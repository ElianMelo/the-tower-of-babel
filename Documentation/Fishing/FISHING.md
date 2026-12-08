# Fishing

Cast into any lake, wait for a bite, then reel the fish in by keeping it inside a catch bar on a vertical track.
Every catch gets a random size, which, together with its rarity, decides how many points it is worth. The points are
Fishing experience and also **fish** in the inventory, the material that stocks the fish tanks. The catch is shown in the
player's hands so everyone nearby can see it.

## How it plays

1. **Aim at water.** Look at open water within 22 m (nothing else targeted). The interaction panel shows
   *Fishing spot – Press 'E' – cast*. The water must be at least 0.35 m deep and the line must not be blocked by a
   bank, wall or player.
2. **Cast (E).** The avatar throws (Kevin Iglesias `FishingThrow01` → `Fishing01 - Loop`); the bobber flies to the
   spot, splashes and floats. A dark fish shadow circles it.
3. **Wait.** 6–12 s (shorter with *Bite Speed*). One or two false **nibbles** dip the bobber and pull the shadow in.
   **E** reels the line in; walking away or opening a menu gives up.
4. **Bite → reel.** The bobber plunges and the reel panel pops up: a vertical track with the fish darting up and
   down it, a green catch bar and a progress meter beside it. After a short "!" warning (0.7 s):
   - **hold E or the left mouse button** to lift the bar; let go and it falls (with a little bounce at the ends);
   - while the fish is inside the bar the meter fills (0.4 per second); while it is outside the meter drains
     (0.28 per second). The meter starts at 0.3;
   - a full meter lands the fish; an empty one, or 30 s without landing it, lets it go;
   - never losing the fish from the bar is a **perfect** catch: **2 fish**.

   Rarer fish move faster and change direction more abruptly (`FishingRules.BaseSpeed` / `BaseAgility`). A simulated
   player that simply follows the fish lands about 100% of common fish and 88% of legendary ones without upgrades.
5. **Catch.** The fish is yanked out in an arc into both hands (`FishingPullOut01` → `Carry01_Idle01`) and held up for
   10 s (`FishingPresenter.ShowDuration`), flapping, with its rarity, size label and length floating above it, rarity-coloured sparkles and
   dripping water. A perfect catch shows both fish stacked. A compact catch card at the top centre of the screen sums up the points, clear of the fish being shown.

## Fish and points

| Fish | Rarity | Rarity points | True length |
| --- | --- | --- | --- |
| Bubble Minnow | Common | 1 | 50 cm |
| Glass Perch | Uncommon | 2 | 60 cm |
| Pearl Puffer | Rare | 3 | 50 cm |
| Aurora Koi | Epic | 4 | 80 cm |
| Halo Moonfish | Legendary | 5 | 95 cm |

Base chances: 50 / 27 / 14 / 7 / 2 (weights). **Size** is rolled when the fish is landed: a log-normal factor from
0.25× (super tiny) to 4× (huge) of true length, but without upgrades a fish only rolls between 0.8× and 1.25×:
close to its true size. The **Fish Size** upgrade opens that window toward the full range. True size is a fish held in both hands; the held model is drawn at its rolled length, capped at 2 m so a huge fish doesn't fill the screen. Size points run from **1** near true size up to **5** at either
extreme, in fifths of the log range (labels True Size, Petite/Hefty, Small/Big, Tiny/Large, Super Tiny/Huge).
About half of all fish are worth 1 size point and roughly one in twelve is super tiny or huge.

**Fish value = size points + rarity points** (2 to 10). A legendary fish is worth 5, and a super tiny or huge one
another 5, so one fish can be worth **10 fish** in the inventory. A perfect catch rolls two fish of the same species
with their own sizes. The total value is granted as Fishing experience (and General experience), with the usual
floating XP label, and as that many **Fish** (`ResourceType.Fish`) in the inventory.

