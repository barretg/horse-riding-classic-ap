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
        /// <summary>Ancestor of both the martyr and the grate they open.</summary>
        const string StorageName = "HorseStorage";

        /// <summary>The grate, relative to <see cref="StorageName"/>.</summary>
        const string GratePath = "Pipe/Grate";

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

                OpenStorageGrate(martyr);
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
        /// Reopens the grate the martyr blew up, after a reload has put it back.
        /// </summary>
        /// <remarks>
        /// The martyr's dialogue disables that grate through a plain UnityEvent
        /// with no save entry behind it, so the grate returns on the next load
        /// while "Rebel Martyr Interaction Completed" stays true and the martyr
        /// does not. In vanilla that strands the player one room short of the
        /// golden apple with nothing left to talk to. Reasserting it from the
        /// flag that did persist is the whole repair (PLAN.md section 1.8).
        /// </remarks>
        static void OpenStorageGrate(EnableRebelMartyr martyr)
        {
            var storage = martyr.transform;
            while (storage != null && storage.gameObject.name != StorageName)
            {
                storage = storage.parent;
            }

            if (storage == null)
            {
                return;
            }

            var grate = storage.Find(GratePath);
            if (grate != null && grate.gameObject.activeSelf)
            {
                grate.gameObject.SetActive(false);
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
