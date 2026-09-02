using HarmonyLib;
using UnityEngine;

namespace HorseRidingClassic.Archipelago.Patches
{
    /// <summary>
    /// The last thing between the player and the golden apple, and the one place
    /// a run can be unwinnable through no fault of the logic (PLAN.md section 2.12).
    /// </summary>
    /// <remarks>
    /// Everything else in this mod is a question of reachability, which fill can
    /// reason about. The trench run is not: it is a timed race, and whether the
    /// player wins it depends on how fast their horse is, which depends on how
    /// many breedings the multiworld happened to hand them. A seed can be
    /// perfectly beatable by Archipelago's definition and still be impossible to
    /// finish, and there is nothing the player can do about it at that point
    /// because every apple has already been spent.
    /// <para>
    /// `Breeding Time` items (PLAN.md section 4.4) make that unlikely. This makes
    /// it impossible. Once the goal condition is met, the general will not start
    /// the race for a horse that cannot win it; they hand over a horse instead,
    /// and go on doing so until the horse is fast enough. It costs nothing in a
    /// run that never needed it, because a player who bred normally is already
    /// past the thresholds by the time they get here.
    /// </para>
    /// </remarks>
    [HarmonyPatch(typeof(Race))]
    public static class FinalRacePatches
    {
        /// <summary>The race object's name, and the room it lives in.</summary>
        const string RaceName = "TrenchRunRace";
        const string RoomName = "TrenchRun";

        /// <summary>
        /// The bar the horse has to clear.
        /// </summary>
        /// <remarks>
        /// A starting horse is 50/50. Working through <c>GenerateMate</c> and
        /// <c>BreedFunction</c>, each breeding lands a stat at roughly
        /// <c>(current + 2.5 + generation / 2.5) * 1.0375</c> on average, which
        /// puts horsePower past 120 at around the tenth breeding and
        /// neighStamina past 70 at around the fourth. So horsePower is the real
        /// gate here and the stamina clause almost never binds, which is fine:
        /// both were asked for, and a redundant clause costs nothing.
        /// <para>
        /// For scale, a default seed hands out 12 to 15 breedings (8 from 80
        /// apples plus 4 to 7 Breeding Time), so a player who bred as they went
        /// is already past this and never sees the failsafe at all.
        /// </para>
        /// </remarks>
        const float RequiredHorsePower = 120f;
        const float RequiredNeighStamina = 70f;

        [HarmonyPrefix]
        [HarmonyPatch("StartRace")]
        public static bool StartRacePrefix(Race __instance)
        {
            if (!ApSession.CanPlay || !IsFinalRace(__instance))
            {
                return true;
            }

            // Before the goal is met the race is ordinary content, and being here
            // early is the player's business rather than ours.
            if (!ApState.AppleGoalMet)
            {
                return true;
            }

            float horsePower, neighStamina;
            if (!GameRefs.TryGetHorseStats(out horsePower, out neighStamina))
            {
                // No save loaded to read. Never block the race on ignorance.
                return true;
            }

            if (horsePower > RequiredHorsePower && neighStamina > RequiredNeighStamina)
            {
                return true;
            }

            if (ItemApplier.RequestBreedingNow())
            {
                ArchipelagoClient.Log(string.Format(
                    "your horse is not fast enough for the trench run "
                    + "({0:F0} power, {1:F0} stamina); breeding one instead",
                    horsePower, neighStamina));
            }
            else
            {
                // A breeding is already owed, so it is about to happen anyway.
                // Blocking the race is still right; saying so is what stops this
                // reading as the general being broken.
                ArchipelagoClient.Log(
                    "your horse is not fast enough for the trench run, and a "
                    + "breeding is already waiting");
            }

            return false;
        }

        /// <summary>
        /// Whether this is the trench run rather than one of the five ordinary
        /// races, which share the <see cref="Race"/> component.
        /// </summary>
        /// <remarks>
        /// Two ways in, because the failsafe going quiet is worse than it firing
        /// somewhere unexpected: the race object's own name, and failing that any
        /// ancestor named for the room. A race in the trench run room is the
        /// trench run.
        /// </remarks>
        static bool IsFinalRace(Race race)
        {
            if (race == null)
            {
                return false;
            }

            if (race.gameObject.name == RaceName)
            {
                return true;
            }

            for (var node = race.transform; node != null; node = node.parent)
            {
                if (node.gameObject.name == RoomName)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
