# TODO

## Done, needs play testing

* **Unlock items for the dentist, Doctor Evil, the construction horse and the mole
  miner.** Plus a fifth, `Bear Spray`, for the cave bear in the forest. Five new
  progression items, ids from `ITEM_BASE_ID + 30` so the twelve group unlocks keep
  the ids they shipped with. Pool is still 118; there are five fewer carrots.

  | Item | NPC | Apple | Anchor |
  |---|---|---|---|
  | `Dentist` | Dentist, Farm | id 92, `Apple #026` | 7m from the cupboard, next nearest apple 140m |
  | `Doctor Evil` | Doctor Evil, City | id 85, `Apple #005` | 77m, next nearest 295m |
  | `Construction Horse` | Construction Horse, City | id 60, `Apple #011` | 6.9m from the closed crane hook, next nearest 176m |
  | `Bear Spray` | CaveBear, Forest | id 39, `Apple #054` | 33m, next nearest 277m |
  | `Mole Miner` | MoleMiner, Western | id 47, `Apple #086` | 43m from the `Frame_1 (2)` blockade, next nearest apple to any blockade 175m |

* **Every other NPC that gates an apple has been checked.** Dumped all 123
  `NPCDialogue` components in `level6`-`level15` that have any persistent calls at
  all, with their targets resolved. The seventeen above and in `NPC_UNLOCKS` are the complete set.
  HorseGPT's apple is a prop and is correctly excluded. No apple locations were
  missing from the table.

* **Locked NPCs cannot be talked to.** `NPCDialogue.OnTriggerEnter` is suppressed
  and the exclamation point becomes a red cross, generated in code. This is what
  fixes the high noon softlock, and it also stops the other one-shot NPCs being
  spent before their item lands. Crystals and Roulette need nothing: they have no
  NPC, and the persisted quest record already handles either order for both.

* **Breeding is a queue.** Earned (`received apples / 10`) minus delivered, with
  delivered persisted in the sidecar and each handover latched on the game's own
  `New Horse Owed` flag. Bursts, offline arrivals and quitting mid-queue all drain
  in order now. The old code fired once per sync and, worse, cancelled every owed
  horse if the whole pool arrived at once.

* **The factory grates.** Root cause of the horses being unreachable: all three
  grates in the factory have a target GameObject named exactly `Grate`, and the
  patch was matching on that name. It caught the tutorial grate and bound it to a
  flag that is not set until the endgame. Grates are now matched on the save entry
  they are bound to.
  * The first grate is forced open once received apples reach `factory_access`.
  * The last grate before the golden apple is untouched, still opened by the rebel
    martyr on the goal condition.
  * The escape grate after the apple is left entirely to vanilla.

* **A dead end that was not on this list.** The rebel martyr opens the
  `HorseStorage` grate through a UnityEvent with no save entry, so reloading after
  talking to them puts the grate back with the martyr already gone. Now reasserted
  from `Rebel Martyr Interaction Completed`.

* **A second one, same shape.** `RunningBuildingSequence.phase` is a plain public
  int that `Start()` zeroes on every load, and Doctor Evil's dialogue is the only
  call to `PhaseValueChange()` in the entire game, while `Doctor Evil Save` does
  persist. Talk to him, reload, and `Apple #005` was gone for good. The mod now
  replays the phase change from the flag.

* **Both open attributions are now settled**, from your description plus a redone
  position pass. The first pass summed local positions and ignored parent
  rotation, which is harmless for the unrotated group objects everywhere else in
  this game and completely wrong for the crane, the one rotated hierarchy in it.
  * The crane apple is **id 60, `Apple #011`**, sitting inside the closed hook
    190m up. `ExplodingRock` is directly below it in the same column at y = -76
    and is removed by the same save entry, which is where the apple lands.
    `Apple #015` (id 62), which the first pass blamed, is just an apple on the
    roof next to the horse and is not gated.
  * The mine apple is **id 47, `Apple #086`**, 43m from the blockade at
    (-42, -107, 1635). The other two cave apples (ids 25 and 34) are 229m and
    512m from the nearest blockade and are no longer gated.

* **`God` is now `???` everywhere**, matching the in-game name. The GameObject,
  the save entry and the AppleGroup are still called `God` in the scene data;
  only the item the player sees changed. **This renames an item**, so any yaml or
  seed that referred to `God` needs updating.

## Open

* **Repackage the apworld.** `Options.py`, `Items.py`, `Locations.py` and
  `__init__.py` have all changed. Generation tests have not been re-run against the
  new item pool; the arithmetic checks out on paper (pool sums to 118 in every
  configuration, solo ceiling is still exactly 80 at the defaults) but that is not
  the same as a real generate.
