# Statues (second floor interior)

The second floor (floor index 1) is a sculpture gallery. Each statue starts as a block of concrete that players
chisel away, strike by strike, until the finished marble figure is left. Every chunk removed is shared with nearby
players, and far players see the statue through ten carving LODs.

## Designs

Four designs, one `TowerAssetType` each (appended after `Bench`, so cached values never shift):

| Type | Design | Shape |
| --- | --- | --- |
| `Statue0` (25) | Muse | A bust on a plinth |
| `Statue1` (26) | Amphora | A tall vase |
| `Statue2` (27) | Spiral | A twisted column |
| `Statue3` (28) | Orrery | A ringed sphere on a stem |

The block is a 16 × 28 × 16 voxel grid (`StatueGrid`, 0.125 m voxels, so 2 × 3.5 × 2 m). Each design is a signed
distance function (`StatueGrid.Distance`). The voxels inside it are the statue; the rest is concrete to carve.
`StatueGrid.CarveOrder` sorts the concrete voxels from the outside in. That order defines the far stages and rebuilds
a statue from a stage number.

The designs are procedural SDFs, not Blender models: the Blender MCP was not available in this session.
`StatueMesher` turns any carving state into a smooth mesh (surface nets). uv0.x selects the palette in
`Models/Statues/Statue_Palette.png`: 0 is rough grey concrete, 1 is polished pearl marble.

## Playing

- Aim at a block: the popup reads *Muse – Carved 40% – Press 'E' to chisel*.
- Holding **E** strikes every `Statue.ChiselDuration` seconds: 1.1 s at the base rate, down to 0.25 s with upgrades.
  Each strike removes the concrete within `Statue.ChunkRadius` voxels of the aimed voxel: 1.6 at the base rate, up to
  6 with upgrades. The finished statue's voxels never come away.
- Striking finished stone or empty air chips the nearest concrete instead, so every strike makes progress.
- A strike gives Sculpting XP (`NetworkStatueService.StrikeExperience`: a quarter of the voxels removed, at least 1).
  General gets the same XP.
- The statue is complete (stage 10) only when every concrete voxel is gone. It then counts toward the floor's
  interior phase and the "Statues" line in Statistics.

## Upgrades: the Sculpting board

`UpgradeJob.Sculpt` has its own 7×7 board on the upgrade rail (the last tab, chisel icon). Its nodes alternate two
effects, each stronger further from the centre:

| Effect | Per node | What it does |
| --- | --- | --- |
| Chunk Size (`ChiselChunkSize`) | +0.06 to +0.15 | Each point adds 4 voxels of strike radius. |
| Chisel Speed (`ChiselSpeed`) | +1.5% to +3.9% | Shortens the time between strikes. |

The level-50 capstone adds +0.5 Chunk Size.

## Networking

`NetworkStatueService` (on `ResourceAuthority` in `Tower.unity`) is server-authoritative.

1. **Observing.** A client observes a statue when it loads it as a near object (`Statue` in the near pool). The
   server answers with a snapshot: the removed voxels as a bit field (`StatueCarving.ToBits`, 896 bytes).
2. **Striking.** A strike is a `ChiselServerRpc` with the aimed voxel. The server checks that the player is within reach of the block,
   then carves.
3. **Syncing.** The removed voxel indices go to every client observing that statue (`RemovedTargetRpc`), so nearby
   players see each chunk come away.
4. **Far stages.** Only when the tenth changes does the far stage go to everyone (`StageObserversRpc`). It also goes
   through the shared construction data, like any building's stage.

A newly arriving player therefore gets the exact carving, and everyone else gets the stage LOD.

## Far LODs

The `Building` on each prefab has 11 stage meshes: the block, nine intermediate carvings and the finished statue.
These are the 10 LODs past the block. Stage *n* is the carving with the first *n* tenths of `CarveOrder` removed,
rounded up, so the stage rebuilt from a number reports the same number back. Distant statues draw these meshes
through the instanced far renderer, like every other building.

Preview: `_Screenshots-and-previews-to-delete/statues/statue-stages.png` (stages 0, 3, 6 and 10 of each design;
**Tower of Babel/Interior/Render statue stages**).

## Authoring

**Tower of Babel/Interior/Apply second-floor statues and progression** (`StatueAuthoring.Apply`) is idempotent. It:

- builds the palette, material, stage meshes (`Models/Statues/Statue_Meshes.asset`) and the four
  `Prefabs/Buildings/Interior_Statue_{Design}.prefab`;
- registers them with the generator and the chunk prefab set, and places the gallery: 20 statues on floor 1,
  clear of stairs and pillars;
- adds `NetworkStatueService` and `NetworkStatisticsService` to the scene;
- installs the Fish resource, the fish-tank late cost and the Fish, General and Sculpt upgrade boards.

## Tests

`StatueEditModeTests` (12) cover:

- the type mapping and the designs;
- the stage maths (round trip for every stage);
- chisel limits and progress;
- sync by bit field and strike lists;
- outward-facing mesh winding and the palette;
- upgrade clamps;
- the prefabs (11 distinct LOD meshes, the chisel interaction);
- the gallery in `Tower.unity`.
