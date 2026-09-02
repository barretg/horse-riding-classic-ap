using System;
using HorseRidingClassic.Archipelago.Data;
using HorseRidingClassic.Archipelago.Patches;
using HorseRidingClassic.Source.GameState;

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
            appliedCount = 0;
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
        /// How many breeding cutscenes the received apples have earned in total.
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
            var needed = GameRefs.ApplesNeededForBreeding;
            if (needed <= 0)
            {
                return 0;
            }

            var apples = ApState.ReceivedApples;
            var ceiling = ApState.Options.ApplesInPool;
            if (ceiling > 0 && apples > ceiling - 1)
            {
                apples = ceiling - 1;
            }

            return apples <= 0 ? 0 : apples / needed;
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
            if (sidecar.BreedsDelivered >= earned)
            {
                return;
            }

            var newHorseOwed = GameRefs.NewHorseOwed;
            if (newHorseOwed == null || newHorseOwed.Value)
            {
                // Either no apple has loaded to lend us the reference yet, or a
                // breeding is already owed and possibly on screen. Both are
                // "come back next frame".
                return;
            }

            sidecar.BreedsDelivered++;
            SaveIsolation.Flush();

            newHorseOwed.Value = true;
            GameRefs.Save();

            var manager = GameManager.Instance;
            if (manager != null)
            {
                manager.LoadBreeding();
            }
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
