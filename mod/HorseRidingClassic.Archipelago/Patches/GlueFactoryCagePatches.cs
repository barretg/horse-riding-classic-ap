using System.Collections.Generic;
using HarmonyLib;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// The 19 cages: locations in every configuration, gated by the Tooth
    /// Sharpener (PLAN.md section 2.5).
    /// </summary>
    /// <remarks>
    /// Until the Tooth Sharpener arrives the wire-chewing trigger is switched
    /// off, so no cage can be opened at all. When it arrives, all 19 become
    /// openable at once.
    /// </remarks>
    [HarmonyPatch(typeof(GlueFactoryCage))]
    public static class GlueFactoryCagePatches
    {
        static readonly List<GlueFactoryCage> Cages = new List<GlueFactoryCage>();

        static readonly AccessTools.FieldRef<GlueFactoryCage, int> IndexRef =
            AccessTools.FieldRefAccess<GlueFactoryCage, int>("index");

        static readonly AccessTools.FieldRef<GlueFactoryCage, bool> OpenRef =
            AccessTools.FieldRefAccess<GlueFactoryCage, bool>("open");

        static readonly AccessTools.FieldRef<GlueFactoryCage, TriggerEnterEvent> WiresEatenRef =
            AccessTools.FieldRefAccess<GlueFactoryCage, TriggerEnterEvent>("wiresEatenEvent");

        [HarmonyPostfix]
        [HarmonyPatch("OnEnable")]
        public static void OnEnablePostfix(GlueFactoryCage __instance)
        {
            if (!Cages.Contains(__instance))
            {
                Cages.Add(__instance);
            }

            ApplyToothGate(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch("OnDisable")]
        public static void OnDisablePostfix(GlueFactoryCage __instance)
        {
            Cages.Remove(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch("OnLoaded")]
        public static void OnLoadedPostfix(GlueFactoryCage __instance)
        {
            ApplyToothGate(__instance);
        }

        /// <summary>
        /// Sends the check, then lets vanilla free the horse.
        /// </summary>
        /// <remarks>
        /// Guarded on the cage not already being open, because vanilla returns
        /// early in that case and a resend would be a lie about a new check. The
        /// original still runs, so the popup and the save write are untouched.
        /// </remarks>
        [HarmonyPrefix]
        [HarmonyPatch("CageOpened")]
        public static bool CageOpenedPrefix(GlueFactoryCage __instance)
        {
            if (OpenRef(__instance))
            {
                return true;
            }

            LocationSender.SendCage(IndexRef(__instance));
            return true;
        }

        static void ApplyToothGate(GlueFactoryCage cage)
        {
            if (cage == null)
            {
                return;
            }

            var trigger = WiresEatenRef(cage);
            if (trigger == null)
            {
                return;
            }

            // Disabling the component is enough: OnTriggerEnter does not fire on a
            // disabled behaviour. OnLoaded calls InvokeOnCollected directly for a
            // cage that is already open, which is unaffected and should be.
            var allowed = ApState.HasToothSharpener;
            if (trigger.enabled != allowed)
            {
                trigger.enabled = allowed;
            }
        }

        public static void RefreshAll()
        {
            for (var index = Cages.Count - 1; index >= 0; index--)
            {
                var cage = Cages[index];
                if (cage == null)
                {
                    Cages.RemoveAt(index);
                    continue;
                }

                ApplyToothGate(cage);
            }
        }
    }
}
