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
subtree, matching `Locations.py` apple for apple. `GodAppleGroup` really is the
`God` NPC in the Farm and not the `Dentist`, who is a separate NPC in the same
scene with no group of its own.

**Apples with a prerequisite that is not an AppleGroup.** Some NPCs gate a single
apple without going through the group system at all, so the apple is an ordinary
location with no unlock item. Two confirmed, identified by world position, since
apples live in `level3` while the NPCs live in the area scenes:

| Apple | Save id | Region | Gated by |
|---|---:|---|---|
| `Apple #026` | 92 | Farm | The `Dentist`, whose dialogue opens `CupboardDoor` (24m away, six times nearer than any other apple) |
| `Apple #005` | 85 | City | `Doctor Evil` and the `RunningBuildingSequence` (77m; also the nearest apple to the sequencer) |

For Archipelago logic this changes nothing: both are in-region activities with no
cross-region prerequisite, which is exactly the case §2.6 already covers. Neither
apple is missing from the location table, and neither needs an item.

**What does need checking is persistence, and one of them looks wrong.** The
Dentist writes no save entry at all, so a reload makes the dentist talkable again
and the cupboard reopenable, which is safe. `Doctor Evil` is the opposite: its
dialogue *does* set a `BoolSaveEntry` and swaps itself for a `Doctor Evil
(Grieving)` variant, while `RunningBuildingSequence.phase` is a plain `public int`
reset to zero by `Start()` on every load. If reaching the apple needs the building
past phase 0, and only Doctor Evil can advance it, then reloading between the
conversation and the apple strands `Apple #005` permanently. That is the same
failure class as the grate bug in §1.8, and it is unproven rather than confirmed:
what advances `phase`, and whether the apple is really behind it, has to be settled
in Phase 0 with the game running. **Do not close Phase 0 without answering it.**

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

**Latent vanilla bug worth knowing about.** The object `Enable Golden Apple Grate` is an
`EnabledIfBoolSaveEntry` configured as `enableIf = false`, `saveEntry = Golden Apple Collected`,
`target = Grate`, i.e. `Grate.SetActive(!GoldenAppleCollected)`. It re-runs on `Start` and
on every value change. So if the player talks to the rebel and then **reloads before
collecting the golden apple, the grate comes back**, and `EnableRebelMartyr` will not
re-show the martyr, because `interactionCompleted` is now true. The mod must not inherit
this: see §3.2, where the grate is rebound to `Rebel Martyr Interaction Completed` instead.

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

Note the consequence for `include_horses == true`: the Tooth Sharpener becomes a hard goal
requirement, since the martyr will not appear until every cage is open.

### 2.6 NPC unlocks are AND-gated with the quest

**The quest still has to be done.** An NPC unlock item does not conjure its apples. It
grants *permission*, and the player must still win the race, beat the wizard, collect the
crystals, hit the jackpot, and so on. A group's apples become collectible only when:

```
questCompleted[group]  &&  itemReceived[group]
```

Order does not matter. Completing the race before the item arrives is not wasted effort:
the apples appear the moment the item lands, and vice versa. This is deliberately
forgiving: the alternative (locking the NPC itself until the item arrives) would be
tidier-looking but would let a player grind out a race that silently does nothing, and
would risk dead ends around one-shot quest objects.

For Archipelago logic this changes nothing: quests are ordinary in-region activities with
no cross-region prerequisites, so a group's apple locations are in logic at
`region access && has(NPC item)`, and the quest is a matter of play. §1.5 confirms none of
the twelve quests depend on anything outside its own region.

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

