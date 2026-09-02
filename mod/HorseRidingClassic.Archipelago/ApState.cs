using System;
using System.Collections.Generic;
using HorseRidingClassic.Archipelago.Data;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// Everything the game asks the multiworld about, in one place.
    /// </summary>
    /// <remarks>
    /// The central inversion of PLAN.md section 2.3 lives here: the game keeps
    /// counting apples it has picked up, and this class counts apples the
    /// multiworld has sent. The two are deliberately not the same number, and
    /// the patches decide which one each consumer should read.
    /// <para>
    /// Received state is never persisted. It is rebuilt from the server's
    /// ReceivedItems replay on every connect, which is what makes local drift
    /// impossible by construction (PLAN.md section 3.4.1).
    /// </para>
    /// </remarks>
    public static class ApState
    {
        public static SlotOptions Options = new SlotOptions();

        public static int ReceivedApples { get; private set; }

        public static bool HasToothSharpener { get; private set; }

        /// <summary>
        /// Breeding Time items received. Each one is a horse owed, on top of the
        /// horses the received apples have earned.
        /// </summary>
        /// <remarks>
        /// A pool smaller than 99 apples hands out fewer horses than vanilla
        /// would, and horses are the game's speed. These make up the difference
        /// (PLAN.md section 4.4).
        /// </remarks>
        public static int ReceivedBreedingTime { get; private set; }

        static readonly HashSet<string> ReceivedUnlocks = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// NPC quests the player has finished, keyed by AppleGroup GameObject name.
        /// Persisted in the sidecar, because eight of the twelve groups do not
        /// restore themselves after a reload in vanilla (PLAN.md sections 1.5, 2.6).
        /// </summary>
        static readonly HashSet<string> QuestCompleted = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Raised after any change to received items or quest state.</summary>
        public static event Action Changed;

        /// <summary>
        /// Set while ItemApplier is driving a group on, so the AppleGroup patch can
        /// tell an item-driven enable from a genuine quest completion.
        /// </summary>
        public static bool ApplyingItems;

        // ------------------------------------------------------------ predicates

        /// <summary>
        /// Whether the apple half of the goal condition is satisfied. Drives the
        /// rebel martyr only; the area gates are driven by <see cref="ReceivedApples"/>
        /// in both modes (PLAN.md sections 2.4, 3.3).
        /// </summary>
        public static bool AppleGoalMet
        {
            get
            {
                return Options.GoalIsReceived
                    ? ReceivedApples >= Options.AppleGoalRequirement
                    : GameRefs.TotalCollected >= Options.AppleGoalRequirement;
            }
        }

        /// <summary>
        /// Whether the grate additionally needs all 19 horses. The APWorld has
        /// already applied the "collect mode only" rule, so this is just the flag.
        /// </summary>
        public static bool RequireHorses
        {
            get { return Options.IncludeHorses; }
        }

        public static bool HasUnlock(string item)
        {
            return item != null && ReceivedUnlocks.Contains(item);
        }

        public static bool IsQuestCompleted(string groupName)
        {
            return groupName != null && QuestCompleted.Contains(groupName);
        }

        /// <summary>
        /// The AND from PLAN.md section 2.6: an unlock item grants permission, and
        /// the player still has to finish the quest. Order between the two does
        /// not matter.
        /// </summary>
        public static bool GroupVisible(string groupName)
        {
            var item = GroupTable.ItemForGameObject(groupName);
            if (item == null)
            {
                // Not one of the twelve. Leave whatever vanilla decided alone.
                return true;
            }

            return IsQuestCompleted(groupName) && HasUnlock(item);
        }

        /// <summary>
        /// Whether an apple can be picked up at all: its group has to be visible,
        /// which for ungated apples is trivially true.
        /// </summary>
        public static bool AppleAvailable(int saveId)
        {
            string unlock;
            if (!AppleTable.SaveIdToUnlockItem.TryGetValue(saveId, out unlock))
            {
                return true;
            }

            return HasUnlock(unlock);
        }

        // -------------------------------------------------------------- mutation

        public static void MarkQuestCompleted(string groupName)
        {
            if (groupName == null || !QuestCompleted.Add(groupName))
            {
                return;
            }

            SaveIsolation.MarkDirty();
            NotifyChanged();
        }

        public static IEnumerable<string> CompletedQuests
        {
            get { return QuestCompleted; }
        }

        public static void LoadCompletedQuests(IEnumerable<string> names)
        {
            QuestCompleted.Clear();
            if (names != null)
            {
                foreach (var name in names)
                {
                    if (!string.IsNullOrEmpty(name))
                    {
                        QuestCompleted.Add(name);
                    }
                }
            }

            NotifyChanged();
        }

        /// <summary>
        /// Throws away every received item. Called at the start of each connect,
        /// before the server's replay is applied, so a reconnect can never double
        /// count (PLAN.md section 3.4.3 step 3).
        /// </summary>
        public static void ClearReceived()
        {
            ReceivedApples = 0;
            HasToothSharpener = false;
            ReceivedBreedingTime = 0;
            ReceivedUnlocks.Clear();
            NotifyChanged();
        }

        /// <summary>Applies one received item by name. Unknown names are ignored.</summary>
        public static void ApplyItem(string itemName)
        {
            if (string.IsNullOrEmpty(itemName))
            {
                return;
            }

            if (itemName == AppleTable.ItemApple)
            {
                ReceivedApples++;
            }
            else if (itemName == AppleTable.ItemToothSharpener)
            {
                HasToothSharpener = true;
            }
            else if (itemName == AppleTable.ItemBreedingTime)
            {
                ReceivedBreedingTime++;
            }
            else if (itemName == AppleTable.ItemFiller)
            {
                // A carrot. Deliberately does nothing.
            }
            else
            {
                ReceivedUnlocks.Add(itemName);
            }
        }

        public static void NotifyChanged()
        {
            var handler = Changed;
            if (handler == null)
            {
                return;
            }

            try
            {
                handler();
            }
            catch (Exception error)
            {
                // A throwing subscriber must not take the others down with it,
                // and must never abort the packet pump that called us.
                if (GameRefs.Log != null)
                {
                    GameRefs.Log.LogError("ApState.Changed subscriber threw: " + error);
                }
            }
        }
    }
}
