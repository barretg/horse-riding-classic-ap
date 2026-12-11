"""
Location definitions for Horse Riding Classic.

The apple table is authoritative: it was extracted from the shipped scene files
(level3) and cross-checked against a completed save. See PLAN.md sections 1.3, 1.5
and Appendix A/C.

Save id 41 does not exist in the scene. Save id 999 is the golden apple, which is
the goal event rather than a location, so it is deliberately absent here.
"""

from typing import Dict, List, NamedTuple, Optional, Tuple

BASE_ID = 9_940_000
"""Start of this world's reserved id block. Must be registered in the
Archipelago id registry before release (PLAN.md section 4.3)."""

CAGE_COUNT = 19


class AppleData(NamedTuple):
    save_id: int
    """The id ``Apple.ID`` reports in game, and the key used in the save file."""
    region: str
    display_name: str
    """The in-scene GameObject name, e.g. ``Apple #079``."""
    unlock_item: Optional[str]
    """Unlock item required before this apple can be obtained at all, if any.

    Two shapes of gate share this field. Twelve of them are AppleGroups, where
    the item is one of three apples that do not exist until the NPC's quest is
    finished. The other five are single apples that an NPC or an obstacle stands
    in front of; there the mod gates the NPC rather than the apple, because most
    of those interactions fire once and cannot be replayed (PLAN.md section 1.9).
    """

    @property
    def name(self) -> str:
        return f"{self.region} - {self.display_name}"

    @property
    def code(self) -> int:
        return BASE_ID + self.save_id


