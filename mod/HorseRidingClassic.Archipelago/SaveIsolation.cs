using System;
using System.Collections.Generic;
using System.IO;
using HorseRidingClassic.Archipelago.Data;
using HorseRidingClassic.Source.SaveSystem;
using Newtonsoft.Json;
using UnityEngine;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// Chooses which save file the game uses, and keeps the sidecar beside it.
    /// </summary>
    /// <remarks>
    /// The vanilla save is never touched while the mod is loaded: the redirect is
    /// unconditional and applies to every slot whether or not a session is
    /// connected, so there is no code path that can write to the vanilla
    /// Save1.ride (PLAN.md section 2.7).
    /// </remarks>
    public static class SaveIsolation
    {
        public const string UnboundDirectoryName = "_unbound";

        static ApSidecar sidecar = ApSidecar.CreateFresh();
        static bool dirty;

        /// <summary>The bound room, or null before the first successful connect.</summary>
        public static ApIdentity Identity { get; private set; }

        public static bool IsBound
        {
            get { return Identity != null; }
        }

        public static ApSidecar Sidecar
        {
            get { return sidecar; }
        }

        public static string RootDirectory
        {
            get { return Path.Combine(Application.persistentDataPath, "AP"); }
        }

        public static string CurrentDirectory
        {
            get
            {
                return Path.Combine(
                    RootDirectory, IsBound ? Identity.DirectoryName : UnboundDirectoryName);
            }
        }

        // ------------------------------------------------------- path redirect

        /// <summary>
        /// The replacement for SaveEntryManager.FilePath. Keeps only the basename
        /// of whatever vanilla asked for, so every vanilla save slot lands inside
        /// the AP namespace rather than beside the vanilla save.
        /// </summary>
        public static string RedirectFilePath(string originalPath)
        {
            var fileName = string.IsNullOrEmpty(originalPath)
                ? "Save1.ride"
                : Path.GetFileName(originalPath);

            var directory = CurrentDirectory;
            EnsureDirectory(directory);
            return Path.Combine(directory, fileName);
        }

        public static string SidecarPath
        {
            get
            {
                var manager = GameRefs.SaveEntryManager;
                var savePath = manager == null ? null : manager.FilePath;
                var name = string.IsNullOrEmpty(savePath)
                    ? "Save1"
                    : Path.GetFileNameWithoutExtension(savePath);
                return Path.Combine(CurrentDirectory, name + ".apmeta.json");
            }
        }

        static void EnsureDirectory(string directory)
        {
            try
            {
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }
            }
            catch (Exception error)
            {
                LogError("could not create save directory \"" + directory + "\": " + error.Message);
            }
        }

        // ------------------------------------------------------------- binding

        /// <summary>
        /// Points the save system at this identity and loads it.
        /// </summary>
        /// <remarks>
        /// Only ever called with the game at the title screen. Reloading the save
        /// entries is not a quiet operation: SaveEntryManager.Load rewrites every
        /// entry and then raises Loaded on every listener, which for a live level
        /// means every apple, cage and checkpoint in it re-applies itself at once.
        /// Reconnecting to the room that is already bound therefore goes through
        /// <see cref="RefreshBinding"/> instead, and a genuine room change waits
        /// for the level to be gone (PLAN.md section 3.4.2).
        /// </remarks>
        /// <returns>True when the identity changed, which is the reset case.</returns>
        public static bool Bind(ApIdentity identity, string slotName, SlotOptions options)
        {
            if (identity == null)
            {
                throw new ArgumentNullException("identity");
            }

            var changed = !identity.Equals(Identity);
            Identity = identity;
            EnsureDirectory(CurrentDirectory);

            LoadSidecar();

            sidecar.Identity = identity;
            sidecar.SlotName = slotName ?? string.Empty;
            if (options != null)
            {
                sidecar.Options = options;
            }

            ApState.Options = sidecar.Options;
            ApState.LoadCompletedQuests(sidecar.QuestCompleted);

            var manager = GameRefs.SaveEntryManager;
            if (manager != null)
            {
                // Load reads from the redirected path, which now points here.
                manager.Load();
            }

            // The .ride file may hold checks the sidecar does not, if the sidecar
            // was lost. Costs one round trip to repair, and nothing when the two
            // already agree.
            AdoptChecksFromSaveEntries();

            Flush();
            return changed;
        }

        /// <summary>
        /// Updates what a reconnect to the room we are already bound to can
        /// safely change, and nothing else.
        /// </summary>
        /// <remarks>
        /// Deliberately touches neither the save file nor the sidecar on disk.
        /// The in-memory sidecar is the newer of the two whenever a write is
        /// pending, so re-reading it here would lose whatever had not been
        /// flushed yet, and reloading the save file underneath a running level is
        /// what <see cref="Bind"/> explains at length.
        /// </remarks>
        public static void RefreshBinding(string slotName, SlotOptions options)
        {
            if (!IsBound)
            {
                return;
            }

            sidecar.SlotName = slotName ?? string.Empty;
            if (options != null)
            {
                sidecar.Options = options;
                ApState.Options = options;
            }

            MarkDirty();
        }

        /// <summary>
        /// Drops the binding without deleting anything. The previous directory
        /// stays on disk, so returning to that room later resumes it.
        /// </summary>
        public static void Unbind()
        {
            Flush();
            Identity = null;
            sidecar = ApSidecar.CreateFresh();
            ApState.Options = sidecar.Options;
            ApState.LoadCompletedQuests(null);
        }

        // ------------------------------------------------------------- sidecar

        public static void MarkDirty()
        {
            dirty = true;
        }

        public static void FlushIfDirty()
        {
            if (dirty)
            {
                Flush();
            }
        }

        public static void Flush()
        {
            dirty = false;
            if (!IsBound)
            {
                return;
            }

            // ApState owns the live quest set; the sidecar is its durable copy.
            sidecar.QuestCompleted = new HashSet<string>(ApState.CompletedQuests);

            try
            {
                var json = JsonConvert.SerializeObject(sidecar, Formatting.Indented);
                var path = SidecarPath;
                EnsureDirectory(Path.GetDirectoryName(path));

                // Write beside the target and move into place, so a crash during
                // the write cannot leave a truncated sidecar behind.
                var temporary = path + ".tmp";
                File.WriteAllText(temporary, json);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                File.Move(temporary, path);
            }
            catch (Exception error)
            {
                LogError("could not write the sidecar: " + error.Message);
            }
        }

        static void LoadSidecar()
        {
            var path = SidecarPath;
            if (!File.Exists(path))
            {
                sidecar = ApSidecar.CreateFresh();
                return;
            }

            try
            {
                var loaded = JsonConvert.DeserializeObject<ApSidecar>(File.ReadAllText(path));
                sidecar = loaded ?? ApSidecar.CreateFresh();
            }
            catch (Exception error)
            {
                // A corrupt sidecar costs a round trip, not a run: the checks are
                // rebuilt from the .ride file below and resent on connect
                // (PLAN.md section 3.4.5).
                LogError("sidecar at \"" + path + "\" is unreadable, rebuilding: " + error.Message);
                sidecar = ApSidecar.CreateFresh();
            }

            if (sidecar.CheckedLocations == null)
            {
                sidecar.CheckedLocations = new HashSet<long>();
            }

            if (sidecar.UnsentLocations == null)
            {
                sidecar.UnsentLocations = new HashSet<long>();
            }

            if (sidecar.QuestCompleted == null)
            {
                sidecar.QuestCompleted = new HashSet<string>();
            }

            if (sidecar.Options == null)
            {
                sidecar.Options = new SlotOptions();
            }
        }

        // -------------------------------------------------- checked locations

        /// <summary>
        /// Records a check locally. Always called before the packet goes out: the
        /// durable record leads the network, never trails it.
        /// </summary>
        public static bool RecordCheck(long location)
        {
            if (sidecar.CheckedLocations.Contains(location))
            {
                return false;
            }

            var added = sidecar.UnsentLocations.Add(location);
            if (added)
            {
                MarkDirty();
            }

            return added;
        }

        /// <summary>Moves acknowledged ids from the unsent queue to the settled set.</summary>
        public static void Acknowledge(IEnumerable<long> locations)
        {
            if (locations == null)
            {
                return;
            }

            var changed = false;
            foreach (var location in locations)
            {
                if (sidecar.UnsentLocations.Remove(location))
                {
                    changed = true;
                }

                if (sidecar.CheckedLocations.Add(location))
                {
                    changed = true;
                }
            }

            if (changed)
            {
                MarkDirty();
            }
        }

        /// <summary>
        /// Applies a check the server knows about and the save does not, so the
        /// apple despawns or the cage shows as freed. Step 1 of section 3.4.3.
        /// </summary>
        public static void ApplyServerCheck(long location)
        {
            int cageIndex;
            if (AppleTable.TryGetCageIndex(location, out cageIndex))
            {
                var cages = GameRefs.HorseCageDatas;
                if (cages != null && !cages.GetDataFromID(cageIndex).free)
                {
                    cages.SetDataFromID(cageIndex, new HorseCageData(cageIndex, true));
                }

                return;
            }

            if (AppleTable.NpcLocationToDisplayName.ContainsKey(location))
            {
                // Nothing to show in game: the NPC can still be talked to, and
                // the sidecar already stops the check going out twice.
                return;
            }

            int saveId;
            if (!AppleTable.LocationToSaveId.TryGetValue(location, out saveId))
            {
                LogWarning("server reported a check for unknown location " + location);
                return;
            }

            var apples = GameRefs.CollectedApples;
            if (apples != null && !apples.GetAppleDataFromID(saveId).collected)
            {
                apples.SetCollectedFromID(saveId, true);
            }
        }

        /// <summary>
        /// Undoes a local check, so the apple comes back and the cage reads as
        /// occupied. Only ever reached through StrictServerAuthority, which is off
        /// by default precisely because this throws progress away.
        /// </summary>
        public static void RevertCheck(long location)
        {
            int cageIndex;
            if (AppleTable.TryGetCageIndex(location, out cageIndex))
            {
                var cages = GameRefs.HorseCageDatas;
                if (cages != null && cages.GetDataFromID(cageIndex).free)
                {
                    cages.SetDataFromID(cageIndex, new HorseCageData(cageIndex, false));
                }

                return;
            }

            int saveId;
            if (!AppleTable.LocationToSaveId.TryGetValue(location, out saveId))
            {
                return;
            }

            var apples = GameRefs.CollectedApples;
            if (apples != null && apples.GetAppleDataFromID(saveId).collected)
            {
                apples.SetCollectedFromID(saveId, false);
            }
        }

        /// <summary>
        /// Reads checks back out of the vanilla save entries and folds them into
        /// the sidecar. This is the repair path for a lost or corrupt sidecar:
        /// anything found here is recorded as unsent, so the handshake resends it.
        /// </summary>
        public static void AdoptChecksFromSaveEntries()
        {
            var apples = GameRefs.CollectedApples;
            if (apples != null && apples.Value != null)
            {
                foreach (var apple in apples.Value)
                {
                    long location;
                    if (apple.collected
                        && AppleTable.SaveIdToLocation.TryGetValue(apple.id, out location))
                    {
                        RecordCheck(location);
                    }
                }
            }

            var cages = GameRefs.HorseCageDatas;
            if (cages != null && cages.Value != null)
            {
                foreach (var cage in cages.Value)
                {
                    if (cage.free && cage.id >= 0 && cage.id < AppleTable.CageCount)
                    {
                        RecordCheck(AppleTable.CageLocation(cage.id));
                    }
                }
            }
        }

        static void LogWarning(string message)
        {
            if (GameRefs.Log != null)
            {
                GameRefs.Log.LogWarning(message);
            }
        }

        static void LogError(string message)
        {
            if (GameRefs.Log != null)
            {
                GameRefs.Log.LogError(message);
            }
        }
    }
}
