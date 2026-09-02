using HarmonyLib;
using HorseRidingClassic.Source.GameState;
using HorseRidingClassic.Source.Menus.WinScreen;
using HorseRidingClassic.Source.SaveSystem;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// The vanilla win condition, replaced by the golden apple goal.
    /// </summary>
    [HarmonyPatch(typeof(WinScreen))]
    public static class WinScreenPatches
    {
        /// <summary>
        /// Suppresses the "all 100 apples collected" screen entirely. In a
        /// randomiser the run ends at the golden apple, and collecting every
        /// apple is a location sweep rather than a victory (PLAN.md section 3.2).
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch("OnValueChanged")]
        public static bool OnValueChangedPrefix()
        {
            return false;
        }
    }

    /// <summary>
    /// The save redirect. Unconditional, and the reason the vanilla save is safe.
    /// </summary>
    [HarmonyPatch(typeof(SaveEntryManager))]
    public static class SaveEntryManagerPatches
    {
        /// <summary>
        /// Sends every save slot into the AP namespace, connected or not.
        /// </summary>
        /// <remarks>
        /// Unconditional on purpose. A player who installs the plugin and launches
        /// the game cannot lose their existing Save1.ride, because with this in
        /// place the mod has no code path that writes to it at all
        /// (PLAN.md section 2.7).
        /// </remarks>
        [HarmonyPostfix]
        [HarmonyPatch("get_FilePath")]
        public static void FilePathPostfix(ref string __result)
        {
            __result = SaveIsolation.RedirectFilePath(__result);
        }
    }

    /// <summary>
    /// Gameplay entry, gated on a bound room, and the in-game/menu flag.
    /// </summary>
    [HarmonyPatch(typeof(GameManager))]
    public static class GameManagerPatches
    {
        /// <summary>
        /// Blocks play until a connection has chosen a save file.
        /// </summary>
        /// <remarks>
        /// Not an arbitrary restriction: the save file is picked by identity, so
        /// before the first successful connect the mod genuinely does not know
        /// which file to load (PLAN.md section 2.7).
        /// </remarks>
        [HarmonyPrefix]
        [HarmonyPatch("LoadGame")]
        public static bool LoadGamePrefix()
        {
            if (ApSession.CanPlay)
            {
                return true;
            }

            ConnectPanel.Open("Connect to Archipelago first. The room decides which save file this run uses.");
            return false;
        }

        [HarmonyPostfix]
        [HarmonyPatch("LoadGame")]
        public static void LoadGamePostfix()
        {
            ApSession.InGame = true;
        }

        [HarmonyPostfix]
        [HarmonyPatch("LoadMainMenu")]
        public static void LoadMainMenuPostfix()
        {
            ApSession.InGame = false;
        }
    }
}