APPLES: List[AppleData] = [
    # Intro (1)
    AppleData(71, "Intro", "Apple #075", None),
    # Forest (24)
    AppleData( 1, "Forest", "Apple #052", None),
    AppleData( 3, "Forest", "Apple #059", None),
    AppleData( 4, "Forest", "Apple #062", None),
    AppleData( 6, "Forest", "Apple #064", None),
    AppleData( 7, "Forest", "Apple #061", None),
    AppleData( 8, "Forest", "Apple #050", None),
    AppleData(12, "Forest", "Apple #057", None),
    AppleData(15, "Forest", "Apple #055", None),
    AppleData(16, "Forest", "Apple #056", None),
    AppleData(17, "Forest", "Apple #060", None),
    AppleData(18, "Forest", "Apple #058", None),
    AppleData(20, "Forest", "Apple #063", None),
    AppleData(21, "Forest", "Apple #053", None),
    AppleData(24, "Forest", "Apple #066", None),
    AppleData(26, "Forest", "Apple #069", "Crystals"),
    AppleData(27, "Forest", "Apple #068", "Crystals"),
    AppleData(28, "Forest", "Apple #067", "Crystals"),
    AppleData(29, "Forest", "Apple #051", None),
    AppleData(36, "Forest", "Apple #073", "Wizard"),
    AppleData(37, "Forest", "Apple #072", "Wizard"),
    AppleData(38, "Forest", "Apple #071", "Wizard"),
    AppleData(39, "Forest", "Apple #054", "Bear Spray"),
    AppleData(45, "Forest", "Apple #065", None),
    AppleData(72, "Forest", "Apple #070", "Free Horse"),
    # Western (25)
    AppleData( 0, "Western", "Apple #079", None),
    AppleData( 2, "Western", "Apple #078", None),
    AppleData( 5, "Western", "Apple #082", None),
    AppleData( 9, "Western", "Apple #080", None),
    AppleData(10, "Western", "Apple #091", None),
    AppleData(11, "Western", "Apple #081", None),
    AppleData(13, "Western", "Apple #083", None),
    AppleData(14, "Western", "Apple #084", None),
    AppleData(19, "Western", "Apple #090", None),
    AppleData(22, "Western", "Apple #077", None),
    AppleData(23, "Western", "Apple #085", None),
    AppleData(25, "Western", "Apple #088", None),
    AppleData(30, "Western", "Apple #097", "Roulette"),
    AppleData(31, "Western", "Apple #096", "Roulette"),
    AppleData(32, "Western", "Apple #098", "Roulette"),
    AppleData(33, "Western", "Apple #093", "Gorge Race"),
    AppleData(34, "Western", "Apple #087", None),
    AppleData(35, "Western", "Apple #092", "Dare Devil"),
    AppleData(42, "Western", "Apple #089", None),
    AppleData(43, "Western", "Apple #095", "Jailor"),
    AppleData(44, "Western", "Apple #076", None),
    AppleData(47, "Western", "Apple #086", "Mole Miner"),
    AppleData(59, "Western", "Apple #094", "Horseboy"),
    AppleData(83, "Western", "Apple #100", None),
    AppleData(84, "Western", "Apple #099", None),
    # Farm (25)
    AppleData(46, "Farm", "Apple #049", "Sacrifice"),
    AppleData(48, "Farm", "Apple #025", None),
    AppleData(49, "Farm", "Apple #037", None),
    AppleData(50, "Farm", "Apple #041", None),
    AppleData(51, "Farm", "Apple #047", "???"),
    AppleData(52, "Farm", "Apple #033", None),
    AppleData(54, "Farm", "Apple #032", None),
    AppleData(73, "Farm", "Apple #042", None),
    AppleData(74, "Farm", "Apple #038", None),
    AppleData(75, "Farm", "Apple #030", None),
    AppleData(76, "Farm", "Apple #035", None),
    AppleData(77, "Farm", "Apple #029", None),
    AppleData(78, "Farm", "Apple #031", None),
    AppleData(79, "Farm", "Apple #036", None),
    AppleData(80, "Farm", "Apple #039", None),
    AppleData(81, "Farm", "Apple #044", None),
    AppleData(82, "Farm", "Apple #045", None),
    AppleData(92, "Farm", "Apple #026", "Dentist"),
    AppleData(93, "Farm", "Apple #048", "Metal Horse Race"),
    AppleData(94, "Farm", "Apple #028", None),
    AppleData(95, "Farm", "Apple #034", None),
    AppleData(96, "Farm", "Apple #040", None),
    AppleData(97, "Farm", "Apple #043", None),
    AppleData(98, "Farm", "Apple #046", None),
    AppleData(99, "Farm", "Apple #027", None),
    # City (24)
    AppleData(40, "City", "Apple #001", None),
    AppleData(53, "City", "Apple #004", None),
    AppleData(55, "City", "Apple #022", "City Race"),
    AppleData(56, "City", "Apple #023", "City Race"),
    AppleData(57, "City", "Apple #024", "City Race"),
    AppleData(58, "City", "Apple #002", None),
    AppleData(60, "City", "Apple #011", "Construction Horse"),
    AppleData(61, "City", "Apple #014", None),
    AppleData(62, "City", "Apple #015", None),
    AppleData(63, "City", "Apple #016", None),
    AppleData(64, "City", "Apple #017", None),
    AppleData(65, "City", "Apple #018", None),
    AppleData(66, "City", "Apple #019", None),
    AppleData(67, "City", "Apple #020", None),
    AppleData(68, "City", "Apple #007", None),
    AppleData(69, "City", "Apple #008", None),
    AppleData(70, "City", "Apple #003", None),
    AppleData(85, "City", "Apple #005", "Doctor Evil"),
    AppleData(86, "City", "Apple #013", None),
    AppleData(87, "City", "Apple #009", None),
    AppleData(88, "City", "Apple #010", None),
    AppleData(89, "City", "Apple #006", None),
    AppleData(90, "City", "Apple #012", None),
    AppleData(91, "City", "Apple #021", None),
]

CAGE_BASE_ID = BASE_ID + 1000


def cage_name(index: int) -> str:
    return f"Glue Factory - Cage {index}"


APPLE_LOCATIONS: Dict[str, int] = {a.name: a.code for a in APPLES}
CAGE_LOCATIONS: Dict[str, int] = {
    cage_name(i): CAGE_BASE_ID + i for i in range(CAGE_COUNT)
}

NPC_BASE_ID = BASE_ID + 3000


class NpcData(NamedTuple):
    index: int
    """Offset from ``NPC_BASE_ID``. Never renumber one that has shipped."""
    region: str
    display_name: str
    game_objects: Tuple[str, ...]
    """Every GameObject that is this NPC, as the parent of its NPCDialogue.

    Several NPCs are replaced by another object once their quest moves on, and
    all of those share the one check, so it cannot be lost with the original.
    The mod ignores a trailing `` (n)`` when there is no exact match, which is
    what folds the fairies together.
    """
    unlock_item: Optional[str] = None

    @property
    def name(self) -> str:
        return f"{self.region} - Talk to {self.display_name}"

    @property
    def code(self) -> int:
        return NPC_BASE_ID + self.index


