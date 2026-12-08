using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TowerOfBabel.Buildings;
using TowerOfBabel.Players;
using TowerOfBabel.Resources.Interaction;
using TowerOfBabel.World.Chunks;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using ProcessKind = TowerOfBabel.Resources.Interaction.ProcessorMachineAnimation.ProcessKind;

namespace TowerOfBabel.Resources.Tests
{
    /// <summary>
    /// The FrutigirGirl animation set from the Kevin Iglesias Human Animations pack: directional locomotion, work
    /// animations picked by reach height, side and machine, idle life, and the ten emote-wheel dances.
    /// </summary>
    public sealed class PlayerAnimationEditModeTests
    {
        private const string ControllerPath = "Assets/_Project/Models/FrutigirGirl/Generated/FrutigirGirl.controller";
        private const string AvatarPrefabPath = "Assets/_Project/Prefabs/Player/FrutigirGirl.prefab";
        private const string PackRoot = "Assets/Kevin Iglesias/Human Animations/Animations/Female/";

        private readonly List<Object> made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
        }

        private T Make<T>(T o) where T : Object { made.Add(o); return o; }

        private static AnimatorController Controller => AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        private static AnimatorState State(string name) =>
            Controller.layers[0].stateMachine.states.Select(s => s.state).SingleOrDefault(s => s.name == name);
        private static string ClipPath(Motion motion) => AssetDatabase.GetAssetPath(motion).Replace(PackRoot, "");

        // ------------------------------------------------------------------ selection

        [Test]
        public void ClassifyReach_SplitsHeightsIntoGroundKneeChestHead()
        {
            Assert.That(PlayerWorkAnimations.ClassifyReach(-.2f), Is.EqualTo(ReachHeight.Ground));
            Assert.That(PlayerWorkAnimations.ClassifyReach(.29f), Is.EqualTo(ReachHeight.Ground));
            Assert.That(PlayerWorkAnimations.ClassifyReach(.3f), Is.EqualTo(ReachHeight.Knee));
            Assert.That(PlayerWorkAnimations.ClassifyReach(.79f), Is.EqualTo(ReachHeight.Knee));
            Assert.That(PlayerWorkAnimations.ClassifyReach(.8f), Is.EqualTo(ReachHeight.Chest));
            Assert.That(PlayerWorkAnimations.ClassifyReach(1.44f), Is.EqualTo(ReachHeight.Chest));
            Assert.That(PlayerWorkAnimations.ClassifyReach(1.45f), Is.EqualTo(ReachHeight.Head));
            Assert.That(PlayerWorkAnimations.ClassifyReach(12f), Is.EqualTo(ReachHeight.Head));
        }

        [Test]
        public void BuildAndGather_MapEveryReachAndMirrorForTheLeftHand()
        {
            var builds = new[] { PlayerAnimationTrigger.BuildGround, PlayerAnimationTrigger.BuildKnee, PlayerAnimationTrigger.BuildChest, PlayerAnimationTrigger.BuildHead };
            var gathers = new[] { PlayerAnimationTrigger.GatherGround, PlayerAnimationTrigger.GatherKnee, PlayerAnimationTrigger.GatherChest, PlayerAnimationTrigger.GatherHead };
            for (int i = 0; i < 4; i++)
            {
                var reach = (ReachHeight)i;
                Assert.That(PlayerWorkAnimations.Build(reach), Is.EqualTo(builds[i]));
                Assert.That(PlayerWorkAnimations.Gather(reach), Is.EqualTo(gathers[i]));
                var left = PlayerWorkAnimations.Build(reach, true);
                Assert.That(PlayerAnimationTriggers.IsMirrored(left), Is.True);
                Assert.That(PlayerAnimationTriggers.WithoutMirror(left), Is.EqualTo(builds[i]));
                Assert.That(PlayerAnimationTriggers.IsWork(left), Is.True, "Mirrored work actions are still work.");
                Assert.That(PlayerAnimationTriggers.StateFor(left), Is.EqualTo(PlayerAnimationState.Build));
                Assert.That(PlayerAnimationTriggers.StateFor(PlayerWorkAnimations.Gather(reach, true)), Is.EqualTo(PlayerAnimationState.Gather));
            }
            Assert.That(PlayerAnimationTriggers.Mirrored(PlayerAnimationTrigger.ProcessMill), Is.EqualTo(PlayerAnimationTrigger.ProcessMill), "Machines are not mirrored.");
            Assert.That(PlayerAnimationTriggers.Mirrored(PlayerAnimationTrigger.DanceSkyWave), Is.EqualTo(PlayerAnimationTrigger.DanceSkyWave));
        }

