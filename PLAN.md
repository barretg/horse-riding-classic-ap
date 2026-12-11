# Horse Riding Classic: Archipelago Implementation Plan

Target game: **Horse Riding Classic** (Juice Cube), Steam build at
`F:\SteamLibrary\steamapps\common\Horse Riding Classic`.

This plan is written against facts verified by decompiling the shipped assemblies and
parsing the shipped scene files, not against guesses. Section 1 records what was
verified so the rest can be trusted.

---

## 1. Verified technical reconnaissance

### 1.1 Engine and runtime

| Property | Value | Consequence |
|---|---|---|
| Unity version | `6000.0.58f2` (Unity 6) | Modern, but Mono |
| Scripting backend | **Mono**; `Horse Riding Classic_Data/Managed/*.dll` are real IL | Harmony patching works; no IL2CPP interop needed |
| Architecture | x64 | Use x64 loader builds |
| `Newtonsoft.Json.dll` | **already shipped** in `Managed/` | AP JSON needs no new dependency |
| `System.Net.WebSockets.ClientWebSocket` | **present** in the shipped `System.dll`, type-forwarded from `netstandard.dll` | A real in-process WebSocket is available with **zero** extra native or managed libraries |

The game's own code lives in three small assemblies, all cleanly decompilable:

- `JuiceCube.HorseRidingClassic.Source.dll` (211 KB): all gameplay systems
- `JuiceCube.GameName.Content.dll` (12 KB): per-set-piece glue scripts
- `JuiceCube.HorseRidingClassic.dll` (5.6 KB): constants only

`Assembly-CSharp.dll` contains only Timeline playable boilerplate and is irrelevant.

**The ClientWebSocket finding is the key one for the "no external client" requirement:**
the mod can open its own `wss://` connection from inside the game process using only
types the game already ships. No separate Archipelago client application, and no bundled
WebSocket library strictly required.

### 1.2 Scene layout

Scenes are unnamed `levelN` files. Scanning every scene for the relevant components:

| Scene | Contents | Role |
|---|---|---|
| `level3` | **100 `Apple`**, 12 `AppleGroup`, 1 `AppleManager`, 11 `DisableAppleGroupOnStart` | The `applesScene`, holding every apple in the game |
| `level13` | **5 `AppleGate`** | The `Gates` object, holding all area gating |
| `level15` | **19 `GlueFactoryCage`**, 3 `NPCDialogue` | Glue Factory |
| `level7` | 86 `NPCDialogue`, 7 `AppleGroupEvent` | Forest |
| `level8` | 7 `NPCDialogue`, 8 `AppleGroupEvent` | Western |
| `level9` | 11 `NPCDialogue`, 1 `AppleGroupEvent` | Modern / City |
| `level10` | 15 `NPCDialogue`, 3 `AppleGroupEvent`, 1 `SetAppleGroup` | Farm |

`GameManager` loads `playerScene` + `applesScene` together, with area scenes and a
lighting scene kept always-loaded via `SceneProfile`. **All apples live in one
always-loaded scene**, which makes hooking them trivial and avoids per-area re-hooking.

### 1.3 The apple set (authoritative)

Extracted from `level3` by binary-parsing the `Apple` MonoBehaviour field layout, then
cross-checked against a completed save file
(`%USERPROFILE%\AppData\LocalLow\Juice Cube\Horse Riding Classic\Save1.ride`), which
contained exactly the same 100 IDs.

- **100 `Apple` components**, save IDs `0-40` and `42-99` (note: **41 is not used**), plus
  **`999`**.
- ID `999` is the in-scene object `Apple #074`, parented under `GlueFactory`. **This is
  the golden apple** and is the goal, not a check.
- That leaves exactly **99 ordinary apples** as location candidates.

Per-region breakdown (region = the direct child of the `Apples` root that contains it):

| Region | Apples | Freely placed | Behind an NPC apple-group |
|---|---:|---:|---:|
| Intro | 1 | 1 | 0 |
| Forest | 24 | 17 | 7 |
| Western | 25 | 18 | 7 |
| Farm | 25 | 22 | 3 |
| City (Modern) | 24 | 21 | 3 |
| GlueFactory | 1 (golden) | n/a | n/a |
| **Total** | **100** | **79** | **20** |

Full table in Appendix A.

### 1.4 The apple gates (authoritative)

From `level13`, reading `AppleGate.requiredApples`:

| Gate | Required apples (vanilla) |
|---|---:|
| Western Gate | 10 |
| Farm Gate | 20 |
| Modern Gate from Farm | 30 |
| Modern Gate from Western | 30 |
| **Glue Factory Gate** | **80** |

`AppleGate` reads `collectedApples.TotalCollected` in `OnCollectedApplesChanged()` and
again in `Update()` for its on-screen `x / y` readout. Two touch points, both easy to
patch.

**All five thresholds become yaml options** (§4.2). The randomiser tightens the topology
relative to vanilla, `20 / 40 / 60 / 80` against vanilla's `10 / 20 / 30 / 80`, so apples
stay relevant for the whole run instead of the map opening up in the first tenth of it.
The two Modern gates share one option, since they are two doors into the same region.

Implied topology. The thresholds are certain; the specific gate-to-region adjacency is
inferred from gate names and should be confirmed with one playthrough (Phase 0):

```
Intro   -> Forest        (start, no gate)
Forest  -> Western       (10)
Forest  -> Farm          (20)
Western -> City          (30)
Farm    -> City          (30)
Farm    -> GlueFactory   (80 vanilla)
City    -> GlueFactory   (80 vanilla)
```

The glue factory's two doors are the one adjacency not read directly out of the scene.
They are recorded here because the region graph is wrong without them: treating the
factory as reachable from the forest makes the goal look attainable at orderings where it
is not (§4.5). Confirm both doors in the Phase 0 playthrough.

### 1.5 The NPC apple groups (authoritative)

`AppleGroup` is a static-event-driven container. `AppleGroup.SetEnabled(AppleGroupId, bool)`
fires a static event; each `AppleGroup` with a matching `AppleGroupId` toggles its
`content` GameObject after a delay. `DisableAppleGroupOnStart` disables 11 of the 12 at
scene start, and `AppleGroupEvent.Activate(true)`, invoked from NPC and quest
`UnityEvent`s out in the area scenes, is what turns them on in vanilla.

This is a **perfect fit for the "NPC unlock" items**: each group is an atomic,
event-driven unlock that already has a clean on/off API.

| Apple group | Region | Apples behind it | Triggered in vanilla by |
|---|---|---|---|
| `CrystalsAppleGroup` | Forest | 26, 27, 28 | The four `Crystal` objects |
| `WizardAppleGroup` | Forest | 36, 37, 38 | `DeadWizard` / wizard battle |
| `FreeHorseGroup` | Forest | 72 | `FreeHorseRace` NPC |
| `RouletteAppleGroup` | Western | 30, 31, 32 | Casino roulette |
| `GorgeRaceAppleGroup` | Western | 33 | `GorgeRace` NPC |
| `DareDevilAppleGroup` | Western | 35 | `ThrillHunter` NPC |
| `JailorAppleGroup` | Western | 43 | `Jailor` NPC |
| `HorseboyAppleGroup` | Western | 59 | `Horseboy` NPC |
| `Race Apple Group` | City | 55, 56, 57 | `Race` NPC |
| `GodAppleGroup` | Farm | 51 | `God` NPC |
| `SacrifiiceAppleGroup` *(sic; the typo is in the game)* | Farm | 46 | `Sacrifice` NPC |
| `MetalHorseRaceAppleGroup` | Farm | 93 | `MetalHorseRace` NPC |

**12 groups covering 20 apples.** These become the 12 NPC unlock items.

**Re-verified from the scene data rather than from names.** Every `AppleGroup` and
`AppleGroupEvent` was resolved to the `AppleGroupId` asset it actually points at,
and the table above came back exactly right: twelve groups, twelve distinct ids,
each driven by the trigger listed. Separately, walking the parent chain of all 100
`Apple` components in `level3` found exactly **20** inside an `AppleGroup` content
subtree, matching `Locations.py` apple for apple.

**Apples with a prerequisite that is not an AppleGroup.** Some NPCs gate a single
apple without going through the group system at all. An earlier revision of this
section found two of them and concluded they needed no item, because both looked
like ordinary in-region activities. That conclusion was wrong on the second half:
there are five, and each one needs an unlock, because the interaction that frees
the apple can only happen once. The full treatment is §1.9.

`GodAppleGroup` is the `God` NPC in the Farm, not the `Dentist`, who is a separate
NPC in the same scene with no group of its own. The `God` NPC's item is named
`???`, after what the game calls it on screen rather than what the GameObject and
its save entry call it.

The completed save file also confirms a matching set of persisted quest booleans
(`CrystalsFinished`, `AppleJackpotWon`, `GorgeRaceWon`, `thrilHunterDead`,
`WizardDefeatedSave`, `GotJailed`, `GodTalkedTo`, `MetalHorseRaceWon`, `HorseboyDead`,
`FreeHorseQuest`, ...), useful as a secondary signal and for debugging.

**Group identity.** Eleven of the twelve carry a `DisableAppleGroupOnStart`; the exception
is `WizardAppleGroup`, which instead has its own `EnabledIfBoolSaveEntry`
(`WizardDefeatedSave == true -> Content`). The `AppleGroupId` ScriptableObjects live
outside the scene file, so their asset names must be dumped at runtime (Phase 0). The
`AppleGroup` **GameObject** names in the table above are stable and unique, and are a
reliable fallback identifier if the `AppleGroupId` names turn out to be unhelpful.

**Vanilla persistence across reload is inconsistent, and this matters (§3.2).** Only four
of the twelve groups demonstrably restore themselves after a save reload:

| Group | Restore mechanism |
|---|---|
| `WizardAppleGroup` | `EnabledIfBoolSaveEntry`, `WizardDefeatedSave` |
| `DareDevilAppleGroup` | `EventIfBoolSaveEntry`, `ThrillHunterDead` |
| `HorseboyAppleGroup` | `EventIfBoolSaveEntry`, `HorseboyDead` |
| `RouletteAppleGroup` | `EventIfBoolSaveEntry`, `AppleJackpotWon` |

The other eight are disabled on start with no scene-level restore path found, so they
depend on their quest objects re-firing (or, in vanilla, may simply not come back). The
mod must therefore **not** rely on the vanilla restore paths. See §3.2, where the mod
keeps its own persisted quest-completion set.

**These twelve are not the whole set of gated apples.** Five more NPCs gate one
apple each without going through `AppleGroup` at all, which is why this section
missed them. See §1.9.

### 1.6 The glue factory cages (authoritative)

From `level15`: **19 `GlueFactoryCage` components, indices 0-18, contiguous.**

`GlueFactoryCage` has a `TriggerEnterEvent wiresEatenEvent` field and a public
`CageOpened()` method that writes `HorseCageData(index, free: true)` into the
`HorseCageDataListSaveEntry` and saves. Cage 0 sits in `GlueFactory/Interior`; cages 1-18
sit under `GlueFactory/HorseStorage/HorseCages`.

This gives a clean 19-location set and a clean insertion point for the **Tooth Sharpener**
gate at the wires-chewing trigger.

### 1.7 Save system

`SaveEntryManager` serialises a flat list of `SaveEntry` ScriptableObjects to
`Application.persistentDataPath/<fileName><ext>` (observed: `Save1.ride`) as indented
JSON via Newtonsoft. Relevant entries:

- `CollectedApples`: `List<AppleData{int id, bool collected}>`
- `HorseCageDatas`: `List<HorseCageData{int id, bool free}>`
- `GoldenAppleCollected`, `OutroCompleted`: bools
- roughly 25 named quest booleans

`AppleDataListSaveEntry.TotalCollected` is a LINQ count over `collected`. `SaveEntry`
exposes a `ValueChanged` event that `AppleGate`, `WinScreen` and `HorsesFreedDisplay` all
subscribe to, so pushing state through these entries makes the vanilla UI update for
free.

### 1.8 The golden apple grate, the real final gate (authoritative)

**This is the gate the randomiser targets.** It is *not* the `AppleGate` named
"Glue Factory Gate" (that is merely the area boundary); it is the grate over the golden
apple, deep inside the factory, past the cages.

The full vanilla chain, recovered by parsing the `EnableRebelMartyr` fields and the
`RebelMartyr` NPC's `dialogueConfirmed` UnityEvent out of `level15`:

1. **`EnableRebelMartyr.UpdateVisibility()`** shows the `RebelMartyr` NPC only when

   ```csharp
   content.SetActive(!interactionCompleted.Value
                     && horseCageDatas.Value.Count == horseCageDatas.TotalFreed);
   ```

   That is: **all 19 cages freed**, and `Rebel Martyr Interaction Completed` still false.
   The NPC lives at `GlueFactory/HorseStorage/Enable Martyr/RebelMartyr`.

