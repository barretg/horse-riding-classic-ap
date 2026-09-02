using HarmonyLib;
using HorseRidingClassic.Archipelago.Data;
using HorseRidingClassic.Source.Apples;
using HorseRidingClassic.Source.Audio;
using HorseRidingClassic.Source.SaveSystem;
using UnityEngine;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// The central inversion: picking an apple up sends a check and gives you
    /// nothing (PLAN.md sections 2.3, 3.2).
    /// </summary>
    [HarmonyPatch(typeof(Apple))]
    public static class ApplePatches
    {
        static readonly AccessTools.FieldRef<Apple, bool> CollectedRef =
            AccessTools.FieldRefAccess<Apple, bool>("collected");

        static readonly AccessTools.FieldRef<Apple, SoundEffect> CollectedSoundRef =
            AccessTools.FieldRefAccess<Apple, SoundEffect>("collectedSound");

        static readonly AccessTools.FieldRef<Apple, GameObject> CollectUiRef =
            AccessTools.FieldRefAccess<Apple, GameObject>("collectUI");

        static readonly AccessTools.FieldRef<Apple, IntSaveEntry> LastCheckpointRef =
            AccessTools.FieldRefAccess<Apple, IntSaveEntry>("lastCheckpoint");

        static readonly AccessTools.FieldRef<Apple, IntSaveEntry> LastCollectedAppleRef =
            AccessTools.FieldRefAccess<Apple, IntSaveEntry>("lastCollectedApple");

        static readonly AccessTools.FieldRef<Apple, AppleDataListSaveEntry> CollectedApplesRef =
            AccessTools.FieldRefAccess<Apple, AppleDataListSaveEntry>("collectedApples");

        static readonly AccessTools.FieldRef<Apple, BoolSaveEntry> NewHorseOwedRef =
            AccessTools.FieldRefAccess<Apple, BoolSaveEntry>("newHorseOwed");

        static readonly AccessTools.FieldRef<Apple, int> ApplesNeededForBreedingRef =
            AccessTools.FieldRefAccess<Apple, int>("applesNeededForBreeding");

        /// <summary>
        /// Borrows the two breeding references off the first apple to load. They
        /// are private serialized fields, identical on every apple, and there is
        /// no other route to them.
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch("Awake")]
        public static void AwakePostfix(Apple __instance)
        {
            if (GameRefs.NewHorseOwed == null)
            {
                GameRefs.NewHorseOwed = NewHorseOwedRef(__instance);
            }

            if (GameRefs.ApplesNeededForBreeding <= 0)
            {
                GameRefs.ApplesNeededForBreeding = ApplesNeededForBreedingRef(__instance);
            }

            AppleSkin.Apply(__instance);
        }

        /// <summary>
        /// Replaces SetCollected outright.
        /// </summary>
        /// <remarks>
        /// Everything vanilla does is kept, deliberately: the sound, the pickup
        /// popup, the checkpoint reset and the save write all still happen, and
        /// TotalCollected still increments, because the apples_collected goal and
        /// the save round trip both depend on it staying honest.
        /// <para>
        /// Two things change. The breeding block is gone, because a horse is now
        /// earned by receiving apples rather than by finding them, and
        /// ItemApplier fires it instead. And collecting sends a location check,
        /// or reports the goal when it is the golden apple.
        /// </para>
        /// </remarks>
        [HarmonyPrefix]
        [HarmonyPatch("SetCollected")]
        public static bool SetCollectedPrefix(Apple __instance, bool collected)
        {
            if (CollectedRef(__instance) == collected)
            {
                return false;
            }

            var id = __instance.ID;

            if (collected)
            {
                var sound = CollectedSoundRef(__instance);
                if (sound != null)
                {
                    sound.Play();
                }

                var collectUi = CollectUiRef(__instance);
                if (collectUi != null)
                {
                    Object.Instantiate(collectUi);
                }
            }

            var lastCheckpoint = LastCheckpointRef(__instance);
            if (lastCheckpoint != null)
            {
                lastCheckpoint.Value = -1;
            }

            // Writing the save entry is what flips the private collected flag and
            // hides the visuals, through the entry's ValueChanged event. Vanilla
            // relies on the same thing.
            var apples = CollectedApplesRef(__instance);
            if (apples != null)
            {
                apples.SetCollectedFromID(id, collected);
            }

            var lastCollected = LastCollectedAppleRef(__instance);
            if (lastCollected != null)
            {
                lastCollected.Value = id;
            }

            GameRefs.Save();

            if (!collected)
            {
                return false;
            }

            if (id == AppleTable.GoldenAppleSaveId)
            {
                GoalHandler.OnGoldenAppleCollected();
            }
            else
            {
                LocationSender.SendApple(id);
            }

            return false;
        }
    }
}