NPCS: List[NpcData] = [
    NpcData(0, "Intro", "Nature Lover", ("HippieHorse",)),
    NpcData(1, "Forest", "Gem, The Free Horse", ("FreeHorse",), "Free Horse"),
    NpcData(2, "Forest", "Talking Tree", ("TalkingTreeFace",)),
    NpcData(3, "Forest", "a Fairy",
            ("BlueEvilFairy", "RedEvilFairy", "YellowEvilFairy")),
    NpcData(4, "Forest", "Cave Bear", ("CaveBear", "SadCaveBear"), "Bear Spray"),
    NpcData(5, "Forest", "Appaloosar The Wise",
            ("Wizard", "BattleWizard", "DeadWizard"), "Wizard"),
    NpcData(6, "Western", "Chuck", ("MoleMiner",), "Mole Miner"),
    NpcData(7, "Western", "Jailor", ("Jailor",), "Jailor"),
    NpcData(8, "Western", "Horseboy", ("Duel Partner",), "Horseboy"),
    NpcData(9, "Western", "Straw Fisherman", ("Straw Fisherman",)),
    NpcData(10, "Western", "Gorge Runner", ("Racer",), "Gorge Race"),
    NpcData(11, "Western", "Guy in a Cactus", ("CactusGuy",)),
    NpcData(12, "Western", "Daredevil", ("Thrill Hunter",), "Dare Devil"),
    NpcData(13, "City", "HorseGPT", ("HorseGPT",)),
    NpcData(14, "City", "Trueno the Racer", ("Trueno",), "City Race"),
    NpcData(15, "City", "Crane Controller",
            ("Construction Horse", "Construction Horse (Fired)"),
            "Construction Horse"),
    NpcData(16, "City", "Doctor Evil",
            ("Doctor Evil", "Doctor Evil (Grieving)"), "Doctor Evil"),
    NpcData(17, "City", "Pondering Horse", ('"Man" Horse',)),
    NpcData(18, "City", "Porch", ("Confused Car",)),
    NpcData(19, "City", "Worried Horse", ("Worried Horse",)),
    NpcData(20, "City", "Mac Laren", ("Mac Laren",)),
    NpcData(21, "Farm", "Dog", ("Dog",)),
    NpcData(22, "Farm", "Standing Dog", ("StandDog",)),
    NpcData(23, "Farm", "Sacrificial Horse", ("Sacrifice",), "Sacrifice"),
    NpcData(24, "Farm", "Cultist 1", ("Cultist",)),
    NpcData(25, "Farm", "Cultist 2", ("Cultist (3)",)),
    NpcData(26, "Farm", "Cultist 3", ("Cultist (5)",)),
    NpcData(27, "Farm", "Horse Rebels", ("Revolutionaries",)),
    NpcData(28, "Farm", "Alien Horse 1", ("AlienHorse",)),
    NpcData(29, "Farm", "Alien Horse 2", ("AlienHorse (1)",)),
    NpcData(30, "Farm", "Alien Horse 3", ("FakeAlienHorse",)),
    NpcData(31, "Farm", "Alien Horse 4", ("FakeAlienHorse (1)",)),
    NpcData(32, "Farm", "???", ("God",), "???"),
    NpcData(33, "Farm", "Dentist", ("Dentist",), "Dentist"),
    NpcData(34, "Farm", "Smiling Corn", ("MouthCorn",)),
    NpcData(35, "Farm", "Metal Horse", ("MetalHorse",), "Metal Horse Race"),
    NpcData(36, "Glue Factory", "Rebel", ("IntroRebel",)),
]
"""Locations only when ``npcsanity`` is on.

Left out on purpose: the Berg Bear and the Overseeing Horse, which are too far
out of the way, and the rebel martyr and Colonel Neighs, because the factory
only counts the first NPC you meet there.
"""

NPC_LOCATIONS: Dict[str, int] = {n.name: n.code for n in NPCS}

LOCATION_NAME_TO_ID: Dict[str, int] = {
    **APPLE_LOCATIONS, **CAGE_LOCATIONS, **NPC_LOCATIONS
}

APPLES_BY_REGION: Dict[str, List[AppleData]] = {}
for _apple in APPLES:
    APPLES_BY_REGION.setdefault(_apple.region, []).append(_apple)
del _apple

GOLDEN_APPLE_SAVE_ID = 999
"""Not a location. Taking it is the goal (PLAN.md section 3.3)."""
