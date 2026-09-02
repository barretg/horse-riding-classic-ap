using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using HorseRidingClassic.Source.Apples;
using HorseRidingClassic.Source.Apples.Groups;
using HorseRidingClassic.Source.Common;
using HorseRidingClassic.Source.GameModes;
using HorseRidingClassic.Source.GameState;
using HorseRidingClassic.Source.HorseBreeding;
using HorseRidingClassic.Source.Menus.WinScreen;
using HorseRidingClassic.Source.NonPlayerCharacters.Common;
using HorseRidingClassic.Source.SaveSystem;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// Checks that everything the mod patches or reflects on still exists.
    /// </summary>
    /// <remarks>
    /// Harmony would throw on the first missing target and stop, which tells you
    /// about one problem at a time and buries it in a stack trace. A game update
    /// that renames things is better reported as a list, once, in plain language,
    /// before any patching is attempted.
    /// </remarks>
    public static class PatchSanity
    {
        public static bool Verify(ManualLogSource log)
        {
            var problems = new List<string>();

            CheckMethod(problems, typeof(Apple), "Awake");
            CheckMethod(problems, typeof(Apple), "SetCollected");
            CheckField(problems, typeof(Apple), "collected", "visuals", "collectedSound",
                "id", "collectedApples", "lastCollectedApple", "newHorseOwed",
                "applesNeededForBreeding", "collectUI", "lastCheckpoint");

            CheckMethod(problems, typeof(AppleGate), "OnEnable", "OnDisable",
                "OnCollectedApplesChanged", "Update");
            CheckField(problems, typeof(AppleGate), "requiredApples", "closedGateContent",
                "openGateContent", "requirementDisplay", "requirementDisplayFormat");

            CheckMethod(problems, typeof(AppleGroup), "OnEnable", "OnDisable", "OnSetEnable");
            CheckField(problems, typeof(AppleGroup), "content");

            CheckMethod(problems, typeof(GlueFactoryCage), "OnEnable", "OnDisable",
                "OnLoaded", "CageOpened");
            CheckField(problems, typeof(GlueFactoryCage), "index", "open", "wiresEatenEvent");

            CheckMethod(problems, typeof(EnableRebelMartyr), "OnEnable", "OnDisable",
                "UpdateVisibility");
            CheckField(problems, typeof(EnableRebelMartyr), "horseCageDatas", "content",
                "interactionCompleted");

            CheckMethod(problems, typeof(EnabledIfBoolSaveEntry), "Check");
            CheckField(problems, typeof(EnabledIfBoolSaveEntry), "enableIf", "target", "saveEntry");

            CheckMethod(problems, typeof(NPCDialogue), "OnTriggerEnter", "Update", "OnDisable");

            CheckMethod(problems, typeof(Crystal), "ChangeMaterial");

            CheckMethod(problems, typeof(Race), "StartRace");
            CheckField(problems, typeof(HorseData), "horsePower", "neighStamina");

            CheckMethod(problems, typeof(RunningBuildingSequence), "Start", "PhaseValueChange");
            CheckField(problems, typeof(RunningBuildingSequence), "phase");

            CheckMethod(problems, typeof(WinScreen), "OnValueChanged");
            CheckMethod(problems, typeof(SaveEntryManager), "get_FilePath", "Load");
            CheckMethod(problems, typeof(GameManager), "LoadGame", "LoadMainMenu");

            CheckMethod(problems, typeof(GameModeSelectMenu), "StartMenu");
            CheckField(problems, typeof(GameModeSelectMenu), "gameModeDisplayPrefab",
                "gameModeDisplayDataList", "gameModeDisplayParent", "gameMode",
                "menuSequenceEntry");

            CheckMethod(problems, typeof(PlayerDamage), "OnCollisionEnter");
            CheckField(problems, typeof(PlayerDamage), "totalDeaths", "gameMode",
                "deathPosition", "playerDiedEvent");

            if (problems.Count == 0)
            {
                return true;
            }

            log.LogError(
                "the game does not look like the build this mod was written against. "
                + "Patching would fail, so it has been skipped. Missing:");
            foreach (var problem in problems)
            {
                log.LogError("  " + problem);
            }

            return false;
        }

        static void CheckMethod(List<string> problems, Type type, params string[] names)
        {
            foreach (var name in names)
            {
                if (AccessTools.Method(type, name) == null)
                {
                    problems.Add(type.Name + "." + name + "() is missing");
                }
            }
        }

        static void CheckField(List<string> problems, Type type, params string[] names)
        {
            foreach (var name in names)
            {
                if (AccessTools.Field(type, name) == null)
                {
                    problems.Add(type.Name + "." + name + " field is missing");
                }
            }
        }
    }
}
