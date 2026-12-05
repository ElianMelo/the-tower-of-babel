# Viewing benches: sitting in the aquarium hall

Requested on 2026-12-05: benches across the interior that players can sit on. **Awaiting user review.**

The benches are part of the first floor's **interior** phase, beside the [aquaria](FISH_TANKS.md). Like the tanks they are built step by step; once a bench is complete, players can sit on it. Phase rules (release, rollback, cheats) are in [tower progression](../../TOWER_PROGRESSION.md#interior-phase).

## Story

The water-keepers who raised the aquaria also set benches in the walkways between them, so visitors can sit and watch the fish. They are cast from the same pearl ceramic and chrome as the tanks.

- **Two fluted pedestals** are bolted to the deck on chrome foot plates, with a chrome rail between them.
- **A pearl seat shell** carries three piped cushions, one per sitter, each with a chrome tuft button.
- **The backrest** reclines 12° on four chrome posts and carries the keepers' bubble-trio emblem on its back, facing the walkway behind.
- **Looped chrome armrests** with pearl pads close the ends.
- **A glow strip** under the seat front lights the floor at the sitters' feet; lamp lenses sit on the pedestals.
- **Wear and asymmetry:** the pearl at the pedestals' front toes is scuffed where heels rest, and only the right pedestal carries the keepers' plaque.

## Build steps

Each step costs **1 Processed Stone** and takes 2 s.

| Step | What appears |
|---|---|
| 0 | Blueprint: the footprint outline, a glowing ring where each of the three sitters will sit, plumb threads at the corners |
| 1 | Chrome foot plates with anchor bolts |
| 2 | Fluted pearl pedestals |
| 3 | Chrome rail, its collars and the azure enamel bands |
| 4 | Pearl seat shell and its brackets |
| 5 | Three cushions with azure piping and chrome buttons |
| 6 | Four chrome back posts |
| 7 | Reclined backrest with its azure band and the emblem |
| 8 | Armrests |
| 9 | Front trim, bolts and the plaque |
| 10 | Glow strip and lamp lenses; **the seats open** |

The bench is 2.4 m long, with its seat top 0.5 m above the deck and its backrest top at 0.93 m. It is sized for the player avatar, which is 1.94 m tall.

## Sitting

- **Prompt:** looking at a complete bench shows *Viewing bench*, how many seats are free and *Press 'E' - sit*. The player sits on the free seat nearest to them. A full bench shows *Every seat is taken*.
- **Seated:**
  - The player glides onto the seat in 0.3 s, facing the bench's front. Their feet stay on the deck.
  - Walking is locked. The camera stays free to look and zoom.
  - In first person the eyes follow the head down to the seated height.
  - No other interaction starts while seated.
- **Standing up:** moving, jumping or pressing E again stands the player up 0.8 m in front of the seat. Stick drift below 0.2 does not count.
- **Losing the seat:** if the bench is rolled back, unloaded or disabled, the player stands up on their own.
- **Multiplayer:**
  - The sitting pose replicates as the new `PlayerAnimationState.Sit` (value 9, appended).
  - Remote avatars hold the pose at the seat, because the replicated player position is the seat anchor.
  - A seat counts as taken while a remote player in the sitting state is within 0.35 m of it.
  - No new RPC was added. Two players who press E on the same last seat in the same instant can both sit there; this is accepted for now.

### The sitting pose

The avatar rig is generic (3ds Max Biped bones, not humanoid), so the pose is a transform clip, `Models/FrutigirGirl/Generated/Sit.anim`, authored from the idle's first frame:

- the pelvis is levelled (the idle stands hip-shot), while the spine keeps its world rotation so the torso stays upright;
- the thighs are aimed level and slightly apart, the shins straight down with the feet a touch forward, and the feet keep their flat rotation;
- the body drops until the hip joints are 0.59 m above the deck, on the cushion;
- the arms reach forward so the hands rest on the thighs.

The pelvis, spine, legs, arms and hands are held still. The chest, neck, head and fingers keep the idle's breathing. The avatar's animator (`FrutigirGirl.controller`) gains a `Sitting` bool and a `Sit` state: any state enters it while `Sitting` is set (0.3 s blend), and it returns to `Idle` when `Sitting` clears (0.25 s).

## Placement

`TowerGenerator.BenchPlacements` repeats one arrangement in each quarter of the deck, **20** benches per quarter and **80** in all. Each bench stands in a walkway, facing straight across it toward a wall of water or a tank on the row in front.

| Ring | Benches per quarter |
|---|---|
| 27.75 m | 3 singles: two facing the inner arcs at 32 m, one facing the arc by the central pool |
| 36.25 m | 2 back-to-back pairs (the 32 m and 40.5 m arcs) and a single facing the hex |
| 59 m | 3 back-to-back pairs between the outer-arc rows |
| 68 m | 3 back-to-back pairs between the outer-arc rows |

Placement rules:

