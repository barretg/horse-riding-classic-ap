"""
Options for Horse Riding Classic.

The four ``*_access`` options are thresholds on *received* apples, not collected
ones (PLAN.md section 2.4). Validation of the combinations lives in
``__init__.py:generate_early`` so that a bad yaml fails with a clear message
instead of making Fill thrash.
"""

from dataclasses import dataclass

from Options import Choice, DeathLink, PerGameCommonOptions, Range, Toggle


class GoalCondition(Choice):
    """What opens the final grate to the golden apple.

    apples_received: receive `apple_goal_requirement` Apple items from the multiworld.
    apples_collected: pick up `apple_goal_requirement` apples in game.
    """

    display_name = "Goal Condition"
    option_apples_received = 0
    option_apples_collected = 1
    default = 0


class AppleGoalRequirement(Range):
    """How many apples the goal condition needs. Shared by both goal conditions."""

    display_name = "Apple Goal Requirement"
    range_start = 1
    range_end = 99
    default = 80


class IncludeHorses(Toggle):
    """Also require freeing all 19 glue factory horses before the grate opens.

    Only applies when goal_condition is apples_collected; silently ignored
    otherwise. The 19 cages are locations in every configuration either way.
    """

    display_name = "Include Horses"
    default = False


class DesertAccess(Range):
    """Apples needed to open the gate from the Forest into the Desert (Western)."""

    display_name = "Desert Access"
    range_start = 0
    range_end = 99
    default = 20


class FarmAccess(Range):
    """Apples needed to open the gate from the Forest into the Farm."""

    display_name = "Farm Access"
    range_start = 0
    range_end = 99
    default = 40


class CityAccess(Range):
    """Apples needed to open either gate into the City. Both doors share this value."""

    display_name = "City Access"
    range_start = 0
    range_end = 99
    default = 60


class FactoryAccess(Range):
    """Apples needed to open the gate into the Glue Factory.

    This is the tightest option in the set. At the defaults it sits exactly on its
    ceiling (it equals apple_goal_requirement), which means every apple in the pool
    must be placed before the factory door. Solo seeds at the defaults do generate,
    but fill has to work for it. Lowering this to around 70 restores a comfortable
    margin without changing how the run feels.
    """

    display_name = "Factory Access"
    range_start = 0
    range_end = 99
    default = 80


class Npcsanity(Toggle):
    """Talking to an NPC for the first time is a check.

    Adds 37 locations. NPCs tied to apples still need their unlock item before
    they will talk. The fairies in the forest share one check, and only the first
    NPC you meet in the Glue Factory counts.
    """

    display_name = "NPCsanity"
    default = False


class DeathLinkAmnesty(Range):
    """How many of your own deaths pass before one is broadcast.

    0, the default, sends a DeathLink on every death. 3 lets you die three times
    for free and broadcasts the fourth, then starts counting again. Deaths handed
    to you by someone else never count against it, so a DeathLink you received
    cannot spend one of your free deaths and cannot bounce back out.

    Note that death_link forces the run into Classic mode: Horse Riding mode has
    no death to link (PLAN.md section 2.8).
    """

    display_name = "Death Link Amnesty"
    range_start = 0
    range_end = 30
    default = 0


@dataclass
class HorseRidingClassicOptions(PerGameCommonOptions):
    goal_condition: GoalCondition
    apple_goal_requirement: AppleGoalRequirement
    include_horses: IncludeHorses
    desert_access: DesertAccess
    farm_access: FarmAccess
    city_access: CityAccess
    factory_access: FactoryAccess
    npcsanity: Npcsanity
    death_link: DeathLink
    death_link_amnesty: DeathLinkAmnesty
