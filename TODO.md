# TODO

## Done, needs play testing

* **npcsanity.** Off by default, 37 locations, one per NPC (PLAN.md section 2.14).
  Sent from `NPCDialogue.dialogueConfirmed`.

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


## NEXT TEST ROUND RESULTS 9-2-26 2am
* Crystals are still interactable without receiving them
* If the game is paused, receiving the apples still doesn't trigger a breeding cutscene
* Wasn't able to beat the game due to lack of speed.
  * I think we should have some percentage of the filler items be "breeding time" or something similar to ensure the user can breed up enough
    in order to beat the final goal. If all apples are in the world we don't need any, but there should be one for every 5 apples that are *not*
    in the world. These should be marked "useful" not filler. Then a random percent of filler items between 5 and 20 percent should always be
    replaced with "useful" breeding time items to ensure there's always going to be enough.


## FIXES FOR THAT ROUND

* **Crystals gated.** `Crystal.ChangeMaterial` is the whole interaction, so a
  prefix on it is the same gate the NPCs get. The crystals will not cycle until
  `Crystals` arrives. There is nothing to hang a red cross on, so the reason goes
  to the message log instead, rate limited to once per 20s so bumping a crystal
  cannot spam it.

* **Breeding while paused.** Cause: `PauseMenu.SetPaused` sets `Time.timeScale` to
  zero, and `HorseBreedingMenu` runs its whole entrance on coroutines that wait on
  scaled time. A breeding started from a paused frame arrives stuck on the first
  frame of a fade and never advances. The pump now waits for `Time.timeScale > 0`
  and logs "breeding is waiting for you to unpause". The queue drains on unpause.