- **Footprint:** `TowerGenerator.BenchFootprint` covers the bench and the strip in front of it where sitters' legs rest.
- **Clearance:** a bench is left out if its footprint touches a river channel or the deck edge, or comes within 0.6 m (`BenchTankClearance`) of any tank's footprint. On floor 0 all 80 fit.
- **Pairs:** the two benches of a back-to-back pair stand 0.84 m apart, which leaves a gap of about 8 cm between their backrests.
- **Floors:** benches go on the same floors as the aquaria (`fishTankFloors`, default `{ 0 }`).

## Implementation

- **Model:** `Tools/BuildingAero/build_bench.py` builds the bench in Blender (through the MCP socket or headless) and exports `Assets/_Project/Models/Interior/Bench.fbx`. Parts are named `S{step}_…`, plus a `Collider` hull. The source file is `ArtSource/Interior/Bench.blend`. It uses the aquaria's palette swatch names, so it shares `FishTank_Body.mat` and the far GPU path. The finished bench is about 7k vertices.
- **Authoring:** **Tower of Babel/Interior/Apply first-floor benches** (`BenchAuthoring.Apply`) does the following, then writes the 80 benches into the Tower scene's cached floor data:
  - builds the sitting pose and wires the animator (**Build sitting pose**);
  - adds `PlayerSeating` to `Prefabs/Player/Player.prefab`;
  - builds `Prefabs/Buildings/Interior_Bench.prefab`: 11 cumulative stage meshes in `Bench_Meshes.asset`, the hull box collider, and a `Seat` child holding the sit collider, three seat anchors and the `Bench` component.

  **Capture bench preview** renders the review images.
- **`FishTankAuthoring.Apply`** now replaces only the tanks in the cached data, so re-running it keeps the benches.
- **Runtime:**
  - **`Bench`** lives on the `Seat` child. It is the sit interaction and tracks occupancy. `Building` calls `Bench.ApplyStage` on every stage change, which enables the sit collider only at step 10. Until then the crosshair finds the root's build prompt; after that it finds the seat.
  - **`PlayerSeating`** sits the local player down and stands them up.
  - **`PlayerControlStateMachine`** has a new `Seated` state: no walking, the camera stays free.
  - **`PlayerVisuals.SetSitting`** holds the pose and reports `Sit`.
  - **`PlayerFollower.SetFollowHeadBone`** lowers the eyes while seated.
  - **`PlayerInteractionRaycaster`** targets nothing while seated, and nothing on the frame the player stands up.
- **Type value:** `TowerAssetType.Bench = 24`, appended after the aquaria and included in `InteriorTypes`.

## Open items

- Benches cost Processed Stone. Change `ProcessedStonePerStage` or the resource in `BenchAuthoring` if another material fits better.
- Seat claims are not server-checked (see *Multiplayer* above).
- Only floor 0 has benches, as it is the only floor with an interior.

Previews (disposable), in `_Screenshots-and-previews-to-delete/Bench/`:

- `unity_sitting_front.png` and `unity_sitting_side.png`: the avatar seated on the middle seat.
- `unity_build_steps.png`: steps 0 to 10 in a row.
- `front_three_quarter.png`, `back_three_quarter.png` and `side.png`: Blender renders.

## Verification

EditMode: `BenchInteriorEditModeTests` (12) cover:

- the appended interior type and its prefab slot;
- ten cumulative build steps on the aquaria material, with the bench facing +Z;
- the build prompt before completion, the sit prompt after it, and the seats closing on rollback;
- seat anchors at standing root height, facing the front, with room for three;
- sitting on the nearest free seat, a full bench, standing up in front and the seat freeing again;
- unfinished benches refusing sitters;
- the stand-up input;
- the held and replicated `Sit` state;
- the clip's pose: hips on the cushion, thighs level, feet on the deck in front of the bench, hands on the thighs;
- the animator wiring and the player prefab's `PlayerSeating`;
- the 80-bench layout: clear of the river and tanks, each facing a tank, 64 benches in back-to-back pairs, none overlapping;
- the Tower scene's cached benches, with the 92 tanks kept.

Related EditMode classes also pass:

- `FishTankInteriorEditModeTests` (13)
- `DetailPhaseEditModeTests` (11)
- `ChunkManagerEditModeTests` (20)
- `PlayerCameraEditModeTests` (13)
- `TowerLavaLampEditModeTests` (20)
- `AeroSurfaceEditModeTests` (4)
- `FrutigerAeroEditModeTests` (12)
- `CheatAndTerrainEditModeTests` (11)
- `TowerProgressionEditModeTests` (6)
- `PlayerScriptCompileEditModeTests` (1)

`ResourceInteractionEditModeTests` passes 19 of 21. The two failures test code this change does not touch:

- `Resource_CancelRestoresVisualPosition` checks resource visuals.
- The floor tile collider test checks the floor tile prefab's ground collider.

PlayMode, run through the test runner after the implementation was finished:

- `FrutigirGirlPlayModeTests` 1/1
- `TowerProgressionPlayModeTests` 5/5
- `CheatMenuPlayModeTests` 10/10
- `ResourceInteractionPlayModeTests` 12/12
- `FrutigerAeroPlayModeTests` 11/14. The three failures are menu UI checks unrelated to benches: click shake, menu fonts and hover light.

The Editor was left in Edit Mode on the saved Tower scene.
