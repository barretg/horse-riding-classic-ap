using HarmonyLib;
using HorseRidingClassic.Source.Common.UI;
using HorseRidingClassic.Source.GameModes;
using HorseRidingClassic.Source.SaveSystem;
using UnityEngine;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// Constrains the game mode to what the slot actually supports.
    /// </summary>
    /// <remarks>
    /// DeathLink needs a mode in which the player can die, and only the Classic
    /// family has one: <c>PlayerDamage</c> ignores collisions entirely in Horse
    /// Riding mode. So a slot with death_link on is forced to Classic and the
    /// picker is skipped, and a slot without it gets a picker offering Horse
    /// Riding and Classic. The Plus variants are left out because their extra
    /// rules are orthogonal to the randomiser and untested against it
    /// (PLAN.md section 2.8).
    /// </remarks>
    [HarmonyPatch(typeof(GameModeSelectMenu))]
    public static class GameModePatches
    {
        static readonly AccessTools.FieldRef<GameModeSelectMenu, GameModeDisplay> PrefabRef =
            AccessTools.FieldRefAccess<GameModeSelectMenu, GameModeDisplay>("gameModeDisplayPrefab");

        static readonly AccessTools.FieldRef<GameModeSelectMenu, GameModeDisplayDataList> DataListRef =
            AccessTools.FieldRefAccess<GameModeSelectMenu, GameModeDisplayDataList>("gameModeDisplayDataList");

        static readonly AccessTools.FieldRef<GameModeSelectMenu, Transform> ParentRef =
            AccessTools.FieldRefAccess<GameModeSelectMenu, Transform>("gameModeDisplayParent");

        static readonly AccessTools.FieldRef<GameModeSelectMenu, GameModeSaveEntry> GameModeRef =
            AccessTools.FieldRefAccess<GameModeSelectMenu, GameModeSaveEntry>("gameMode");

        static readonly AccessTools.FieldRef<GameModeSelectMenu, MenuSequenceEntry> SequenceRef =
            AccessTools.FieldRefAccess<GameModeSelectMenu, MenuSequenceEntry>("menuSequenceEntry");

        /// <summary>Modes offered when the player gets a choice at all.</summary>
        public static bool IsOffered(GameMode mode)
        {
            return mode == GameMode.HorseRiding || mode == GameMode.Classic;
        }

        [HarmonyPrefix]
        [HarmonyPatch("StartMenu")]
        public static bool StartMenuPrefix(GameModeSelectMenu __instance)
        {
            var gameMode = GameModeRef(__instance);
            var sequence = SequenceRef(__instance);
            if (gameMode == null || sequence == null)
            {
                return true;
            }

            if (ApState.Options.DeathLink)
            {
                // No choice to offer: DeathLink without deaths is not DeathLink.
                if (gameMode.Value != GameMode.Classic)
                {
                    gameMode.Value = GameMode.Classic;
                    GameRefs.Save();
                    ArchipelagoClient.Log("death_link is on, so this run is locked to Classic mode");
                }

                sequence.GoNext();
                return false;
            }

            if (gameMode.Value != GameMode.Undefined)
            {
                sequence.GoNext();
                return false;
            }

            var prefab = PrefabRef(__instance);
            var dataList = DataListRef(__instance);
            var parent = ParentRef(__instance);
            if (prefab == null || dataList == null || dataList.List == null)
            {
                return true;
            }

            GameObject firstButton = null;
            foreach (var data in dataList.List)
            {
                if (data == null || !IsOffered(data.GameMode))
                {
                    continue;
                }

                var display = Object.Instantiate(prefab, parent);
                display.DisplayData = data;

                // Vanilla routes this through a private handler. Doing it here
                // keeps the mode write and the save in one place.
                display.Selected += selection =>
                {
                    gameMode.Value = selection;
                    GameRefs.Save();
                    sequence.GoNext();
                };

                if (firstButton == null)
                {
                    firstButton = display.Button;
                }
            }

            if (firstButton == null)
            {
                // Nothing matched, which would leave the player staring at an
                // empty menu. Vanilla is a better outcome than that.
                return true;
            }

            MenuSelectionManager.Selection = firstButton;
            return false;
        }
    }
}
