using System.Collections.Generic;
using HarmonyLib;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// Puts Doctor Evil's building back where the player left it.
    /// </summary>
    /// <remarks>
    /// The dialogue does two things: it sets "Doctor Evil Save", which persists,
    /// and it calls PhaseValueChange on the building sequencer, which does not.
    /// The phase is a plain public int that Start resets to zero on every load,
    /// and the only thing in the entire game that calls PhaseValueChange is that
    /// one line of dialogue. So a player who talks to Doctor Evil and reloads
    /// comes back to a Doctor Evil who has already been talked to and a building
    /// that has forgotten it, and the apple behind the sequence is gone for good.
    /// <para>
    /// That is a vanilla dead end and an unrecoverable one in a randomiser, where
    /// the apple is a location somebody else's progression may sit on. Replaying
    /// the phase change from the flag that did survive costs nothing and closes
    /// it. Deliberately not gated on being connected: it repairs the save rather
    /// than changing the rules, and a save this mod wrote is the only kind there
    /// is while it is installed.
    /// </para>
    /// </remarks>
    [HarmonyPatch(typeof(RunningBuildingSequence))]
    public static class DoctorEvilPatches
    {
        const string SaveEntryName = "Doctor Evil Save";

        static readonly List<RunningBuildingSequence> Sequencers =
            new List<RunningBuildingSequence>();

        [HarmonyPostfix]
        [HarmonyPatch("Start")]
        public static void StartPostfix(RunningBuildingSequence __instance)
        {
            if (!Sequencers.Contains(__instance))
            {
                Sequencers.Add(__instance);
            }
        }

        /// <summary>
        /// Re-asserts the phase once a frame.
        /// </summary>
        /// <remarks>
        /// Not done from Start, because the sequencer's Start can run before the
        /// save entries have finished loading, and reading the flag then would
        /// see a false that means "not loaded yet" rather than "not talked to".
        /// Once the phase has advanced this stops doing anything, so the repeated
        /// check costs an int compare.
        /// </remarks>
        public static void RefreshAll()
        {
            for (var index = Sequencers.Count - 1; index >= 0; index--)
            {
                var sequencer = Sequencers[index];
                if (sequencer == null)
                {
                    Sequencers.RemoveAt(index);
                    continue;
                }

                if (sequencer.phase != 0)
                {
                    continue;
                }

                var talkedTo = GameRefs.FindBool(SaveEntryName);
                if (talkedTo == null || !talkedTo.Value)
                {
                    continue;
                }

                // Exactly what the dialogue does, and no more: one phase, which
                // is as far as anything in the game ever advances this.
                sequencer.PhaseValueChange();
            }
        }
    }
}
