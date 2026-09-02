using HarmonyLib;
using HorseRidingClassic.Source.Common;
using HorseRidingClassic.Source.SaveSystem;
using UnityEngine;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// Rebinds the golden apple grate, and does not inherit the vanilla bug.
    /// </summary>
    /// <remarks>
    /// Vanilla wires the grate to <c>Golden Apple Collected</c> with
    /// <c>enableIf = false</c>, so it re-closes on any reload where the apple has
    /// not been taken yet. Since the rebel martyr will not reappear once their
    /// interaction is marked complete, a player who talks to the rebel and then
    /// reloads before grabbing the apple is locked out permanently. In vanilla
    /// that is an annoyance at the very end of the game. In a randomiser it is an
    /// unrecoverable run, so the grate is rebound to the interaction flag instead
    /// (PLAN.md sections 1.8, 3.2).
    /// </remarks>
    [HarmonyPatch(typeof(EnabledIfBoolSaveEntry))]
    public static class GratePatches
    {
        const string HolderName = "Enable Golden Apple Grate";
        const string TargetName = "Grate";

        static readonly AccessTools.FieldRef<EnabledIfBoolSaveEntry, bool> EnableIfRef =
            AccessTools.FieldRefAccess<EnabledIfBoolSaveEntry, bool>("enableIf");

        static readonly AccessTools.FieldRef<EnabledIfBoolSaveEntry, GameObject> TargetRef =
            AccessTools.FieldRefAccess<EnabledIfBoolSaveEntry, GameObject>("target");

        static readonly AccessTools.FieldRef<EnabledIfBoolSaveEntry, BoolSaveEntry> SaveEntryRef =
            AccessTools.FieldRefAccess<EnabledIfBoolSaveEntry, BoolSaveEntry>("saveEntry");

        [HarmonyPrefix]
        [HarmonyPatch("Check")]
        public static bool CheckPrefix(EnabledIfBoolSaveEntry __instance)
        {
            if (!IsGrate(__instance))
            {
                return true;
            }

            var interaction = GameRefs.RebelMartyrInteractionCompleted;
            if (interaction == null)
            {
                // The martyr has not loaded yet, so the flag is unknown. Vanilla
                // behaviour is right at that point anyway: nobody has talked to
                // the rebel in a scene that is not loaded.
                return true;
            }

            var target = TargetRef(__instance);
            if (target == null)
            {
                return true;
            }

            var open = interaction.Value;
            if (target.activeSelf == open)
            {
                target.SetActive(!open);
            }

            return false;
        }

        static bool IsGrate(EnabledIfBoolSaveEntry component)
        {
            if (component == null)
            {
                return false;
            }

            if (component.gameObject.name == HolderName)
            {
                return true;
            }

            // Fallback identification, in case the holder is ever renamed: the
            // grate is the only enableIf-false binding whose target is the Grate.
            var target = TargetRef(component);
            return target != null
                   && target.name == TargetName
                   && !EnableIfRef(component)
                   && SaveEntryRef(component) != null;
        }
    }
}