2. Talking to them fires `dialogueConfirmed`, whose persistent calls are exactly:

   | Target | Call |
   |---|---|
   | `ExclamationPoint` (GameObject) | `SetActive(false)` |
   | `RebelMartyr` (GameObject) | `SetActive(false)` |
   | **`Grate` (GameObject)** | **`SetActive(false)`** |
   | `SingleShotExplosions` | `SetActive(true)` |
   | `SingleShotExplosions (1)` | `SetActive(true)` |
   | `Rebel Martyr Interaction Completed` (`BoolSaveEntry`) | `set_Value(true)` |

   The grate opening is a plain `SetActive(false)`, so it is trivially controllable.

3. The golden apple (`Apple` id 999) sits behind it inside `GoldenAppleContainment`.
   Collecting it sets `Golden Apple Collected`, which flips `EscapePipe` /
   `TempEndingParent` on and drives `EndingSequenceDirty` (explosions, fade, credits,
   achievements).

**So horses are strictly *before* the grate, and the golden apple is strictly *after* it.**
`include_horses` is therefore satisfiable exactly as specified, with no split needed.

**There are three grates in the factory, and every one of them has a `target`
GameObject named exactly `Grate`.** Telling them apart by that name is not
possible; they are distinguished only by the save entry each is bound to. This
was got wrong on the first pass and cost a live softlock, so the table is worth
stating once, in full:

| Path | Bound to | Meaning |
|---|---|---|
| `GlueFactory/Interior/Pipe/Grate` | `Intro Grate Opened`, `enableIf = false` | The **first** grate. Opened by driving into a powerbox the `IntroRebel` switches on, as part of the factory's tutorial. |
| `GlueFactory/HorseStorage/Pipe/Grate` | nothing at all | The **last** grate before the golden apple. The rebel martyr blows it up with a plain `SetActive(false)`. |
| `GlueFactory/EscapePipe/Enable Golden Apple Grate/Grate` | `Golden Apple Collected`, `enableIf = false` | The way *out*, after the apple. Opens on its own when the apple is taken. |

**Latent vanilla bug worth knowing about.** It is the middle row. The martyr
opens that grate through a UnityEvent with no save entry behind it, so the grate
is active again on the next load, while `Rebel Martyr Interaction Completed` is
true and `EnableRebelMartyr` therefore refuses to bring the martyr back. A player
who talks to the rebel and **reloads before collecting the golden apple** is
sealed one room short of the ending with nothing left to interact with. The mod
must not inherit this: see §3.2, where the grate is re-derived from
`Rebel Martyr Interaction Completed` on every refresh.

The third row is left entirely to vanilla. It is the exit, not an obstacle, and
`Golden Apple Collected` is set by a `TriggerEnterEvent` on the golden apple
itself rather than by `Apple.SetCollected`, so the mod's inversion does not touch
it. The first row is opened early on purpose; see §2.11.

### 1.9 The single-apple NPCs (authoritative)

The first pass found the twelve `AppleGroup` NPCs because they announce
themselves: an `AppleGroupEvent.Activate` call in the dialogue's
`dialogueConfirmed` list. NPCs that gate **one** apple do not announce anything.
They just move, explode or open something, and an ordinary `level3` apple that
was always in the scene becomes reachable. Nothing in the data links the two.

Recovered by dumping every `NPCDialogue` in `level6`-`level15` with its
persistent calls resolved, then matching world positions against the 100 apples
in `level3` (all scenes load additively into one coordinate space, so the
positions are directly comparable):

| NPC | Scene | What talking to them does | Persists as | Apple | Anchor |
|---|---|---|---|---|---|
| `Dentist` | Farm | Plays `TeethCleaning`, opens the `Cupboard` door | **nothing** | id 92, `Apple #026` | 7m from `Cupboard`, 24m from the NPC, next nearest apple 140m |
| `Doctor Evil` | City | `RunningBuildingSequencer.PhaseValueChange()`, swaps in `Doctor Evil (Grieving)` | `Doctor Evil Save` | id 85, `Apple #005` | 77m from the NPC, next nearest 295m |
| `Construction Horse` | City | Opens `CraneHookClosed` -> `CraneHookOpen`, removes `ExplodingRock`, swaps in `(Fired)` | `ConstructionHorseSave` | id 60, `Apple #011` | **6.9m from `CraneHookClosed`**, next nearest 176m |
| `CaveBear` | Forest | Bear leaves the cave, collider removed | `BearLeft` | id 39, `Apple #054` | 33m from the NPC, next nearest 277m |
| `MoleMiner` | Western | `MineShortcut.ExplodeBlockade()` on three rock frames | `ChucksplosionHappened` | id 47, `Apple #086` | **43m from the `Frame_1 (2)` blockade**, next nearest apple to any blockade 175m |

**Positions here are full TRS, not summed local positions.** The distinction is
not academic: the crane is the one hierarchy in the game with a rotated parent,
and summing local positions put its hook 164m away in the wrong direction.
Reading it that way attributed the apple to `Apple #015` (id 62), which is
simply an apple lying on the roof next to the construction horse and is not
gated by anything. `tools/`-adjacent analysis scripts that ignore rotation are
fine for the unrotated group objects everywhere else and wrong here.

The real chain is worth stating, because it is unusually literal: `Apple #011`
sits **inside the closed crane hook**, 190m up. `CraneHookOpen` is the same hook
with the jaws 3.3m lower, and `ExplodingRock` is directly below it in the same
x/z column at y = -76, removed by the same save entry. Talking to the horse opens
the jaws, the apple falls to where the rock was, and only then can it be picked
up.

The mine is the same shape of answer. The cave is a branching tunnel holding
three apples (ids 25, 34 and 47), but only **one** of them is behind a blockade:
id 47 is 43m from the rock frame at (-42, -107, 1635), and the other two are
229m and 512m from the nearest frame, in branches reachable from the well.
The miner himself stands inside the cave, so the entrance is not what he opens.

**Also confirmed while looking:** `God` and `Dentist` are two different NPCs in
the Farm, not one mislabelled one. `HorseGPT`'s apple is a prop, and is not an
`Apple` component. No apple locations are missing from Appendix A; all 100
`Apple` components live in `level3` and exactly 20 of them are inside `AppleGroup`
content subtrees.

**A second latent vanilla bug, and a worse one than the grate.**
`RunningBuildingSequence.phase` is a plain `public int` that `Start()` resets to
zero on every load, and the *only* call to `PhaseValueChange()` anywhere in the
game is the one line in Doctor Evil's dialogue. `Doctor Evil Save` does persist,
and it drives an `EnabledIfBoolSaveEntry` that hides `Evil Building Idle` and
swaps the doctor for the grieving variant. So talking to Doctor Evil and then
reloading leaves a doctor who has already been talked to, a building that has
forgotten it, and `Apple #005` stranded. See §3.2.

---

## 2. Design decisions

### 2.1 Mod loader: BepInEx 5 (Unity Mono, x64)

**Recommendation: BepInEx `5.4.23.x`, the `BepInEx_win_x64` Unity Mono build.**

Rationale:

- The game is Unity **Mono**, which is BepInEx 5's stable, supported configuration.
  BepInEx's own guidance is that BepInEx 5 is the recommendation for new Unity Mono games
  because its API is stable, while BepInEx 6 pre-releases target IL2CPP primarily.
- BepInEx 5 ships HarmonyX, which is what all the patching in Section 3 needs.
- Installation is a drag-and-drop of a zip into the game folder plus one launch, which
  is the simplest possible story for end users.

MelonLoader is the weaker choice here: it is built around IL2CPP-first workflows, its
Unity Mono support is secondary, and it rewrites more of the game bootstrap than this
project needs.

**Risk:** Unity 6 is newer than BepInEx 5's most-tested range. Phase 0 must verify that
BepInEx 5.4.23.3 loads on this specific build **before** any other work starts. If it does
not, the fallback is BepInEx 6 bleeding-edge Unity Mono x64, published for exactly this
case; the plugin code is nearly identical, only the plugin base class and attributes
change.

### 2.2 Archipelago connectivity: in-process, no external client

Two viable routes. **Recommendation: bundle `Archipelago.MultiClient.Net` (6.x).**

- 6.x targets **netstandard2.0 with no dependencies**, which the game's Mono runtime
  satisfies, and there is an official BepInEx plugin template for exactly this setup.
- It handles the protocol details that are tedious and easy to get subtly wrong:
  `DataPackage` caching, `ItemsHandlingFlags`, item-index resynchronisation,
  reconnect/backoff, `PrintJSON` parsing, `Bounce`/DeathLink.
- It runs **inside the game process**. The "fully built-in websocket connection, no
  external client" requirement is about not shipping a separate client application, and
  bundling one managed DLL next to the plugin satisfies that completely.

