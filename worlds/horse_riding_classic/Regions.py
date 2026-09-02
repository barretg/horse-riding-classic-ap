"""
Region graph for Horse Riding Classic (PLAN.md section 4.5).

    Menu    -> Intro         : True
    Intro   -> Forest        : True
    Forest  -> Western       : apples >= desert_access
    Forest  -> Farm          : apples >= farm_access
    Western -> City          : apples >= city_access
    Farm    -> City          : apples >= city_access
    Farm    -> Glue Factory  : apples >= factory_access
    City    -> Glue Factory  : apples >= factory_access

``apples`` is *received* apples throughout.

Both the City and the Glue Factory have two doors, and each pair shares one
option, so reaching them is a disjunction over the regions before them:

    City         needs city_access    AND (Western OR Farm)
    Glue Factory needs factory_access AND (Farm OR City)

Hanging the Glue Factory off the Forest instead would be wrong rather than
merely loose. It is equivalent only while the thresholds happen to be
non-decreasing; set ``factory_access`` below ``farm_access`` and the logic would
believe the factory is open while the player is still stuck in the Forest with
no way to reach either of its doors.
"""

from typing import Dict, List, Set

REGION_NAMES: List[str] = [
    "Menu",
    "Intro",
    "Forest",
    "Western",
    "Farm",
    "City",
    "Glue Factory",
]

APPLE_REGIONS: List[str] = ["Intro", "Forest", "Western", "Farm", "City"]
"""Regions that hold apple locations. The Glue Factory holds only cages; its one
apple is the golden apple, which is the goal event rather than a location."""

CAGE_REGION = "Glue Factory"

def reachable_regions(access: Dict[str, int], apples: int) -> Set[str]:
    """Which regions are open to a player holding `apples` received apples.

    Used by the solo feasibility check in ``__init__.py``. Archipelago's own
    ``CollectionState`` does the same job during fill; this is a standalone
    walk of the same graph so that generate_early can answer the question
    before any state exists.
    """
    reached = {"Menu"}
    changed = True
    while changed:
        changed = False
        for source, dest, option in CONNECTIONS.values():
            if source not in reached or dest in reached:
                continue
            if option is None or apples >= access[option]:
                reached.add(dest)
                changed = True
    return reached


# entrance name -> (source, destination, access option, or None for free)
CONNECTIONS: Dict[str, tuple] = {
    "Start": ("Menu", "Intro", None),
    "Leave the Intro": ("Intro", "Forest", None),
    "Western Gate": ("Forest", "Western", "desert_access"),
    "Farm Gate": ("Forest", "Farm", "farm_access"),
    "Modern Gate from Western": ("Western", "City", "city_access"),
    "Modern Gate from Farm": ("Farm", "City", "city_access"),
    "Glue Factory Gate from Farm": ("Farm", "Glue Factory", "factory_access"),
    "Glue Factory Gate from City": ("City", "Glue Factory", "factory_access"),
}
