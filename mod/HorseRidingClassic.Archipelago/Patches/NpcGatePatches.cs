using System.Collections.Generic;
using HarmonyLib;
using HorseRidingClassic.Archipelago.Data;
using HorseRidingClassic.Source.NonPlayerCharacters.Common;
using UnityEngine;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// Locked NPCs cannot be talked to, and say so (PLAN.md section 2.10).
    /// </summary>
    /// <remarks>
    /// <see cref="NPCDialogue"/> starts on collision, so there is no button to
    /// withhold: riding into an NPC is the interaction. Suppressing
    /// OnTriggerEnter is therefore the whole gate, and it has to be the gate,
    /// because the alternative of letting the conversation happen and quietly
    /// dropping its reward loses the interaction for good. The events it fires
    /// swap the NPC for a post-quest variant and, for most of them, write a
    /// BoolSaveEntry, none of which the mod can undo.
    /// <para>
    /// The exclamation point over a locked NPC becomes a red cross, so the reason
    /// nothing happens is visible from horseback rather than something the player
    /// has to infer from a wall they keep bouncing off.
    /// </para>
    /// </remarks>
    [HarmonyPatch(typeof(NPCDialogue))]
    public static class NpcGatePatches
    {
        class Gate
        {
            public string Item;
            public SpriteRenderer Marker;
            public Sprite OriginalSprite;
            public Color OriginalColor;
            public Sprite LockedSpriteInstance;
            public bool ShowingLocked;
        }

        static readonly Dictionary<NPCDialogue, Gate> Gates = new Dictionary<NPCDialogue, Gate>();

        /// <summary>
        /// Whether an NPC is currently off limits.
        /// </summary>
        /// <remarks>
        /// Unbound sessions are never gated. Before the first connect the mod has
        /// no idea what has been received, and treating "nothing received" as
        /// "everything locked" would make the game look broken to someone who has
        /// only just installed the plugin.
        /// </remarks>
        public static bool IsLocked(NPCDialogue dialogue)
        {
            if (dialogue == null || !ApSession.CanPlay)
            {
                return false;
            }

            var gate = GateFor(dialogue);
            return gate.Item != null && !ApState.HasUnlock(gate.Item);
        }

        [HarmonyPrefix]
        [HarmonyPatch("OnTriggerEnter")]
        public static bool OnTriggerEnterPrefix(NPCDialogue __instance)
        {
            return !IsLocked(__instance);
        }

        /// <summary>
        /// Keeps the marker in step with what has been received.
        /// </summary>
        /// <remarks>
        /// Riding the NPC's own Update rather than keeping a registry: it already
        /// runs once a frame for exactly the objects that matter, and the work is
        /// a dictionary lookup plus a bool compare unless the answer changed.
        /// </remarks>
        [HarmonyPostfix]
        [HarmonyPatch("Update")]
        public static void UpdatePostfix(NPCDialogue __instance)
        {
            var gate = GateFor(__instance);
            if (gate.Item == null || gate.Marker == null)
            {
                return;
            }

            var locked = ApSession.CanPlay && !ApState.HasUnlock(gate.Item);
            if (locked == gate.ShowingLocked)
            {
                return;
            }

            gate.ShowingLocked = locked;

            if (locked)
            {
                if (gate.LockedSpriteInstance == null)
                {
                    gate.LockedSpriteInstance = LockedSprite.For(gate.OriginalSprite);
                }

                gate.Marker.sprite = gate.LockedSpriteInstance;
                gate.Marker.color = Color.white;
            }
            else
            {
                gate.Marker.sprite = gate.OriginalSprite;
                gate.Marker.color = gate.OriginalColor;
            }
        }

        /// <summary>
        /// Drops the cached gate. Unity raises OnDisable before OnDestroy, so this
        /// is also what stops the dictionary holding destroyed NPCs from every
        /// scene the player has ever loaded.
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch("OnDisable")]
        public static void OnDisablePostfix(NPCDialogue __instance)
        {
            Gates.Remove(__instance);
        }

        static Gate GateFor(NPCDialogue dialogue)
        {
            Gate gate;
            if (Gates.TryGetValue(dialogue, out gate))
            {
                return gate;
            }

            gate = new Gate { Item = NpcTable.ItemForDialogue(dialogue.transform) };

            if (gate.Item != null)
            {
                gate.Marker = FindMarker(dialogue.transform);
                if (gate.Marker != null)
                {
                    gate.OriginalSprite = gate.Marker.sprite;
                    gate.OriginalColor = gate.Marker.color;
                }
                else if (GameRefs.Log != null)
                {
                    GameRefs.Log.LogWarning(
                        "no ExclamationPoint under the gated NPC \""
                        + dialogue.gameObject.name + "\"; it will be locked "
                        + "silently rather than marked");
                }
            }

            Gates[dialogue] = gate;
            return gate;
        }

        static SpriteRenderer FindMarker(Transform dialogue)
        {
            var direct = dialogue.Find("ExclamationPoint");
            if (direct != null)
            {
                var renderer = direct.GetComponent<SpriteRenderer>();
                if (renderer != null)
                {
                    return renderer;
                }
            }

            // Fallback for any NPC that nests its marker differently. Includes
            // inactive children, because a marker the player has already
            // dismissed is still the thing we want a handle on.
            foreach (var renderer in dialogue.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (renderer.gameObject.name == "ExclamationPoint")
                {
                    return renderer;
                }
            }

            return null;
        }
    }
}