**The grate: rebind it, and do not inherit the vanilla bug (§1.8).** Patch the
`EnabledIfBoolSaveEntry` on `Enable Golden Apple Grate` so its `saveEntry` is
`Rebel Martyr Interaction Completed` rather than `Golden Apple Collected`. The simplest
robust form is a `Check()` prefix that matches on that specific component and sets
`target.SetActive(!RebelMartyrInteractionCompleted.Value)`. Without this, a reload between
talking to the rebel and taking the apple restores the grate with no way to reopen it,
which in a randomiser is an unrecoverable run, not a minor annoyance.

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
  "goldenAppleTaken": false
}
```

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
- **Connect succeeds with a *different* identity while already bound.** This is the reset
  case. It is **not** applied in place: swapping the save file underneath a loaded scene
  would leave scene objects holding stale `SaveEntry` references. Instead: refuse the swap
  mid-level, show "Connected to a different seed/slot, returning to the main menu", tear
  down to the title screen, then bind and load as above. If the player is already on the
  title screen, do it immediately and silently.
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
- Treat `ConnectionRefused` as terminal for that attempt: report the reason
  (`InvalidSlot`, `InvalidPassword`, `IncompatibleVersion`) verbatim in the connect panel
  and stay in whatever state the mod was already in. Never bind on a refusal.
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

**Total: 118 locations, always.** A fixed location count regardless of options is a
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

filler_items = 118 - apple_items - 12 - 1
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
| 12 NPC unlocks: `Crystals`, `Wizard`, `Free Horse`, `Roulette`, `Gorge Race`, `Dare Devil`, `Jailor`, `Horseboy`, `City Race`, `God`, `Sacrifice`, `Metal Horse Race` | 12 | Progression |
| `Tooth Sharpener` | 1 | Progression |
| **`A Carrot`** | `105 - apple_items` (default **25**) | Filler |
| | **118** | |

Worked examples, with the default access values `20 / 40 / 60 / 80` unless noted:

| Goal mode | Requirement | Access | `max_access` | Apples | Carrots |
|---|---:|---|---:|---:|---:|
| received | 80 | defaults | 80 | 80 | 25 |
| collected | 80 | defaults | 80 | 80 | 25 |
| received | 99 | defaults | 80 | **99** | 6 |
| collected | 99 | defaults | 80 | **80** | 25 |
| collected | 90 | `20/40/60/70` | 70 | **70** | 35 |

The first two rows are the defaults, where both modes coincide at 80 apples and 25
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
tight**: 80 apples plus 12 NPC unlocks plus the Tooth Sharpener must fit into the 99
pre-factory apple locations, leaving 6 spare slots and pushing all 25 carrots into the
cages and those leftovers. It does generate, but fill has to work for it, and Rule 4
below is what makes it reliable.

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
implemented: the collect/receive inversion, the four gates, NPC group AND-gating, the
Tooth Sharpener, the rebel martyr, the grate rebinding, save isolation, the sidecar,
the reconcile handshake, reconnect with backoff, DeathLink with amnesty, the mode
lock, the connect panel and the HUD.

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

**Phase 6: packaging and docs.** `tools/package_mod.py` builds Release and writes
`build/HorseRidingClassic-Archipelago-vX.Y.Z.zip` in the §5 layout, with the README
and the apple artwork included.

---

## 7. Risks

| Risk | Likelihood | Mitigation |
|---|---|---|
| BepInEx 5 does not load on Unity 6.0.58 | Medium | Phase 0 gate; fall back to BepInEx 6 BE Unity Mono x64 |
| Mono TLS fails against `wss://` | Medium | Phase 0 gate; fall back to hand-rolled `ClientWebSocket`, or `ws://` for local hosts |
| Gate-to-region adjacency differs from the inferred graph | Medium | Confirm in Phase 0; only `Regions.py` changes |
| A game update shifts apple IDs | Low | `tools/extract.py` regenerates the tables; IDs are also mirrored in save files |
| Apple group unlocks have side effects beyond apples | Low | `AppleGroup.content` only toggles its own subtree; verify visually in Phase 2 |
| Reload between the rebel dialogue and the golden apple restores the grate (vanilla bug, §1.8) | **Certain if unpatched** | Rebind the grate to `Rebel Martyr Interaction Completed` (§3.2); add to the Phase 5 test matrix |
| Solo fill fails at `factory_access = apple_goal_requirement` (zero slack, §4.6) | ~~Medium~~ **Closed** | Observed and fixed in Phase 4: Rule 4 declares the sphere-1 unlocks as early items, after which the defaults generate on 15/15 solo seeds |
| Player lowers `apple_goal_requirement` and leaves access defaults, producing an unsatisfiable seed | High without validation | §4.6 Rule 1, with an error naming the offending option |
| Eight of twelve apple groups do not restore after reload in vanilla (§1.5) | Medium | Mod keeps its own persisted `questCompleted` set (§2.6), which repairs this as a side effect |
| Pool size vs. goal requirement | n/a | Resolved by making the cages unconditional locations (§2.5) |
| `Apple #005` (id 85) stranded by reloading after Doctor Evil, since `RunningBuildingSequence.phase` is not a save entry (§1.5) | **Unknown, and cheap to be wrong about** | Settle it in Phase 0. If confirmed, the fix is the same shape as the grate: persist the phase, or re-enable whatever advances it |
| DeathLink loop between two clients | Low | Incoming deaths are applied behind a flag that refuses to send, they never touch the amnesty counter, and the client library drops the echo of the last death sent (§2.8) |
| A game update renames a patched method or private field | Low | `PatchSanity.Verify` lists everything that moved and skips patching rather than half-patching |

---

## Appendix A: full apple location table

Save id, in-scene display name, and NPC group gate, grouped by region. Generated from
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
| 39 | Apple #054 | - |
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
| 47 | Apple #086 | - |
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
| 51 | Apple #047 | GodAppleGroup |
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
| 92 | Apple #026 | - |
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
| 60 | Apple #011 | - |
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
| 85 | Apple #005 | - |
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
