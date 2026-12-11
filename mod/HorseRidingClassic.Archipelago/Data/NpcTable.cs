using System;
using System.Collections.Generic;
using UnityEngine;

namespace HorseRidingClassic.Archipelago.Data
{
    /// <summary>
    /// Which NPCs may not be talked to until their unlock item has arrived.
    /// </summary>
    /// <remarks>
    /// Gating the apples alone is not enough (PLAN.md section 2.10). Most of
    /// these NPCs fire a one-shot scene event on first contact and then replace
    /// themselves with a post-quest variant, several of them writing a
    /// BoolSaveEntry as they go. Talking to one while its item is still missing
    /// therefore burns the interaction: the apples stay hidden, the NPC does not
    /// come back, and the run is short an apple for good. Two of them are worse
    /// than that. The Horseboy duel teleports the player into a shootout that
    /// cannot be won without its item, and Doctor Evil advances a building
    /// sequence whose phase is not saved at all.
    /// <para>
    /// The key is the GameObject name of the NPC root, which is the parent of the
    /// object carrying the NPCDialogue. Matching is exact and walks up the
    /// parents, so "BattleWizard" and "DeadWizard" are untouched by the "Wizard"
    /// entry, which is what we want: the item gates starting the fight, not
    /// finishing it.
    /// </para>
    /// </remarks>
    public static class NpcTable
    {
        /// <summary>How far up the parent chain to look for a known NPC name.</summary>
        const int SearchDepth = 6;

        public static readonly Dictionary<string, string> GameObjectNameToItem =
            new Dictionary<string, string>
            {
                // The twelve AppleGroup quests. The group is AND-gated as well;
                // this stops the quest being spent before the item exists.
                { "Wizard", "Wizard" },
                { "FreeHorse", "Free Horse" },
                { "Racer", "Gorge Race" },
                { "Thrill Hunter", "Dare Devil" },
                { "Jailor", "Jailor" },
                { "Duel Partner", "Horseboy" },
                { "Trueno", "City Race" },
                // The GameObject is called God; the NPC calls itself ??? in
                // an achievement, and the item is named after what the player sees.
                { "God", "???" },
                { "Sacrifice", "Sacrifice" },
                { "MetalHorse", "Metal Horse Race" },

                // The five that gate a single apple each, outside the AppleGroup
                // system entirely.
                { "CaveBear", "Bear Spray" },
                { "MoleMiner", "Mole Miner" },
                { "Construction Horse", "Construction Horse" },
                { "Construction Horse (Fired)", "Construction Horse" },
                { "Doctor Evil", "Doctor Evil" },
                { "Dentist", "Dentist" },
            };

        /// <summary>
        /// The unlock item for the NPC that owns <paramref name="dialogue"/>, or
        /// null when this is not one of the gated NPCs.
        /// </summary>
        public static string ItemForDialogue(Transform dialogue)
        {
            var node = dialogue;
            for (var depth = 0; node != null && depth < SearchDepth; depth++)
            {
                string item;
                if (GameObjectNameToItem.TryGetValue(node.gameObject.name, out item))
                {
                    return item;
                }

                node = node.parent;
            }

            return null;
        }

        /// <summary>
        /// The npcsanity location for the NPC that owns <paramref name="dialogue"/>.
        /// False for the NPCs that are deliberately not checks.
        /// </summary>
        /// <remarks>
        /// Only the direct parent is looked at, since that is the NPC in every
        /// scene. The exact name wins; otherwise Unity's " (n)" copy suffix is
        /// dropped, which is how all 79 fairies reach the same location.
        /// </remarks>
        public static bool TryGetLocation(Transform dialogue, out long location)
        {
            location = 0;
            var owner = dialogue.parent;
            if (owner == null)
            {
                return false;
            }

            var name = owner.gameObject.name;
            if (AppleTable.NpcToLocation.TryGetValue(name, out location))
            {
                return true;
            }

            var suffix = name.LastIndexOf(" (", StringComparison.Ordinal);
            return suffix > 0
                && AppleTable.NpcToLocation.TryGetValue(name.Substring(0, suffix), out location);
        }
    }
}
