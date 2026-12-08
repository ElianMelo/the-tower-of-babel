# Aquaria: the first floor's interior

Requested on 2026-12-04: a third build phase, **interior**, after structure and detail. The first floor's interior is fish tanks across the deck. Each takes ten steps: steps 1–5 build the tank and steps 6–10 fill it with fish. Fishing itself comes later. For now the tanks are only something to build.

Reworked on 2026-12-05 after review. The first version was a single 2.1 m stadium tank (24 of them), and it was rejected for four reasons:

- it had only one shape
- there were too few tanks
- it did not fill the floor's height
- the models were too crude

The rework follows the [hand-made art direction guide](../../../Assets/_Project/handmade-art-direction-guide.md).

A second review the same day found too much empty floor between the tanks and some fish rendering inside out. The arcs became long, deep walls of water that fill the bands between the river rings (see [placement](#placement)), and the fish bodies were rebuilt with outward-facing normals. **Awaiting user review.**

Phase rules (release, rollback, cheats) are in [tower progression](../../TOWER_PROGRESSION.md#interior-phase).

## Story

The tower's water-keepers raised these civic aquaria from the same pearl ceramic and chrome as the pillars.

- **Fed from below:** each tank draws from the glass river under the deck through a valved chrome pipe.
- **Lit from above:** a crown lamp bolted to the deck above lights it, so every tank stands floor to ceiling like a column of living water.
- **Finished on its own:** the crown also reads as complete while the floor above is still hidden.

One line per shape:

| Shape | Story |
|---|---|
| **Column** | The fluted round tank, like the glowing acrylic lamp of the references; the commonest civic tank. |
| **Hex** | A six-paned tank whose seams are held by chrome posts; the keepers' sturdy workhorse. |
| **Bubble stack** | Three sealed glass globes in bolted necks, tied by three rods; pressure globes for delicate fish. |
| **Inner arc** | A curved wall of water 14 m long and 3 m deep, curved for a 32 m ring, in four bays between chrome mullions. |
| **Outer arc** | The same wall, 20 m long and curved for a 63.5 m ring, in six bays. |
| **Stadium** | A tall rounded tank with four posts; the old tank's shape, grown to the full floor. |

## Look and construction

Every tank runs from the deck (0 m) to the underside of the deck above (5.74 m in tank space; that underside is 5.95 m in the world, with the deck top at 0.2 m).

The tanks share one vocabulary, so they read as one family. Each piece is swept along the shape's outline, using a small library of profiles.

- **Plinth (0–0.55 m):**
  - a chrome toe
  - a bead and a cove into a fluted pearl body
  - an azure enamel band
  - a lip under the collar
- **Base collar:** a stepped chrome ledge with an odd number of hex bolts, seated on an azure gasket.
- **Glass (0.72–5.0 m):** curved glass on every shape. The column's glass is fluted. The water stops at 4.82 m, and a limescale line marks where it meets the glass.
- **Crown (5.0–5.74 m):**
  - a bolted top collar
  - a pearl hood with a narrowed neck and an azure band
  - a chrome flange bolted to the deck above
  - an odd count of glowing lamp lenses
  - a glowing lamp ring under the crown that lights the water
- **Asymmetry and wear:**
  - the feed pipe and valve (deck flange, five-spoke wheel, union and wall flange) sit on one side only
  - the service hatch, with the bubble-trio emblem and its hinges, faces the front
  - the pearl below the hatch is scuffed where the keepers stand
- **Aquascape:**
  - a sand bank
  - worn stones in odd clusters, sizes graded
  - a kelp forest up to about 4 m, with gold gas floats and ruffled blades
  - branching and brain coral
  - a half-buried miniature ziggurat, the keepers' joke about the tower above
  - an azure airstone that feeds the bubble column
- **Fish:** five lofted species (normals recalculated outward after lofting, so no body renders inside out) with rayed fins, pectoral fins and glossy eyes, 0.3–0.42 m long:
  - orange with pearl saddles
  - neon with a cyan stripe
  - a yellow disc fish
  - lime with a violet back
  - a pearl angelfish with long pink sails

| Step | What appears |
|---|---|
| 0 | Blueprint: a glowing footprint ring, five survey ticks and three plumb threads up to the ceiling |
| 1 | Plinth, service hatch and feed pipe with its valve |
| 2 | Bolted collars, posts or mullions, the crown and its ceiling flange |
| 3 | Aquascape |
| 4 | Gaskets and the **glass** |
| 5 | Lamp lenses, lamp ring, limescale line, name plaque; **water** and **bubbles** |
| 6 | 5 orange fish |
| 7 | 7 neon fish |
| 8 | 3 disc fish |
| 9 | 5 lime fish |
| 10 | 1 angelfish |

Those are the counts for one pod, 21 fish. The inner arc holds two pods and the outer arc three, one per stretch of its length, so they finish with 42 and 63 fish.

The fish swim slow loops in schools, drifting and bobbing as their tails beat.

- In the arcs, each pod swims its own stretch of the wall, and the loops curve with the glass.
- In the bubble stack, each globe has its own schools.
- Fish animate only while the tank's water is on screen.

Steps 1–5 cost **1 Glass** each. Steps 6–10 (stocking the tank) cost **100 Fish** each: fish points from
[fishing](../../Fishing/FISHING.md#fish-and-points), up to 10 per catch. `Building.ConfigureLateCost(5, Fish, 100)`
sets this on every tank prefab (`StatueAuthoring.ConfigureFishTankLateCost`, also run by the tank builder).

Previews (disposable), in `_Screenshots-and-previews-to-delete/FishTank/`:

- `compare/before_after_side_by_side.png`: the old tank on the left and the new column on the right, same camera, between a deck and a ceiling 5.75 m up.
- `compare/kit_lineup.png`: all six shapes.
- `compare/garden_top.png`: all 92 tanks from above.
- `compare/garden_eye.png` and `compare/garden_eye_inner.png`: eye level in the outer and inner bands.
- `kit/`: Blender renders.

## Placement

`TowerGenerator.FishTankPlacements` repeats one arrangement in each quarter of the deck, between two river spokes. That gives 23 tanks per quarter and **92** in all:

- 20 inner arcs and 32 outer arcs: about 920 m of glass wall, 3 m deep
- 16 columns
- 16 bubble stacks
- 4 hexes
- 4 stadiums

Within a quarter there are six rows, about 5 m apart, three in each band between the river rings:

| Ring | Row |
|---|---|
| 23.5 m | inner arc between two bubble stacks, by the central pool |
| 32 m | two inner arcs |
| 40.5 m | two inner arcs around a hex, by the middle river ring |
| 54.5 m | column, outer arc, stadium, outer arc, column |
| 63.5 m | three outer arcs with bubble stacks in the gaps |
| 72.5 m | three outer arcs with columns in the gaps, by the outer river ring |

Placement rules:

- Each arc is curved for one ring (`FishTankArcInnerRadius` 32 m, `FishTankArcOuterRadius` 63.5 m) and also used on the neighbouring rows. There its curve differs from the ring's by at most about 0.3 m over its length. Arcs keep their exact ring; the other tanks get up to 0.6° and 0.4 m of seeded jitter.
- Each tank's front (hatch, pipe and plaque) faces away from the tower centre.
- A tank is left out if any of its footprint samples (`FishTankFootprint`, which covers the plinth and feed pipe) touches a river channel. On floor 0 all 92 fit. Footprints, which include clearance, stay at least 2.2 m apart, so every gap is a walkway.

`fishTankFloors` (default `{ 0 }`) chooses the furnished floors.

## Implementation

- **Model:** `Tools/BuildingAero/build_fish_tank.py`, run in Blender through the Blender MCP socket. It writes `ArtSource/Interior/Fish_Tank.blend` with all shapes side by side.
  - It exports `Assets/_Project/Models/Interior/FishTank_{Shape}.fbx`. Parts are named `S{step}_…`, plus Glass, Water and a low-poly WaterCore.
  - It also exports `FishTankFish.fbx`: five species, each a body and a hinged tail, plus the bubble.
  - The arcs are modelled straight and bent around the tower centre.
  - Tank parts are mirrored across Y on export, because the FBX conversion carries Blender's +Y to Unity's +Z. Unity's +Z is the tank's front.
- **Authoring:** **Tower of Babel/Interior/Apply first-floor aquaria** (`FishTankAuthoring`) builds `Prefabs/Buildings/Interior_FishTank_{Shape}.prefab` for each shape, then writes the 92 tanks into the Tower scene's cached floor data.
  - **Near stage meshes:** the full detail, kept on the `FishTank` component.
  - **Far stage meshes:** the `Building`'s stage meshes. Up to step 4 they match the near meshes. From step 5 they replace the aquascape, glass and water with an opaque WaterCore.
  - **Mesh files:** each shape's stage meshes live in `Models/Interior/FishTank_{Shape}_Meshes.asset`, and the fish and bubble in `FishTank_Meshes.asset`. They are stored compactly, with half-float normals and UVs and no tangents (the material has no normal map), so the largest file is about 29 MB.
  - **Material:** everything sits on one palette-textured, keyword-free URP Lit material (`FishTank_Body.mat`), so the tanks draw through the far tower's GPU-culled path.
  - **Colliders:** round shapes get a capsule and the stadium a box. The arcs get a mesh collider built from a `Collider` part, the plinth's outline swept floor to ceiling, so the walkway inside the curve stays open. All are 5.74 m tall.
  - **Fish:** stocked per shape from the shape's water volume. The arc's curve is fitted from the centre line of its water, away from the rounded ends.
- **Runtime:** `Building` calls `FishTank.ApplyStage` on every stage change.
  - The tank swaps in its near mesh.
  - It toggles the glass (step 4), the water and bubbles (step 5), and each fish at its release step.
  - `Fish.bend` curves a swim loop to match an arc tank.
  - Far away, tanks use the detail draw distance (140 m).
- **Type values:** `TowerAssetType.FishTankColumn`…`FishTankStadium` are 18–23, appended after the lava lamp. The first version's single `FishTank = 18` was never committed, so nothing saved depends on it. `TowerConstructionPhase.Interior = 2` and `CheatCommand.BuildFloorInterior = 30` are unchanged.

## Open items

- Only floor 0 has an interior. Other floors complete after their detail, as before.
- The chrome and lamp glow are palette colours rather than real metal or emission. This is the price of the far GPU path.
- The near meshes are 27k–78k vertices per shape; the arcs' plinths are left unfluted to keep that down. They draw only inside the near pool.

## Verification

EditMode: `FishTankInteriorEditModeTests` (13) cover:

- the six appended types, phase gating and release events
- near and far visibility, and the interior cheat
- that every shape stands from the deck to the ceiling, builds in five steps and stocks 21 fish per pod over the next five
- arc tanks colliding with their own curve
- far meshes that are lighter than the near ones
- the arcs curving around the tower centre
- the near mesh, glass, water, bubbles and fish shown at each step
- fish staying inside each shape's water, checked with raycasts against the water mesh
- fish bodies whose triangles face outward
- the 92-tank layout: counts per shape, at least 900 m of arc wall, facing, arcs near their rings, clear of the river, walkways between footprints
- the Tower scene's first-floor garden

Related classes also pass:

- `DetailPhaseEditModeTests` (11)
- `CheatAndTerrainEditModeTests` (11)
- `ChunkManagerEditModeTests` (20)
- `TowerProgressionEditModeTests` (6)
- `TowerLavaLampEditModeTests` (20)
- `IronWorkshopEditModeTests` (8)
- `FloorListenerRegistryEditModeTests` (1)
- `TowerTileVisibilityEditModeTests` (6)
- `FarResidentInstancingEditModeTests` (16)
- `FarGpuCullingEditModeTests` (17)

PlayMode, run through the test runner after the implementation was finished:

- `TowerProgressionPlayModeTests` 5/5
- `TowerLavaLampPlayModeTests` 1/1
- `CheatMenuPlayModeTests` 10/10 (on the first run after the denser layout, two input-timing tests, god mode and F3/Escape, failed once and passed on the rerun)

The Editor was left in Edit Mode on the saved Tower scene.
