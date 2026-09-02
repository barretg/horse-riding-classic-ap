using System;
using System.Collections.Generic;
using System.Linq;
using Archipelago.MultiClient.Net;
using HorseRidingClassic.Source.GameState;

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

        /// <summary>
        /// True once the player has been through a successful connect and a save
        /// file has been chosen. Play is blocked until then, because the room is
        /// what picks the file (PLAN.md section 2.7).
        /// </summary>
        public static bool CanPlay
        {
            get { return SaveIsolation.IsBound; }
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
            if (SaveIsolation.IsBound && !identity.Equals(SaveIsolation.Identity))
            {
                StartReset(identity, slotName, options);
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

            // One frame later, so the title screen has actually taken over before
            // the file underneath it changes.
            pendingWork = () => BindAndReconcile(identity, slotName, options);
        }

        static void BindAndReconcile(ApIdentity identity, string slotName, SlotOptions options)
        {
            SaveIsolation.Bind(identity, slotName, options);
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

            // 5. Make it durable, so a connection that drops immediately after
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
                // there is nothing to repair here beyond keeping the record.
                ArchipelagoClient.Log("connection lost; checks will be buffered until it returns");
            }

            SaveIsolation.FlushIfDirty();
        }

        /// <summary>Runs work deferred by one frame. Called from ApRuntime.Update.</summary>
        public static void Pump()
        {
            var work = pendingWork;
            if (work == null)
            {
                return;
            }

            pendingWork = null;
            work();
        }

        public static void ClearResetNotice()
        {
            ResetNotice = null;
        }
    }
}
