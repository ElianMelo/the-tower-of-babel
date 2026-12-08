# Player animation system

The FrutigirGirl avatar is animated with the Kevin Iglesias *Human Animations* pack
(`Assets/Kevin Iglesias/Human Animations`). Every clip in the pack is listed in [ANIMATION_CATALOG.md](ANIMATION_CATALOG.md),
with its length, whether it loops, and which game feature uses it.

## Pipeline

| Piece | Role |
|---|---|
| `Editor/FrutigirGirlHumanoid.cs` | Builds the **humanoid** avatar (`Generated/FrutigirGirlAvatar.asset`) for the 3ds Max Biped rig: an explicit Biped → Mecanim bone map and a straightened T-pose. |
| `Editor/PlayerAnimationLibrary.cs` | Picks the clips: locomotion rings, idles, sits, relaxing, jump, and the clip pair for every `PlayerAnimationTrigger`. It also writes the catalog. |
| `Editor/PlayerAnimatorBuilder.cs` | **Tower of Babel/Player/Animations/Build player animator**. It rebuilds the avatar, measures the clips on the avatar, generates `Generated/FrutigirGirl.controller` and writes the calibration into the prefab's `PlayerVisuals`. |
| `Editor/HumanoidPose.cs` | Edit Mode posing for humanoid clips (`SampleAnimation` ignores muscle curves). Previews and tests use it. |
| `Editor/AnimationPreviewSheet.cs` | Contact sheets of clips, written to `_Screenshots-and-previews-to-delete/animations/`. |
| `Scripts/Player/PlayerVisuals.cs` | Runtime driver: locomotion blend, actions, idle moves, relaxing, sitting, jump, and hand-lift IK. |
| `Scripts/Player/PlayerAnimationTrigger.cs` | The replicated trigger byte. Bit 7 means mirrored (left-handed). |
| `Scripts/Player/PlayerWorkAnimations.cs` | Picks the build, gather, mining and process animation from the target. Also holds the dance list. |
| `Scripts/Player/PlayerToolHolder.cs` | Shows the hammer or pickaxe in the hand while an action needs it (see [Held tools](#held-tools)). |
| `Editor/ToolAuthoring.cs` | **Tower of Babel/Player/Tools/Install hammer and pickaxe**: tool materials, model import, and the tools on the avatar. |

`FrutigirGirlBuilder.Build` (the full character rebuild) and `BenchAuthoring.BuildSitting` both finish by calling
`PlayerAnimatorBuilder.BuildAll`. Re-run the menu item after changing clips in the library.

## Locomotion

`Locomotion` is a 2D freeform directional blend tree on `MoveX` / `MoveZ`, the avatar's own velocity in metres per second
in its local frame. Because the velocity is the avatar's own position change, remote players blend correctly with no
extra network data. The tree is built from three rings around an idle centre:

| Ring | Clips | Speed (measured) |
|---|---|---:|
| Walk | `Walk01_Forward/Backward`, `StrafeWalk01_*` (sides and diagonals) | 2.16 m/s |
| Run | `Run01_Forward/Backward`, `StrafeRun01_*` | 4.32 m/s |
| Sprint | `Sprint01_Forward/ForwardLeft/ForwardRight` | 6.47 m/s |

Ring speeds come from the `[RM]` root-motion twin of each clip, scaled by the avatar's `humanScale` (0.928) and the
prefab scale (1.2). Each clip sits at its own measured speed, so the feet do not slide. The strafe clips are used for the
sides and diagonals because they keep the torso facing forward. Above the sprint ring, `MoveSpeedScale` speeds the
whole tree up.

Regular movement goes at 4.32 m/s and plays the run clips at their natural pace. Sprint (Shift) **toggles** running on
and off. Running moves forward at 6.47 m/s on the sprint clips, also at their natural pace. Sideways and backward
movement stays at 4.32 m/s, because the pack's sprint clips only face forward. `PlayerAnimatorBuilder` writes
`PlayerController.walkSpeed` and `sprintSpeed` from the measured run and sprint speeds, so no clip ever plays faster than
it was animated. The walk clips play while speeding up, slowing down, and when an analog stick is only partly pushed.
Holding Sprint still speeds up god-mode flight.

## Work animations

All work actions loop until the interaction ends. Build, gather and mining clips are mirrored when the target is more
than 0.15 m to the player's left (`PlayerWorkAnimations.IsOnLeft`).

Rock nodes (`Stone`, `IronStone`; `PlayerWorkAnimations.IsRock`) are **mined** with the pickaxe (triggers
`MineGround`–`MineHead`, 24–27, still in the gather range so they report the `Gather` state). Every other node is
picked by hand.

**Reach bands** use the target's height above the player's feet (`ClassifyReach`):

| Band | Height | Build (target: top of the current stage mesh) | Gather (target: the resource's feedback point) | Mine (rock nodes) |
|---|---|---|---|---|
| Ground | < 0.30 m | `HammeringGround01_R` (kneeling) | `Gathering03` (kneeling pick) | `Mining01 - Loop Ground` (two-handed) |
| Knee | 0.30 – 0.80 m | `HammeringGround01_R`, hands lifted 0.25 m | `Gathering02` (squatting pick) | `MiningOneHand01_R - Ground` |
| Chest | 0.80 – 1.45 m | `HammeringTable01_R`, hands lifted 0.10 m | `Gathering01` (standing pick) | `MiningOneHand01_R - Wall` |
| Head | ≥ 1.45 m | `HammeringWall01_R`, hands lifted 0.25 m | `Gathering01`, hands lifted 0.30 m | `Mining01 - Loop Wall` (two-handed), hands lifted 0.15 m |

The hand lift is applied with IK (`PlayerAnimationTriggers.HandLift`), so local and remote avatars match.

**Process animations** depend on the machine's `ProcessorMachineAnimation.ProcessKind`:

| Kind | Machines | Animation |
|---|---|---|
| Crush | Stone Processor | Feeding the hopper: `Carry01_PickUp01` (lift a stone from the pile) then `Carry01_Drop01` (heave it in), cycled |
| Melt | Glass Furnace | Opening (working a heavy door) |
| Mill | River Mill | Farming with a plow (pushing a bar) |
| Press | Water Press | Skinning at a table (pressing down) |
| Spin | Wind Condenser (Silk Turbine) | Fishing pull-out (reeling) |
| Grow | Grass Planter | Watering |
| Smelt | Iron Smelter | Hammering at an anvil, hammer in hand |

An action whose `ActionClips` has a `Then` clip holds a two-clip cycle (`<Trigger>` ↔ `<Trigger>_Then`) instead of
looping one clip; the crusher uses it.

## Held tools

`PlayerToolHolder` (on the avatar, next to `PlayerVisuals`) shows the **hammer** for every build action and for
forging at the Iron Smelter's anvil (`ProcessSmelt`), and the **pickaxe** for every mining action, and hides both otherwise (`PlayerAnimationTriggers.ToolFor`). It reads
`PlayerVisuals.CurrentAction`, so remote avatars show the same tool from the replicated trigger.

The tools are children of the avatar root, not of a hand bone. Each `LateUpdate` (after animation and IK) the held one
is posed from the hand: the handle runs along the knuckle line from little finger to index finger (head on the thumb
side), the striking end faces the way the knuckles point from the wrist, and the grip sits 2.2 cm into the palm. The
same rule works for the left hand, so mirrored actions hold the tool in the left hand.

The models are lofted in Blender by `Tools/BuildingAero/build_tools.py` (run with
`blender_socket_client.py build_tools.py` against the Blender MCP add-on); it exports
`Assets/_Project/Models/Tools/Hammer.fbx` and `Pickaxe.fbx` and renders review images to
`_Screenshots-and-previews-to-delete/Tools/<round>/`. Tool space: origin at the grip, Unity +Y up the handle, +Z the
striking direction. After re-exporting, run **Tower of Babel/Player/Tools/Install hammer and pickaxe**.
`FrutigirGirlBuilder` re-attaches the tools whenever it rebuilds the avatar. `AnimationPreviewSheet.Render` takes a
`HeldTool` to draw a tool in the hand.

## Fishing

Fishing actions (`FishCast`, `FishFight`, `FishLand`, `FishReel`, ids 60–69, state `Fish`) are played by
`PlayerVisuals.PlayFishing` and cancel on movement. `ToolFor` returns `None` for them: the rod, line, bobber and fish
are drawn by `FishingPresenter` from the fishing broadcasts, with the rod posed by the same fist rule as the tools
(`FishingPresenter.PoseRod`). The rod, bait and fish models carry their own legacy clips. See
[Fishing](../Fishing/FISHING.md).

## Idle, relaxing and sitting

These run on each client from the replicated `Idle` state. They are not sent over the network.

- **Idle moves**: every 9–18 s of standing still, one of four moves plays, never the same one twice in a row:
  a look-around (`Idle01_Break01`), or a shift into `Idle02`, `Idle03` or `Idle04` that is held twice and then shifts back.
- **Relaxing**: after 45 s idle the player sits on the ground (`SitGround01`). After 150 s she lies down for a nap
  (`SleepGround01`). Any movement or action stands her up.
- **Bench seats** use `SitMedium01` (Begin, then Loop). `Measure` picks the seat clip whose hips are closest to
  `BenchAuthoring.SitHipHeight` (0.59 m). `PlayerVisuals.seatedOffset` (0, 0, 0.32) slides the avatar back so its hips
  rest on the deck.
- **Jump**: `Jump01 - Begin` → `Fall01` → `Jump01 - Land`. Walking off a ledge goes straight to `Fall01`.

## Dances (emote wheel)

`PlayerDances.All` sets the wheel order. Each dance is a different step clip from `Social/Dance/Steps`.

| Wheel name | Trigger | Clip |
|---|---|---|
| Groove Bounce | `DanceGrooveBounce` | `Dance01` |
| Knee Pop | `DanceKneePop` | `Dance02` |
| Disco Point | `DanceDiscoPoint` | `Dance04` |
| Island Sway | `DanceIslandSway` | `Dance05` |
| Sky Wave | `DanceSkyWave` | `Dance07` |
| Sprinkler | `DanceSprinkler` | `Dance08` |
| Spin Step | `DanceSpinStep` | `Dance10` |
| Whirlwind | `DanceWhirlwind` | `Dance14` |
| High Kick | `DanceHighKick` | `Dance16` |
| Airplane Glide | `DanceAirplaneGlide` | `Dance17` |

## Adding an animation

1. Find the clip in [ANIMATION_CATALOG.md](ANIMATION_CATALOG.md) and add a trigger to `PlayerAnimationTrigger`.
   Keep existing byte values, because they are replicated.
2. Map the trigger to its clips in `PlayerAnimationLibrary.Actions`, and give it a category in `PlayerAnimationTriggers`.
3. Run **Tower of Babel/Player/Animations/Build player animator**, then **Write animation catalog**.
4. Extend `PlayerAnimationEditModeTests`.