        [Test]
        public void IsOnLeft_UsesTheActorsFacingWithADeadZone()
        {
            var actor = Make(new GameObject("Actor")).transform;
            actor.rotation = Quaternion.Euler(0, 90, 0); // Facing +X, so +Z is on the left.
            Assert.That(PlayerWorkAnimations.IsOnLeft(actor, new Vector3(1, 0, .5f)), Is.True);
            Assert.That(PlayerWorkAnimations.IsOnLeft(actor, new Vector3(1, 0, -.5f)), Is.False);
            Assert.That(PlayerWorkAnimations.IsOnLeft(actor, new Vector3(1, 0, .1f)), Is.False, "Straight ahead stays right-handed.");
        }

        [Test]
        public void Process_GivesEveryMachineKindItsOwnAnimation()
        {
            var kinds = (ProcessKind[])System.Enum.GetValues(typeof(ProcessKind));
            var triggers = kinds.Select(PlayerWorkAnimations.Process).ToArray();
            Assert.That(triggers, Is.Unique);
            foreach (var trigger in triggers)
            {
                Assert.That(System.Enum.IsDefined(typeof(PlayerAnimationTrigger), trigger), Is.True, trigger.ToString());
                Assert.That(PlayerAnimationTriggers.StateFor(trigger), Is.EqualTo(PlayerAnimationState.Process));
            }
            Assert.That(PlayerWorkAnimations.Process(ProcessKind.Smelt), Is.EqualTo(PlayerAnimationTrigger.ProcessSmelt));
        }

