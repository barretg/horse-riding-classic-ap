"""
Horse Riding Classic (Juice Cube) Archipelago world.

Locations are the 99 ordinary apples plus the 19 glue factory cages, and with
npcsanity the 37 NPCs worth talking to. Items are
apples, 17 unlocks and the Tooth Sharpener, padded with Breeding Time and
carrots. Collecting
an apple in game sends a check instead of granting an apple; the apples that
open the area gates come from the multiworld. The goal is the golden apple
behind the grate.

The game side is a BepInEx plugin with the Archipelago client compiled in, so
there is no external client to run. See PLAN.md.
"""

import logging
from typing import Any, Dict, List

from BaseClasses import Item, ItemClassification, Region, Tutorial
from worlds.AutoWorld import WebWorld, World

from .Items import (
    ALL_UNLOCKS,
    APPLE,
    BREEDING_TIME,
    FILLER,
    ITEM_NAME_GROUPS,
    ITEM_NAME_TO_ID,
    ITEM_TABLE,
    TOOTH_SHARPENER,
    apple_count,
    breeding_time_count,
    filler_count,
    location_count,
)
from .Locations import (
    APPLES,
    APPLES_BY_REGION,
    BASE_ID,
    CAGE_COUNT,
    LOCATION_NAME_TO_ID,
    NPCS,
    cage_name,
)
from .Regions import (
    APPLE_REGIONS,
    CAGE_REGION,
    CONNECTIONS,
    REGION_NAMES,
    reachable_regions,
)
from .Rules import set_rules

try:
    from Options import OptionError
except ImportError:  # Archipelago < 0.5.0
    class OptionError(Exception):
        pass

from .Options import HorseRidingClassicOptions

logger = logging.getLogger("Horse Riding Classic")

ACCESS_OPTIONS = ("desert_access", "farm_access", "city_access", "factory_access")

SPHERE_ONE_REGIONS = ("Intro", "Forest")

SPHERE_ONE_FREE_LOCATIONS = sum(
    1 for a in APPLES if a.region in SPHERE_ONE_REGIONS and a.unlock_item is None
)
"""Apple locations open before any item has been received at all: 17."""

SPHERE_ONE_UNLOCKS = sorted(
    {a.unlock_item for a in APPLES
     if a.region in SPHERE_ONE_REGIONS and a.unlock_item is not None}
)
"""Bear Spray, Crystals, Free Horse, Wizard. See _request_early_unlocks."""


class HorseRidingClassicWeb(WebWorld):
    theme = "grass"
    tutorials = [
        Tutorial(
            "Multiworld Setup Guide",
            "A guide to setting up Horse Riding Classic for Archipelago.",
            "English",
            "setup_en.md",
            "setup/en",
            ["barretglass"],
        )
    ]


class HorseRidingClassicItem(Item):
    game = "Horse Riding Classic"


