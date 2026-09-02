using System;
using HorseRidingClassic.Archipelago.Data;
using HorseRidingClassic.Archipelago.Patches;
using HorseRidingClassic.Source.GameState;
using UnityEngine;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// Turns received items into game state, on the Unity main thread.
    /// </summary>
    /// <remarks>
    /// Items are applied by walking the session's own received list rather than by
    /// consuming an event queue. The list is the server's replay, indexed from
    /// zero, so applying a prefix of it is idempotent and a reconnect cannot
    /// double count: reset the index, walk again, land on the same state.
    /// </remarks>
    public static class ItemApplier
    {
        static int appliedCount;

        /// <summary>Whether the queue is currently held up by a paused clock.</summary>
        static bool deferredForPause;

        /// <summary>Whether the "no more breedings after the goal" line has been said.</summary>
        static bool breedingRetired;

        public static int AppliedCount
        {
            get { return appliedCount; }
        }

        /// <summary>
        /// Discards local received state and replays the server's list from the
        /// start. Step 3 of the reconcile handshake.
        /// </summary>
        public static void RebuildFromServer()
        {
            if (ArchipelagoClient.ReceivedItems() == null)
            {
                // No session to replay from, which means the socket went away
                // between connecting and getting here. Clearing now would strip
                // every item the player holds and leave nothing to put them back:
                // gates would slam shut, NPCs re-lock and cages re-lock, all for a
                // connection that is already being retried. Keep what we have.
                ArchipelagoClient.Log(
                    "the connection went away before the item replay arrived; "
                    + "keeping the items already applied");
                return;
            }

            appliedCount = 0;
            breedingRetired = false;
            ApState.ClearReceived();
            SyncFromSession(silent: true);
        }

        /// <summary>Applies anything the server has sent since the last call.</summary>
        public static void SyncFromSession(bool silent = false)
        {
            var items = ArchipelagoClient.ReceivedItems();
            if (items == null || items.Count <= appliedCount)
            {
                return;
            }

            var changed = false;

            for (var index = appliedCount; index < items.Count; index++)
            {
                var name = ArchipelagoClient.ResolveItemName(items[index]);
                ApState.ApplyItem(name);
                changed = true;

                if (!silent && !string.IsNullOrEmpty(name))
                {
                    ArchipelagoClient.Log("received " + name);
                }
            }

            appliedCount = items.Count;

            if (!changed)
            {
                return;
            }

            ApState.NotifyChanged();
        }

        /// <summary>
        /// How many breeding cutscenes have been earned in total, from received
        /// apples and from Breeding Time items.
        /// </summary>
        /// <remarks>
        /// Breeding is redirected from collected apples to received ones
        /// (PLAN.md section 3.2): picking an apple up no longer earns a horse,
        /// because picking one up no longer gives you an apple.
        /// <para>
        /// Vanilla skips the trigger on the very last apple so the ending is not
        /// interrupted by a breeding menu. Capping the count one short of the
        /// pool reproduces that without the side effect the old inline check had,
        /// where receiving the whole pool in one go tripped the "at the end
        /// already" test and cancelled every horse the player was owed.
        /// </para>
        /// </remarks>
        static int BreedsEarned()
        {
            // Breeding Time items are horses in their own right and do not go
            // through the apple maths at all, so they still count when no apple
            // has loaded to tell us the divisor.
            var earned = ApState.ReceivedBreedingTime;

            var needed = GameRefs.ApplesNeededForBreeding;
            if (needed <= 0)
            {
                return earned;
            }

            var apples = ApState.ReceivedApples;
            var ceiling = ApState.Options.ApplesInPool;
            if (ceiling > 0 && apples > ceiling - 1)
            {
                apples = ceiling - 1;
            }

            return apples <= 0 ? earned : earned + apples / needed;
        }

        /// <summary>
        /// Hands over one owed horse per breeding, in order, as fast as the game
        /// will take them.
        /// </summary>
        /// <remarks>
        /// A queue rather than a single trigger, because received apples arrive in
        /// bursts in a way collected ones never did: ten at once from a released
        /// hoard, or a hundred replayed on the connect after an evening offline.
        /// Each of those is a horse the player is owed, and firing the cutscene
        /// once would quietly eat the rest.
        /// <para>
        /// The latch is the game's own New Horse Owed flag, which the breeding
        /// menu clears when it finishes. Waiting on it means the next horse is
        /// offered when the last one is done, and never while a cutscene is on
        /// screen. Anything still owed when the game is closed is still owed on
        /// the next load, because the counter is in the sidecar and the flag is
        /// in the save.
        /// </para>
        /// </remarks>
        public static void PumpBreeding()
        {
            if (!ApSession.InGame || !ApSession.CanPlay)
            {
                return;
            }

            var sidecar = SaveIsolation.Sidecar;
            var earned = BreedsEarned();

            if (!sidecar.BreedsDelivered.HasValue)
            {
                // A save from before the queue existed. It handed its horses out
                // under the old one-per-sync rule and kept no count, so the only
                // safe reading of it is "square". Counting it as zero instead is
                // what dumps a whole run's worth of cutscenes on someone the
                // first time they load an older save.
                sidecar.BreedsDelivered = earned;
                SaveIsolation.Flush();
                return;
            }

            var delivered = sidecar.BreedsDelivered.Value;
            if (delivered >= earned)
            {
                deferredForPause = false;
                return;
            }

            if (sidecar.GoldenAppleTaken)
            {
                // The run is over. Apples keep arriving afterwards, because other
                // players keep finding them, and a horse per ten of those is a
                // cutscene every few seconds for someone who is only still here
                // to sweep the remaining checks. Write the queue off rather than
                // letting it build, so this cannot come back later either.
                if (!breedingRetired)
                {
                    breedingRetired = true;
                    ArchipelagoClient.Log(
                        "the golden apple is collected, so breedings are no longer "
                        + "handed out");
                }

                sidecar.BreedsDelivered = earned;
                SaveIsolation.Flush();
                deferredForPause = false;
                return;
            }

            var newHorseOwed = GameRefs.NewHorseOwed;
            if (newHorseOwed == null || newHorseOwed.Value)
            {
                // Either the flag has not resolved yet, or a breeding is already
                // owed and possibly on screen. Both are "come back next frame".
                return;
            }

            // Never start a breeding while the clock is stopped. PauseMenu sets
            // timeScale to zero, and HorseBreedingMenu drives its whole entrance
            // through coroutines that wait on scaled time, so a cutscene started
            // here arrives frozen on the first frame of a fade and never
            // advances. Waiting is also what section 3.2 promised: apples that
            // land while the game is paused are owed, not lost, and the queue
            // drains the moment play resumes.
            if (Time.timeScale <= 0f)
            {
                if (!deferredForPause)
                {
                    deferredForPause = true;
                    ArchipelagoClient.Log(
                        "breeding is waiting for you to unpause");
                }

                return;
            }

            deferredForPause = false;

            // Start first, count second. If the handover cannot happen this frame
            // after all, the horse stays owed rather than being marked delivered
            // and quietly lost.
            if (StartBreeding())
            {
                sidecar.BreedsDelivered = delivered + 1;
                SaveIsolation.Flush();
            }
        }

        /// <summary>
        /// Hands over one horse outside the queue, for the final-race failsafe.
        /// </summary>
        /// <remarks>
        /// Deliberately does not touch <c>BreedsDelivered</c>. That counter is the
        /// record of what the received items have paid for, and a failsafe horse
        /// is not something the multiworld sent; charging it against the queue
        /// would cancel a horse the player is separately owed
        /// (PLAN.md section 2.12).
        /// </remarks>
        public static bool RequestBreedingNow()
        {
            if (!ApSession.InGame || !ApSession.CanPlay)
            {
                return false;
            }

            return StartBreeding();
        }

        /// <summary>
        /// Puts the game into the breeding scene, or reports why it cannot.
        /// </summary>
        static bool StartBreeding()
        {
            var newHorseOwed = GameRefs.NewHorseOwed;
            if (newHorseOwed == null || newHorseOwed.Value)
            {
                return false;
            }

            if (Time.timeScale <= 0f)
            {
                return false;
            }

            // Everything that can refuse is checked before the flag is written, so
            // a refusal cannot leave a horse owed in the save but uncounted here.
            var manager = GameManager.Instance;
            if (manager == null)
            {
                return false;
            }

            newHorseOwed.Value = true;
            GameRefs.Save();
            manager.LoadBreeding();
            return true;
        }

        /// <summary>
        /// Pushes current state back onto every registered scene object. Cheap, and
        /// the only way an item arriving for an already-finished quest takes effect
        /// without something else poking the group (PLAN.md section 3.2).
        /// </summary>
        public static void RefreshWorld()
        {
            ApState.ApplyingItems = true;
            try
            {
                AppleGroupPatches.RefreshAll();
                GlueFactoryCagePatches.RefreshAll();
                AppleGatePatches.RefreshAll();
                RebelMartyrPatches.RefreshAll();
                DoctorEvilPatches.RefreshAll();
            }
            catch (Exception error)
            {
                if (GameRefs.Log != null)
                {
                    GameRefs.Log.LogError("failed to refresh the world: " + error);
                }
            }
            finally
            {
                ApState.ApplyingItems = false;
            }
        }
    }
}