        [TestCase("StoneProcessor", PlayerAnimationTrigger.ProcessCrush)]
        [TestCase("GlassFurnace", PlayerAnimationTrigger.ProcessMelt)]
        [TestCase("RiverMill", PlayerAnimationTrigger.ProcessMill)]
        [TestCase("WaterPress", PlayerAnimationTrigger.ProcessPress)]
        [TestCase("WindCondenser", PlayerAnimationTrigger.ProcessSpin)]
        [TestCase("GrassPlanter", PlayerAnimationTrigger.ProcessGrow)]
        [TestCase("IronSmelter", PlayerAnimationTrigger.ProcessSmelt)]
        public void Processor_PicksTheAnimationForItsMachine(string prefab, PlayerAnimationTrigger expected)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/Processor/{prefab}.prefab");
            Assert.That(source, Is.Not.Null, prefab);
            var processor = source.GetComponentInChildren<ResourceProcessor>(true);
            Assert.That(processor, Is.Not.Null);
            Assert.That(((IInteractionAnimation)processor).SelectInteractionAnimation(null, Vector3.zero), Is.EqualTo(expected));
        }

        [TestCase("Stone", PlayerAnimationTrigger.MineGround)]
        [TestCase("IronStone", PlayerAnimationTrigger.MineGround)]
        [TestCase("Sand", PlayerAnimationTrigger.GatherGround)]
        [TestCase("Grass", PlayerAnimationTrigger.GatherGround)]
        public void Resource_MinesRockAndPicksOtherNodesByHeightAndSide(string prefab, PlayerAnimationTrigger ground)
        {
            var node = Make((GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/Resources/{prefab}.prefab")));
            var resource = node.GetComponentInChildren<Resource>(true);
            var actor = Make(new GameObject("Actor")).transform;
            Vector3 target = resource.FeedbackPosition;
            actor.position = target - Vector3.forward * 1.2f;
            IInteractionAnimation select = resource;
            PlayerAnimationTrigger Band(int reach) => (PlayerAnimationTrigger)((byte)ground + reach);
            Assert.That(select.SelectInteractionAnimation(actor, target - Vector3.up * .1f), Is.EqualTo(Band(0)));
            Assert.That(select.SelectInteractionAnimation(actor, target - Vector3.up * .5f), Is.EqualTo(Band(1)));
            Assert.That(select.SelectInteractionAnimation(actor, target - Vector3.up * 1.1f), Is.EqualTo(Band(2)));
            Assert.That(select.SelectInteractionAnimation(actor, target - Vector3.up * 1.7f), Is.EqualTo(Band(3)));
            actor.position = target - Vector3.forward * 1.2f + Vector3.right;
            Assert.That(select.SelectInteractionAnimation(actor, target - Vector3.up * 1.1f),
                Is.EqualTo(PlayerAnimationTriggers.Mirrored(Band(2))), "A node on the left uses the left hand.");
            bool rock = PlayerWorkAnimations.IsRock(resource.Definition.ResourceType);
            Assert.That(rock, Is.EqualTo(ground == PlayerAnimationTrigger.MineGround));
            Assert.That(PlayerAnimationTriggers.ToolFor(select.SelectInteractionAnimation(actor, target)),
                Is.EqualTo(rock ? HeldTool.Pickaxe : HeldTool.None), "Rock is mined with the pickaxe; other nodes by hand.");
        }

        [Test]
        public void Mine_MapsEveryReachIsGatheringAndMirrors()
        {
            var mines = new[] { PlayerAnimationTrigger.MineGround, PlayerAnimationTrigger.MineKnee, PlayerAnimationTrigger.MineChest, PlayerAnimationTrigger.MineHead };
            for (int i = 0; i < 4; i++)
            {
                var reach = (ReachHeight)i;
                Assert.That(PlayerWorkAnimations.Mine(reach), Is.EqualTo(mines[i]));
                Assert.That(PlayerAnimationTriggers.IsMining(mines[i]), Is.True);
                Assert.That(PlayerAnimationTriggers.IsWork(mines[i]), Is.True);
                Assert.That(PlayerAnimationTriggers.StateFor(mines[i]), Is.EqualTo(PlayerAnimationState.Gather));
                var left = PlayerWorkAnimations.Mine(reach, true);
                Assert.That(PlayerAnimationTriggers.IsMirrored(left) && PlayerAnimationTriggers.IsMining(left), Is.True);
                Assert.That(PlayerAnimationTriggers.IsMining(PlayerWorkAnimations.Gather(reach)), Is.False);
            }
        }

        [Test]
        public void ToolFor_HammerForBuildingAndTheAnvilPickaxeForMiningOtherwiseNone()
        {
            foreach (var trigger in System.Enum.GetValues(typeof(PlayerAnimationTrigger)).Cast<PlayerAnimationTrigger>())
            {
                var category = PlayerAnimationTriggers.Category(trigger);
                var expected = category == PlayerAnimationCategory.Build || trigger == PlayerAnimationTrigger.ProcessSmelt ? HeldTool.Hammer
                    : PlayerAnimationTriggers.IsMining(trigger) ? HeldTool.Pickaxe : HeldTool.None;
                Assert.That(PlayerAnimationTriggers.ToolFor(trigger), Is.EqualTo(expected), trigger.ToString());
                Assert.That(PlayerAnimationTriggers.ToolFor(PlayerAnimationTriggers.Mirrored(trigger)), Is.EqualTo(expected), "Mirrored " + trigger);
            }
            Assert.That(PlayerAnimationTriggers.ToolFor(PlayerAnimationTrigger.ProcessCrush), Is.EqualTo(HeldTool.None), "The crusher is fed by hand.");
            Assert.That(PlayerAnimationTriggers.ToolFor(PlayerWorkAnimations.Process(ProcessKind.Smelt)), Is.EqualTo(HeldTool.Hammer), "The smelter forges on the anvil with the hammer.");
        }

        [Test]
        public void Building_HammersAtTheTopOfWhatIsBuiltSoFar()
        {
            var bench = Make((GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Buildings/Interior_Bench.prefab")));
            var building = bench.GetComponent<Building>();
            var actor = Make(new GameObject("Actor")).transform;
            actor.position = new Vector3(0, 0, -1.5f);
            float lastTop = float.MinValue;
            foreach (byte stage in new byte[] { 2, 5, ChunkAssetData.CompletedStage })
            {
                building.ApplyStageImmediately(stage);
                Vector3 top = building.ConstructionWorkPoint;
                Assert.That(top.y, Is.GreaterThanOrEqualTo(lastTop - 1e-4f), $"Stage {stage} builds upward.");
                lastTop = top.y;
                var mesh = bench.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(top.y, Is.EqualTo(bench.transform.TransformPoint(mesh.bounds.max).y).Within(1e-3f));
            }
            IInteractionAnimation select = building;
            Assert.That(select.SelectInteractionAnimation(actor, Vector3.zero),
                Is.EqualTo(PlayerWorkAnimations.Build(PlayerWorkAnimations.ClassifyReach(lastTop))));
            Assert.That(select.SelectInteractionAnimation(actor, Vector3.up * (lastTop - 1.6f)), Is.EqualTo(PlayerAnimationTrigger.BuildHead));
            Assert.That(select.SelectInteractionAnimation(actor, Vector3.up * (lastTop - .05f)), Is.EqualTo(PlayerAnimationTrigger.BuildGround));
        }

        [Test]
        public void HandLift_RaisesOnlyTheBandsNoClipStrikesExactly()
        {
            Assert.That(PlayerAnimationTriggers.HandLift(PlayerAnimationTrigger.BuildGround), Is.Zero);
            Assert.That(PlayerAnimationTriggers.HandLift(PlayerAnimationTrigger.BuildKnee), Is.GreaterThan(0f));
            Assert.That(PlayerAnimationTriggers.HandLift(PlayerAnimationTriggers.Mirrored(PlayerAnimationTrigger.BuildHead)), Is.GreaterThan(0f));
            Assert.That(PlayerAnimationTriggers.HandLift(PlayerAnimationTrigger.GatherHead), Is.GreaterThan(0f));
            Assert.That(PlayerAnimationTriggers.HandLift(PlayerAnimationTrigger.DanceHighKick), Is.Zero);
        }

        // ------------------------------------------------------------------ dances

        [Test]
        public void EmoteWheel_HasTenDifferentNamedDances()
        {
            var dances = PlayerDances.All;
            Assert.That(dances.Count, Is.EqualTo(10));
            Assert.That(dances.Select(d => d.Trigger), Is.Unique);
            Assert.That(dances.Select(d => d.Name), Is.Unique);
            foreach (var dance in dances)
            {
                Assert.That(PlayerAnimationTriggers.IsDance(dance.Trigger), Is.True, dance.Name);
                Assert.That(PlayerVisuals.IsEmote(dance.Trigger), Is.True);
                Assert.That(string.IsNullOrWhiteSpace(dance.Name), Is.False);
            }
            var defined = System.Enum.GetValues(typeof(PlayerAnimationTrigger)).Cast<PlayerAnimationTrigger>().Where(PlayerAnimationTriggers.IsDance);
            Assert.That(dances.Select(d => d.Trigger), Is.EquivalentTo(defined), "Every dance is on the wheel.");

            var clips = dances.Select(d => State(d.Trigger.ToString())?.motion).ToArray();
            Assert.That(clips, Has.None.Null);
            Assert.That(clips.Select(AssetDatabase.GetAssetPath), Is.Unique, "Each dance plays its own clip.");
            Assert.That(clips.Select(ClipPath), Has.All.StartsWith("Social/Dance/Steps/"));
        }

        // ------------------------------------------------------------------ controller and avatar

        [Test]
        public void Avatar_IsHumanoidOnEveryPlayerPrefab()
        {
            foreach (string path in new[] { AvatarPrefabPath, "Assets/_Project/Prefabs/Player/Player.prefab", "Assets/_Project/Prefabs/Player/RemotePlayer.prefab" })
            {
                var animator = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<PlayerVisuals>(true).GetComponent<Animator>();
                Assert.That(animator.avatar.isValid && animator.avatar.isHuman, Is.True, path);
                Assert.That(animator.runtimeAnimatorController, Is.SameAs(Controller), path);
                Assert.That(animator.applyRootMotion, Is.False);
            }
        }

        [Test]
        public void Controller_HasEveryParameterPlayerVisualsDrives()
        {
            var parameters = Controller.parameters.ToDictionary(p => p.name, p => p.type);
            var expected = new (string, AnimatorControllerParameterType)[]
            {
                (PlayerVisuals.WalkingParameter, AnimatorControllerParameterType.Bool), (PlayerVisuals.RunningParameter, AnimatorControllerParameterType.Bool),
                (PlayerVisuals.SittingParameter, AnimatorControllerParameterType.Bool), (PlayerVisuals.SitDownParameter, AnimatorControllerParameterType.Trigger),
                (PlayerVisuals.GroundedParameter, AnimatorControllerParameterType.Bool), (PlayerVisuals.MoveXParameter, AnimatorControllerParameterType.Float),
                (PlayerVisuals.MoveZParameter, AnimatorControllerParameterType.Float), (PlayerVisuals.MoveSpeedScaleParameter, AnimatorControllerParameterType.Float),
                (PlayerVisuals.MirrorParameter, AnimatorControllerParameterType.Bool), (PlayerVisuals.ActionIdParameter, AnimatorControllerParameterType.Int),
                (PlayerVisuals.ActionParameter, AnimatorControllerParameterType.Trigger), (PlayerVisuals.CancelParameter, AnimatorControllerParameterType.Trigger),
                (PlayerVisuals.JumpParameter, AnimatorControllerParameterType.Trigger), (PlayerVisuals.IdleBreakParameter, AnimatorControllerParameterType.Trigger),
                (PlayerVisuals.IdleVariantParameter, AnimatorControllerParameterType.Int), (PlayerVisuals.RelaxParameter, AnimatorControllerParameterType.Int)
            };
            foreach (var (name, type) in expected)
                Assert.That(parameters.TryGetValue(name, out var actual) && actual == type, Is.True, $"{name} ({type})");
            Assert.That(Controller.parameters.Single(p => p.name == PlayerVisuals.GroundedParameter).defaultBool, Is.True);
        }

        [Test]
        public void Locomotion_BlendsWalkRunAndSprintInEveryDirectionWithStrafes()
        {
            var tree = (BlendTree)State("Locomotion").motion;
            Assert.That(tree.blendType, Is.EqualTo(BlendTreeType.FreeformDirectional2D));
            Assert.That(tree.blendParameter, Is.EqualTo(PlayerVisuals.MoveXParameter));
            Assert.That(tree.blendParameterY, Is.EqualTo(PlayerVisuals.MoveZParameter));
            Assert.That(State("Locomotion").speedParameterActive && State("Locomotion").speedParameter == PlayerVisuals.MoveSpeedScaleParameter, Is.True);
            var children = tree.children;
            string ClipAt(Vector2 direction, float minSpeed, float maxSpeed) => children
                .Where(c => c.position.magnitude >= minSpeed && c.position.magnitude <= maxSpeed && Vector2.Angle(c.position, direction) < 1f)
                .Select(c => c.motion.name).Single();
            Assert.That(children.Count(c => c.position == Vector2.zero), Is.EqualTo(1), "Idle in the centre.");
            Assert.That(ClipAt(Vector2.up, 2f, 2.4f), Does.Contain("Walk01_Forward"));
            Assert.That(ClipAt(Vector2.left, 2f, 2.4f), Does.Contain("StrafeWalk01_Left"));
            Assert.That(ClipAt(new Vector2(1, -1), 2f, 2.4f), Does.Contain("StrafeWalk01_BackwardRight"));
            Assert.That(ClipAt(Vector2.down, 4f, 4.6f), Does.Contain("Run01_Backward"));
            Assert.That(ClipAt(Vector2.right, 4f, 4.6f), Does.Contain("StrafeRun01_Right"));
            Assert.That(ClipAt(new Vector2(-1, 1), 4f, 4.6f), Does.Contain("StrafeRun01_ForwardLeft"));
            Assert.That(ClipAt(Vector2.up, 6f, 7f), Does.Contain("Sprint01_Forward"));
            Assert.That(children.Count(c => c.position.magnitude > 2f && c.position.magnitude < 2.4f), Is.EqualTo(8), "Eight walk directions.");
            Assert.That(children.Count(c => c.position.magnitude > 4f && c.position.magnitude < 4.6f), Is.EqualTo(8), "Eight run directions.");

            var visuals = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath).GetComponent<PlayerVisuals>();
            Assert.That(visuals.FastestBlendSpeed, Is.EqualTo(children.Max(c => c.position.magnitude)).Within(.01f), "Speed-up starts past the sprint ring.");
        }

        [Test]
        public void PlayerSpeeds_MatchTheRunAndSprintClipsNaturalPace()
        {
            var tree = (BlendTree)State("Locomotion").motion;
            float Ring(string clip) => tree.children.Single(c => c.motion.name.EndsWith(clip)).position.magnitude;
            var controller = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Player/Player.prefab").GetComponent<PlayerController>());
            float walk = controller.FindProperty("walkSpeed").floatValue, run = controller.FindProperty("sprintSpeed").floatValue;
            Assert.That(walk, Is.EqualTo(Ring("@Run01_Forward")).Within(.02f), "Regular movement plays the run clips at their own pace.");
            Assert.That(run, Is.EqualTo(Ring("@Sprint01_Forward")).Within(.02f), "Toggled running plays the sprint clips at their own pace.");
            var visuals = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath).GetComponent<PlayerVisuals>();
            Assert.That(visuals.FastestBlendSpeed, Is.GreaterThanOrEqualTo(run - .02f), "Top speed never plays a clip faster than animated.");
            Assert.That(controller.FindProperty("crouchSpeed").floatValue, Is.LessThan(walk));
        }

        [Test]
        public void Actions_EveryWorkAndDanceTriggerHasAnAnimatorState()
        {
            var machine = Controller.layers[0].stateMachine;
            var actions = System.Enum.GetValues(typeof(PlayerAnimationTrigger)).Cast<PlayerAnimationTrigger>()
                .Where(t => PlayerAnimationTriggers.IsWork(t) || PlayerAnimationTriggers.IsDance(t)).ToArray();
            Assert.That(actions.Length, Is.EqualTo(4 + 4 + 4 + 7 + 10));
            foreach (var trigger in actions)
            {
                var enter = machine.anyStateTransitions.Where(t => t.conditions.Any(c =>
                    c.parameter == PlayerVisuals.ActionIdParameter && c.mode == AnimatorConditionMode.Equals && (int)c.threshold == (byte)trigger)).ToArray();
                Assert.That(enter.Length, Is.EqualTo(1), trigger.ToString());
                Assert.That(enter[0].conditions.Any(c => c.parameter == PlayerVisuals.ActionParameter), Is.True);
                Assert.That(enter[0].canTransitionToSelf, Is.False);
                var loop = State(trigger.ToString());
                Assert.That(loop, Is.Not.Null, trigger.ToString());
                Assert.That(enter[0].destinationState == loop || enter[0].destinationState.transitions.Any(t => t.destinationState == loop), Is.True, $"{trigger} reaches its loop.");
                bool mirrors = PlayerAnimationTriggers.Category(trigger) is PlayerAnimationCategory.Build or PlayerAnimationCategory.Gather;
                Assert.That(loop.mirrorParameterActive, Is.EqualTo(mirrors), trigger.ToString());
                if (mirrors) Assert.That(loop.mirrorParameter, Is.EqualTo(PlayerVisuals.MirrorParameter));
            }
            Assert.That(ClipPath(State("BuildGround").motion), Does.Contain("HammeringGround"));
            Assert.That(ClipPath(State("BuildChest").motion), Does.Contain("HammeringTable"));
            Assert.That(ClipPath(State("BuildHead").motion), Does.Contain("HammeringWall"));
            Assert.That(ClipPath(State("GatherGround").motion), Does.Contain("Gathering03"));
            Assert.That(ClipPath(State("GatherKnee").motion), Does.Contain("Gathering02"));
            Assert.That(ClipPath(State("GatherChest").motion), Does.Contain("Gathering01"));
            Assert.That(ClipPath(State("MineGround").motion), Does.Contain("Mining01 - Loop Ground"));
            Assert.That(ClipPath(State("MineKnee").motion), Does.Contain("MiningOneHand01_R - Ground"));
            Assert.That(ClipPath(State("MineChest").motion), Does.Contain("MiningOneHand01_R - Wall"));
            Assert.That(ClipPath(State("MineHead").motion), Does.Contain("Mining01 - Loop Wall"));
            var processClips = actions.Where(t => PlayerAnimationTriggers.Category(t) == PlayerAnimationCategory.Process)
                .Select(t => AssetDatabase.GetAssetPath(State(t.ToString()).motion));
            Assert.That(processClips, Is.Unique, "Each machine has its own motion.");
            Assert.That(processClips, Has.None.Contain("/Mining/"), "Pickaxe swings belong to rock nodes, not to machines.");

            var cancel = machine.anyStateTransitions.Single(t => t.conditions.Any(c => c.parameter == PlayerVisuals.CancelParameter));
            Assert.That(cancel.destinationState.name, Is.EqualTo("Idle"));
            Assert.That(cancel.conditions.Any(c => c.parameter == PlayerVisuals.SittingParameter && c.mode == AnimatorConditionMode.IfNot), Is.True,
                "Cancelling never knocks a seated player out of the pose.");
        }

        [Test]
        public void Crusher_LiftsAStoneAndHeavesItInOverAndOver()
        {
            var lift = State("ProcessCrush"); var heave = State("ProcessCrush_Then");
            Assert.That(ClipPath(lift.motion), Does.Contain("Work/Carry/HumanF@Carry01_PickUp01"));
            Assert.That(ClipPath(heave.motion), Does.Contain("Work/Carry/HumanF@Carry01_Drop01"));
            Assert.That(lift.transitions.Any(t => t.destinationState == heave && t.hasExitTime), Is.True, "Lift, then heave.");
            Assert.That(heave.transitions.Any(t => t.destinationState == lift && t.hasExitTime), Is.True, "Heave, then lift the next stone.");
            Assert.That(lift.transitions.Any(t => t.destinationState == lift), Is.False);
            Assert.That(lift.mirrorParameterActive || heave.mirrorParameterActive, Is.False, "Machines are not mirrored.");
        }

        [Test]
        public void IdleLife_HasFourIdleMovesAndGroundRelaxing()
        {
            var machine = Controller.layers[0].stateMachine;
            var idle = State("Idle");
            Assert.That(machine.defaultState, Is.SameAs(idle));
            for (int variant = 1; variant <= PlayerVisuals.IdleVariantCount; variant++)
            {
                var start = idle.transitions.Where(t => t.conditions.Any(c => c.parameter == PlayerVisuals.IdleVariantParameter && (int)c.threshold == variant)).ToArray();
                Assert.That(start.Length, Is.EqualTo(1), $"Idle move {variant}");
                Assert.That(start[0].conditions.Any(c => c.parameter == PlayerVisuals.IdleBreakParameter), Is.True);
                Assert.That(ClipPath(start[0].destinationState.motion), Does.StartWith("Idles/"));
            }
            foreach (var name in new[] { "RelaxSitDown", "RelaxSitting", "RelaxStandUp", "RelaxLieDown", "RelaxNapping", "RelaxGetUp" })
                Assert.That(State(name)?.motion, Is.Not.Null, name);
            Assert.That(ClipPath(State("RelaxSitting").motion), Does.Contain("SitGround01"));
            Assert.That(ClipPath(State("RelaxNapping").motion), Does.Contain("SleepGround01"));
            Assert.That(ClipPath(State("Fall").motion), Does.Contain("Fall01"));
        }

        [Test]
        public void TickIdle_PlaysVariedIdleMovesThenSitsThenNapsAndMovingResetsIt()
        {
            var visuals = Make(new GameObject("Idle visuals")).AddComponent<PlayerVisuals>();
            visuals.SetMovement(false, false, true);
            var variants = new List<int>();
            for (int second = 0; second < 44; second++)
            {
                int before = visuals.IdleBreaksPlayed;
                visuals.TickIdle(1f);
                if (visuals.IdleBreaksPlayed != before) variants.Add(visuals.LastIdleVariant);
            }
            Assert.That(variants.Count, Is.InRange(2, 6), "An idle move every 9-18 s.");
            Assert.That(variants, Has.All.InRange(1, PlayerVisuals.IdleVariantCount));
            for (int i = 1; i < variants.Count; i++) Assert.That(variants[i], Is.Not.EqualTo(variants[i - 1]), "Never the same move twice in a row.");
            Assert.That(visuals.RelaxStage, Is.Zero);

            visuals.TickIdle(2f);
            Assert.That(visuals.RelaxStage, Is.EqualTo(1), "Sits on the ground after 45 s.");
            int breaks = visuals.IdleBreaksPlayed;
            visuals.TickIdle(60f);
            Assert.That(visuals.IdleBreaksPlayed, Is.EqualTo(breaks), "No idle moves while relaxing.");
            visuals.TickIdle(50f);
            Assert.That(visuals.RelaxStage, Is.EqualTo(2), "Lies down after 150 s.");

            visuals.SetMovement(true, false, true);
            visuals.TickIdle(.1f);
            Assert.That(visuals.RelaxStage, Is.Zero, "Moving stands her up.");
            visuals.SetMovement(false, false, true);
            visuals.TickIdle(1f);
            Assert.That(visuals.RelaxStage, Is.Zero, "The relax timer starts over.");

            visuals.PlayEmote(PlayerAnimationTrigger.DanceSpinStep);
            visuals.TickIdle(500f);
            Assert.That(visuals.RelaxStage, Is.Zero, "Dancing is not idling.");
        }

        [Test]
        public void Fishing_EveryTriggerHasAnAnimatorStateAndReplicates()
        {
            var fishing = System.Enum.GetValues(typeof(PlayerAnimationTrigger)).Cast<PlayerAnimationTrigger>()
                .Where(PlayerAnimationTriggers.IsFishing).ToArray();
            Assert.That(fishing, Is.EquivalentTo(new[] { PlayerAnimationTrigger.FishCast, PlayerAnimationTrigger.FishFight, PlayerAnimationTrigger.FishLand, PlayerAnimationTrigger.FishReel }));
            var machine = Controller.layers[0].stateMachine;
            foreach (var trigger in fishing)
            {
                Assert.That(PlayerAnimationTriggers.StateFor(trigger), Is.EqualTo(PlayerAnimationState.Fish));
                Assert.That(PlayerAnimationTriggers.ToolFor(trigger), Is.EqualTo(HeldTool.None), "The fishing presenter holds the rod.");
                Assert.That(PlayerAnimationTriggers.IsCancelableByMovement(trigger), Is.True);
                var enter = machine.anyStateTransitions.Where(t => t.conditions.Any(c =>
                    c.parameter == PlayerVisuals.ActionIdParameter && c.mode == AnimatorConditionMode.Equals && (int)c.threshold == (byte)trigger)).ToArray();
                Assert.That(enter.Length, Is.EqualTo(1), trigger.ToString());
                Assert.That(State(trigger.ToString()), Is.Not.Null, trigger.ToString());
            }
            Assert.That(ClipPath(State("FishCast").motion), Does.Contain("Fishing01 - Loop"));
            Assert.That(ClipPath(State("FishFight").motion), Does.Contain("FishingFighting01"));
            Assert.That(ClipPath(State("FishLand").motion), Does.Contain("Carry01_Idle01"));
            Assert.That(ClipPath(State("FishReel").motion), Does.Contain("FishingPullOut02 - Loop"));

            var local = Make(new GameObject("Local")).AddComponent<PlayerVisuals>();
            local.PlayFishing(PlayerAnimationTrigger.FishCast);
            Assert.That(local.CurrentAnimationState, Is.EqualTo(PlayerAnimationState.Fish));
            var remote = Make(new GameObject("Remote")).AddComponent<PlayerVisuals>();
            remote.ApplyNetworkAnimation(local.CurrentAnimationState, local.LatestTrigger, local.TriggerSequence);
            Assert.That(remote.CurrentAction, Is.EqualTo(PlayerAnimationTrigger.FishCast));
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("is not a fishing animation"));
            local.PlayFishing(PlayerAnimationTrigger.GatherKnee);
        }

        [Test]
        public void WorkAndDances_ReplicateWithTheirMirrorFlag()
        {
            var local = Make(new GameObject("Local")).AddComponent<PlayerVisuals>();
            var mirrored = PlayerAnimationTriggers.Mirrored(PlayerAnimationTrigger.BuildHead);
            local.PlayWork(mirrored);
            Assert.That(local.CurrentAnimationState, Is.EqualTo(PlayerAnimationState.Build));
            Assert.That(local.LatestTrigger, Is.EqualTo(mirrored));

            var remote = Make(new GameObject("Remote")).AddComponent<PlayerVisuals>();
            remote.ApplyNetworkAnimation(local.CurrentAnimationState, local.LatestTrigger, local.TriggerSequence);
            Assert.That(remote.CurrentAction, Is.EqualTo(mirrored));
            Assert.That(remote.CurrentAnimationState, Is.EqualTo(PlayerAnimationState.Build));

            remote.ApplyNetworkAnimation(PlayerAnimationState.Gather, PlayerAnimationTrigger.DanceKneePop, local.TriggerSequence + 1);
            Assert.That(remote.CurrentAction, Is.EqualTo(mirrored), "A trigger that disagrees with the replicated state is ignored.");

            remote.ApplyNetworkAnimation(PlayerAnimationState.Dance, PlayerAnimationTrigger.DanceKneePop, local.TriggerSequence + 2);
            Assert.That(remote.CurrentAction, Is.EqualTo(PlayerAnimationTrigger.DanceKneePop));

            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("is not an emote animation"));
            local.PlayEmote(PlayerAnimationTrigger.GatherKnee);
            Assert.That(local.CurrentAnimationState, Is.EqualTo(PlayerAnimationState.Build), "Work is not an emote.");
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("is not a work animation"));
            local.PlayWork(PlayerAnimationTrigger.DanceKneePop);
            Assert.That(local.CurrentAction, Is.EqualTo(mirrored), "A dance is not work.");
        }
    }
}
