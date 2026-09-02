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

        /// <summary>Received apples at the last breeding trigger.</summary>
        static int lastBreedingApples;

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

            // Whatever the run was already at is the baseline: reconnecting must
            // not fire a breeding cutscene for every apple received so far.
            lastBreedingApples = ApState.ReceivedApples;
        }

        /// <summary>Applies anything the server has sent since the last call.</summary>
        public static void SyncFromSession(bool silent = false)
        {
            var items = ArchipelagoClient.ReceivedItems();
            if (items == null || items.Count <= appliedCount)
            {
                return;
            }

            var applesBefore = ApState.ReceivedApples;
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

            if (!silent)
            {
                TriggerBreedingIfDue(applesBefore);
            }
        }

        /// <summary>
        /// The breeding cutscene, redirected from collected apples to received
        /// ones (PLAN.md section 3.2). Picking an apple up no longer earns a
        /// horse, because picking one up no longer gives you an apple.
        /// </summary>
        static void TriggerBreedingIfDue(int applesBefore)
        {
            var needed = GameRefs.ApplesNeededForBreeding;
            if (needed <= 0 || !ApSession.InGame)
            {
                return;
            }

            var now = ApState.ReceivedApples;
            if (now <= applesBefore)
            {
                return;
            }

            // Vanilla skips the trigger on the very last apple, so the ending is
            // not interrupted by a breeding menu. The pool size is the equivalent
            // ceiling here.
            var ceiling = ApState.Options.ApplesInPool;
            var crossed = now / needed > lastBreedingApples / needed;
            if (!crossed || now == 0 || (ceiling > 0 && now >= ceiling))
            {
                lastBreedingApples = now;
                return;
            }

            lastBreedingApples = now;

            var newHorseOwed = GameRefs.NewHorseOwed;
            if (newHorseOwed != null)
            {
                newHorseOwed.Value = true;
            }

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
