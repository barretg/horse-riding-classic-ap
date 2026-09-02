using System.Collections.Generic;
using HarmonyLib;
using HorseRidingClassic.Archipelago.Data;
using HorseRidingClassic.Source.Apples.Groups;
using UnityEngine;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// NPC apple groups: visible only when the quest is done AND the item has
    /// arrived (PLAN.md section 2.6).
    /// </summary>
    /// <remarks>
    /// The quest path is deliberately left intact. An unlock item grants
    /// permission rather than conjuring apples, so the player still has to win the
    /// race, beat the wizard or collect the crystals. Order does not matter: a
    /// quest finished before the item arrives is not wasted, and neither is an
    /// item that arrives before the quest.
    /// <para>
    /// The mod keeps its own persisted record of completions because only four of
    /// the twelve groups restore themselves after a reload in vanilla
    /// (PLAN.md section 1.5). Repairing the other eight falls out of doing this
    /// at all.
    /// </para>
    /// </remarks>
    [HarmonyPatch(typeof(AppleGroup))]
    public static class AppleGroupPatches
    {
        static readonly List<AppleGroup> Groups = new List<AppleGroup>();

        static readonly AccessTools.FieldRef<AppleGroup, GameObject> ContentRef =
            AccessTools.FieldRefAccess<AppleGroup, GameObject>("content");

        [HarmonyPostfix]
        [HarmonyPatch("OnEnable")]
        public static void OnEnablePostfix(AppleGroup __instance)
        {
            if (!Groups.Contains(__instance))
            {
                Groups.Add(__instance);
            }

            Refresh(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch("OnDisable")]
        public static void OnDisablePostfix(AppleGroup __instance)
        {
            Groups.Remove(__instance);
        }

        /// <summary>
        /// Intercepts every enable request, from whatever source.
        /// </summary>
        /// <remarks>
        /// An enable that did not come from the mod is a genuine quest completion,
        /// which is exactly the signal the mod wants to persist. Whether it then
        /// shows anything is a separate question, answered by the AND.
        /// </remarks>
        [HarmonyPrefix]
        [HarmonyPatch("OnSetEnable")]
        public static bool OnSetEnablePrefix(AppleGroup __instance, AppleGroupId id, bool enabled)
        {
            if (__instance.Id != id)
            {
                // Vanilla no-ops here anyway; skipping saves a coroutine.
                return false;
            }

            var groupName = __instance.gameObject.name;
            if (GroupTable.ItemForGameObject(groupName) == null)
            {
                // Not one of the twelve the randomiser owns. Leave it to vanilla.
                return true;
            }

            if (enabled && !ApState.ApplyingItems)
            {
                ApState.MarkQuestCompleted(groupName);
            }

            Refresh(__instance);
            return false;
        }

        static void Refresh(AppleGroup group)
        {
            if (group == null)
            {
                return;
            }

            var content = ContentRef(group);
            if (content == null)
            {
                return;
            }

            var groupName = group.gameObject.name;
            if (GroupTable.ItemForGameObject(groupName) == null)
            {
                return;
            }

            var visible = ApState.GroupVisible(groupName);
            if (content.activeSelf != visible)
            {
                content.SetActive(visible);
            }
        }

        /// <summary>
        /// Re-asserts visibility on every registered group.
        /// </summary>
        /// <remarks>
        /// Called once a frame, which sounds excessive and is not. Each call is a
        /// bool compare against activeSelf and a SetActive only on a real change.
        /// It buys immunity from every other route the game has into these
        /// objects, and there are several: WizardAppleGroup is toggled by an
        /// EnabledIfBoolSaveEntry that never goes through AppleGroup at all, and
        /// three more are re-fired by EventIfBoolSaveEntry on load.
        /// </remarks>
        public static void RefreshAll()
        {
            for (var index = Groups.Count - 1; index >= 0; index--)
            {
                var group = Groups[index];
                if (group == null)
                {
                    Groups.RemoveAt(index);
                    continue;
                }

                Refresh(group);
            }
        }
    }
}
