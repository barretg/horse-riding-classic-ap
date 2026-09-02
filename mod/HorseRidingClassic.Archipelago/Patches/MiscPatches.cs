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
        /// <summary>Whether the last LoadGame was allowed through to the game.</summary>
        static bool loadGameAllowed;

        [HarmonyPrefix]
        [HarmonyPatch("LoadGame")]
        public static bool LoadGamePrefix()
        {
            loadGameAllowed = ApSession.CanPlay;
            if (loadGameAllowed)
            {
                RefreshSaveBeforeBranching();
                return true;
            }

            ConnectPanel.Open("Connect to Archipelago first. The room decides which save file this run uses.");
            return false;
        }

        /// <summary>
        /// Reloads the save file before vanilla decides which scene to open.
        /// </summary>
        /// <remarks>
        /// LoadGame picks between the level and the breeding scene by reading
        /// New Horse Owed, and it reads it before it loads the file, so the
        /// branch is taken on whatever the last run left in memory. In vanilla
        /// that is always the same file and the two agree. Here the file can have
        /// changed underneath, and a flag left over from another room is what
        /// puts a breeding cutscene in front of somebody loading a new seed for
        /// the first time. Reloading first costs a file read at the title screen,
        /// where there is no level for the Loaded event to disturb.
        /// </remarks>
        static void RefreshSaveBeforeBranching()
        {
            if (ApSession.InGame)
            {
                return;
            }

            var manager = GameRefs.SaveEntryManager;
            if (manager != null)
            {
                manager.Load();
            }
        }

        /// <summary>
        /// Marks the player as being in a level rather than on the title screen.
        /// </summary>
        /// <remarks>
        /// A postfix still runs when the prefix skipped the original, so this has
        /// to ask whether the load actually happened. Saying "in game" for a load
        /// that was refused would let the breeding queue and everything else that
        /// waits on it run against the title screen.
        /// </remarks>
        [HarmonyPostfix]
        [HarmonyPatch("LoadGame")]
        public static void LoadGamePostfix()
        {
            if (!loadGameAllowed)
            {
                return;
            }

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