Fish stocks the fish tanks: steps 6–10 of every tank cost **100 fish** each (see
[fish tanks](../FrutigerAero/Interior/FISH_TANKS.md)). The bag holds 4× the base allowance of fish (200 at the
start), so one step's fish fits in a fresh bag.

All rules live in `Assets/_Project/Scripts/Fishing/FishingRules.cs` (pure functions, covered by
`FishingEditModeTests`).

## Upgrade tree

**Fishing** (`UpgradeJob.Fish`) has its own 7×7 board in the Upgrade window (the Fishing tab of the rail). Nodes
alternate four effects, each stronger further from the centre:

| Effect | `UpgradeEffectType` | Per node | What it does |
| --- | --- | --- | --- |
| Fish Size | `FishSize` | +0.03 to +0.075 | Widens the size window from 0.8–1.25× toward 0.25–4×, so tinier and huger (more valuable) fish can bite. |
| Fish Rarity | `FishRarity` | +4% to +10% | Each rarity tier's weight grows by `luck × tier` (Common unchanged), so rarer fish bite more often. |
| Fish Velocity | `FishVelocity` | +1.5% to +3.9% | Calms the fish: less speed and fewer sudden direction changes (at most 60% calmer, `MaxCalm`). |
| Bar Size | `FishBarSize` | +0.6% to +1.5% of the track | A taller catch bar (22% of the track at the start, at most 50%). |

The level-50 capstone adds +0.3 Fish Size. The board is generated by `FishingAuthoring.BuildFishBoard`.
The cheat menu's speed multiplier (Gather speed) scales the bite wait.

## Networking

`NetworkFishingService` (on `ResourceAuthority` in `Tower.unity`) is server-authoritative:

- `RequestCast(feet, bobber)` → the server validates the spot (`FishingWater.IsFishable`), rolls the species with the
  player's luck and size window, the bite delay and the reel (the fish's path is a seeded function of time,
  `FishingRules.FishPosition`, so client and server agree on where the fish is), and runs the session.
- `Cast`, `Nibble`, `Bite`, `Landed`, `Escaped` and `None` go only to the caster and to clients that have the
  caster's avatar loaded (`NetworkPlayerService.IsObserving`, the nearby priority list). On those clients they arrive
  through the static `NetworkFishingService.Broadcast` event. Far players get nothing. The species stays hidden
  until the bite.
- The reel goes only to the caster, who runs it locally (`FishingRules.Step`) and reports the result: caught or not,
  perfect or not, and when. The server judges the claim against its own clock (`FishingRules.JudgeReel`): a catch
  reported sooner than the meter could possibly fill (`MinCatchTime`) or later than the reel's time limit is
  rejected. A perfect claim must arrive about when a non-stop meter would fill (within 0.5 s plus latency slack),
  or it counts as an ordinary catch. No report by the end of the reel plus 1.5 s is a miss.
- Sizes are rolled on the server when the fish is landed and broadcast with the result.

## Presentation

- `FishingPresenter` (on the FrutigirGirl avatar root, so on both the local and remote avatars) draws everything from
  the broadcasts: rod posed in the right fist each `LateUpdate` (same grip rule as `PlayerToolHolder`), a sagging
  line that goes taut when a fish is on, bobber flight/float/nibble/bite, the circling shadow, the fighting fish with
  splashes, the yank into the hands, the held catch and its label, the escape (fish darts away, line reels back).
  The local cast is predicted on the key press.
- `PlayerFishing` (on the Player prefab) reads input, plays the avatar's fishing animations (`FishCast`, `FishFight`,
  `FishLand`, `FishReel` — replicated like every other action) and runs `FishingHUD`.
- `FishingHUD` is built at runtime (procedural sprites, Frutiger fonts): waiting hint, the reel panel (track, catch bar,
  darting fish, progress meter, verdict), and the compact glass catch card hanging from the top centre.
