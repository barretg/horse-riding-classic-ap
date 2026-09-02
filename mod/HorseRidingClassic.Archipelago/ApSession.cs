using System;
using System.Collections.Generic;
using System.Linq;
using Archipelago.MultiClient.Net;
using HorseRidingClassic.Source.Apples;
using HorseRidingClassic.Source.GameState;
using UnityEngine;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// Ties a connection to a save file, and makes the two agree.
    /// </summary>
    /// <remarks>
    /// Everything here runs on the Unity main thread, posted from
    /// <see cref="ArchipelagoClient"/>. This is the implementation of the binding
    /// state machine and the reconcile handshake, PLAN.md sections 3.4.2 and
    /// 3.4.3.
    /// </remarks>
    public static class ApSession
    {
        static Action pendingWork;
        static int pendingFrames;
        static int pendingDeadline;

        /// <summary>Frames to wait past the level being gone before rebinding.</summary>
        const int ResetSettleFrames = 2;

        /// <summary>
        /// How long the rebind will wait for the level to disappear before doing
        /// it anyway. Five seconds at 60fps. A room swap that never completes is
        /// worse than one that completes untidily.
        /// </summary>
        const int ResetDeadlineFrames = 300;

        /// <summary>
        /// True once the player has been through a successful connect and a save
        /// file has been chosen. Play is blocked until then, because the room is
        /// what picks the file (PLAN.md section 2.7).
        /// </summary>
        /// <remarks>
        /// Also false for the few frames of a room swap. During those the old
        /// level is still being torn down and the new save file has not been
        /// chosen yet, so everything that reads or writes game state has to hold
        /// off: sending a check, gating an NPC or handing over a horse in that
        /// window would all be done against the wrong room.
        /// </remarks>
        public static bool CanPlay
        {
            get { return SaveIsolation.IsBound && !Resetting && !SceneReset.Pending; }
        }

        /// <summary>Whether a room swap is in flight.</summary>
        public static bool Resetting
        {
            get { return pendingWork != null; }
        }

        /// <summary>Set while a reset is waiting for the title screen to come up.</summary>
        public static string ResetNotice { get; private set; }

        /// <summary>Whether the player is in a level rather than on the title screen.</summary>
        public static bool InGame { get; set; }

        // ----------------------------------------------------------- connected

        public static void OnConnected(
            ApIdentity identity,
            string slotName,
            SlotOptions options,
            LoginSuccessful login,
            ArchipelagoSession session)
        {
            if (SaveIsolation.IsBound)
            {
                if (!identity.Equals(SaveIsolation.Identity))
                {
                    StartReset(identity, slotName, options);
                    return;
                }

                // The room we are already in. A reconnect must not re-bind: Bind
                // reloads the save file, and doing that under a running level
                // re-applies every apple, cage and checkpoint in it at once,
                // which sounds exactly like the pile-up of noise and respawns it
                // is. Take the slot data, then reconcile and nothing else.
                SaveIsolation.RefreshBinding(slotName, options);
                Reconcile();
                return;
            }

            BindAndReconcile(identity, slotName, options);
        }

        /// <summary>
        /// Connecting to a different room while already bound. The swap is never
        /// applied in place: scene objects hold references into the old save, so
        /// the reset is routed through the title screen (PLAN.md section 3.4.2).
        /// </summary>
        static void StartReset(ApIdentity identity, string slotName, SlotOptions options)
        {
            var previous = SaveIsolation.Identity;
            ResetNotice =
                "Connected to a different room.\n"
                + "Was: " + previous + "\n"
                + "Now: " + identity + "\n"
                + "Returning to the main menu. The previous run has been saved and is kept.";
            ArchipelagoClient.Log(ResetNotice.Replace("\n", " "));

            if (InGame)
            {
                var manager = GameManager.Instance;
                if (manager != null)
                {
                    // Saves and unloads first, which writes to the old identity.
                    manager.LoadMainMenu();
                }
            }

            // Not this frame, and not merely the next one either. SetScenes
            // unloads asynchronously, so the level the player was standing in is
            // still alive and still listening for save events for some frames
            // after LoadMainMenu returns. Rebinding while it is there would load
            // the new room's file into the old room's objects and let them write
            // whatever they had back out over it.
            pendingWork = () => BindAndReconcile(identity, slotName, options);
            pendingFrames = ResetSettleFrames;
            pendingDeadline = ResetDeadlineFrames;
        }

        static void BindAndReconcile(ApIdentity identity, string slotName, SlotOptions options)
        {
            // Whether this process has had a room before. The first bind of a
            // session does not need the world put back: nothing has loaded a save
            // into it yet, so it is already pristine, and reloading it would be
            // pure cost on every launch.
            var hadRoom = SaveIsolation.IsBound;

            var changed = SaveIsolation.Bind(identity, slotName, options);
            if (changed && hadRoom)
            {
                // A different room means a different save, and the world is still
                // showing the last one: the area scenes are loaded once at bootup
                // and never unloaded, so every door a UnityEvent opened is still
                // open. Put the world back (SceneReset).
                SceneReset.Request();
            }

            Reconcile();
        }

        // --------------------------------------------------------- handshake

        /// <summary>
        /// Makes the local record and the server agree, in both directions.
        /// </summary>
        public static void Reconcile()
        {
            var sidecar = SaveIsolation.Sidecar;
            var server = ArchipelagoClient.ServerCheckedLocations();
            var local = sidecar.AllKnownChecks();

            // 1. The server has it and we do not: apply it locally, so the apple
            //    despawns or the cage reads as freed.
            var serverOnly = new List<long>();
            foreach (var location in server)
            {
                if (!local.Contains(location))
                {
                    serverOnly.Add(location);
                }
            }

            foreach (var location in serverOnly)
            {
                SaveIsolation.ApplyServerCheck(location);
            }

            SaveIsolation.Acknowledge(server);

            // 2. We have it and the server does not: send the whole set in one
            //    packet. LocationChecks is set-valued, so an overlapping resend
            //    costs nothing.
            var localOnly = local.Where(location => !server.Contains(location)).ToList();
            if (localOnly.Count > 0)
            {
                if (ApConfig.StrictServerAuthority != null && ApConfig.StrictServerAuthority.Value)
                {
                    // Off by default. Silently deleting progress is worse than the
                    // failure it prevents (PLAN.md section 3.4.3).
                    ArchipelagoClient.Log(
                        "StrictServerAuthority is on: discarding " + localOnly.Count
                        + " local checks the server does not have");
                    DiscardLocalChecks(localOnly);
                }
                else
                {
                    ArchipelagoClient.Log("sending " + localOnly.Count + " checks the server is missing");
                    SaveIsolation.Flush();
                    ArchipelagoClient.SendChecks(localOnly);
                }
            }

            // 3. Received state is rebuilt, never appended to. A fresh session
            //    replays from index 0, so ItemApplier only has to start empty.
            ItemApplier.RebuildFromServer();

            // 4. Recompute everything derived from the rebuilt state.
            ApState.NotifyChanged();

            // 5. A goal taken while the connection was down. The golden apple
            //    can only be collected once, so nothing else will ever raise this
            //    again; the handshake is the retry.
            GoalHandler.ReportGoal();

            // 6. Make it durable, so a connection that drops immediately after
            //    this still leaves a consistent save behind.
            GameRefs.Save();
            SaveIsolation.Flush();

            ArchipelagoClient.Log(
                "reconciled: " + sidecar.CheckedLocations.Count + " checked, "
                + sidecar.UnsentLocations.Count + " pending, "
                + ApState.ReceivedApples + " apples received");
        }

        static void DiscardLocalChecks(IEnumerable<long> locations)
        {
            var sidecar = SaveIsolation.Sidecar;
            foreach (var location in locations)
            {
                sidecar.CheckedLocations.Remove(location);
                sidecar.UnsentLocations.Remove(location);
                SaveIsolation.RevertCheck(location);
            }

            SaveIsolation.MarkDirty();
        }

        // -------------------------------------------------------------- events

        public static void OnChecksAcknowledged(IEnumerable<long> locations)
        {
            SaveIsolation.Acknowledge(locations);
            SaveIsolation.FlushIfDirty();
        }

        public static void OnDisconnected(bool clean)
        {
            if (!clean)
            {
                // The next connect re-runs the handshake from scratch anyway, so
                // there is nothing to repair here beyond keeping the record. Play
                // continues: the sidecar is the offline queue, and it is already
                // durable (PLAN.md section 3.4.4).
                var pending = LocationSender.PendingCount;
                ArchipelagoClient.Log(pending > 0
                    ? "connection lost; " + pending
                      + " checks are buffered and will be sent when it returns"
                    : "connection lost; keep playing, checks will be buffered until it returns");

                if (SaveIsolation.Sidecar.GoldenAppleTaken && !SaveIsolation.Sidecar.GoalReported)
                {
                    ArchipelagoClient.Log(
                        "the goal has not reached the server yet; it will be sent on "
                        + "the next connection");
                }
            }

            SaveIsolation.Flush();
        }

        /// <summary>
        /// Runs a deferred rebind once the level it was waiting on is gone.
        /// Called from ApRuntime.Update.
        /// </summary>
        public static void Pump()
        {
            var work = pendingWork;
            if (work == null)
            {
                return;
            }

            pendingDeadline--;
            if (pendingDeadline > 0)
            {
                if (LevelStillLoaded())
                {
                    // Restart the settle count: the level going away is the event
                    // being waited on, not the frames themselves.
                    pendingFrames = ResetSettleFrames;
                    return;
                }

                if (pendingFrames-- > 0)
                {
                    return;
                }
            }

            pendingWork = null;
            work();
        }

        /// <summary>
        /// Whether any part of a playable level is still in the scene.
        /// </summary>
        /// <remarks>
        /// Apple is the cheapest honest proxy: there are a hundred of them in the
        /// level and none anywhere else, so finding one means the teardown has
        /// not finished. Only ever called during the handful of frames a room
        /// swap takes.
        /// </remarks>
        static bool LevelStillLoaded()
        {
            return UnityEngine.Object.FindAnyObjectByType<Apple>() != null;
        }

        public static void ClearResetNotice()
        {
            ResetNotice = null;
        }
    }
}
