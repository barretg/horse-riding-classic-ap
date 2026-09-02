using System.Collections.Generic;
using HarmonyLib;
using HorseRidingClassic.Source.SaveSystem;
using TMPro;
using UnityEngine;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// The four area gates, driven by received apples instead of collected ones.
    /// </summary>
    /// <remarks>
    /// Received in both goal modes, without exception. Region access has to be
    /// received-based or the logic is unsound: nobody can be expected to collect
    /// apples in an area they have no way to enter (PLAN.md section 2.4).
    /// </remarks>
    [HarmonyPatch(typeof(AppleGate))]
    public static class AppleGatePatches
    {
        /// <summary>
        /// Gate GameObject name to yaml option. Both Modern gates share
        /// city_access, because they are two doors into one region.
        /// </summary>
        static readonly Dictionary<string, string> GateOption = new Dictionary<string, string>
        {
            { "Western Gate", "desert_access" },
            { "Farm Gate", "farm_access" },
            { "Modern Gate from Farm", "city_access" },
            { "Modern Gate from Western", "city_access" },
            { "Glue Factory Gate", "factory_access" },
        };

        static readonly List<AppleGate> Gates = new List<AppleGate>();

        static readonly AccessTools.FieldRef<AppleGate, int> RequiredApplesRef =
            AccessTools.FieldRefAccess<AppleGate, int>("requiredApples");

        static readonly AccessTools.FieldRef<AppleGate, GameObject> ClosedContentRef =
            AccessTools.FieldRefAccess<AppleGate, GameObject>("closedGateContent");

        static readonly AccessTools.FieldRef<AppleGate, GameObject> OpenContentRef =
            AccessTools.FieldRefAccess<AppleGate, GameObject>("openGateContent");

        static readonly AccessTools.FieldRef<AppleGate, TextMeshProUGUI> RequirementDisplayRef =
            AccessTools.FieldRefAccess<AppleGate, TextMeshProUGUI>("requirementDisplay");

        static readonly AccessTools.FieldRef<AppleGate, string> RequirementFormatRef =
            AccessTools.FieldRefAccess<AppleGate, string>("requirementDisplayFormat");

        [HarmonyPostfix]
        [HarmonyPatch("OnEnable")]
        public static void OnEnablePostfix(AppleGate __instance)
        {
            if (!Gates.Contains(__instance))
            {
                Gates.Add(__instance);
            }

            ApplyThreshold(__instance);
            Refresh(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch("OnDisable")]
        public static void OnDisablePostfix(AppleGate __instance)
        {
            Gates.Remove(__instance);
        }

        /// <summary>Replaces the vanilla open/closed decision.</summary>
        [HarmonyPrefix]
        [HarmonyPatch("OnCollectedApplesChanged")]
        public static bool OnCollectedApplesChangedPrefix(AppleGate __instance)
        {
            Refresh(__instance);
            return false;
        }

        /// <summary>
        /// Rewrites the gate readout after vanilla Update has run.
        /// </summary>
        /// <remarks>
        /// A postfix rather than a replacement, because Update is mostly fence
        /// positioning maths that has nothing to do with the randomiser. The only
        /// line worth changing is the one that prints the apple count.
        /// </remarks>
        [HarmonyPostfix]
        [HarmonyPatch("Update")]
        public static void UpdatePostfix(AppleGate __instance)
        {
            var display = RequirementDisplayRef(__instance);
            if (display == null)
            {
                return;
            }

            var format = RequirementFormatRef(__instance);
            if (string.IsNullOrEmpty(format))
            {
                return;
            }

            display.text = string.Format(
                format, ApState.ReceivedApples, RequiredApplesRef(__instance));
        }

        /// <summary>Overrides the scene threshold with the one from the yaml.</summary>
        static void ApplyThreshold(AppleGate gate)
        {
            string option;
            if (!GateOption.TryGetValue(gate.gameObject.name, out option))
            {
                if (GameRefs.Log != null)
                {
                    GameRefs.Log.LogWarning(
                        "unrecognised AppleGate \"" + gate.gameObject.name
                        + "\"; leaving its vanilla requirement alone");
                }

                return;
            }

            var options = ApState.Options;
            switch (option)
            {
                case "desert_access":
                    RequiredApplesRef(gate) = options.DesertAccess;
                    break;
                case "farm_access":
                    RequiredApplesRef(gate) = options.FarmAccess;
                    break;
                case "city_access":
                    RequiredApplesRef(gate) = options.CityAccess;
                    break;
                case "factory_access":
                    RequiredApplesRef(gate) = options.FactoryAccess;
                    break;
            }
        }

        static void Refresh(AppleGate gate)
        {
            if (gate == null)
            {
                return;
            }

            var closed = ApState.ReceivedApples < RequiredApplesRef(gate);

            var closedContent = ClosedContentRef(gate);
            if (closedContent != null && closedContent.activeSelf != closed)
            {
                closedContent.SetActive(closed);
            }

            var openContent = OpenContentRef(gate);
            if (openContent != null && openContent.activeSelf == closed)
            {
                openContent.SetActive(!closed);
            }
        }

        public static void RefreshAll()
        {
            for (var index = Gates.Count - 1; index >= 0; index--)
            {
                var gate = Gates[index];
                if (gate == null)
                {
                    Gates.RemoveAt(index);
                    continue;
                }

                ApplyThreshold(gate);
                Refresh(gate);
            }
        }
    }
}