**Documented fallback:** if the library misbehaves on Mono (the realistic failure being
TLS negotiation to `wss://archipelago.gg` through Mono's stack), hand-roll the client on
`System.Net.WebSockets.ClientWebSocket` + `Newtonsoft.Json`, both of which the game
already ships (§1.1). The protocol surface this game needs is small: send `Connect`,
`ConnectUpdate`, `LocationChecks`, `StatusUpdate`, `Sync`, `Say`; handle `RoomInfo`,
`Connected`, `ConnectionRefused`, `ReceivedItems`, `RoomUpdate`, `PrintJSON`,
`DataPackage`. Phase 0 proves the TLS handshake works before anything is committed to.

Either way, **all networking runs off the Unity main thread**, and every inbound packet is
marshalled onto a `ConcurrentQueue` drained from a persistent `MonoBehaviour.Update()`.
Touching Unity objects from the socket thread will crash the game.

### 2.3 The central inversion: collected vs. received

This is the heart of the mod and deserves stating precisely.

The game has exactly one apple counter, `AppleDataListSaveEntry.TotalCollected`, and it
currently drives *everything*: gates, the breeding trigger, and the win screen. The
randomiser needs **two** independent counters:

| Counter | Meaning | Drives |
|---|---|---|
| `TotalCollected` (vanilla, unchanged) | apples physically picked up = **locations checked** | apple visuals, save persistence, the `apples_collected` goal |
| `ApState.ReceivedApples` (new) | `Apple` items granted by the multiworld | **all five `AppleGate`s**, breeding, HUD |

Keeping `TotalCollected` semantically intact is deliberate: apple visuals, the save file
round-trip, and the `apples_collected` goal all keep working with no patching. Only the
*consumers* that should react to received apples get redirected.

So: **picking up an apple sends a check and makes the apple disappear, but does not open
any gate.** Gates open when the multiworld sends `Apple` items. That matches the spec.

### 2.4 Area gates and the final gate

Two different mechanisms, and it is worth keeping them cleanly separated:

| Barrier | Kind | Condition | Metric |
|---|---|---|---|
| Desert / Farm / City / Glue Factory | the four `AppleGate`s | `desert_access` / `farm_access` / `city_access` / `factory_access` | **always received apples** |
| **The grate** (§1.8) | rebel martyr + dialogue | `apple_goal_requirement`, plus all 19 cages when `include_horses` applies | the chosen `goal_condition` metric |

**Every `AppleGate` reads received apples, in both goal modes.** Region access has to be
received-based or the logic is unsound: you cannot be expected to collect apples in an
area you have no way to enter. Only the grate switches on `goal_condition`.

`factory_access` and `apple_goal_requirement` are separate options that both default to
80. At the defaults they coincide, so in `apples_received` mode the grate is already
satisfied the moment the player is inside and its remaining job is the horse requirement,
which is exactly the vanilla shape.

**`include_horses` semantics.** Vanilla *always* requires all 19 horses, via
`EnableRebelMartyr`. So the flag is implemented as a relaxation, not an addition:

- `include_horses == true` (collect mode): keep the vanilla check. The martyr appears
  only once all 19 cages are freed and the apple condition is met.
- `include_horses == false`, or `goal_condition == apples_received`: patch
  `EnableRebelMartyr.UpdateVisibility` to drop the `TotalFreed == Count` clause, so the
  martyr appears on the apple condition alone.

### 2.5 Cages and the Tooth Sharpener

**The 19 cages are always locations**, in every configuration. This is worth stating
plainly because it does two good things at once: it removes the item-pool squeeze
described in §4.4, and it means the Tooth Sharpener is always a meaningful progression
item rather than a conditional one.

Tooth Sharpener is a single progression item. Until it is received, the wire-chewing
trigger on every cage is inert, so **no cage can be opened at all**. Once received, all 19
become openable.

Gated in two places, because the first attempt did not hold in testing. Each cage's
`wiresEatenEvent` is a `TriggerEnterEvent` on a `Collider` object under the cage's
`Powerbox`, and disabling the behaviour was not enough on its own; the object is switched
off as well. The gate that decides, though, is a prefix on `GlueFactoryCage.CageOpened`,
because that is the method the scene's `UnityEvent` actually calls. Nothing can free a
horse without going through it, whatever happens to the trigger. The prefix lets an
already-open cage through untouched, since `OnLoaded` replays the event for cages freed in
an earlier session and vanilla no-ops on those anyway.

Note the consequence for `include_horses == true`: the Tooth Sharpener becomes a hard goal
requirement, since the martyr will not appear until every cage is open.

### 2.6 NPC unlocks are AND-gated with the quest

**The quest still has to be done.** An NPC unlock item does not conjure its apples. It
grants *permission*, and the player must still win the race, beat the wizard, collect the
crystals, hit the jackpot, and so on. A group's apples become collectible only when:

```
questCompleted[group]  &&  itemReceived[group]
```

Order does not matter *to the apples*. Completing the race before the item arrives is
not wasted effort: the apples appear the moment the item lands, and vice versa.

**Superseded in part by §2.10.** This section originally rejected locking the NPC
itself, on the grounds that it would let a player grind out a race that silently
did nothing. Play testing found the opposite problem, and a worse one: the
one-shot quest objects this section worried about are not a hypothetical, they are
most of the twelve, and talking to them early destroys the location. The NPC is now
locked. The AND described here still stands and still does its job, because the
quest can be finished in the same session the item arrives and the group must then
be re-shown without anything else poking it.

For Archipelago logic this changes nothing: quests are ordinary in-region activities with
no cross-region prerequisites, so a gated apple location is in logic at
`region access && has(unlock item)`, and the quest is a matter of play. §1.5 confirms none
of the twelve quests depend on anything outside its own region, and §1.9 the same for the
five single-apple gates.

**Implementation note: do not trust the vanilla restore paths.** Only four of the twelve
groups reliably re-enable themselves after a reload (§1.5). The mod therefore keeps its
own persisted `questCompleted` set: whenever vanilla tries to enable a group, the mod
records the completion in its save sidecar and then recomputes visibility from the AND
above. This both implements the rule and incidentally repairs the eight groups whose
vanilla persistence is unreliable.

### 2.7 Save isolation and connection identity

Three requirements sit together and are easiest to reason about as one decision.

**The vanilla save is never touched while the mod is loaded.** `SaveEntryManager.FilePath`
is redirected unconditionally (§3.2), for every vanilla save slot, not merely when
connected. A player who installs the plugin and launches the game cannot lose their
existing `Save1.ride`, because the mod has no code path that writes to it.

**Connection identity is the save key.** Define

```
identity = (seed_name, team, slot_number)
```

taken from `RoomInfo.SeedName` and the `Connected` packet. Host and port are deliberately
*excluded*: a host who moves the room to a new port, or a player who switches from
`archipelago.gg` to a LAN address, is continuing the same run and must keep their save.
Slot *name* is excluded for the same reason it is a poor key: it is display text, while
`slot_number` is the room's stable identifier for that player. Team is included because
two teams in one room are genuinely separate runs over the same seed.

The identity maps to a save file:

```
<persistentDataPath>/AP/<seed_name>_T<team>_P<slot>/Save1.ride
                     .../Save1.apmeta.json
```

with `seed_name` sanitised for path characters. Two consequences fall out for free:
reconnecting to the same room always lands on the same save, and connecting to a
*different* room lands on a different save, a reset that destroys neither.

**The server is the authority on checked locations.** The local save is a cache of what
the server knows, plus whatever was checked while offline. §3.4 defines the handshake that
makes those two agree on every connect.

**Play requires a binding.** Because the save file is chosen by identity, the mod cannot
know which file to load until a connection has succeeded at least once. The mod therefore
gates "Continue"/"New Game" behind a bound identity: before the first successful connect
of a session the connect panel is shown and gameplay entry is blocked. After binding, a
later disconnect does *not* unbind, and offline play continues against the bound save.

### 2.8 Game mode, DeathLink and amnesty

`PlayerDamage.OnCollisionEnter` only kills the player when `GameModeSaveEntry` is
`Classic`, `ClassicPlus` or `ClassicPlusPlus`. In `HorseRiding` mode collisions do
nothing at all. **DeathLink therefore requires a Classic mode**, and the two options
are tied together rather than left to trip over each other:

| `death_link` | What the mode picker does |
|---|---|
| on | Skipped. The run is set to `Classic` and saved. |
| off | Shown, offering **Horse Riding** and **Classic** only. |

The Plus variants are dropped from the picker because their extra rules are
orthogonal to the randomiser and untested against it, not because they would break.
Nothing stops a future option from putting them back.

**DeathLink amnesty** (`death_link_amnesty`, default `0`) is a tolerance on outgoing
deaths only. The mod counts deaths since the last broadcast; when that count exceeds
the amnesty the death is sent and the counter resets. At `0` every death is sent. At
`3` three deaths are free and the fourth goes out.

**Deaths received never touch the counter**, which is both the fair reading of
"your own deaths" and half of the loop prevention. The other half is that an
incoming DeathLink is applied with a flag set that refuses to send, and the client
library already drops the echo of the last death this client broadcast. So a death
can travel outward or inward but never both.

The counter lives in the save sidecar, so it survives a relaunch rather than quietly
handing back free deaths every session.

### 2.9 Apple artwork

The apples are billboarded sprites drawn from a single `Texture2D` named `Apple`
(1280x1025, with transparency) in `sharedassets1.assets`. Replacing them is a sprite
swap and nothing more, so the mod ships an Archipelago-branded apple and loads it at
runtime from beside the plugin. Nothing under `Horse Riding Classic_Data` is
modified, so §5's promise about Steam file verification still holds.

A replacement of any resolution keeps the same on-screen size, because
pixels-per-unit is scaled by the width ratio. Only sprites named `Apple` are
touched, so a mismatched image cannot silently repaint something else.
`tools/export_apple_texture.py` writes the original out for editing.

### 2.10 Locked NPCs cannot be talked to at all

§2.6 gates the *apples*. That is not enough on its own, and playtesting found the
gap: the quest still runs, and running it is destructive.

`NPCDialogue` starts on `OnTriggerEnter`. There is no prompt and no button, so
riding into an NPC **is** the interaction, and a player exploring an area they
have just unlocked will trigger every NPC in it whether they meant to or not. On
`dialogueConfirmed` most of these NPCs disable themselves and enable a post-quest
variant, and eleven of them write a `BoolSaveEntry` while doing it. The mod cannot
undo any of that. So an NPC talked to before its item arrives is an NPC that has
been spent: the apples never appear, the NPC never returns, and the location is
dead for the rest of the run.

Two are worse than dead. The Horseboy `Duel Partner` teleports the player into a
high noon shootout, which is where this was first noticed. Doctor Evil advances
the building sequence described in §1.9, whose phase is not saved.

**Decision: an NPC whose unlock item has not arrived does not respond.** The
`OnTriggerEnter` prefix returns false and nothing happens at all.

The exclamation point over a locked NPC becomes a **red cross**, generated in
code rather than shipped as an asset, and sized from the sprite it replaces so it
lands in the same place. Without it the gate is invisible and reads as the game
being broken; with it, the reason is legible from horseback. It reverts to the
exclamation point the moment the item lands.

This is a real restriction and it is worth being honest that it costs something:
the "quest first, item later" order that §2.6 allows for apple groups is no longer
available for the NPC half. The alternative is losing apples permanently, which is
not a trade.

`Crystals` and `Roulette` are the two unlocks with no NPC behind them, so
`NPCDialogue` cannot reach either.

`Roulette` needs nothing further: the jackpot is repeatable, and §2.6's persisted
quest record handles either order.

**`Crystals` did need something, and the first pass got the reasoning wrong.** It
argued the puzzle was harmless to leave open, because the completion is persisted
and the apples appear when the item lands. That is true of the apples and beside
the point: solving a puzzle and being shown nothing reads as a broken mod, with
nothing to tell the player it was recorded. `Crystal.ChangeMaterial` is the whole
interaction, and a prefix on it is the same gate the NPCs get. There is nothing to
draw a marker on, so the reason goes to the message log instead, rate limited so
bumping a crystal cannot spam it.

### 2.11 The factory's first grate opens on arrival

Per the table in §1.8, the grate at `GlueFactory/Interior/Pipe/Grate` is vanilla's
tutorial: the `IntroRebel` switches on a powerbox, the player drives into it, and
`Intro Grate Opened` flips.

That sequence is fine the first time through a linear game and hostile in a
randomiser, where the factory is somewhere the player arrives at with an errand,
the grate is lethal to touch, and the route to the caged horses runs straight
through it. The door into the factory already cost `factory_access` apples; the
very next obstacle is not a second gate worth having.

**Decision: force that grate open once received apples reach `factory_access`.**
Below the threshold vanilla decides, so the tutorial still works for anyone who
gets there another way. The mod does not write `Intro Grate Opened`; it asserts
the grate's state directly, so nothing about the save changes.

Only that grate. The last grate before the golden apple stays exactly as designed,
opened by the rebel martyr, who appears on the goal condition.

### 2.12 The final race cannot be lost for good

Everything else in this plan is a question of **reachability**, which is what
Archipelago's fill reasons about and what §4.5 and §4.6 protect. The trench run is
not a reachability problem. It is a timed race against `TrenchRunRace`, and
winning it depends on how fast the horse is, which depends on how many breedings
the multiworld happened to hand out and when.

That makes a category of failure the logic cannot see: a seed that is beatable by
Archipelago's definition and impossible to finish in practice. It is also the
worst possible place for it, because by the time the player reaches the general
every apple has already been spent and there is no way back. The first full
playthrough attempt died exactly here.

`Breeding Time` (§4.4) makes it unlikely by putting horses back into the pool.
This makes it impossible:

> Once the goal condition is met, the rebel general will not start the race for a
> horse that cannot win it. Talking to them hands over a horse instead, and goes
> on doing so until `horsePower > 120` and `neighStamina > 70`.

The layout confirms the general is the right place for it. Resolved with full TRS,
the run is `HorseStorage` (martyr, grate) at (8873, -1651, -1672), then `TrenchRun`
(general, race) at (8786, -2067, -12), then `FinalWall` opens on `TrenchRunComplete`,
then the golden apple. So the general is the last interaction before the goal and
strictly behind the grate: the failsafe cannot fire anywhere a player could reach
early.

**Why those numbers.** A starting horse is 50/50, and working through
`GenerateMate` and `BreedFunction` each breeding lands a stat at roughly
`(current + 2.5 + generation / 2.5) * 1.0375` on average. That puts `horsePower`
past 120 at around the tenth breeding and `neighStamina` past 70 at around the
fourth, so horsePower is the real gate and the stamina clause almost never binds.
For scale, a default seed hands out 12 to 15 breedings, so a player who bred as
they went is already past this and never sees the failsafe at all. It costs
nothing in the runs that did not need it, which is the whole point of a failsafe.

**Implemented as a prefix on `Race.StartRace`**, not on the general's dialogue.
The dialogue still plays, which is what keeps the general feeling like an NPC
rather than a locked door, and only the race is withheld. The trench run is
identified by the race object's name *or* by an ancestor named `TrenchRun`, on the
principle that a failsafe going quiet after a rename is worse than one that fires
somewhere mildly unexpected.

The horse handed over here deliberately does **not** count against the breeding
queue's `BreedsDelivered`. That counter records what the received items have paid
for; a failsafe horse is not something the multiworld sent, and charging it to the
queue would cancel a horse the player is separately owed.

### 2.13 The world outlives the save (authoritative)

The area scenes are loaded once at bootup and never unloaded again.
`GameManager.Initialize` sets the scene profile, the first `SetScenes` loads it, and
after that `LoadMainMenu` only swaps the *extra* scenes (player, apples, breeding, menu).
Nothing in the game calls `SceneManager.ReloadAllScenes`, and that method could not do the
job anyway: it asks for the unloads and the loads in the same call, and `SceneProfile.Load`
skips any scene still listed as loaded, so it would unload the world and not put it back.

The consequence is that **every object in the world lives for the whole process**, and
anything a `UnityEvent` switched on or off stays that way across as many saves as the
player loads. In vanilla that is invisible, because a launch can only ever load one save.
Here the room decides the save, so one launch can load several.

About half of it heals itself. `EnabledIfBoolSaveEntry` re-checks its target whenever its
bool entry changes, and `SaveEntryManager.Load` sets every entry, so those objects follow
the file. Scanning `level3` through `level15` for `SetActive` calls on persistent
`UnityEvent`s and matching them against those targets, exactly the *first* half of each
quest pair is covered and the second half is not:

| Restored by an entry | Not restored |
|---|---|
| `Wizard` | `BattleWizard` |
| `Construction Horse`, `Construction Horse (Fired)` | `CraneHookOpen` |
| `CraneHookClosed` | `FreeHorseRunning` |
| `Doctor Evil`, `Doctor Evil (Grieving)` | `ThrillHunterActive` |
| `Thrill Hunter` | `SingleShotExplosions`, `SingleShotExplosions (1)` |
| `Grate < Pipe < Interior` (the intro grate) | **`Grate < Pipe < HorseStorage`** (the martyr's) |
| | **`Door`, `Wires`, `EatenWires` on all 19 cages** |
| | `FreeHorse`, `OpenTrap`, `ClosedTrap` |
| | every NPC's `ExclamationPoint` |

The two in bold cost progress rather than merely looking wrong, and both were seen in
testing: loading a completed save and then a fresh seed left the last room before the
golden apple standing open, and left a cage that had been freed in the other save with no
cage around it.

**The fix is to reload the world, not to maintain that list.** On a room change, and only
at the title screen the reset already routes through, the mod unloads the area scenes, and
reloads them through the game's own `SceneProfile.Load` once the unloads have actually
completed. It is the same thing the game does at bootup and it is exhaustive by
construction, where a hand-written list of objects to reassert is a list to keep up to
date and a list to be wrong about.

The two that cost progress are *also* repaired directly, on every save load, from
`SaveEntryManager.Load`. That is deliberate belt and braces: it covers a save load the
reset never sees, it is nearly free, and a repair that only works if the more invasive fix
worked is not much of a repair. The martyr's grate is restored only on a save load and
never per frame, because the martyr's own dialogue takes it down through an event and a
per-frame assertion would fight the explosion as it happens.

---


### 2.14 npcsanity

Off by default. When on, finishing a conversation with an NPC for the first time
is a check, for 37 extra locations. The table is `NPCS` in `Locations.py`, built
from `tools/dump_npcs.py`, and `gen_apple_table.py` carries it to the mod.

- **One check per NPC, not per dialogue.** Variants that replace an NPC after its
  quest (`DeadWizard`, `Construction Horse (Fired)`, `Doctor Evil (Grieving)`,
  `SadCaveBear`) share the original's check. The 79 fairies say the same thing and
  share one too.
- **Left out:** the Berg Bear and the Overseeing Horse, which are too far out of
  the way, and every glue factory NPC after the `IntroRebel`.
- **Logic** is the NPC's region, plus its unlock item where §2.10 locks it.
- **Sent from `dialogueConfirmed`**, not `OnTriggerEnter`. The trigger only says
  something touched the NPC. The event is the one that spends a one-shot NPC, so
  the check goes out at the moment it would otherwise be lost.

The pool grows with the locations. Carrots and `Breeding Time` fill the gap by the
same formula (§4.4), so the progression in the pool does not change.

---

## 3. Game-side mod (BepInEx plugin)

### 3.1 Project shape

```
HorseRidingClassic.Archipelago/
  HorseRidingClassic.Archipelago.csproj   # net472 or netstandard2.0, x64
  Plugin.cs                # BaseUnityPlugin, config, Harmony bootstrap
  ArchipelagoClient.cs     # session, connect/reconnect, packet -> queue
  ApState.cs               # authoritative mod state (received apples, NPC unlocks, ...)
  ItemApplier.cs           # main-thread queue drain, applies items to the game
  LocationSender.cs        # check batching + offline buffer
  SaveIsolation.cs         # identity -> save path, binding, sidecar (2.7, 3.4)
  Data/
    AppleTable.cs          # save id <-> location id <-> region   (generated, see Phase 1)
    GroupTable.cs          # AppleGroupId name <-> NPC item
  Patches/
    ApplePatches.cs
    AppleGatePatches.cs
    AppleGroupPatches.cs
    GlueFactoryCagePatches.cs
    WinScreenPatches.cs
    SaveEntryManagerPatches.cs
  UI/
    ConnectPanel.cs        # IMGUI connect/status overlay
    HudOverlay.cs
```

References: `BepInEx.dll`, `0Harmony.dll`, the game's `JuiceCube.*.dll`,
`UnityEngine.*.dll`, `Newtonsoft.Json.dll`, and `Archipelago.MultiClient.Net.dll`.

Most fields the mod needs are `private [SerializeField]`: `AppleGate.requiredApples`,
`GlueFactoryCage.index`, `GlueFactoryCage.wiresEatenEvent`, `AppleGroup.id`. (`Apple.id`
is the exception; it has a public `ID` property.) Use
`AccessTools.FieldRefAccess<T,F>` for these. A publicised-assembly build step is the
alternative but adds a dependency for little gain at this scale.

### 3.2 Harmony patches

**Prefix on `Apple.SetCollected(bool collected)`.** The single most important hook. When
`collected == true`:

1. Read `ID`. If it is `999`, route to the goal handler (§3.3) and return `false`.
2. Send `LocationChecks` for the mapped AP location id.
3. Let the original run, so the visuals hide, the sound plays, and the save records it.
   `TotalCollected` legitimately increments, which is what `apples_collected` wants.
4. **Suppress the breeding side effect** and drive it from received apples instead. The
   original calls `GameManager.Instance.LoadBreeding()` when
   `TotalCollected % applesNeededForBreeding == 0`; redirect this to fire on
   `ApState.ReceivedApples` crossing the same multiple, from `ItemApplier`.

   **It has to be a queue, not a trigger.** Received apples arrive in bursts in a
   way collected ones never did: ten at once when someone releases a hoard, or a
   hundred replayed on the connect after an evening offline. Each of those is a
   horse the player is owed. `ItemApplier` therefore compares breeds *earned*
   (`ReceivedApples / applesNeededForBreeding`) against breeds *delivered*, which
   is persisted in the sidecar, and hands over one per frame that the game will
   take one. The latch is the game's own `New Horse Owed` flag, which
   `HorseBreedingMenu` clears when a breeding finishes and `GameManager.LoadGame`
   reads to route straight back into the breeding scene. Waiting on it means the
   next horse is offered when the last is done, never over the top of a cutscene,
   and anything still owed at quit is still owed on the next load.

   Vanilla skips the trigger on the very last apple so the ending is not
   interrupted; the count is capped one short of the pool to match. That cap is
   applied to the apple count rather than used as an "are we at the end" test,
   which is what an earlier revision did, and which cancelled every owed horse at
   once if the whole pool arrived in a single burst. `Breeding Time` items are
   added on top of the apple maths and are not subject to that cap, since they are
   horses in their own right rather than a count of apples.

   **The queue retires at the goal.** Once the golden apple is taken the run is
   over, but apples keep arriving, because the other players keep finding them. A
   horse per ten of those is a cutscene every few seconds for somebody who is only
   still in the world to sweep the remaining checks. `BreedsDelivered` is
   fast-forwarded to the earned count instead, once, with a line in the log, so
   the backlog cannot build up and cannot come back on a later load either. The
   final-race failsafe (§2.12) is unaffected: it runs before the apple is taken and
   does not go through the queue at all.

   **Never start one while the clock is stopped.** `PauseMenu.SetPaused` sets
   `Time.timeScale` to zero, and `HorseBreedingMenu` drives its entire entrance
   through coroutines that wait on scaled time, so a cutscene started from a
   paused frame arrives stuck on the first frame of a fade and never advances.
   The pump therefore waits on `Time.timeScale > 0`, which is also what §2.8
   promised in the first place: apples that land while the game is paused are
   owed, not lost, and the queue drains the moment play resumes.

**Prefix on `AppleGate.OnCollectedApplesChanged` and `AppleGate.Update`.** Replace the
`collectedApples.TotalCollected` read with `ApState.ReceivedApples` (§2.4, always
received, in both goal modes). A prefix that recomputes `closedGateContent` /
`openGateContent` and the `requirementDisplay` text is simpler and more robust than a
transpiler here; `Update` is per-frame but the work is trivial.

Also override each gate's `requiredApples` from the yaml, keyed on `gameObject.name` as
verified in `level13`:

| GameObject name | Option |
|---|---|
| `Western Gate` | `desert_access` |
| `Farm Gate` | `farm_access` |
| `Modern Gate from Farm` | `city_access` |
| `Modern Gate from Western` | `city_access` |
| `Glue Factory Gate` | `factory_access` |

Both Modern gates take `city_access`, because they are two doors into one region.

**Prefix on `AppleGroup.OnSetEnable`.** This implements the AND from §2.6, and it does
*not* sever the quest path.

```csharp
static bool Prefix(AppleGroup __instance, AppleGroupId id, bool enabled)
{
    if (__instance.Id != id) return false;              // vanilla no-ops anyway
    if (enabled && !ApState.FromItemApplier)            // a genuine vanilla quest completion
        ApState.MarkQuestCompleted(__instance.Id);      // persisted in the mod sidecar
    ApState.RefreshGroup(__instance);                   // sets content = quest && item
    return false;                                       // we own visibility from here
}
```

`ApState.RefreshGroup` activates the group's `content` iff
`questCompleted[id] && itemReceived[id]`, and is also called on scene load and on every
item receipt. That last case matters, or an item arriving for an already-completed quest
would not take effect until something else poked the group.

`AppleGroupEvent.Activate` can be left alone, since this prefix catches everything
downstream of it. Identify groups by `AppleGroupId.name`, dumped at runtime in Phase 0;
the `AppleGroup` GameObject names from §1.5 are the fallback key.

**Prefix on `GlueFactoryCage.CageOpened`.** Send the cage's location check. Keep the
original, so the horse-freed popup and the save write still happen.

**Postfix on `GlueFactoryCage.OnEnable` / `OnLoaded`.** If the Tooth Sharpener has not been
received, disable the `wiresEatenEvent` trigger collider so the cage cannot be opened.
Re-enable all of them when the item arrives.

**Prefix (replacing) on `EnableRebelMartyr.UpdateVisibility`.** This is the final-gate hook.
Recompute visibility as:

```csharp
content.SetActive(!interactionCompleted.Value
                  && ApState.AppleGoalMet
                  && (!ApState.RequireHorses || cages.TotalFreed == cages.Value.Count));
```

`ApState.RequireHorses` is `goal_condition == apples_collected && include_horses`. Note
the vanilla clause compares against `horseCageDatas.Value.Count` rather than a literal 19;
keep that, since the list is populated from the scene and stays correct.

Subscribe the recompute to `ApState` changes too, not only to `horseCageDatas.ValueChanged`.
Otherwise receiving the apple that satisfies the goal will not make the martyr appear
until some cage state changes.

**Reassert the martyr's grate from the flag that persisted (§1.8).** Folded into
the same `EnableRebelMartyr` refresh: whenever `Rebel Martyr Interaction Completed`
is true, walk up to `HorseStorage` and force `Pipe/Grate` inactive. That grate is
opened by a UnityEvent with no save entry, so a reload between talking to the rebel
and taking the apple restores it with no way to reopen it, which in a randomiser is
an unrecoverable run rather than a minor annoyance.

Identify grates by the **save entry they are bound to**, never by the target's
name. All three factory grates have a target named exactly `Grate`, and an
earlier revision of this patch matched on that name, caught the tutorial grate as
well as the intended one, and welded the route to the caged horses shut for the
whole run.

**Prefix on `EnabledIfBoolSaveEntry.Check` for the intro grate (§2.11).** Matches
on `saveEntry.name == "Intro Grate Opened"` and forces the target inactive once
received apples reach `factory_access`. Below the threshold it defers to vanilla.
Nothing is written to the save.

**Prefix on `NPCDialogue.OnTriggerEnter` (§2.10).** Returns `false` when the NPC's
unlock item has not been received, so the conversation never starts and none of
its one-shot events fire. Unbound sessions are never gated, or a fresh install
would look broken before the first connect.

A postfix on `NPCDialogue.Update` keeps the marker in step, swapping the
`ExclamationPoint` sprite renderer between the game's exclamation mark and a
generated red cross. Riding the NPC's own `Update` avoids a registry: it already
runs once a frame for exactly the objects that matter, and the work is a
dictionary lookup and a bool compare unless the answer changed. `OnDisable` drops
the cache entry, which is also what stops it accumulating destroyed NPCs.

**Postfix on `RunningBuildingSequence.Start`, plus a per-frame reassert (§1.9).**
If `Doctor Evil Save` is true and `phase` is still 0, call `PhaseValueChange()`
once, exactly as the dialogue would have. Done from the refresh rather than from
`Start`, because the sequencer's `Start` can run before the save entries finish
loading, where a false flag means "not loaded yet" rather than "not talked to".

**Prefix on `WinScreen.OnValueChanged`.** Return `false` unconditionally. The vanilla
"all 100 apples collected" win condition is replaced by the golden-apple goal, driven
explicitly from §3.3.

**Postfix on `SaveEntryManager.FilePath`.** Redirect into the AP namespace
(`<persistentDataPath>/AP/<identity>/<fileName>.ride`, or `AP/_unbound/` before binding),
keeping only the basename from the original path. **Non-negotiable, and unconditional:**
it applies whether or not a session is connected, and to every vanilla save slot. Without
it an AP run overwrites the player's vanilla save and two rooms share one file. See §2.7
for how the identity is derived and §3.4 for the binding state machine.

### 3.3 Goal handling

On the golden apple being collected, i.e. `Apple.SetCollected` with `ID == 999`:

1. Verify the configured goal condition is genuinely met (defence in depth; the gate
   should already have prevented arrival).
2. Set `GoldenAppleCollected`, send `StatusUpdate { status: ClientStatus.ClientGoal }`.
3. Show the win screen / outro.

The two predicates the mod evaluates:

```
ApState.AppleGoalMet =
    goal_condition == apples_received   ->  ReceivedApples >= apple_goal_requirement
    goal_condition == apples_collected  ->  TotalCollected >= apple_goal_requirement

ApState.RequireHorses =
    goal_condition == apples_collected && include_horses
```

`AppleGoalMet` drives the **rebel martyr only**. The area gates are driven separately by
`ReceivedApples` against the four `*_access` options (§2.4). This is a deliberate split, so
that changing the goal requirement never silently moves the map's gating and vice versa.
`RequireHorses` adds the `TotalFreed == Count` clause to the martyr.

Reaching the golden apple therefore already proves the full goal condition, and the check
in step 1 is pure defence in depth.

### 3.4 Save isolation, sync and reconnect

This section is the contract for `SaveIsolation.cs`, `ArchipelagoClient.cs` and
`LocationSender.cs`. The design decision behind it is §2.7.

#### 3.4.1 The sidecar

Alongside each AP save sits `Save1.apmeta.json`, written by the mod (plain Newtonsoft, not
a `SaveEntry`):

```jsonc
{
  "identity":        { "seed": "...", "team": 0, "slot": 3 },
  "slotName":        "Rider",            // display only, never a key
  "options":         { ... },            // slot data as received, for offline restart
  "checkedLocations":[ 100004, 100019 ], // AP location ids the mod believes are checked
  "unsentLocations": [ 100031 ],         // checked offline, not yet acknowledged
  "questCompleted":  [ "WizardAppleGroup", ... ],   // §2.6
  "goldenAppleTaken": false,
  "breedsDelivered": 4,                  // §3.2, absent in files older than the queue
  "deathsSinceLastSend": 0               // §2.8
}
```

`breedsDelivered` is nullable, and the distinction earns its keep. Absent means a sidecar
written before the breeding queue existed: that run handed its horses out under the old
one-per-sync rule and kept no count, so the only safe reading of it is "square", and the
mod adopts the earned count on first use. Zero means a sidecar this build created, which
genuinely is owed everything the room has sent. Reading absent as zero delivered a whole
run's worth of cutscenes at once, which is exactly what testing found.

`checkedLocations` is the mod's own record and is what §3.4.3 reconciles. It is *derived
from* `CollectedApples` and `HorseCageDatas`, never their source; those two vanilla
entries remain the thing the game renders, and the mod keeps them in step.

Note what is deliberately **absent**: received items. Received state is never persisted.
It is rebuilt from `ReceivedItems` on every connect and, when offline, from the last
rebuilt list held in memory plus the sidecar's `options`. Making the server the sole
source of received items removes an entire class of drift: there is no local number that
can disagree with the room.

#### 3.4.2 Binding, rebinding and reset

```
state: Unbound -> Bound(identity) -> [Bound(identity), disconnected] -> ...
```

- **Unbound.** `SaveEntryManager.FilePath` returns a scratch path
  (`<persistentDataPath>/AP/_unbound/Save1.ride`) so nothing the title screen does can
  write anywhere meaningful. Gameplay entry is blocked; the connect panel is up.
- **Connect succeeds.** Compute `identity`. If unbound, bind: point `FilePath` at that
  identity's directory, create it if new, call `SaveEntryManager.Load()`, then run the
  reconcile handshake (§3.4.3) before releasing the player into the world.
- **Connect succeeds with the identity already bound.** A reconnect, and the common case.
  Take the slot data, run the reconcile handshake, and **do not re-bind**. `Bind` calls
  `SaveEntryManager.Load()`, which rewrites every save entry and then raises `Loaded` on
  every listener. Under a running level that is every apple, cage and checkpoint in it
  re-applying itself at once, with `Last Checkpoint Index` reset out from under the
  player. Observed in testing as an inescapable death loop with the audio piling up on
  itself. The in-memory sidecar is left alone too, because it is the newer of the two
  whenever a write is pending.
- **Connect succeeds with a *different* identity while already bound.** This is the reset
  case. It is **not** applied in place: swapping the save file underneath a loaded scene
  would leave scene objects holding stale `SaveEntry` references. Instead: refuse the swap
  mid-level, show "Connected to a different seed/slot, returning to the main menu", tear
  down to the title screen, then bind and load as above. If the player is already on the
  title screen, do it immediately and silently.
- **The reset waits for the level to actually be gone.** `SceneManager.SetScenes` unloads
  asynchronously, so the level the player was standing in outlives the `LoadMainMenu` call
  by some frames and is still listening for save events. Binding into that window loads
  the new room's file into the old room's objects and lets them write what they were
  holding back out over it. The rebind therefore waits until no `Apple` component is left
  in the scene, plus two frames, with a five-second deadline so a swap can never wedge.
  `CanPlay` is false throughout, which holds off checks, NPC gating and the breeding
  queue.
- **`New Horse Owed` is re-read before `LoadGame` branches on it.** `GameManager.LoadGame`
  chooses between the level and the breeding scene from that flag and reads it *before* it
  loads the file. In vanilla the file never changes, so the two always agree. Here a flag
  left in memory by another room put a breeding cutscene in front of a player loading a
  new seed for the first time. The `LoadGame` prefix reloads the save first, at the title
  screen, where there is no level for the `Loaded` event to disturb.
- **Reset destroys nothing.** The previous identity's directory is left on disk. Returning
  to that room later re-binds to it and resumes. "Reset" means *this run starts fresh*,
  not *your other run is gone*.
- **Disconnect.** Stay bound. Keep playing, keep saving to the same file, buffer checks.
  The HUD shows a disconnected indicator; the mod attempts reconnect with backoff.

The one case worth calling out: the player connects to room A, plays, quits the game
entirely, relaunches, and connects to room A again. The mod is Unbound at launch, binds on
connect, finds the existing directory, and loads it. There is no "which save slot" prompt
and no way to pick the wrong one, because the room chooses the file.

#### 3.4.3 The reconcile handshake

Runs on **every** successful connect, first or reconnect, before the player regains
control. `Connected` carries `checked_locations`; call it `S`. The sidecar's
`checkedLocations ∪ unsentLocations` is `L`.

1. **`S \ L`: the server has it, we do not.** Apply locally: mark the apple collected (so it
   despawns) or the cage freed, write it into `CollectedApples` / `HorseCageDatas`, and add
   to `checkedLocations`. This is the path that repairs a save that lost writes to a crash,
   and the path that matters if the same slot is ever played from two machines.
2. **`L \ S`: we have it, the server does not.** Send a single `LocationChecks` with the
   whole set. `LocationChecks` is idempotent and set-valued, so a partially-overlapping
   resend is harmless. This is how offline progress lands. On the resulting `RoomUpdate`,
   move those ids from `unsentLocations` to `checkedLocations`.
3. **Received items.** Discard the in-memory received state and rebuild from the
   `ReceivedItems` replay (`index == 0`). Never append to a pre-existing list on connect.
4. **Recompute everything derived** from the rebuilt state: area gates, NPC group
   visibility (§2.6), martyr visibility and HUD. Only then unblock input.
5. **Save**, so the reconciled state is durable even if the connection drops immediately.

After step 5, `L == S` by construction. That equality is the invariant the whole section
exists to maintain, and it is worth asserting in a debug build.

**Where union is the wrong merge.** Step 2 makes the converged state the *union* of the
two sets. That is right for every ordinary cause of divergence (offline play, lost writes,
a crash between check and send). It is wrong in exactly one situation: the room was rolled
back or regenerated and reused its seed name, so the server has legitimately *forgotten*
checks the client still holds. Rather than guess, expose a config toggle
`StrictServerAuthority` (default off) that replaces step 2 with "trust `S`, discard
`L \ S`, and rewrite the local save to match". Off by default because silently deleting a
player's progress is worse than the failure it prevents; documented so the one player who
needs it can find it.

#### 3.4.4 Sending checks

- `LocationSender` batches checks inside a frame and sends one `LocationChecks` per batch.
- Every check is written to the sidecar's `unsentLocations` and the sidecar flushed
  **before** the packet goes out. The durable record leads the network, never trails it.
- On acknowledgement (the location appearing in a `RoomUpdate.checked_locations`, or the
  next connect's `S`), migrate the id to `checkedLocations`.
- While disconnected, the send is skipped and the id simply stays in `unsentLocations`
  until §3.4.3 step 2 flushes it. There is no separate offline queue to keep coherent:
  `unsentLocations` *is* the queue, and it is already persisted.

#### 3.4.5 Drift insurance

- Send `Sync` after any reconnect that follows an unclean disconnect, and re-run steps 3-5
  on the resulting replay. Cheap, and it covers a `ReceivedItems` stream truncated
  mid-flight.
- **Tell a refusal apart from silence.** These need opposite treatment, and treating them
  the same is what left the mod permanently offline after a server restart. A refusal is
  the server answering and saying no (`InvalidSlot`, `InvalidPassword`,
  `IncompatibleVersion`): report the reason verbatim, stay in whatever state the mod was
  already in, and never bind on it. Silence is nothing answering at all, which is a server
  that is down, restarting, or a network that dropped, and all three come back: keep
  retrying on the backoff, indefinitely.
- **A refusal is terminal only for a connection that has not worked yet.** A room that has
  already accepted this slot and then refuses is nearly always still coming back up, so
  those are retried, to a limit of five in a row before the mod stops and says so. A
  refusal to a manual Connect stops immediately, because that is a wrong slot name or
  password and retrying it only annoys the server.
- **Drop the session when the socket closes.** A closed session's `ReceivedItems` replay is
  a snapshot of a conversation that has ended, and anything walking it afterwards works
  from a list the server can no longer confirm. Dropping it makes "we are offline" one
  observable fact rather than two that can disagree. The corollary: the rebuild in step 3
  must refuse to run with no session rather than clearing and finding nothing to replay,
  which would strip every item the player holds, slam the gates shut and re-lock the NPCs
  for a connection that is already being retried.
- **The goal is the one thing with no natural retry.** The golden apple can be taken only
  once, so a `StatusUpdate` dropped because the connection was down would finish the run
  everywhere except on the server. `goldenAppleTaken` and `goalReported` are therefore
  separate flags, and the handshake resends the goal until the server has it.
- If the sidecar is missing or unparseable but the `.ride` file exists, rebuild
  `checkedLocations` from `CollectedApples` + `HorseCageDatas` via the generated
  `AppleTable`, mark everything unsent, and let step 2 resynchronise. A corrupt sidecar
  should cost a round trip, not a run.


### 3.5 User-facing UX

- **Credentials via BepInEx config** (`BepInEx/config/com.<you>.hrc.archipelago.cfg`):
  `Host`, `Port`, `SlotName`, `Password`. Editable without launching the game, and BepInEx
  generates the file with comments automatically.
- **In-game IMGUI overlay** (toggle key, default F1): connection status, editable
  host/slot/password, Connect/Disconnect, and a scrolling AP message log fed by
  `PrintJSON`. This is what makes "no external client" pleasant rather than merely
  technically true.
- **HUD**: show `received apples / next gate threshold` and, in horse mode,
  `horses freed / 19`. `HorsesFreedDisplay` and the `AppleGate` indicator already provide
  format strings to mirror.
- **Connection state must be legible at a glance**, because §3.4 lets play continue while
  disconnected. Use a persistent corner indicator with three states: connected (seed/slot
  shown), disconnected with `n` checks pending, and unbound. Unbound additionally blocks
  the menu's Continue/New Game with "Connect to Archipelago first", since the save file is
  chosen by the room.
- **The reset is explained, not just performed.** When connecting to a different
  seed/slot forces a return to the menu (§3.4.2), say so plainly, name both rooms, and
  state that the previous run's save is kept.
- **Nothing holds the panel open against the player.** The panel is drawn from its own
  open flag and nothing else, so the toggle key always closes it. An earlier revision drew
  it whenever a reset notice was up or the session was unbound, which meant F1 did nothing
  and one particular button was the only way out. Closing the panel counts as having read
  the notice; the things that need the panel open (an unbound session pressing Play, a
  reset) open it rather than pinning it.

---

## 4. The APWorld (Python side)

### 4.1 Layout

```
worlds/horse_riding_classic/
  __init__.py     # HorseRidingClassicWorld
  Options.py
  Items.py
  Locations.py
  Regions.py
  Rules.py
  docs/
    en_Horse Riding Classic.md
    setup_en.md
```

### 4.2 Options

```python
class GoalCondition(Choice):
    """What opens the final gate to the golden apple."""
    display_name = "Goal Condition"
    option_apples_received = 0     # receive N Apple items from the multiworld
    option_apples_collected = 1    # pick up N apples in-game
    default = 0

class AppleGoalRequirement(Range):
    """How many apples the goal condition needs. Shared by both goal conditions."""
    display_name = "Apple Goal Requirement"
    range_start = 1
    range_end = 99
    default = 80

class IncludeHorses(Toggle):
    """Also require freeing all 19 glue-factory horses before the grate opens.
    Only applies when goal_condition is apples_collected."""
    display_name = "Include Horses"
    default = False
```

Region access, one option per gate. All four are thresholds on **received** apples (§2.4):

```python
class DesertAccess(Range):
    """Apples needed to open the gate into the Desert (Western)."""
    display_name = "Desert Access"; range_start = 0; range_end = 99; default = 20

class FarmAccess(Range):
    """Apples needed to open the gate into the Farm."""
    display_name = "Farm Access"; range_start = 0; range_end = 99; default = 40

class CityAccess(Range):
    """Apples needed to open either gate into the City. Both doors share this value."""
    display_name = "City Access"; range_start = 0; range_end = 99; default = 60

class FactoryAccess(Range):
    """Apples needed to open the gate into the Glue Factory."""
    display_name = "Factory Access"; range_start = 0; range_end = 99; default = 80
```

Plus conventional `death_link`, and:

```python
class DeathLinkAmnesty(Range):
    """How many of your own deaths pass before one is broadcast (§2.8)."""
    display_name = "Death Link Amnesty"; range_start = 0; range_end = 30; default = 0
```

`death_link_amnesty` is sent in slot data whether or not `death_link` is on, so the
mod never has to invent a default. Turning `death_link` on forces the run into
Classic mode and skips the mode picker (§2.8).

`include_horses` must be **silently ignored** (not an error) when
`goal_condition == apples_received`, per the spec. It affects only the goal, since the cages
are locations either way (§2.5).

### 4.3 Locations

- **99 apple locations**, one per save id in `0-40` and `42-99`. Naming:
  `"<Region> - <in-game name>"`, e.g. `"Western - Apple #079"` (save id 0). Using the
  in-scene display names keeps hints readable; the plugin maps display name to save id via
  the generated `AppleTable`.
- **19 cage locations**, `"Glue Factory - Cage 0"` through `"Cage 18"`, **always
  present** in every configuration.
- The golden apple (id 999) is the **goal event**, not a location.

- **37 NPC locations**, only with `npcsanity` (§2.14).

**Total: 118 locations, or 155 with `npcsanity`.** Otherwise a fixed location count regardless of options is a
genuine simplification: `AppleTable` and the APWorld's location list stop being
option-dependent, and there is one shape to test rather than four.

Reserve a contiguous location/item ID block and register it in the Archipelago ID registry
so it cannot collide with other worlds.

### 4.4 Items

**The apple count is derived from whatever actually consumes apples, and filler absorbs
the remainder.** There are never surplus apples in the pool.

What consumes apple *items* differs by goal mode, and this is the crux:

- **`apples_received`**: the goal is satisfied by receiving items, so the goal itself
  consumes `apple_goal_requirement` apples. The gates need `max_access` on top, but Rule 1
  (§4.6) guarantees `max_access <= apple_goal_requirement`, so the goal binds.
- **`apples_collected`**: the goal is satisfied by *checking locations*, which consumes no
  items at all. The only thing apple items are needed for is **opening the gates**. So the
  pool only has to reach the largest access threshold.

```python
max_access = max(desert_access, farm_access, city_access, factory_access)

if goal_condition == apples_received:
    apple_items = apple_goal_requirement          # == max(requirement, max_access) under Rule 1
else:                                             # apples_collected
    apple_items = max_access                      # == min(requirement, max_access) under Rule 1

filler_items = locations - apple_items - 17 - 1   # locations: 118, or 155 with npcsanity
```

In collect mode this is exactly `min(apple_goal_requirement, max_access)`, which is the
right shape: raising the goal in collect mode should ask the player to *find* more apples,
not hand them more apple items.

**The guard that makes `min` safe.** Taken alone, `min` breaks when `max_access` exceeds
the requirement. `apple_goal_requirement = 40` with `factory_access = 80` would yield 40
apples against a factory door needing 80, leaving the golden apple unreachable. Rule 1 in
§4.6 already rejects that combination, which is what makes the `min` form well-defined.
The floor `apple_items >= max_access` is worth asserting in code regardless, as a cheap
guard against the two rules drifting apart later.

| Item | Count | Classification |
|---|---:|---|
| `Apple` | `apple_items` above (default **80**) | Progression (**not** `progression_skip_balancing`, since the gates need them flowing steadily) |
| 12 group unlocks: `Crystals`, `Wizard`, `Free Horse`, `Roulette`, `Gorge Race`, `Dare Devil`, `Jailor`, `Horseboy`, `City Race`, `???`, `Sacrifice`, `Metal Horse Race` | 12 | Progression |
| 5 single-apple unlocks (§1.9): `Bear Spray`, `Mole Miner`, `Construction Horse`, `Doctor Evil`, `Dentist` | 5 | Progression |
| `Tooth Sharpener` | 1 | Progression |
| **`Breeding Time`** | see below (default **4-7**) | **Useful** |
| **`A Carrot`** | the rest (default **13-16**) | Filler |
| | **118** | |

**`Breeding Time`, and why the pool needed it.** Horses are the game's speed, and
§3.2 redirects breeding from apples *collected* to apples *received*: one horse
per ten, from `Apple.applesNeededForBreeding`. That is a fair redirect and it has
a consequence nobody costed. A pool of 80 apples is 8 horses where vanilla's 99
would have been 9, and the shortfall lands on the end of the run, where the goal
is furthest away and the player is slowest. The first full playthrough attempt
failed on exactly this.

```python
missing  = 99 - apple_items                     # apples not in the pool
floor    = missing // 5                          # 0 when the pool is full
share    = round(raw_filler * randint(5, 20) / 100)
breeding = min(floor + share, raw_filler)
carrots  = raw_filler - breeding
```

The floor repays the deficit, so a small pool is never worse than a full one, and
it is zero when every apple is in the world. The rolled share is on top, so even a
full pool has some slack and two seeds with the same options differ. Rolled from
the world's own `random`, so it is reproducible from the seed.

**Useful, not progression, and not filler.** No rule anywhere requires a horse, so
progression would have fill protect these for nothing. Filler is worse: filler is
the class Archipelago is free to discard or swap, and these are the difference
between a winnable run and a slow one.

At the extremes: 99 apples yields 0, because 9 horses is what vanilla gives and
nothing is owed. 20 apples yields 19 to 31, which is far more horses than vanilla
can hand out at all. That is the formula working as specified rather than
overshooting, since a 20-apple pool is otherwise a whole run on 2 horses, but it
is worth a look in play testing to confirm the breeding curve holds up that far
out.

Item ids for the five late additions start at `ITEM_BASE_ID + 30` rather than
continuing the `+10` block, so the twelve group unlocks keep the ids they
shipped with. Location ids are untouched.

Worked examples, with the default access values `20 / 40 / 60 / 80` unless noted:

| Goal mode | Requirement | Access | `max_access` | Apples | Carrots |
|---|---:|---|---:|---:|---:|
| received | 80 | defaults | 80 | 80 | 20 |
| collected | 80 | defaults | 80 | 80 | 20 |
| received | 99 | defaults | 80 | **99** | 1 |
| collected | 99 | defaults | 80 | **80** | 20 |
| collected | 90 | `20/40/60/70` | 70 | **70** | 30 |

The first two rows are the defaults, where both modes coincide at 80 apples and 20
carrots. The third and fourth are where the distinction earns its keep: raising the goal to
99 adds 19 apple items in received mode, but in collect mode it correctly changes nothing
about the pool and simply asks the player to find 99 apples instead of 80.

One consequence to keep in mind in **received** mode: every apple in the pool is
goal-critical, since the goal is exactly "receive every apple that exists". No apple is a
throwaway and none may sit anywhere unreachable, which makes fill tighter than a surplus
pool would. That is what §4.6 exists to protect. Collect mode is materially looser,
because the pool is sized to the gates rather than the goal.

### 4.5 Region graph and rules

```python
menu    -> intro         : True
intro   -> forest        : True
forest  -> desert        : apples >= desert_access     # default 20
forest  -> farm          : apples >= farm_access       # default 40
desert  -> city          : apples >= city_access       # default 60
farm    -> city          : apples >= city_access       # default 60
farm    -> glue_factory  : apples >= factory_access    # default 80
city    -> glue_factory  : apples >= factory_access    # default 80
```

where `apples = state.count("Apple", player)`, i.e. **received** apples, matching §2.3 and
§2.4. `desert` is the region the scene hierarchy calls `Western`.

**Both the City and the Glue Factory have two doors**, and each pair shares one option, so
reaching either is a disjunction over what lies before it:

```
city         needs city_access    AND (desert OR farm)
glue_factory needs factory_access AND (farm   OR city)
```

An earlier draft hung the glue factory off the forest instead, on the grounds that §1.4
lists that door's adjacency as inferred rather than read out of the scene, and that a
threshold depending on nothing else was the conservative choice. That was wrong, not
merely loose. The two forms agree only while the thresholds happen to be non-decreasing.
Set `factory_access` below `farm_access` and the forest edge tells logic the factory is
open while the player is still in the forest with no way to reach either of its doors,
which is precisely the sort of unreachable-goal seed the region graph exists to prevent.
The disjunction above is correct at every ordering, so it is what the world implements.

Apple locations attach to their region; NPC-gated apples additionally require their unlock
item:

```python
set_rule(world.get_location("Forest - Apple #069"), lambda s: s.has("Crystals", player))
```

Cage locations require `state.has("Tooth Sharpener", player)` plus glue-factory access.

### 4.6 Generation-time validation (required)

Because the apple pool is derived rather than fixed (§4.4), the access options can easily
be set to values no fill can satisfy. Reject these at generation with a clear message
rather than letting `Fill` thrash and die:

**Rule 1: no threshold may exceed the goal requirement.** Every `*_access` value must be
`<= apple_goal_requirement`. This is the trap a player falls into by lowering the goal and
leaving the access defaults alone: `apple_goal_requirement = 40` with the default
`city_access = 60`.

Rule 1 does double duty, and it is worth being explicit about why, because the two modes
fail differently:

- In **received** mode it prevents a gate demanding more apples than the pool contains.
- In **collect** mode it is what makes the `min` form in §4.4 well-defined. Without it,
  `max_access > requirement` would size the pool below the factory door and strand the
  golden apple.

**Rule 1a: in collect mode, the requirement cannot exceed the apple locations.**
`apple_goal_requirement <= 99`, since there are only 99 apples to physically collect. The
`Range` ceiling already enforces this; assert it anyway, as the `Range` and the location
count are two facts that could drift apart.

**Rule 2: a threshold cannot exceed what is reachable before it, but only in a solo
seed.** This rule was originally written as a fixed table of ceilings (22 / 42 / 64 / 87),
computed by taking the cumulative apple locations before each gate and subtracting the NPC
unlocks that tier needs. That table was wrong twice over, and both errors are worth
recording because they are easy to make again.

**It assumed this world's locations are the only ones in the multiworld.** They are not.
A player's apples are placed in other players' worlds as often as in their own, so no
count of local locations bounds what they can receive. Applying the ceiling universally
rejected configurations that generate perfectly well: `desert_access = 30` was refused
outright, yet the same yaml paired with any other game generates without complaint. Where
placement is concerned, Archipelago's own fill is the authority, and it fails loudly
rather than silently shipping an unbeatable seed. The world's job is to state its logic
correctly, not to second-guess the filler.

**The table was also wrong solo**, whenever the thresholds were not in the order it
assumed. It was derived by walking the tiers in the sequence Desert, Farm, City, Factory,
so it silently assumed that sequence. Set `farm_access = 0` and the Farm opens first,
which puts 50 locations in reach before the Desert gate rather than 25, and lifts the
Desert ceiling from 22 to 44. `desert_access = 40` is then perfectly reachable, and the
table refused it. A fixed table cannot express a bound that depends on the other
thresholds.

The rule is therefore **scoped to solo and computed rather than tabulated**, as a monotone
fixed point over the actual region graph:

```python
apples = 0
while True:
    regions = reachable_regions(access, apples)          # walk of §4.5's graph
    locations = [a for a in APPLES if a.region in regions]
    unlocks = {a.unlock_item for a in locations if a.unlock_item}
    ceiling = len(locations) - len(unlocks)
    if "Glue Factory" in regions:
        ceiling += CAGE_COUNT - 1                        # cages, less the Sharpener
    ceiling = min(ceiling, apple_items)
    if ceiling <= apples:
        break
    apples = ceiling
```

Spending a location on an unlock is never a loss, since the cheapest unlock buys one
gated apple back and the rest buy three, so taking every unlock is optimal and the fixed
point is a true maximum. On the default ordering it reproduces the old table exactly (22,
then 42, 64, 87), which is a reassuring check on both. It diverges only where the table
was wrong: `farm_access = 0` with `desert_access = 40` yields a ceiling of 44 and passes,
while 45 is correctly refused.

Solo is worth catching explicitly, because it is both a common way to try a new world and
the one case where a local bound is real. Everything else is left to fill.

**Rule 3: thresholds should be non-decreasing.** Not strictly required, but a
`farm_access` below `desert_access` makes the Farm reachable before the Desert, which is
almost never intended. Warn rather than error.

**The defaults pass, with these margins:**

| Option | Default | Rule 1 ceiling | Rule 2 ceiling (solo) | Slack |
|---|---:|---:|---:|---:|
| `desert_access` | 20 | 80 | 22 | 2 |
| `farm_access` | 40 | 80 | 42 | 2 |
| `city_access` | 60 | 80 | 64 | 4 |
| `factory_access` | 80 | 80 | 87 | **0** |

`factory_access` sits exactly on its Rule 1 ceiling at the defaults, which is the tight
spot in the whole configuration: 80 apples exist and all 80 are needed to open the
factory, so **every apple must be placed before it**. In a multiworld that is
unremarkable, since apples land in other players' worlds too. **In a solo seed it is
tight**: 80 apples plus 17 unlocks plus the Tooth Sharpener must fit into the 99
pre-factory apple locations, leaving 1 spare slot and pushing all 20 carrots into the
cages and that leftover. It does generate, but fill has to work for it, and Rule 4
below is what makes it reliable.

The five unlocks added in §1.9 tightened this: the margin was 6 slots and is now 1.
The solo ceiling is still exactly 80, so the defaults still pass Rule 5, but they
now pass it with nothing to spare. `factory_access = 70` remains the recommended
adjustment for anyone generating solo.

Note that the §4.4 derivation does not relieve this at the defaults, because
`max_access == apple_goal_requirement == 80` there and both modes land on the same pool.
It helps as soon as the two diverge: in collect mode, `factory_access = 70` with a goal of
90 yields 70 apples and 35 carrots, and the pressure disappears.

If solo generation proves flaky in Phase 4, the cheapest fix is dropping `factory_access`
to ~70, which restores 10 apples of slack without changing the feel of the run. Worth
mentioning in the yaml template's comments.

**Rule 4 (implementation finding): sphere 1 is narrower than the first gate.** This was
not visible from the arithmetic above and only surfaced when the world was first
generated against a real Archipelago install. Intro and the Forest hold 25 apple
locations, but only **18** of them are open before any item has been received; the other
7 sit behind `Crystals`, `Wizard` and `Free Horse`. At the default `desert_access = 20`,
the player therefore *cannot* reach the first gate unless those three unlock items land
inside the 18 open locations, which leaves the pool with 15 apple slots plus the 7 they
unlock, for a maximum of 22.

That is feasible with 2 apples of slack, and it is exactly the Rule 2 ceiling. But fill
has to discover the constraint on its own out of a 93-deep progression pool, and it
frequently does not: **solo seeds at the defaults failed in `fill_restrictive` on the
first attempt.** The fix is to declare the requirement rather than hope fill infers it:

```python
if min(desert_access, farm_access, factory_access) > 18:
    for item in ("Crystals", "Free Horse", "Wizard"):
        multiworld.local_early_items[player][item] = 1
```

The guard matters. Below 19 the hint is unnecessary, and forcing early placement would
only constrain fill for no reason. Above it the hint is what makes the configuration
generate at all. With it in place, the defaults generated on 15 of 15 solo seeds.

**Completion condition.** Reaching `glue_factory` already encodes the apple half of the
goal, since `goal_gate_rule` is the region's entrance rule. The grate adds only the horse
clause:

```python
def completion(s):
    if not s.can_reach_region("glue_factory", player):
        return False
    if goal_condition == apples_collected and include_horses:
        return s.has("Tooth Sharpener", player)
    return True

world.multiworld.completion_condition[player] = completion
```

`Tooth Sharpener` is the whole horse clause: all 19 cages sit inside `glue_factory`, so
once the player can reach the region and chew wires, freeing them is a matter of play
rather than of logic. In the other three configurations the Tooth Sharpener is still
progression, because it gates 19 locations, but it is not required for the goal.

---

## 5. Packaging and installation

Ship a single zip, `HorseRidingClassic-Archipelago-vX.Y.Z.zip`, laid out so it merges
straight into the game folder:

```
BepInEx/
  plugins/
    HorseRidingClassic.Archipelago/
      HorseRidingClassic.Archipelago.dll
      Archipelago.MultiClient.Net.dll
README.txt
```

Install instructions for the player:

1. Download **BepInEx 5.4.23.x, `BepInEx_win_x64`**, and extract it into
   `...\steamapps\common\Horse Riding Classic\`, so `winhttp.dll` sits next to
   `Horse Riding Classic.exe`.
2. Launch the game once, then quit. This generates `BepInEx/config/`.
3. Extract this mod's zip into the same folder, merging `BepInEx/`.
4. Launch, press **F1**, enter host / slot / password, Connect.

Distribute the `.apworld` separately for the host. A Thunderstore listing is worth
considering later; a plain zip plus a short README is sufficient for v1 and is genuinely
one-drag simple.

Do **not** modify any file under `Horse Riding Classic_Data/`. Everything is achieved by
runtime patching, so Steam file verification and game updates stay clean, and uninstalling
is just deleting the BepInEx folder.

---

## 6. Build order

**Phase 0: de-risk. Do this first, in one sitting.**
Install BepInEx 5.4.23.3 x64 and confirm it loads on this Unity 6 build and writes
`LogOutput.log`. Write a throwaway plugin that:

- logs every `AppleGroupId.name`;
- logs every `AppleGate` name and its `requiredApples`;
- dumps `Apple.ID` for all 100 apples;
- opens a `ClientWebSocket` to `wss://archipelago.gg` and logs the handshake result.

**Every later phase depends on these four answers.** Also confirm the gate-to-region
adjacency from §1.4 with a quick in-game look.

**Phase 1: generated data. Done.** `tools/gen_apple_table.py` emits
`mod/.../Data/AppleTable.cs` from the APWorld's own `Locations.py` and `Items.py`, so
the two halves of the project cannot disagree about an id. The APWorld side stays the
single source of truth; the direction is deliberate, because `Locations.py` is the
table that was verified against both the scene files and a completed save.
`tools/export_apple_texture.py` pulls the apple artwork out of the game files for
editing (§2.9).

**Phases 2 and 3: written, not yet run.** The plugin exists in
`mod/HorseRidingClassic.Archipelago/` and compiles clean against the real game
assemblies, BepInEx 5.4.21 and Archipelago.MultiClient.Net 6.7.1. Everything in §3 is
implemented: the collect/receive inversion, the four gates, NPC group AND-gating,
locked-NPC interaction gating, the Tooth Sharpener, the rebel martyr, the grates, the
breeding queue, save isolation, the sidecar, the reconcile handshake, reconnect with
backoff, DeathLink with amnesty, the mode lock, the connect panel and the HUD.

**None of it has been run in the game, and compiling is not evidence that it works.**
Phase 0 still gates everything. What compilation does prove is narrow but real: every
type, method and private field the patches reach for exists with the signature assumed
here. `PatchSanity.Verify` re-checks the same list at startup and refuses to patch with
a plain-language list of what moved, so a game update reports itself instead of
throwing from inside Harmony.

Test the handshake against a deliberately desynced sidecar in both directions
(`S \ L` and `L \ S`) before trusting it in a real run.

**Phase 4: APWorld. Done.** Implemented in `worlds/horse_riding_classic/` and verified
against a real Archipelago install rather than a stub. What was checked:

- 13 generation cases pass: both goal modes, both `include_horses` states, all gates at
  zero, a 4-slot mixed multiworld, and the three validation rules rejecting the yamls
  they are meant to reject with the right message.
- The §4.4 pool derivation was read back out of real spoiler logs and matches the table
  exactly, including the case where the modes diverge (collect mode at a goal of 99 stays
  at 80 apples, while received mode goes to 99).
- The defaults generate solo on 15 of 15 seeds, but only after Rule 4 in §4.6. Before it,
  they failed outright. That rule is the one thing here that could not have been derived
  on paper.

**Phase 5: integration.** Full playthroughs: default (80 received), a low-requirement
seed, a collect-mode seed, and a collect + horses seed. Verify reconnect mid-run, and
verify a second seed does not clobber the first's save. Specifically exercise the §3.4
matrix: reconnect to the same room mid-level (must be seamless); kill the connection, play
offline, check three apples, reconnect (must land on the server); connect to a *different*
seed while in-level (must return to menu and start clean); relaunch the game and reconnect
to the first room (must resume); and confirm the vanilla `Save1.ride` timestamp never
moves across all of it. **Explicitly test the grate
reload case from §1.8**: talk to the rebel, quit to menu, reload, and confirm the grate
is still open and the golden apple still reachable.

Add to the Phase 5 matrix, for the options added after the first draft: a DeathLink
seed with `death_link_amnesty: 0` and one with `3`, checking that the counter only
moves on your own deaths and that two clients pointed at each other do not ping-pong;
and confirming the mode picker offers exactly Horse Riding and Classic with DeathLink
off, and is skipped entirely with it on.

**Phase 5b: the round of fixes that came out of the first play test.** Each of
these is a specific thing to go and look at.

- Ride into every gated NPC with its item still missing. Nothing should happen and
  the marker should be a red cross. Then receive the item and confirm the cross
  turns back into an exclamation mark without a reload. The Horseboy duel is the
  one that softlocked, so start there.
- Enter the glue factory and confirm the first grate is already open and the caged
  horses are reachable, then confirm the grate in front of the golden apple is
  still shut until the martyr appears.
- Talk to Doctor Evil, quit to the menu, reload, and confirm the building is still
  in its post-dialogue state and `Apple #005` is still reachable.
- Talk to the rebel martyr, quit to the menu, reload, and confirm the
  `HorseStorage` grate is still open.
- Receive a burst of apples worth several horses at once, and confirm the breeding
  cutscene runs once per owed horse rather than once in total. Then do the same
  while disconnected, and confirm the queue drains on the next load.
- Try to turn a crystal before `Crystals` has arrived. Nothing should change and
  the message log should say why.
- Receive apples worth a horse while the pause menu is open, then unpause. The
  breeding should start on unpause, not be lost and not start frozen.
- Play a seed far enough to need the speed. `Breeding Time` is the untested part
  of this round: check that the horses arrive at a useful rate, and specifically
  that a very small apple pool, which now yields more horses than vanilla can,
  does not break the breeding curve.
- Reach the rebel general on a deliberately slow horse and confirm the failsafe
  fires: the dialogue should play, the race should not start, a breeding should,
  and repeating it should eventually let the race through. Then confirm a normally
  bred horse walks straight past it and never sees a failsafe breeding at all.
- Confirm the two attributions that were corrected after the first play test:
  `Apple #011` should be sitting in the crane hook and drop when the construction
  horse is fired, and `Apple #086` should be the only one of the three cave apples
  behind a blockade.

**Phase 6: packaging and docs.** `tools/package_mod.py` builds Release and writes
`build/HorseRidingClassic-Archipelago-vX.Y.Z.zip` in the §5 layout, with the README
and the apple artwork included. `tools/package_apworld.py` writes
`build/horse_riding_classic.apworld`. Both stop at `build/`; copying either into a
game folder or an Archipelago `custom_worlds/` is a deliberate step the user takes.

---

## 7. Risks

| Risk | Likelihood | Mitigation |
|---|---|---|
| BepInEx 5 does not load on Unity 6.0.58 | Medium | Phase 0 gate; fall back to BepInEx 6 BE Unity Mono x64 |
| Mono TLS fails against `wss://` | Medium | Phase 0 gate; fall back to hand-rolled `ClientWebSocket`, or `ws://` for local hosts |
| Gate-to-region adjacency differs from the inferred graph | Medium | Confirm in Phase 0; only `Regions.py` changes |
| A game update shifts apple IDs | Low | `tools/extract.py` regenerates the tables; IDs are also mirrored in save files |
| Apple group unlocks have side effects beyond apples | Low | `AppleGroup.content` only toggles its own subtree; verify visually in Phase 2 |
| Reload between the rebel dialogue and the golden apple restores the grate (vanilla bug, §1.8) | **Certain if unpatched** | Reassert `HorseStorage/Pipe/Grate` from `Rebel Martyr Interaction Completed` on every martyr refresh (§3.2); add to the Phase 5 test matrix |
| Matching a factory grate by its target's name catches the wrong one; all three are named `Grate` | ~~Low~~ **Observed** | Hit in testing: the tutorial grate was captured and the route to the caged horses sealed. Grates are now matched on the save entry they are bound to (§1.8, §3.2) |
| Talking to a gated NPC before its item arrives spends the interaction permanently | ~~Not considered~~ **Observed** | Hit in testing, including a hard softlock in the Horseboy duel. `NPCDialogue.OnTriggerEnter` is suppressed for locked NPCs and the marker turns into a red cross (§2.10) |
| Apples arriving in a burst deliver one horse instead of the several owed | ~~Not considered~~ **Observed** | Breeding is a persisted earned-vs-delivered queue latched on `New Horse Owed`, so bursts and offline arrivals both drain in order (§3.2) |
| A breeding started while the game is paused never runs, because its coroutines wait on scaled time | ~~Not considered~~ **Observed** | The pump waits on `Time.timeScale > 0` and says so in the message log; the queue drains on unpause (§3.2) |
| The crystal puzzle is solvable before `Crystals` arrives, and solving it appears to do nothing | ~~Judged harmless~~ **Observed** | `Crystal.ChangeMaterial` is now gated like an NPC, with the reason in the message log (§2.10) |
| A pool smaller than 99 apples silently hands out fewer horses than vanilla, and the run is too slow to finish | ~~Not considered~~ **Observed** | `Breeding Time` items, floored at one per five missing apples plus a rolled 5-20 percent of the carrots (§4.4) |
| A seed is reachable by fill's definition but the trench run cannot be won, with every apple already spent | Low, and unrecoverable when it happens | The rebel general breeds instead of racing until `horsePower > 120` and `neighStamina > 70` (§2.12). This is a hard floor rather than a probabilistic one, so the failure mode is closed rather than made rarer |
| Summing local positions instead of composing full TRS misattributes anything under a rotated parent (§1.9) | ~~Unknown~~ **Observed** | Cost one wrong attribution: the crane apple was read as `Apple #015` when it is `Apple #011` sitting inside the hook. Position analysis now composes rotation and scale; the other four attributions were re-derived and are unchanged |
| Solo fill fails at `factory_access = apple_goal_requirement` (zero slack, §4.6) | ~~Medium~~ **Closed** | Observed and fixed in Phase 4: Rule 4 declares the sphere-1 unlocks as early items, after which the defaults generate on 15/15 solo seeds |
| Player lowers `apple_goal_requirement` and leaves access defaults, producing an unsatisfiable seed | High without validation | §4.6 Rule 1, with an error naming the offending option |
| Eight of twelve apple groups do not restore after reload in vanilla (§1.5) | Medium | Mod keeps its own persisted `questCompleted` set (§2.6), which repairs this as a side effect |
| Pool size vs. goal requirement | n/a | Resolved by making the cages unconditional locations (§2.5) |
| `Apple #005` (id 85) stranded by reloading after Doctor Evil, since `RunningBuildingSequence.phase` is not a save entry (§1.9) | ~~Unknown~~ **Confirmed in the scene data** | `PhaseValueChange` has exactly one call site in the whole game, so nothing re-advances the phase. The mod replays it from `Doctor Evil Save` on every refresh (§3.2) |
| DeathLink loop between two clients | Low | Incoming deaths are applied behind a flag that refuses to send, they never touch the amnesty counter, and the client library drops the echo of the last death sent (§2.8) |
| Reconnecting to the bound room reloads the save file under the live level | ~~Not considered~~ **Observed** | Hit in testing as an infinite death loop with the audio stacking up. A reconnect to the same identity now reconciles only, and never re-binds (§3.4.2) |
| A room swap binds before the old level has finished unloading, so the old scene writes its state into the new room's file | ~~Not considered~~ **Observed** | The rebind waits for the level to be gone, and `CanPlay` is false meanwhile (§3.4.2) |
| `LoadGame` opens the breeding scene from a `New Horse Owed` left in memory by another room | ~~Not considered~~ **Observed** | The save is reloaded at the title screen before vanilla reads the flag (§3.4.2) |
| A sidecar written before the breeding queue existed reads as zero delivered and dumps the whole backlog at once | ~~Not considered~~ **Observed** | `breedsDelivered` is nullable now: absent means square, and only a sidecar this build created starts at zero (§3.4.1) |
| Disabling the wire trigger is not enough to stop a cage being opened | ~~Assumed sufficient~~ **Observed** | Wires could still be cut with no Tooth Sharpener. The trigger's object is deactivated as well, and `CageOpened` itself refuses, which is the method the scene event actually calls (§2.5) |
| Breeding cutscenes keep firing after the goal, as other players release apples | ~~Not considered~~ **Observed** | The queue is retired once the golden apple is taken, and the counter fast-forwarded so it cannot come back (§3.2) |
| A notice the player cannot dismiss holds the connect panel open | ~~Not considered~~ **Observed** | The panel is drawn from `panelOpen` alone; the panel key closes it, and closing counts as having read the notice (§3.5) |
| The server closes the connection and the first retry finds it still down, so the mod gives up permanently | ~~Not considered~~ **Observed** | A failure with no answer is retried indefinitely; only a refusal can be terminal, and only for a connection that has not worked yet (§3.4.5) |
| The socket dies between connecting and the item replay, and the rebuild clears everything with nothing to replay | ~~Not considered~~ **Observed** | The rebuild refuses to run with no session and keeps the items already applied (§3.4.5) |
| The golden apple is taken while the connection is down, and the goal never reaches the server | ~~Not considered~~ **Observed** | `goalReported` is tracked separately from `goldenAppleTaken` and the handshake resends until the server has it (§3.4.5) |
| The area scenes are never unloaded, so scene state set by a UnityEvent survives into the next save loaded in that process (§2.13) | ~~Not considered~~ **Observed** | Hit in testing: the martyr's grate stayed blown open and a freed cage stayed doorless on a fresh seed. The world is reloaded on a room change, and both are additionally repaired on every save load |
| A game update renames a patched method or private field | Low | `PatchSanity.Verify` lists everything that moved and skips patching rather than half-patching |

---

## Appendix A: full apple location table

Save id, in-scene display name, and the gate on it, grouped by region. Generated from
`level3`. Note that save id **41 does not exist**, and id **999** is the golden apple,
the goal rather than a location.

#### Intro (1 apples)

| save id | in-game name | NPC group gate |
|---:|---|---|
| 71 | Apple #075 | - |

#### Forest (24 apples)

| save id | in-game name | NPC group gate |
|---:|---|---|
| 1 | Apple #052 | - |
| 3 | Apple #059 | - |
| 4 | Apple #062 | - |
| 6 | Apple #064 | - |
| 7 | Apple #061 | - |
| 8 | Apple #050 | - |
| 12 | Apple #057 | - |
| 15 | Apple #055 | - |
| 16 | Apple #056 | - |
| 17 | Apple #060 | - |
| 18 | Apple #058 | - |
| 20 | Apple #063 | - |
| 21 | Apple #053 | - |
| 24 | Apple #066 | - |
| 26 | Apple #069 | CrystalsAppleGroup |
| 27 | Apple #068 | CrystalsAppleGroup |
| 28 | Apple #067 | CrystalsAppleGroup |
| 29 | Apple #051 | - |
| 36 | Apple #073 | WizardAppleGroup |
| 37 | Apple #072 | WizardAppleGroup |
| 38 | Apple #071 | WizardAppleGroup |
| 39 | Apple #054 | CaveBear (Bear Spray) |
| 45 | Apple #065 | - |
| 72 | Apple #070 | FreeHorseGroup |

#### Western (25 apples)

| save id | in-game name | NPC group gate |
|---:|---|---|
| 0 | Apple #079 | - |
| 2 | Apple #078 | - |
| 5 | Apple #082 | - |
| 9 | Apple #080 | - |
| 10 | Apple #091 | - |
| 11 | Apple #081 | - |
| 13 | Apple #083 | - |
| 14 | Apple #084 | - |
| 19 | Apple #090 | - |
| 22 | Apple #077 | - |
| 23 | Apple #085 | - |
| 25 | Apple #088 | - |
| 30 | Apple #097 | RouletteAppleGroup |
| 31 | Apple #096 | RouletteAppleGroup |
| 32 | Apple #098 | RouletteAppleGroup |
| 33 | Apple #093 | GorgeRaceAppleGroup |
| 34 | Apple #087 | - |
| 35 | Apple #092 | DareDevilAppleGroup |
| 42 | Apple #089 | - |
| 43 | Apple #095 | JailorAppleGroup |
| 44 | Apple #076 | - |
| 47 | Apple #086 | MoleMiner (Mole Miner) |
| 59 | Apple #094 | HorseboyAppleGroup |
| 83 | Apple #100 | - |
| 84 | Apple #099 | - |

#### Farm (25 apples)

| save id | in-game name | NPC group gate |
|---:|---|---|
| 46 | Apple #049 | SacrifiiceAppleGroup |
| 48 | Apple #025 | - |
| 49 | Apple #037 | - |
| 50 | Apple #041 | - |
| 51 | Apple #047 | GodAppleGroup (???) |
| 52 | Apple #033 | - |
| 54 | Apple #032 | - |
| 73 | Apple #042 | - |
| 74 | Apple #038 | - |
| 75 | Apple #030 | - |
| 76 | Apple #035 | - |
| 77 | Apple #029 | - |
| 78 | Apple #031 | - |
| 79 | Apple #036 | - |
| 80 | Apple #039 | - |
| 81 | Apple #044 | - |
| 82 | Apple #045 | - |
| 92 | Apple #026 | Dentist |
| 93 | Apple #048 | MetalHorseRaceAppleGroup |
| 94 | Apple #028 | - |
| 95 | Apple #034 | - |
| 96 | Apple #040 | - |
| 97 | Apple #043 | - |
| 98 | Apple #046 | - |
| 99 | Apple #027 | - |

#### City (24 apples)

| save id | in-game name | NPC group gate |
|---:|---|---|
| 40 | Apple #001 | - |
| 53 | Apple #004 | - |
| 55 | Apple #022 | Race Apple Group |
| 56 | Apple #023 | Race Apple Group |
| 57 | Apple #024 | Race Apple Group |
| 58 | Apple #002 | - |
| 60 | Apple #011 | Construction Horse |
| 61 | Apple #014 | - |
| 62 | Apple #015 | - |
| 63 | Apple #016 | - |
| 64 | Apple #017 | - |
| 65 | Apple #018 | - |
| 66 | Apple #019 | - |
| 67 | Apple #020 | - |
| 68 | Apple #007 | - |
| 69 | Apple #008 | - |
| 70 | Apple #003 | - |
| 85 | Apple #005 | Doctor Evil |
| 86 | Apple #013 | - |
| 87 | Apple #009 | - |
| 88 | Apple #010 | - |
| 89 | Apple #006 | - |
| 90 | Apple #012 | - |
| 91 | Apple #021 | - |

#### GlueFactory (1 apples)

| save id | in-game name | NPC group gate |
|---:|---|---|
| 999 | Apple #074 | - |

## Appendix B: glue factory cages

19 cages, `GlueFactoryCage.index` 0-18, contiguous. Cage 0 is in `GlueFactory/Interior`;
cages 1-18 are under `GlueFactory/HorseStorage/HorseCages`. Location names
`"Glue Factory - Cage <index>"`. **Always locations**, in every configuration; all 19 are
gated behind the `Tooth Sharpener` item.

The rebel martyr, and therefore the grate over the golden apple, sits at
`GlueFactory/HorseStorage/Enable Martyr/RebelMartyr`, past the cages, so the horse
requirement is always satisfiable from inside the region. See §1.8.

## Appendix C: reconnaissance method (reproducible)

- **Decompile:** `dotnet tool install -g ilspycmd`, then
  `ilspycmd -p -o <out> -r "<game>/Managed" "<game>/Managed/JuiceCube.HorseRidingClassic.Source.dll"`.
- **Scene parsing:** `pip install UnityPy`, and set
  `UnityPy.config.FALLBACK_UNITY_VERSION = "6000.0.58f2"`. Release builds strip
  MonoBehaviour typetrees, so `read_typetree()` fails; instead read `obj.get_raw_data()`
  and parse the header manually: `PPtr m_GameObject` (12 bytes), `byte m_Enabled` plus
  align(4), `PPtr m_Script` (12 bytes), `string m_Name` (int length, bytes, align), then
  the serialised fields in declaration order.
- **Cross-check** against a real save at
  `%USERPROFILE%\AppData\LocalLow\Juice Cube\Horse Riding Classic\Save1.ride`. The
  `AppleManager.OnLoaded` routine registers every apple in the scene into
  `CollectedApples` on first load, so any save enumerates the complete ID set.
