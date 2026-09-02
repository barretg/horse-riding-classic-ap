using System.Collections.Generic;

namespace HorseRidingClassic.Archipelago.Data
{
    /// <summary>
    /// Maps the 12 NPC unlock items onto the game's AppleGroup objects.
    /// </summary>
    /// <remarks>
    /// The key is the <c>AppleGroup</c> GameObject's name, not the
    /// <c>AppleGroupId</c> asset's. The ids are ScriptableObjects living outside
    /// the scene files, so their names could not be read during reconnaissance,
    /// whereas the GameObject names were, and are unique (PLAN.md section 1.5).
    /// The mod still keys its runtime bookkeeping on the AppleGroupId instance,
    /// which it learns by looking at each AppleGroup as it is enabled; this
    /// table only has to bridge that first hop.
    /// </remarks>
    public static class GroupTable
    {
        public static readonly Dictionary<string, string> GameObjectNameToItem =
            new Dictionary<string, string>
            {
                { "CrystalsAppleGroup", "Crystals" },
                { "WizardAppleGroup", "Wizard" },
                { "FreeHorseGroup", "Free Horse" },
                { "RouletteAppleGroup", "Roulette" },
                { "GorgeRaceAppleGroup", "Gorge Race" },
                { "DareDevilAppleGroup", "Dare Devil" },
                { "JailorAppleGroup", "Jailor" },
                { "HorseboyAppleGroup", "Horseboy" },
                // The typo is the game's, not ours. Matching it is the point.
                { "SacrifiiceAppleGroup", "Sacrifice" },
                { "Race Apple Group", "City Race" },
                { "GodAppleGroup", "???" },
                { "MetalHorseRaceAppleGroup", "Metal Horse Race" },
            };

        /// <summary>
        /// The unlock item for an AppleGroup GameObject, or null when the name is
        /// not one of the twelve. Unknown groups are left entirely to vanilla.
        /// </summary>
        public static string ItemForGameObject(string gameObjectName)
        {
            if (gameObjectName == null)
            {
                return null;
            }

            string item;
            return GameObjectNameToItem.TryGetValue(gameObjectName, out item) ? item : null;
        }
    }
}
