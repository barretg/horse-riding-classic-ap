using System;
using System.Collections.Generic;
using System.Globalization;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// The yaml options for this slot, as sent by the APWorld's fill_slot_data.
    /// </summary>
    /// <remarks>
    /// Kept as a plain value type so it can be round-tripped through the save
    /// sidecar. That matters for offline play: a player who relaunches without a
    /// server still has to be gated by the same numbers they were gated by
    /// yesterday, and the only local record of those numbers is the sidecar
    /// (PLAN.md section 3.4.1).
    /// </remarks>
    [Serializable]
    public class SlotOptions
    {
        public const int GoalApplesReceived = 0;
        public const int GoalApplesCollected = 1;

        public int GoalCondition = GoalApplesReceived;
        public int AppleGoalRequirement = 80;

        /// <summary>
        /// Already resolved against the goal mode by the APWorld, so this is
        /// simply "does the grate need all 19 horses" with no further rule to
        /// re-derive here (PLAN.md section 2.4).
        /// </summary>
        public bool IncludeHorses;

        public int DesertAccess = 20;
        public int FarmAccess = 40;
        public int CityAccess = 60;
        public int FactoryAccess = 80;
        /// <summary>Whether talking to an NPC is a check.</summary>
        public bool Npcsanity;

        public bool DeathLink;

        /// <summary>
        /// How many of your own deaths pass without broadcasting one. Zero, the
        /// default, sends every death. Deaths handed to you by someone else never
        /// count against it.
        /// </summary>
        public int DeathLinkAmnesty;

        public long LocationBaseId = Data.AppleTable.BaseId;
        public int ApplesInPool = 80;

        public bool GoalIsReceived
        {
            get { return GoalCondition == GoalApplesReceived; }
        }

        public int LocationCount
        {
            get
            {
                return Data.AppleTable.AppleCount + Data.AppleTable.CageCount
                    + (Npcsanity ? Data.AppleTable.NpcCount : 0);
            }
        }

        /// <summary>The four area gate thresholds, highest last.</summary>
        public int[] AccessThresholds
        {
            get { return new[] { DesertAccess, FarmAccess, CityAccess, FactoryAccess }; }
        }

        /// <summary>
        /// The next gate threshold above <paramref name="received"/>, or -1 when
        /// every gate is already open. Drives the HUD readout only.
        /// </summary>
        public int NextThreshold(int received)
        {
            var next = -1;
            foreach (var threshold in AccessThresholds)
            {
                if (threshold <= received)
                {
                    continue;
                }

                if (next == -1 || threshold < next)
                {
                    next = threshold;
                }
            }

            return next;
        }

        public static SlotOptions FromSlotData(Dictionary<string, object> slotData)
        {
            var options = new SlotOptions();
            if (slotData == null)
            {
                return options;
            }

            options.GoalCondition = ReadInt(slotData, "goal_condition", options.GoalCondition);
            options.AppleGoalRequirement =
                ReadInt(slotData, "apple_goal_requirement", options.AppleGoalRequirement);
            options.IncludeHorses = ReadBool(slotData, "include_horses", options.IncludeHorses);
            options.DesertAccess = ReadInt(slotData, "desert_access", options.DesertAccess);
            options.FarmAccess = ReadInt(slotData, "farm_access", options.FarmAccess);
            options.CityAccess = ReadInt(slotData, "city_access", options.CityAccess);
            options.FactoryAccess = ReadInt(slotData, "factory_access", options.FactoryAccess);
            options.Npcsanity = ReadBool(slotData, "npcsanity", options.Npcsanity);
            options.DeathLink = ReadBool(slotData, "death_link", options.DeathLink);
            options.DeathLinkAmnesty =
                ReadInt(slotData, "death_link_amnesty", options.DeathLinkAmnesty);
            options.LocationBaseId = ReadInt(slotData, "location_base_id", (int)options.LocationBaseId);
            options.ApplesInPool = ReadInt(slotData, "apples_in_pool", options.ApplesInPool);
            return options;
        }

        static int ReadInt(Dictionary<string, object> data, string key, int fallback)
        {
            object raw;
            if (!data.TryGetValue(key, out raw) || raw == null)
            {
                return fallback;
            }

            try
            {
                return Convert.ToInt32(raw, CultureInfo.InvariantCulture);
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        static bool ReadBool(Dictionary<string, object> data, string key, bool fallback)
        {
            object raw;
            if (!data.TryGetValue(key, out raw) || raw == null)
            {
                return fallback;
            }

            try
            {
                // The generator sends real booleans, but a 0/1 integer is just
                // as valid on the wire and costs nothing to accept.
                return Convert.ToBoolean(raw, CultureInfo.InvariantCulture);
            }
            catch (Exception)
            {
                return fallback;
            }
        }
    }
}
