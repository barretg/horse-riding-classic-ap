"""
Item definitions for Horse Riding Classic.

The pool is 118 items against 118 locations, or 155 against 155 with npcsanity.
Beyond that only the apple/carrot split moves, and it is derived from whatever
actually consumes apple items in the chosen goal mode (PLAN.md section 4.4).
"""

from typing import Dict, List, NamedTuple

from BaseClasses import ItemClassification

from .Locations import APPLES, BASE_ID, CAGE_COUNT, NPCS

ITEM_BASE_ID = BASE_ID + 2000

APPLE = "Apple"
TOOTH_SHARPENER = "Tooth Sharpener"
FILLER = "A Carrot"
BREEDING_TIME = "Breeding Time"

NPC_UNLOCKS: List[str] = [
    "Crystals",
    "Wizard",
    "Free Horse",
    "Roulette",
    "Gorge Race",
    "Dare Devil",
    "Jailor",
    "Horseboy",
    "City Race",
    # The GameObject and its save entry call this NPC God. It is referenced
    # as ??? in game, and the item is named after what the player actually sees.
    "???",
    "Sacrifice",
    "Metal Horse Race",
]
"""One per AppleGroup (PLAN.md section 1.5). Receiving one is necessary but not
sufficient for its apples: the player must also finish the NPC's quest or race,
which the mod AND-gates in ApplyGroup patches (PLAN.md section 2.6)."""

SINGLE_APPLE_UNLOCKS: List[str] = [
    "Bear Spray",
    "Mole Miner",
    "Construction Horse",
    "Doctor Evil",
    "Dentist",
]
"""The NPCs that gate one apple each rather than a group of three.

These sit outside the AppleGroup system, which is why the first pass missed
them: their apple is an ordinary level3 Apple that simply cannot be reached, or
does not exist yet, until the NPC has been dealt with. Bear Spray is named for
the effect rather than the NPC, because the cave bear is an obstacle rather than
a quest giver (PLAN.md section 1.9).
"""

ALL_UNLOCKS: List[str] = NPC_UNLOCKS + SINGLE_APPLE_UNLOCKS
"""Every unlock item in the pool. Exactly one of each, always."""


class ItemData(NamedTuple):
    code: int
    classification: ItemClassification


ITEM_TABLE: Dict[str, ItemData] = {
    # Apples are progression and deliberately NOT progression_skip_balancing:
    # the area gates need them arriving steadily through the run.
    APPLE: ItemData(ITEM_BASE_ID + 0, ItemClassification.progression),
    TOOTH_SHARPENER: ItemData(ITEM_BASE_ID + 1, ItemClassification.progression),
    FILLER: ItemData(ITEM_BASE_ID + 2, ItemClassification.filler),
    # Useful rather than progression: no rule anywhere requires a horse, so
    # marking these progression would make fill treat them as gating items and
    # protect them for no reason. They are also not filler, because a run can be
    # unwinnable in practice without enough of them, and filler is exactly the
    # class Archipelago is free to discard or swap out.
    BREEDING_TIME: ItemData(ITEM_BASE_ID + 3, ItemClassification.useful),
}

for _i, _name in enumerate(NPC_UNLOCKS):
    ITEM_TABLE[_name] = ItemData(
        ITEM_BASE_ID + 10 + _i, ItemClassification.progression
    )

# Started at +30 rather than continuing the +10 block on purpose, so the twelve
# group unlocks keep the ids they shipped with.
for _i, _name in enumerate(SINGLE_APPLE_UNLOCKS):
    ITEM_TABLE[_name] = ItemData(
        ITEM_BASE_ID + 30 + _i, ItemClassification.progression
    )
del _i, _name

ITEM_NAME_TO_ID: Dict[str, int] = {
    name: data.code for name, data in ITEM_TABLE.items()
}

ITEM_NAME_GROUPS: Dict[str, set] = {
    "NPC Unlocks": set(ALL_UNLOCKS),
    "Apple Groups": set(NPC_UNLOCKS),
    "Apples": {APPLE},
    "Horses": {BREEDING_TIME},
}


def location_count(npcsanity: bool) -> int:
    """99 apples + 19 cages, plus one per NPC with npcsanity (PLAN.md section 4.3)."""
    return len(APPLES) + CAGE_COUNT + (len(NPCS) if npcsanity else 0)


NON_APPLE_PROGRESSION = len(ALL_UNLOCKS) + 1
"""The 17 unlocks plus the Tooth Sharpener."""


def apple_count(
    goal_is_received: bool, apple_goal_requirement: int, max_access: int
) -> int:
    """How many Apple items belong in the pool.

    What consumes apple *items* differs by goal mode:

    - apples_received: the goal is satisfied by receiving items, so the goal
      itself consumes ``apple_goal_requirement`` apples.
    - apples_collected: the goal is satisfied by checking locations, which
      consumes no items at all. Apple items are then needed only to open gates,
      so the pool only has to reach the largest access threshold.

    In collect mode this is exactly ``min(apple_goal_requirement, max_access)``,
    which is well-defined only because Rule 1 in ``generate_early`` guarantees
    ``max_access <= apple_goal_requirement``. The assertion below is the cheap
    guard against those two ever drifting apart.
    """
    count = apple_goal_requirement if goal_is_received else max_access
    assert count >= max_access, (
        f"apple pool of {count} cannot open a gate needing {max_access}; "
        "Rule 1 validation should have rejected this yaml"
    )
    return count


BREEDING_TIME_PER_MISSING_APPLES = 5
"""One guaranteed Breeding Time for every 5 apples the pool is short of 99."""

BREEDING_TIME_FILLER_SHARE = (5, 20)
"""Inclusive percent range of the remaining carrots to convert, rolled per world."""


def raw_filler_count(apples: int, locations: int) -> int:
    """Slots left once apples and progression are placed. The Breeding Time
    items and the carrots share this number between them."""
    return locations - apples - NON_APPLE_PROGRESSION


def breeding_time_count(apples: int, locations: int, random) -> int:
    """How many Breeding Time items belong in the pool.

    Horses are the game's speed, and in this randomiser they are earned by
    *receiving* apples rather than by finding them: one breeding per ten, from
    ``Apple.applesNeededForBreeding``. So a pool smaller than the full 99 is a
    pool that hands out fewer horses than vanilla would, and the last stretch of
    the run gets slower exactly as the goal gets further away. At the defaults
    that is 80 apples for 8 horses instead of 9, and playtesting found the
    difference decisive rather than cosmetic.

    Two contributions, and they add:

    - **A floor that repays the deficit.** One item per five apples missing from
      the pool, which is zero when every apple is in it. This is the part that
      makes a small pool no worse than a full one.
    - **A rolled share of the carrots**, 5 to 20 percent, so that even a full
      pool has some slack and two seeds with the same options do not hand out
      identical horses.

    Rolled from the world's own ``random`` so it stays reproducible from the
    seed, and clamped to the carrots actually available so the pool cannot
    overflow its locations.
    """
    available = raw_filler_count(apples, locations)
    if available <= 0:
        return 0

    missing = max(0, len(APPLES) - apples)
    floor = missing // BREEDING_TIME_PER_MISSING_APPLES

    low, high = BREEDING_TIME_FILLER_SHARE
    share = round(available * random.randint(low, high) / 100)

    return min(floor + share, available)


def filler_count(apples: int, locations: int, breeding_time: int = 0) -> int:
    return raw_filler_count(apples, locations) - breeding_time
