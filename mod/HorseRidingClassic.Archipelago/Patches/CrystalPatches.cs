using HarmonyLib;
using UnityEngine;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// The crystal puzzle, which §2.10 gates through the one thing it has that
    /// resembles an interaction.
    /// </summary>
    /// <remarks>
    /// The crystals were the acknowledged gap in §2.10: there is no NPC here, so
    /// there was no <c>NPCDialogue.OnTriggerEnter</c> to suppress and the puzzle
    /// stayed solvable before its item arrived. The reasoning at the time was
    /// that this is harmless, because §2.6 persists the completion and the apples
    /// appear when the item lands. That is true of the apples and wrong about the
    /// experience: solving a puzzle and being shown nothing at all reads as a
    /// broken mod, and there is no way for the player to tell it was recorded.
    /// <para>
    /// <c>Crystal.ChangeMaterial</c> is the whole interaction. Suppressing it
    /// leaves the crystals sitting on their starting colours and unable to be
    /// cycled, which is the same shape of gate as the red cross on a locked NPC.
    /// The message log carries the reason, rate limited, because unlike an NPC
    /// there is nothing here to draw a marker on.
    /// </para>
    /// </remarks>
    [HarmonyPatch(typeof(Crystal))]
    public static class CrystalPatches
    {
        /// <summary>The unlock item, as named in the APWorld's item table.</summary>
        const string Item = "Crystals";

        /// <summary>Seconds between reminders, so bumping a crystal cannot spam.</summary>
        const float MessageInterval = 20f;

        static float nextMessageTime;

        [HarmonyPrefix]
        [HarmonyPatch("ChangeMaterial")]
        public static bool ChangeMaterialPrefix()
        {
            if (!ApSession.CanPlay || ApState.HasUnlock(Item))
            {
                return true;
            }

            // Real time, not scaled: the puzzle is reachable while a cutscene has
            // slowed the clock, and a reminder that never expires is worse than
            // none.
            if (Time.realtimeSinceStartup >= nextMessageTime)
            {
                nextMessageTime = Time.realtimeSinceStartup + MessageInterval;
                ArchipelagoClient.Log(
                    "the crystals will not turn until Crystals arrives");
            }

            return false;
        }
    }
}
