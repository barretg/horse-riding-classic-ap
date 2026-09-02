using HarmonyLib;
using HorseRidingClassic.Source.Common;
using HorseRidingClassic.Source.SaveSystem;
using UnityEngine;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// The glue factory's first grate, which the randomiser opens on arrival.
    /// </summary>
    /// <remarks>
    /// Vanilla keeps this one shut until "Intro Grate Opened", which is set by
    /// driving into a powerbox that the IntroRebel enables during the factory's
    /// tutorial. That is a fine sequence to play through the first time and a
    /// hostile one to leave in a randomiser, where the factory is somewhere you
    /// arrive at with a specific errand and the grate is lethal to touch. The
    /// door into the factory already cost the player factory_access apples, so
    /// getting past the very next obstacle is not a gate worth keeping.
    /// <para>
    /// Only this grate is touched. The one in front of the golden apple is the
    /// real gate and is left alone: it opens for the rebel martyr, who appears on
    /// the goal condition (PLAN.md sections 1.8, 3.3).
    /// </para>
    /// </remarks>
    [HarmonyPatch(typeof(EnabledIfBoolSaveEntry))]
    public static class GratePatches
    {
        /// <summary>
        /// The save entry the intro grate is bound to. Identifying the grate by
        /// the entry rather than by the target's name matters: every grate in the
        /// factory has a target called exactly "Grate", so a looser test catches
        /// the golden apple's grate too and welds the ending shut.
        /// </summary>
        const string IntroGrateEntry = "Intro Grate Opened";

        static readonly AccessTools.FieldRef<EnabledIfBoolSaveEntry, GameObject> TargetRef =
            AccessTools.FieldRefAccess<EnabledIfBoolSaveEntry, GameObject>("target");

        static readonly AccessTools.FieldRef<EnabledIfBoolSaveEntry, BoolSaveEntry> SaveEntryRef =
            AccessTools.FieldRefAccess<EnabledIfBoolSaveEntry, BoolSaveEntry>("saveEntry");

        [HarmonyPrefix]
        [HarmonyPatch("Check")]
        public static bool CheckPrefix(EnabledIfBoolSaveEntry __instance)
        {
            if (!ApSession.CanPlay || !IsIntroGrate(__instance))
            {
                return true;
            }

            var target = TargetRef(__instance);
            if (target == null)
            {
                return true;
            }

            // Being inside the factory at all means the gate outside it opened,
            // so this is only ever asserting what the player already paid for.
            // Below the threshold, vanilla decides, which keeps the tutorial
            // intact for anyone who gets here another way.
            if (ApState.ReceivedApples < ApState.Options.FactoryAccess)
            {
                return true;
            }

            if (target.activeSelf)
            {
                target.SetActive(false);
            }

            return false;
        }

        static bool IsIntroGrate(EnabledIfBoolSaveEntry component)
        {
            if (component == null)
            {
                return false;
            }

            var entry = SaveEntryRef(component);
            return entry != null && entry.name == IntroGrateEntry;
        }
    }
}