* **`Breeding Time` item added**, `useful`, id `ITEM_BASE_ID + 3`. Count is
  `(99 - apple_items) // 5` plus a rolled 5-20% of the carrots, clamped to the
  carrots available, rolled from the world's own `random` so it is reproducible
  from the seed. What that yields:

  | apple pool | carrots before | Breeding Time | carrots after | horses from apples | total horses |
  |---:|---:|---:|---:|---:|---:|
  | 99 | 1 | 0 | 1 | 9 | 9 |
  | 90 | 10 | 1-3 | 7-9 | 9 | 10-12 |
  | 80 | 20 | 4-7 | 13-16 | 8 | 12-15 |
  | 60 | 40 | 9-15 | 25-31 | 6 | 15-21 |
  | 20 | 80 | 19-31 | 49-61 | 2 | 21-33 |

  Checked exhaustively: 100 apple pools x 200 rolls each, the pool sums to 118
  every time with no negative carrot count.

  One thing to watch, because it follows your spec rather than overriding it: a
  small apple pool now yields more horses than vanilla can hand out at all (33
  against vanilla's 9 at a 20-apple pool). That is the floor doing its job, since
  20 apples is otherwise a whole run on 2 horses, but the breeding curve has never
  been exercised that far out.

* **`tools/package_apworld.py` added.** Writes `build/horse_riding_classic.apworld`
  and stops there. It does not copy into any Archipelago install.

* **Final race failsafe added.** Prefix on `Race.StartRace`, scoped to the trench
  run. Once the goal condition is met, the rebel general will not start the race
  for a horse with `horsePower <= 120` or `neighStamina <= 70`; they hand over a
  breeding instead, as many times as it takes. The dialogue still plays, so the
  general does not read as a locked door, and only the race is withheld.

  Confirmed the general is the right NPC and is strictly behind the grate.
  Resolved with full TRS the order is `HorseStorage` (martyr, grate) at
  (8873, -1651, -1672), then `TrenchRun` (general, race) at (8786, -2067, -12),
  then `FinalWall` on `TrenchRunComplete`, then the golden apple. So the failsafe
  cannot fire anywhere reachable early.

  Working through `GenerateMate` and `BreedFunction`, a stat lands at roughly
  `(current + 2.5 + generation / 2.5) * 1.0375` per breeding from a 50/50 start.
  That is ~10 breedings to clear 120 power and ~4 to clear 70 stamina, so power is
  the real gate and stamina almost never binds. A default seed hands out 12-15
  breedings, so a normally bred horse never sees the failsafe.

  The failsafe horse deliberately does not count against the queue's
  `BreedsDelivered` -- that counter is what the received items paid for, and
  charging a failsafe horse to it would cancel one the player is separately owed.

* Both `build/` artifacts are rebuilt and current as of this round.

## TODO: fill this in with next round of fix/testing
* Disconnecting and reconnecting got me caught in an infinite death loop and started playing sounds all on top of each other and generally was a bad time
  * Also the menu wouldn't close when i hit f1 and the entire breeding queue from the previous seed dumped on me
* I got a breeding cutscene loading my save for the first time after changing to a new seed without receiving one or apples (same slot name though)
* I could still cut wires without Tooth Sharpener being received
* On goal, the breeding cutscenes should be stopped because the user collecting will spam them

## FIXES FOR THAT ROUND (9-2-26)

* **Reconnecting reloaded the save file underneath the level.** This is the root
  cause of the death loop and the stacked audio, and it was one line of intent:
  every successful connect called `Bind`, and `Bind` calls
  `SaveEntryManager.Load()`. That rewrites every save entry and then raises
  `Loaded` on every listener, so a reconnect mid-level re-applied every apple,
  cage and checkpoint at once and reset `Last Checkpoint Index` out from under
  you, which is a respawn into whatever killed you, forever. A reconnect to the
  room you are already bound to now takes the slot data and runs the reconcile
  handshake, and never re-binds. Reconnecting mid-level is safe now.

* **Switching rooms bound before the old level was gone.** `SetScenes` unloads
  asynchronously, so the level outlives `LoadMainMenu` by several frames and is
  still listening for save events. The old code rebound on the very next frame,
  which let the old room's objects write what they were holding into the new
  room's file. The rebind now waits until no `Apple` component is left in the
  scene plus two frames, with a five-second deadline so it cannot wedge, and
  play is blocked for the duration.

* **The breeding cutscene on a first load of a new seed.** `GameManager.LoadGame`
  picks between the level and the breeding scene by reading `New Horse Owed`, and
  it reads it *before* it loads the save file. Vanilla never changes files, so the
  two always agree; here a flag left in memory by another room decided your first
  load. The `LoadGame` prefix now reloads the save first, at the title screen,
  where there is no level for the load event to disturb.

* **The queue from the previous seed.** `breedsDelivered` did not exist before
  last round, so every sidecar written before it reads as zero delivered against
  a full earned count, and the entire backlog arrives at once. The field is
  nullable now: absent means that save is square and the count is adopted on
  first use, zero means a sidecar this build created and genuinely owes you
  everything. Only new saves start at zero.

* **F1 would not close the panel.** It was drawn whenever a reset notice was up or
  the session was unbound, whatever the toggle said, so the key did nothing and
  the "Understood" button was the only way out. The panel is drawn from its own
  open flag alone now. Closing it counts as having read the notice, and the
  things that need it open (pressing Play while unbound, a room swap) open it
  rather than pinning it.

* **Wires could still be cut without the Tooth Sharpener.** Each cage's
  `wiresEatenEvent` is a `TriggerEnterEvent` on a `Collider` object under the
  cage's `Powerbox`, and disabling the behaviour was evidently not enough. Two
  changes: the object is deactivated as well, and `GlueFactoryCage.CageOpened`
  itself refuses. The second is the one that settles it, since that method is
  what the scene's UnityEvent actually calls, so nothing can free a horse without
  going through it. An already-open cage is still let through, because `OnLoaded`
  replays the event for cages freed in an earlier session.

* **Breedings stop at the goal.** Once the golden apple is taken the queue is
  retired and the delivered count fast-forwarded, once, with a line in the log, so
  apples other players find afterwards cannot spam cutscenes and cannot build up a
  backlog for a later load. The final-race failsafe is unaffected: it runs before
  the apple is taken and never went through the queue.

* One more found while reading, not reported: a refused `LoadGame` still ran the
  postfix that marks you as being in a level, because a Harmony postfix runs even
  when the prefix skipped the original. It now checks whether the load actually
  happened.

* Both `build/` artifacts are rebuilt. Neither has been installed anywhere.

### Server-side disconnects

Four holes, one of them the reason a closed connection did not come back on its
own.

* **The mod gave up permanently the moment a retry failed.** Every failed connect
  ran the same path and cleared the "keep trying" flag, so a server that closed
  the connection and took more than two seconds to come back left the mod offline
  until Connect was pressed by hand. A failure with nothing answering (server
  down, restarting, network dropped) is now retried indefinitely on the backoff.
  Only a refusal, where the server answers and turns the login down, can be
  terminal, and only for a connection that has not worked yet. A room that has
  already accepted this slot gets five retries before the mod stops and says so.

* **The dead session was left in place.** Its received-items replay is a snapshot
  of a conversation that has ended, so anything that walked it afterwards was
  working from a list the server could no longer confirm. It is torn down when the
  socket closes, which makes "offline" one fact instead of two that can disagree.

* **Losing the socket at the wrong moment stripped every item.** The rebuild on
  connect clears received state and replays the server's list. If the socket died
  in between, there was no list, so it cleared and applied nothing: gates shut,
  NPCs re-locked, cages re-locked, for a connection that was already being
  retried. It now refuses to run with no session and keeps what is applied.

* **A goal taken while offline was lost.** The golden apple can only be collected
  once, so nothing would ever raise it again, and the run was finished everywhere
  except on the server. `goalReported` is tracked separately from
  `goldenAppleTaken`, and the reconcile handshake resends the goal until the
  server has it.

Checks were already safe: they are written to the sidecar before the packet goes
out and resent on the next handshake. The log now says how many are buffered when
the connection drops.

### The world outlives the save

Both of those are the same bug, and it is a big one. **The area scenes are loaded
once at bootup and never unloaded.** `LoadMainMenu` only swaps the extra scenes
(player, apples, breeding, menu), the scene profile is set once in
`GameManager.Initialize`, and nothing calls `ReloadAllScenes`. So every object in
the world lives for the whole process, and anything a UnityEvent switched on or
off stays that way across as many saves as you load. Vanilla never notices,
because a launch can only ever load one save. Here the room picks the save, so
one launch can load several.

About half of it heals itself: `EnabledIfBoolSaveEntry` re-checks its target
whenever its bool changes, and loading a save sets every bool. I scanned
`level3` through `level15` for `SetActive` calls on persistent UnityEvents and
matched them against those targets. Exactly the first half of each quest pair is
covered and the second half is not:

| Restored | Not restored |
|---|---|
| `Wizard` | `BattleWizard` |
| `Construction Horse`, `(Fired)` | `CraneHookOpen` |
| `CraneHookClosed` | `FreeHorseRunning` |
| `Doctor Evil`, `(Grieving)` | `ThrillHunterActive` |
| `Thrill Hunter` | `SingleShotExplosions` x2 |
| the intro grate | **the martyr's grate** |
| | **`Door`, `Wires`, `EatenWires` on all 19 cages** |
| | `FreeHorse`, `OpenTrap`, `ClosedTrap` |
| | every NPC's `ExclamationPoint` |

The two you found are the two in bold, and they are the two that cost progress
rather than just looking wrong. The rest were coming: a fresh seed in the same
launch would have shown you a battle wizard with no wizard, an open crane hook,
and no exclamation points on anyone you had talked to in the other save.

**So the fix is to reload the world rather than to maintain that list.** On a room
change, at the title screen the reset already routes through, the mod unloads the
area scenes and reloads them through the game's own `SceneProfile.Load` once the
unloads have actually completed. Same thing the game does at bootup, and
exhaustive by construction. Play is blocked for the second or so it takes.

The game's own `ReloadAllScenes` could not be used: it asks for the unloads and
the loads in one call, and `SceneProfile.Load` skips any scene still listed as
loaded, so it unloads the world and does not put it back. Nothing in the game
calls it, which is presumably why nobody noticed.

The two that cost progress are also repaired directly on every save load, from a
postfix on `SaveEntryManager.Load`. Deliberate belt and braces: it covers a save
load the room change never sees, it is nearly free, and a repair that only works
if the more invasive fix worked is not much of a repair. The martyr's grate is
restored only on a save load and never per frame, because the martyr's own
dialogue takes it down through an event and a per-frame assertion would fight the
explosion as it happens.
