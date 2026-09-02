using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// The 19 cages: locations in every configuration, gated by the Tooth
    /// Sharpener (PLAN.md section 2.5).
    /// </summary>
    /// <remarks>
    /// Until the Tooth Sharpener arrives the wire-chewing trigger is switched
    /// off, so no cage can be opened at all. When it arrives, all 19 become
    /// openable at once.
    /// <para>
    /// Gated in two places, because the first round of testing got through it.
    /// The trigger is switched off, and CageOpened itself refuses. The second is
    /// the one that decides: it is the method the scene's UnityEvent actually
    /// calls, so nothing can free a horse without going through it, whatever the
    /// trigger does.
    /// </para>
    /// </remarks>
    [HarmonyPatch(typeof(GlueFactoryCage))]
    public static class GlueFactoryCagePatches
    {
        static readonly List<GlueFactoryCage> Cages = new List<GlueFactoryCage>();

        static readonly AccessTools.FieldRef<GlueFactoryCage, int> IndexRef =
            AccessTools.FieldRefAccess<GlueFactoryCage, int>("index");

        static readonly AccessTools.FieldRef<GlueFactoryCage, bool> OpenRef =
            AccessTools.FieldRefAccess<GlueFactoryCage, bool>("open");

        static readonly AccessTools.FieldRef<GlueFactoryCage, TriggerEnterEvent> WiresEatenRef =
            AccessTools.FieldRefAccess<GlueFactoryCage, TriggerEnterEvent>("wiresEatenEvent");

        [HarmonyPostfix]
        [HarmonyPatch("OnEnable")]
        public static void OnEnablePostfix(GlueFactoryCage __instance)
        {
            if (!Cages.Contains(__instance))
            {
                Cages.Add(__instance);
            }

            ApplyToothGate(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch("OnDisable")]
        public static void OnDisablePostfix(GlueFactoryCage __instance)
        {
            Cages.Remove(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch("OnLoaded")]
        public static void OnLoadedPostfix(GlueFactoryCage __instance)
        {
            ApplyToothGate(__instance);
        }

        /// <summary>
        /// Sends the check, then lets vanilla free the horse.
        /// </summary>
        /// <remarks>
        /// Guarded on the cage not already being open, because vanilla returns
        /// early in that case and a resend would be a lie about a new check. The
        /// original still runs, so the popup and the save write are untouched.
        /// </remarks>
        [HarmonyPrefix]
        [HarmonyPatch("CageOpened")]
        public static bool CageOpenedPrefix(GlueFactoryCage __instance)
        {
            if (OpenRef(__instance))
            {
                // Already open, so vanilla is about to no-op anyway. This is the
                // path OnLoaded takes when it replays the event for a cage that
                // was freed in an earlier session, and it must not be blocked.
                return true;
            }

            if (ApSession.CanPlay && !ApState.HasToothSharpener)
            {
                if (Time.realtimeSinceStartup >= nextMessageTime)
                {
                    nextMessageTime = Time.realtimeSinceStartup + MessageInterval;
                    ArchipelagoClient.Log(
                        "your horse cannot chew through the wires until the "
                        + "Tooth Sharpener arrives");
                }

                return false;
            }

            LocationSender.SendCage(IndexRef(__instance));
            return true;
        }

        const float MessageInterval = 20f;
        static float nextMessageTime;

        static void ApplyToothGate(GlueFactoryCage cage)
        {
            if (cage == null)
            {
                return;
            }

            var trigger = WiresEatenRef(cage);
            if (trigger == null)
            {
                return;
            }

            // Both the behaviour and the object it sits on. The object is the
            // one that settles it: a GameObject with no active collider cannot
            // raise OnTriggerEnter at all, and it holds nothing but this trigger,
            // so switching it off costs nothing else. OnLoaded calls
            // InvokeOnCollected directly for a cage that is already open, and a
            // direct call into a component works whether or not its object is
            // active, so that path is unaffected and should be.
            var allowed = ApState.HasToothSharpener;
            if (trigger.enabled != allowed)
            {
                trigger.enabled = allowed;
            }

            var host = trigger.gameObject;
            if (host.activeSelf != allowed)
            {
                host.SetActive(allowed);
            }
        }

        /// <summary>The pieces of a cage that only ever get switched one way.</summary>
        const string DoorPath = "Scaler/Door";
        const string WiresPath = "Scaler/Powerbox/Wires";
        const string EatenWiresPath = "Scaler/Powerbox/EatenWires";

        /// <summary>
        /// Rebuilds a closed cage that a previous save left open.
        /// </summary>
        /// <remarks>
        /// Opening a cage is a UnityEvent: the wires go, the chewed wires appear,
        /// the door goes. Vanilla never puts any of the three back, because
        /// <c>OnLoaded</c> only restores the horse behind them, and it never has
        /// to: a launch loads one save. Here the area scenes outlive the save, so
        /// a cage freed in an earlier run is still a doorway in the next one.
        /// Called after every save load, which is when the truth can change.
        /// </remarks>
        public static void RestoreClosedCages()
        {
            for (var index = Cages.Count - 1; index >= 0; index--)
            {
                var cage = Cages[index];
                if (cage == null)
                {
                    Cages.RemoveAt(index);
                    continue;
                }

                if (OpenRef(cage))
                {
                    // Vanilla replays the whole event for an open cage on load,
                    // so this half needs nothing.
                    continue;
                }

                SetActive(cage, DoorPath, true);
                SetActive(cage, WiresPath, true);
                SetActive(cage, EatenWiresPath, false);
            }
        }

        static void SetActive(GlueFactoryCage cage, string path, bool active)
        {
            var target = cage.transform.Find(path);
            if (target != null && target.gameObject.activeSelf != active)
            {
                target.gameObject.SetActive(active);
            }
        }

        public static void RefreshAll()
        {
            for (var index = Cages.Count - 1; index >= 0; index--)
            {
                var cage = Cages[index];
                if (cage == null)
                {
                    Cages.RemoveAt(index);
                    continue;
                }

                ApplyToothGate(cage);
            }
        }
    }
}
