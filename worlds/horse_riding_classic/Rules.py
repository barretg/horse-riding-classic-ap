"""
Access rules for Horse Riding Classic (PLAN.md sections 4.5 and 4.6).
"""

from typing import TYPE_CHECKING

from worlds.generic.Rules import set_rule

from .Items import APPLE, TOOTH_SHARPENER
from .Locations import APPLES, CAGE_COUNT, NPCS, cage_name
from .Regions import CONNECTIONS

if TYPE_CHECKING:
    from . import HorseRidingClassicWorld


def set_rules(world: "HorseRidingClassicWorld") -> None:
    player = world.player
    options = world.options

    for entrance_name, (_source, _dest, option_name) in CONNECTIONS.items():
        if option_name is None:
            continue
        threshold = getattr(options, option_name).value
        entrance = world.get_entrance(entrance_name)
        if threshold <= 0:
            continue
        set_rule(
            entrance,
            lambda state, t=threshold: state.has(APPLE, player, t),
        )

    # NPC-gated apples, and the NPCs themselves, need their unlock item on top of
    # their region's access.
    for location in [*APPLES, *(NPCS if options.npcsanity else ())]:
        if location.unlock_item is None:
            continue
        set_rule(
            world.get_location(location.name),
            lambda state, item=location.unlock_item: state.has(item, player),
        )

    # Every cage is inside the Glue Factory; chewing the wires needs the sharpener.
    for index in range(CAGE_COUNT):
        set_rule(
            world.get_location(cage_name(index)),
            lambda state: state.has(TOOTH_SHARPENER, player),
        )

    world.multiworld.completion_condition[player] = _completion(world)


def _completion(world: "HorseRidingClassicWorld"):
    """Three clauses, matching the three things the grate actually needs.

    **Reaching the Glue Factory**, which carries the ``factory_access``
    threshold.

    **The goal condition itself.** In received mode this is an explicit apple
    count, and it is *not* implied by reaching the factory: ``factory_access``
    is an independent option, and lowering it below ``apple_goal_requirement``
    would otherwise let this function report the seed beatable with no apples at
    all while the in-game grate still wanted the full count.

    Collect mode needs no clause here. Every apple item and every NPC unlock is
    progression, so fill guarantees all of them are obtainable, and a player
    holding all 12 unlocks with enough apples to open every gate can reach all
    99 apple locations. Any requirement the Range permits is satisfiable by
    definition, so restating it would only duplicate what the item
    classifications already enforce.

    **The horses**, when the option asks for them. That clause reduces to the
    Tooth Sharpener: all 19 cages sit inside the region, so once the player can
    reach it and chew wires, freeing them is a matter of play, not of logic.
    """
    player = world.player
    require_horses = world.require_horses
    goal_apples = (
        world.options.apple_goal_requirement.value if world.goal_is_received else 0
    )

    def completion(state) -> bool:
        if not state.can_reach_region("Glue Factory", player):
            return False
        if goal_apples and not state.has(APPLE, player, goal_apples):
            return False
        if require_horses:
            return state.has(TOOTH_SHARPENER, player)
        return True

    return completion
