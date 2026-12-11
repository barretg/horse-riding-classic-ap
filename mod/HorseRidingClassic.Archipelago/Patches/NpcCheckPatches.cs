using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using HorseRidingClassic.Archipelago.Data;
using HorseRidingClassic.Source.NonPlayerCharacters.Common;
using UnityEngine.Events;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// Sends a check when an NPC has been talked to (PLAN.md section 2.14).
    /// </summary>
    /// <remarks>
    /// Listens to the dialogue's own dialogueConfirmed event rather than to
    /// OnTriggerEnter. The trigger only says that something touched the NPC; the
    /// event says the conversation happened, and it is the same one that spends
    /// the NPC, so the check cannot be lost to an NPC that has since gone.
    /// A locked NPC never gets this far, because <see cref="NpcGatePatches"/>
    /// stops its dialogue from starting.
    /// </remarks>
    [HarmonyPatch(typeof(NPCDialogue))]
    public static class NpcCheckPatches
    {
        static readonly FieldInfo ConfirmedField =
            AccessTools.Field(typeof(NPCDialogue), "dialogueConfirmed");

        /// <summary>The listener on each live dialogue, null for NPCs with no check.</summary>
        static readonly Dictionary<NPCDialogue, UnityAction> Listeners =
            new Dictionary<NPCDialogue, UnityAction>();

        static bool warned;

        [HarmonyPostfix]
        [HarmonyPatch("Update")]
        public static void UpdatePostfix(NPCDialogue __instance)
        {
            if (Listeners.ContainsKey(__instance))
            {
                return;
            }

            Listeners[__instance] = Listen(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch("OnDisable")]
        public static void OnDisablePostfix(NPCDialogue __instance)
        {
            UnityAction listener;
            if (!Listeners.TryGetValue(__instance, out listener))
            {
                return;
            }

            Listeners.Remove(__instance);
            if (listener != null)
            {
                ConfirmedEvent(__instance).RemoveListener(listener);
            }
        }

        static UnityAction Listen(NPCDialogue dialogue)
        {
            long location;
            if (!NpcTable.TryGetLocation(dialogue.transform, out location))
            {
                return null;
            }

            var confirmed = ConfirmedEvent(dialogue);
            if (confirmed == null)
            {
                if (!warned && GameRefs.Log != null)
                {
                    warned = true;
                    GameRefs.Log.LogError(
                        "NPCDialogue.dialogueConfirmed is missing or not a UnityEvent; "
                        + "npcsanity checks cannot be sent");
                }

                return null;
            }

            UnityAction listener = () => OnConfirmed(location);
            confirmed.AddListener(listener);
            return listener;
        }

        static void OnConfirmed(long location)
        {
            // Read here rather than when the listener is added, because the
            // scenes outlive a change of room.
            if (ApSession.CanPlay && ApState.Options.Npcsanity)
            {
                LocationSender.SendNpc(location);
            }
        }

        static UnityEvent ConfirmedEvent(NPCDialogue dialogue)
        {
            return ConfirmedField == null ? null : ConfirmedField.GetValue(dialogue) as UnityEvent;
        }
    }
}
