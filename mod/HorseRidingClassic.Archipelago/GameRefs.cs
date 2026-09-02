using System.Collections.Generic;
using BepInEx.Logging;
using HorseRidingClassic.Source.GameModes;
using HorseRidingClassic.Source.GameState;
using HorseRidingClassic.Source.SaveSystem;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// Handles onto the game objects the mod has to read and write.
    /// </summary>
    /// <remarks>
    /// Two very different acquisition routes, and the difference matters.
    /// <para>
    /// The save entries are resolved out of <c>SaveEntryManager.SaveEntries</c>,
    /// which is a public list that exists from bootup. That is what lets the
    /// reconcile handshake (PLAN.md section 3.4.3) write checked locations into
    /// the save while the player is still sitting on the title screen with no
    /// Apple or GlueFactoryCage component loaded anywhere.
    /// </para>
    /// <para>
    /// Everything else is captured opportunistically from Harmony patches as the
    /// owning component is enabled, because it is a private serialized field on a
    /// scene object and there is no other honest way to reach it.
    /// </para>
    /// </remarks>
    public static class GameRefs
    {
        static AppleDataListSaveEntry collectedApples;
        static HorseCageDataListSaveEntry horseCageDatas;
        static GameModeSaveEntry gameMode;

        /// <summary>Captured from EnableRebelMartyr, which owns the reference.</summary>
        public static BoolSaveEntry RebelMartyrInteractionCompleted;

        /// <summary>Captured from Apple, for the breeding redirect.</summary>
        public static BoolSaveEntry NewHorseOwed;

        /// <summary>Captured from Apple. Vanilla is 10; never assume that.</summary>
        public static int ApplesNeededForBreeding = -1;

        public static ManualLogSource Log;

        public static SaveEntryManager SaveEntryManager
        {
            get
            {
                var manager = GameManager.Instance;
                return manager == null ? null : manager.SaveEntryManager;
            }
        }

        public static AppleDataListSaveEntry CollectedApples
        {
            get
            {
                if (collectedApples == null)
                {
                    collectedApples = FindEntry<AppleDataListSaveEntry>();
                }

                return collectedApples;
            }
        }

        public static HorseCageDataListSaveEntry HorseCageDatas
        {
            get
            {
                if (horseCageDatas == null)
                {
                    horseCageDatas = FindEntry<HorseCageDataListSaveEntry>();
                }

                return horseCageDatas;
            }
        }

        public static GameModeSaveEntry GameMode
        {
            get
            {
                if (gameMode == null)
                {
                    gameMode = FindEntry<GameModeSaveEntry>();
                }

                return gameMode;
            }
        }

        /// <summary>Apples physically picked up. The vanilla counter, unchanged.</summary>
        public static int TotalCollected
        {
            get
            {
                var apples = CollectedApples;
                return apples == null ? 0 : apples.TotalCollected;
            }
        }

        public static int CagesFreed
        {
            get
            {
                var cages = HorseCageDatas;
                return cages == null ? 0 : cages.TotalFreed;
            }
        }

        /// <summary>
        /// How many cages the save knows about. Vanilla compares against this
        /// rather than a literal 19, and so does the mod: the list is filled in
        /// from the scene as cages load, so it is right whenever it is used and
        /// misleadingly small before then.
        /// </summary>
        public static int CagesKnown
        {
            get
            {
                var cages = HorseCageDatas;
                return cages == null || cages.Value == null ? 0 : cages.Value.Count;
            }
        }

        public static void Save()
        {
            var manager = SaveEntryManager;
            if (manager != null)
            {
                manager.Save();
            }
        }

        /// <summary>Drops the cached entries. Only needed if the game is torn down.</summary>
        public static void Reset()
        {
            collectedApples = null;
            horseCageDatas = null;
            gameMode = null;
        }

        static T FindEntry<T>() where T : SaveEntry
        {
            var manager = SaveEntryManager;
            if (manager == null)
            {
                return null;
            }

            List<SaveEntry> entries = manager.SaveEntries;
            if (entries == null)
            {
                return null;
            }

            foreach (var entry in entries)
            {
                var typed = entry as T;
                if (typed != null)
                {
                    return typed;
                }
            }

            return null;
        }
    }
}