class HorseRidingClassicWorld(World):
    """A horse riding game about collecting apples, and about the people who
    stand between you and the apples."""

    game = "Horse Riding Classic"
    options_dataclass = HorseRidingClassicOptions
    options: HorseRidingClassicOptions
    web = HorseRidingClassicWeb()

    item_name_to_id = ITEM_NAME_TO_ID
    location_name_to_id = LOCATION_NAME_TO_ID
    item_name_groups = ITEM_NAME_GROUPS

    # Set in generate_early.
    goal_is_received: bool
    require_horses: bool
    max_access: int
    apple_items: int

    # ------------------------------------------------------------------ setup

    def generate_early(self) -> None:
        options = self.options
        self.goal_is_received = (
            options.goal_condition == options.goal_condition.option_apples_received
        )
        # include_horses is silently ignored in received mode, per the spec: the
        # cages are locations either way, so this only affects the grate.
        self.require_horses = bool(options.include_horses) and not self.goal_is_received

        requirement = options.apple_goal_requirement.value
        access = {name: getattr(options, name).value for name in ACCESS_OPTIONS}
        self.max_access = max(access.values())

        self._validate_pool(requirement, access)

        self.apple_items = apple_count(
            self.goal_is_received, requirement, self.max_access
        )

        self._validate_solo_reachability(access)
        self._warn_on_ordering(access)
        self._request_early_unlocks(access)

    def _request_early_unlocks(self, access: Dict[str, int]) -> None:
        """Sphere 1 is 17 locations wide but the first gate can ask for 20 apples.

        Intro and the Forest hold 25 apple locations, of which only 17 are open
        from the start; the other 8 need Crystals, Wizard, Free Horse or Bear
        Spray. So at the defaults the player cannot reach 20 received apples
        without those four items landing in the 17 open locations, and fill has
        to discover that on its own from a pool that is 98 progression items
        deep. It often does not, and a solo seed at the defaults then dies in
        fill_restrictive.

        Saying so directly costs nothing when it is unnecessary, and turns a
        coin flip into a guarantee when it is not.
        """
        # The Forest's only exits are the Desert and the Farm. The Glue Factory
        # is reached through one of those, never straight from here.
        cheapest_exit = min(access["desert_access"], access["farm_access"])
        if cheapest_exit <= SPHERE_ONE_FREE_LOCATIONS:
            return
        for item in SPHERE_ONE_UNLOCKS:
            self.multiworld.local_early_items[self.player][item] = 1

    def _validate_pool(self, requirement: int, access: Dict[str, int]) -> None:
        """Rules that hold in any multiworld, because they are about this
        player's own item pool rather than about where items can be placed.

        See PLAN.md section 4.6.
        """
        player = self.player_name

        # Rule 1: no threshold may exceed the goal requirement. In received
        # mode this stops a gate demanding more apples than exist in the pool;
        # in collect mode it is what makes the pool derivation well-defined.
        too_high = {n: v for n, v in access.items() if v > requirement}
        if too_high:
            listed = ", ".join(f"{n} = {v}" for n, v in sorted(too_high.items()))
            raise OptionError(
                f"Horse Riding Classic ({player}): {listed} exceeds "
                f"apple_goal_requirement = {requirement}. No gate may need more "
                f"apples than the goal, or the golden apple is unreachable. "
                f"Raise apple_goal_requirement or lower those access options."
            )

        # Rule 1a: only 99 apples exist to physically collect. The Range
        # already enforces this; assert it in case the two facts ever drift.
        if not self.goal_is_received and requirement > len(APPLES):
            raise OptionError(
                f"Horse Riding Classic ({player}): apple_goal_requirement = "
                f"{requirement} but only {len(APPLES)} apples exist to collect."
            )

    def _solo_apple_ceiling(self, access: Dict[str, int]) -> int:
        """The most apples this player could ever receive if their world were
        the only one in the multiworld.

        A monotone fixed point: with `n` apples some set of regions is open,
        those regions hold some number of locations, and every location not
        spent on a non-apple progression item can hold an apple. More apples
        opens more regions, which raises the ceiling, until it stops moving.

        Spending a location on an unlock is never a loss: a group unlock costs
        one slot and buys three gated apples back, and a single-apple unlock
        costs one and buys one, so taking every unlock is never worse than
        skipping one. The same goes for the Tooth Sharpener, which costs one
        slot and opens the 19 cages.
        """
        apples = 0
        while True:
            regions = reachable_regions(access, apples)
            locations = [a for a in APPLES if a.region in regions]
            unlocks = {a.unlock_item for a in locations if a.unlock_item}
            ceiling = len(locations) - len(unlocks)
            if self.options.npcsanity:
                # Their unlock items all gate an apple in the same region, so
                # every one of those is already paid for above.
                ceiling += sum(1 for n in NPCS if n.region in regions)
            if CAGE_REGION in regions:
                ceiling += CAGE_COUNT - 1
            ceiling = min(ceiling, self.apple_items)
            if ceiling <= apples:
                return apples
            apples = ceiling

    def _validate_solo_reachability(self, access: Dict[str, int]) -> None:
        """A gate can ask for more apples than this world alone can supply.

        This is only ever a problem in a **solo** seed. In a real multiworld the
        player's apples are placed in other players' worlds as often as their
        own, so no count of local locations bounds what they can receive, and
        Archipelago's own fill is what guarantees the placement works out.
        Applying a local bound to a multiworld would reject configurations that
        generate perfectly well.

        Solo is worth catching explicitly, because it is both a common way to
        try a new world and the one case where the bound is real. Everything
        else is left to fill, which fails loudly rather than silently shipping
        an unbeatable seed.

        Basically this lets it not be annoying trying to generate solo worlds
        and frees up other multiworlds to have more variation in their apple
        placement.
        """
        if len(self.multiworld.player_ids) > 1:
            return

        ceiling = self._solo_apple_ceiling(access)
        unreachable = {n: v for n, v in access.items() if v > ceiling}
        if not unreachable:
            return

        # Name the lowest offender as the cause. Once one gate is unreachable
        # every later one is too, so listing all of them buries the fix.
        cause, value = min(unreachable.items(), key=lambda kv: (kv[1], kv[0]))
        also = sorted(n for n in unreachable if n != cause)
        tail = f" ({', '.join(also)} then cannot open either.)" if also else ""
        raise OptionError(
            f"Horse Riding Classic ({self.player_name}): {cause} = {value} "
            f"cannot be reached in a solo seed, where at most {ceiling} apples "
            f"can be obtained before that gate. This world's own locations are "
            f"then the only place apples can come from; in a multiworld they "
            f"are not, and this setting is fine. Lower {cause} to {ceiling} or "
            f"less, or generate with at least one other world.{tail}"
        )

    def _warn_on_ordering(self, access: Dict[str, int]) -> None:
        # Rule 3: non-decreasing thresholds. This warns rather than erroring,
        # because it is legal, just almost never what someone meant.
        player = self.player_name
        ordered = [access[name] for name in ACCESS_OPTIONS]
        if ordered != sorted(ordered):
            logger.warning(
                "Horse Riding Classic (%s): access thresholds are not "
                "non-decreasing (%s). Later areas will open before earlier "
                "ones. Generating anyway.",
                player,
                ", ".join(f"{n} = {access[n]}" for n in ACCESS_OPTIONS),
            )

    # ---------------------------------------------------------------- regions

    def create_regions(self) -> None:
        regions = {name: Region(name, self.player, self.multiworld) for name in REGION_NAMES}
        self.multiworld.regions.extend(regions.values())

        for region_name in APPLE_REGIONS:
            region = regions[region_name]
            for apple in APPLES_BY_REGION[region_name]:
                region.add_locations({apple.name: apple.code})

        regions[CAGE_REGION].add_locations(
            {cage_name(i): BASE_ID + 1000 + i for i in range(CAGE_COUNT)}
        )

        if self.options.npcsanity:
            for npc in NPCS:
                regions[npc.region].add_locations({npc.name: npc.code})

        for entrance_name, (source, dest, _option) in CONNECTIONS.items():
            regions[source].connect(regions[dest], entrance_name)

    def set_rules(self) -> None:
        set_rules(self)

    # ------------------------------------------------------------------ items

    def create_item(self, name: str) -> HorseRidingClassicItem:
        data = ITEM_TABLE[name]
        return HorseRidingClassicItem(name, data.classification, data.code, self.player)

    def create_items(self) -> None:
        pool: List[Item] = []
        pool += [self.create_item(APPLE) for _ in range(self.apple_items)]
        pool += [self.create_item(name) for name in ALL_UNLOCKS]
        pool.append(self.create_item(TOOTH_SHARPENER))

        # Rolled here rather than in generate_early because nothing before this
        # point needs the number, and the world's random is already seeded.
        # World.random predates the OptionError import this file already guards
        # for, but only just, so fall back the same way.
        rng = getattr(self, "random", None) or self.multiworld.random
        locations = location_count(bool(self.options.npcsanity))
        breeding = breeding_time_count(self.apple_items, locations, rng)
        pool += [self.create_item(BREEDING_TIME) for _ in range(breeding)]

        filler = filler_count(self.apple_items, locations, breeding)
        pool += [self.create_item(FILLER) for _ in range(filler)]

        assert len(pool) == locations, (
            f"pool is {len(pool)} items for {locations} locations"
        )
        self.multiworld.itempool += pool

    def get_filler_item_name(self) -> str:
        return FILLER

    # -------------------------------------------------------------- slot data

    def fill_slot_data(self) -> Dict[str, Any]:
        options = self.options
        return {
            "goal_condition": options.goal_condition.value,
            "apple_goal_requirement": options.apple_goal_requirement.value,
            # Already resolved against the goal mode, so the mod does not have
            # to re-derive the "only in collect mode" rule.
            "include_horses": self.require_horses,
            "desert_access": options.desert_access.value,
            "farm_access": options.farm_access.value,
            "city_access": options.city_access.value,
            "factory_access": options.factory_access.value,
            "npcsanity": bool(options.npcsanity),
            "death_link": bool(options.death_link),
            # Sent even when death_link is off, so the mod never has to guess a
            # default, and so turning DeathLink on from the server side later
            # still finds an amnesty value it can trust.
            "death_link_amnesty": options.death_link_amnesty.value,
            # The plugin's generated AppleTable derives ids the same way, but
            # sending the base makes a mismatch loud instead of silent.
            "location_base_id": BASE_ID,
            "apples_in_pool": self.apple_items,
        }
