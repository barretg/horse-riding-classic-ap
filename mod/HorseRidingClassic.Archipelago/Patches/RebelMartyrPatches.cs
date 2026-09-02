using System.Collections.Generic;
using HarmonyLib;
using HorseRidingClassic.Source.SaveSystem;
using UnityEngine;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// The rebel martyr, who is the real final gate (PLAN.md section 1.8).
    /// </summary>
    /// <remarks>
    /// Vanilla shows the martyr once all 19 cages are free. The randomiser shows
    /// them once the apple goal is met, and additionally requires the horses only
    /// when include_horses applies, which the APWorld has already resolved against
    /// the goal mode.
    /// </remarks>
    [HarmonyPatch(typeof(EnableRebelMartyr))]
    public static class RebelMartyrPatches
    {
        static readonly List<EnableRebelMartyr> Martyrs = new List<EnableRebelMartyr>();

        static readonly AccessTools.FieldRef<EnableRebelMartyr, HorseCageDataListSaveEntry> CagesRef =
            AccessTools.FieldRefAccess<EnableRebelMartyr, HorseCageDataListSaveEntry>("horseCageDatas");

        static readonly AccessTools.FieldRef<EnableRebelMartyr, GameObject> ContentRef =
            AccessTools.FieldRefAccess<EnableRebelMartyr, GameObject>("content");

        static readonly AccessTools.FieldRef<EnableRebelMartyr, BoolSaveEntry> InteractionCompletedRef =
            AccessTools.FieldRefAccess<EnableRebelMartyr, BoolSaveEntry>("interactionCompleted");

        [HarmonyPostfix]
        [HarmonyPatch("OnEnable")]
        public static void OnEnablePostfix(EnableRebelMartyr __instance)
        {
            if (!Martyrs.Contains(__instance))
            {
                Martyrs.Add(__instance);
            }

            // The grate patch needs this entry and has no other way to reach it,
            // so grab it while a component that owns one is in front of us.
            if (GameRefs.RebelMartyrInteractionCompleted == null)
            {
                GameRefs.RebelMartyrInteractionCompleted = InteractionCompletedRef(__instance);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch("OnDisable")]
        public static void OnDisablePostfix(EnableRebelMartyr __instance)
        {
            Martyrs.Remove(__instance);
        }

        [HarmonyPrefix]
        [HarmonyPatch("UpdateVisibility")]
        public static bool UpdateVisibilityPrefix(EnableRebelMartyr __instance)
        {
            Refresh(__instance);
            return false;
        }

        static void Refresh(EnableRebelMartyr martyr)
        {
            if (martyr == null)
            {
                return;
            }

            var content = ContentRef(martyr);
            if (content == null)
            {
                return;
            }

            var completed = InteractionCompletedRef(martyr);
            if (completed != null && completed.Value)
            {
                if (content.activeSelf)
                {
                    content.SetActive(false);
                }

                return;
            }

            var visible = ApState.AppleGoalMet;

            if (visible && ApState.RequireHorses)
            {
                var cages = CagesRef(martyr);

                // Vanilla compares against the list count rather than a literal
                // 19, because the list fills in from the scene. Keep that.
                visible = cages != null
                          && cages.Value != null
                          && cages.Value.Count > 0
                          && cages.Value.Count == cages.TotalFreed;
            }

            if (content.activeSelf != visible)
            {
                content.SetActive(visible);
            }
        }

        /// <summary>
        /// Re-runs the visibility decision on state changes, not only on cage
        /// changes. Without this, the apple that satisfies the goal would not make
        /// the martyr appear until some cage happened to move.
        /// </summary>
        public static void RefreshAll()
        {
            for (var index = Martyrs.Count - 1; index >= 0; index--)
            {
                var martyr = Martyrs[index];
                if (martyr == null)
                {
                    Martyrs.RemoveAt(index);
                    continue;
                }

                Refresh(martyr);
            }
        }
    }
}