- `FishingFx` pools five particle systems (splash, ripple ring, sparkles, bubbles, mist) and `FishingAudio`
  synthesises every cue (whoosh, plunk, nibble, bite, reel ratchet, ticks, perfect/good/miss, catch, legendary
  fanfare, put-away pop), so there are no audio assets.

## Performance

Measured costs that caused hitches, and what was done:

| First-use cost | Fix |
| --- | --- |
| Catch label with the dynamic Frutiger font: 0.5–1.4 s of glyph rasterising | All fishing text uses the static `Frutiger SDF` / `Frutiger Bold SDF` atlases (the rest of the UI's fonts). Shown strings avoid glyphs those atlases lack (`·`, `×`), and `FishingEditModeTests` checks this. |
| Synthesising every sound on the first cast: ~40 ms (the Legendary fanfare alone ~19 ms) | Sounds are synthesised on a worker thread and uploaded one clip per frame. A cue still missing when needed is made alone. |
| HUD sprites, HUD canvas, particle pool: 5–15 ms each | `PlayerFishing.Prewarm` builds them one piece per frame after the local player spawns. |

`FishingPlayModeTests.Prewarm_ThenTheFirstCastAndCatchStayWithinAFrameBudget` keeps each prewarm frame under 40 ms and
the first cast, bite and catch (label included) under 25 ms each. Not covered: first-render shader compilation of the
fish materials in a player build.

## Models

Modelled, rigged and animated in Blender by `Tools/BuildingAero/build_fishing.py` (run with
`blender_socket_client.py build_fishing.py` against the Blender MCP add-on). Source: `ArtSource/Fishing/Fishing.blend`;
review renders: `_Screenshots-and-previews-to-delete/Fishing/`.

| Model | Clips (legacy `Animation`) |
| --- | --- |
| `FishingRod.fbx` – pearl/azure rod with chrome reel and glowing tip | Idle, Cast, Wait, Fight, Reel, Release |
| `FishingBait.fbx` – glass bobber, leader and lure | Fly, Float, Nibble, Bite |
| `Fish_BubbleMinnow`, `Fish_GlassPerch`, `Fish_PearlPuffer`, `Fish_AuroraKoi`, `Fish_HaloMoonfish` | Swim, Flap (in hand), Fight (on the hook) |

Spaces: rod origin at the grip, +Y up the blank, +Z the reel side; bait origin at the waterline; fish origin at the
body centre, nose +Z. Materials (`Models/Fishing/Materials/Fish_*`) mirror the script's palette.

## Installing and reviewing

- **Tower of Babel/Fishing/Install fishing** (`FishingAuthoring.Install`) is idempotent: creates the materials,
  imports the models as legacy animations (takes filtered by prefix and renamed), writes
  `Resources/FishingAssets.asset`, adds the presenter to the avatar and `PlayerFishing` to the Player prefab, writes
  the Fishing board into `UpgradeTreeConfig.asset`, adds the Fishing tab/board to the Upgrade prefab and adds
  `NetworkFishingService` to the Tower scene. `FrutigirGirlBuilder` re-adds the presenter whenever it rebuilds the avatar.
- **Tower of Babel/Fishing/Render pose preview** renders throw/wait/fight/reel with the rod and the carry pose with a
  fish to `_Screenshots-and-previews-to-delete/animations/fishing_poses.png`; `FishingPresenter.rodGripEuler` adjusts
  the rod's seat in the fist.
- After changing the animation library run **Tower of Babel/Player/Animations/Build player animator** and
  **Write animation catalog**.

## Tests

- `FishingEditModeTests` – points, labels, rarity luck, size windows and bite rolls, the reel (fish path, bar
  physics, catching, escaping, upgrades), the server's timing check, cast-point finding, card text, imported clips, prefab/scene wiring, the Fishing board and tab.
- `PlayerAnimationEditModeTests.Fishing_EveryTriggerHasAnAnimatorStateAndReplicates`.
- `FishingPlayModeTests` – the presenter driven offline (cast → wait → bite → catch in hands; escape; reel in) and
  the reel on the game clock (catch and escape).
