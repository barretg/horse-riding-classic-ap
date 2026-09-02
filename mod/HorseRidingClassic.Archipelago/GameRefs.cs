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
        static HorseDataSaveEntry currentHorse;

        static BoolSaveEntry newHorseOwed;

        /// <summary>
        /// The game's own "a horse is waiting for you" flag, for the breeding
        /// redirect.
        /// </summary>
        /// <remarks>
        /// Captured from Apple when one is loaded, and looked up by name
        /// otherwise. The lookup is what makes it readable at the title screen:
        /// GameManager.LoadGame decides whether to open the breeding scene from
        /// this flag, and it decides before it loads the save file, so anything
        /// that has to know what the next Play will do cannot wait for an Apple
        /// to exist.
        /// </remarks>
        public static BoolSaveEntry NewHorseOwed
        {
            get
            {
                if (newHorseOwed == null)
                {
                    newHorseOwed = FindBool("New Horse Owed");
                }

                return newHorseOwed;
            }

            set { newHorseOwed = value; }
        }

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

        /// <summary>
        /// The horse the player is riding. One instance, named "Current Horse".
        /// </summary>
        public static HorseDataSaveEntry CurrentHorse
        {
            get
            {
                if (currentHorse == null)
                {
                    currentHorse = FindEntry<HorseDataSaveEntry>();
                }

                return currentHorse;
            }
        }

        /// <summary>
        /// The current horse's speed and stamina, or the starting horse's 50/50
        /// when the save has not loaded yet.
        /// </summary>
        /// <remarks>
        /// Falling back to the starting values rather than to zero matters: zero
        /// would read as "impossibly slow" to the final-race failsafe and hand out
        /// a horse for a save that simply is not loaded.
        /// </remarks>
        public static bool TryGetHorseStats(out float horsePower, out float neighStamina)
        {
            horsePower = 50f;
            neighStamina = 50f;

            var entry = CurrentHorse;
            if (entry == null)
            {
                return false;
            }

            var horse = entry.Value;
            horsePower = horse.horsePower;
            neighStamina = horse.neighStamina;
            return true;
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

        /// <summary>
        /// A BoolSaveEntry by its asset name, out of the manager's own list.
        /// </summary>
        /// <remarks>
        /// For the handful of flags no patched component hands us a reference to.
        /// Cached once found, and the cache stores misses as null so a flag that
        /// genuinely is not in this build costs one scan rather than one per
        /// frame forever.
        /// </remarks>
        public static BoolSaveEntry FindBool(string entryName)
        {
            if (string.IsNullOrEmpty(entryName))
            {
                return null;
            }

            BoolSaveEntry cached;
            if (boolEntries.TryGetValue(entryName, out cached) && cached != null)
            {
                return cached;
            }

            var manager = SaveEntryManager;
            List<SaveEntry> entries = manager == null ? null : manager.SaveEntries;
            if (entries == null)
            {
                // Nothing loaded yet. Do not cache the miss: it will resolve once
                // the manager exists.
                return null;
            }

            foreach (var entry in entries)
            {
                var typed = entry as BoolSaveEntry;
                if (typed != null && typed.name == entryName)
                {
                    boolEntries[entryName] = typed;
                    return typed;
                }
            }

            boolEntries[entryName] = null;
            return null;
        }

        static readonly Dictionary<string, BoolSaveEntry> boolEntries =
            new Dictionary<string, BoolSaveEntry>();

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
            currentHorse = null;
            newHorseOwed = null;
            boolEntries.Clear();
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
