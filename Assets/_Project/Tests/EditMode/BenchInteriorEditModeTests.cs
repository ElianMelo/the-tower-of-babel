using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TowerOfBabel.Buildings;
using TowerOfBabel.Players;
using TowerOfBabel.Resources;
using TowerOfBabel.Resources.Interaction;
using TowerOfBabel.World.Chunks;
using TowerOfBabel.World.Tower;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TowerOfBabel.World.Tests
{
    /// <summary>
    /// Viewing benches furnish the aquarium floor's walkways in the interior phase. Each builds in ten steps; once
    /// complete, players can sit on its three seats, which locks walking, holds the sitting pose (replicated as
    /// <see cref="PlayerAnimationState.Sit"/>) and stands them up in front of the seat again.
    /// </summary>
    public sealed class BenchInteriorEditModeTests
    {
        private const string PrefabPath = "Assets/_Project/Prefabs/Buildings/Interior_Bench.prefab";
        private const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player/Player.prefab";
        private const string AvatarPrefabPath = "Assets/_Project/Prefabs/Player/FrutigirGirl.prefab";
        private const string ControllerPath = "Assets/_Project/Models/FrutigirGirl/Generated/FrutigirGirl.controller";
        private const string ScenePath = "Assets/_Project/Scenes/Tower.unity";
        // Mirrors BenchAuthoring (an Editor assembly the tests cannot reference) and build_bench.py.
        private const float SeatTop = .5f, SeatFront = .26f, SeatedRootHeight = 1.09f;
        private static readonly Vector3 Away = new(0, 5000, 0);

        private readonly List<Object> made = new();
        private Scene previewScene;

        private static GameObject Prefab => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
            if (previewScene.IsValid()) EditorSceneManager.ClosePreviewScene(previewScene);
        }

        private GameObject Spawn(GameObject prefab, Vector3 position)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.position = position;
            made.Add(go);
            return go;
        }

        private (Building building, Bench bench) SpawnBench(byte stage, Vector3? position = null)
        {
            var go = Spawn(Prefab, position ?? Away);
            var building = go.GetComponent<Building>();
            building.ApplyStageImmediately(stage);
            return (building, go.GetComponentInChildren<Bench>(true));
        }

        private (PlayerSeating seating, PlayerControlStateMachine machine, CharacterController controller) SpawnPlayer(Vector3 position)
        {
            var go = new GameObject("Bench test player");
            made.Add(go);
            go.transform.position = position;
            var controller = go.AddComponent<CharacterController>();
            var machine = go.AddComponent<PlayerControlStateMachine>();
            machine.SetConnected(true);
            return (go.AddComponent<PlayerSeating>(), machine, controller);
        }

        [Test]
        public void Bench_IsAnAppendedInteriorType()
        {
            Assert.That((int)TowerAssetType.Bench, Is.EqualTo(24), "Appended, so cached and saved values never shift.");
            Assert.That(TowerAssetType.Bench.Phase(), Is.EqualTo(TowerConstructionPhase.Interior));
            Assert.That(TowerAssetType.Bench.IsInterior(), Is.True);
            Assert.That(TowerAssetType.Bench.IsFishTank(), Is.False);
            Assert.That(TowerAssetTypeExtensions.InteriorTypes.Except(TowerAssetTypeExtensions.StatueTypes).Last(), Is.EqualTo(TowerAssetType.Bench), "Statues come after the bench.");
            Assert.That(TowerAssetTypeExtensions.GatedTypes, Does.Contain(TowerAssetType.Bench));
            var set = new TowerAssetPrefabSet();
            var model = new GameObject("Bench model");
            made.Add(model);
            set.SetPrefab(TowerAssetType.Bench, model);
            Assert.That(set.GetPrefab(TowerAssetType.Bench), Is.SameAs(model));
            Assert.That(set.GetPrefab(TowerAssetType.FishTankStadium), Is.Null);
        }

        [Test]
        public void Prefab_BuildsInTenStepsOnTheAquariaMaterial()
        {
            var prefab = Prefab;
            Assert.That(prefab, Is.Not.Null, "Run Tower of Babel/Interior/Apply first-floor benches.");
            Assert.That(prefab.GetComponent<TowerAsset>().AssetType, Is.EqualTo(TowerAssetType.Bench));
            var building = prefab.GetComponent<Building>();
            Assert.That(building.ResourceType, Is.EqualTo(ResourceType.ProcessedStone));
            Assert.That(building.ResourceCostPerStage, Is.EqualTo(1));
            var meshes = Enumerable.Range(0, Building.StageCount).Select(s => building.GetStageMesh((byte)s)).ToArray();
            Assert.That(meshes, Has.All.Not.Null);
            Assert.That(meshes.Distinct().Count(), Is.EqualTo(Building.StageCount), "Every step adds something.");
            for (int s = 2; s < meshes.Length; s++)
                Assert.That(meshes[s].vertexCount, Is.GreaterThan(meshes[s - 1].vertexCount), $"Step {s} builds on step {s - 1}.");
            var done = meshes[ChunkAssetData.CompletedStage].bounds;
            Assert.That(done.min.y, Is.EqualTo(0).Within(.01f), "Stands on the deck.");
            Assert.That(done.max.y, Is.InRange(.85f, 1f), "Backrest top under a metre.");
            Assert.That(done.size.x, Is.InRange(2.3f, 2.5f));
            Assert.That(done.center.z, Is.LessThan(0f), "The backrest is behind the seat: the bench faces +Z.");
            Assert.That(prefab.GetComponent<MeshRenderer>().sharedMaterial.name, Is.EqualTo("FishTank_Body"),
                "Shares the aquaria's palette material, so it draws through the far GPU path with them.");
            Assert.That(prefab.GetComponent<BoxCollider>(), Is.Not.Null);
        }

        [Test]
        public void BackrestBand_StandsClearOfTheBackrestFace()
        {
            // build_bench.py: the backrest's front face is at z = -.24 - (y - .5) * tan 12 deg, and its azure band
            // runs from y = .82 to .845 and x = -1.1 to 1.1. Its vertices are only at its rounded ends, inside the
            // outer posts and their bolts (x = 1.12); the backrest's own outline is out at x = 1.18.
            var mesh = Prefab.GetComponent<Building>().GetStageMesh(ChunkAssetData.CompletedStage);
            float Offset(Vector3 v) => v.z - (-.24f - (v.y - .5f) * Mathf.Tan(12f * Mathf.Deg2Rad));
            var band = mesh.vertices.Where(v => Mathf.Abs(v.x) > 1f && Mathf.Abs(v.x) < 1.105f && v.y > .815f && v.y < .85f && Offset(v) > -.02f)
                .Select(Offset).ToArray();
            Assert.That(band, Is.Not.Empty);
            Assert.That(band.Max(), Is.GreaterThan(.01f), "The band stands a centimetre proud; a 6 mm band flickered against the backrest.");
            Assert.That(band.Min(), Is.LessThan(-.002f), "The band is sunk into the backrest, so no face of it lies flush on the backrest's.");
        }

        [Test]
        public void SeatPrompt_ReplacesTheBuildPromptOnlyOnceComplete()
        {
            var (building, bench) = SpawnBench(ChunkAssetData.CompletedStage - 1);
            Assert.That(bench, Is.Not.Null);
            Assert.That(bench.gameObject, Is.Not.SameAs(building.gameObject), "The sit prompt lives on its own child.");
            Assert.That(bench.SeatCount, Is.EqualTo(3));
            Assert.That(bench.SeatCollider.enabled, Is.False);
            Assert.That(bench.IsComplete, Is.False);
            Assert.That(bench.CanInteract, Is.False);
            Physics.SyncTransforms();
            Ray ray = new(Away + new Vector3(0, .7f, 3f), Vector3.back);
            Assert.That(Physics.Raycast(ray, out var hit, 5f), Is.True);
            Assert.That(hit.collider.GetComponentInParent<IInteractable>(), Is.SameAs(building), "Under construction the crosshair finds the build prompt.");

            building.ApplyStageImmediately(ChunkAssetData.CompletedStage);
            Assert.That(bench.SeatCollider.enabled, Is.True);
            Assert.That(bench.IsComplete, Is.True);
            Assert.That(bench.CanInteract, Is.True);
            Assert.That(bench.ShouldShowInteraction, Is.True);
            Assert.That(bench.PromptText, Does.Contain("sit"));
            Assert.That(bench.DetailText, Is.EqualTo("3 of 3 seats free"));
            Physics.SyncTransforms();
            Assert.That(Physics.Raycast(ray, out hit, 5f), Is.True);
            Assert.That(hit.collider.GetComponentInParent<IInteractable>(), Is.SameAs(bench), "Complete, the crosshair finds the seat.");

            building.ApplyStageImmediately(3);
            Assert.That(bench.SeatCollider.enabled, Is.False, "A rolled-back bench closes its seats.");
        }

        [Test]
        public void SeatAnchors_FaceTheFrontAtStandingRootHeight()
        {
            var (_, bench) = SpawnBench(ChunkAssetData.CompletedStage);
            var xs = new List<float>();
            for (int i = 0; i < bench.SeatCount; i++)
            {
                Transform seat = bench.GetSeat(i);
                Vector3 local = seat.position - Away;
                Assert.That(local.y, Is.EqualTo(SeatedRootHeight).Within(.001f), "A sitter's feet stay on the deck.");
                Assert.That(local.z, Is.InRange(-.2f, SeatFront - .2f), "Hips over the cushion, knees past its front.");
                Assert.That(Vector3.Dot(seat.forward, Vector3.forward), Is.GreaterThan(.999f));
                Vector3 stand = bench.StandPoint(i) - Away;
                Assert.That(stand.y, Is.EqualTo(SeatedRootHeight).Within(.001f));
                Assert.That(stand.z, Is.GreaterThan(.7f), "Stands up clear of the seat.");
                xs.Add(local.x);
            }
            xs.Sort();
            Assert.That(xs[1] - xs[0], Is.GreaterThan(.65f), "Room for three.");
            Assert.That(xs[2] - xs[1], Is.GreaterThan(.65f));
        }

        [Test]
        public void Players_SitOnFreeSeatsAndStandUpInFront()
        {
            var (_, bench) = SpawnBench(ChunkAssetData.CompletedStage);
            var right = SpawnPlayer(Away + new Vector3(1.5f, 1.09f, 1.5f));
            Assert.That(right.seating.TrySit(bench), Is.True);
            Assert.That(right.seating.IsSeated, Is.True);
            Transform seat = bench.GetSeat(right.seating.SeatIndex);
            Assert.That(seat.position.x - Away.x, Is.GreaterThan(.5f), "Takes the free seat nearest to them.");
            Assert.That(Vector3.Distance(right.seating.transform.position, seat.position), Is.LessThan(.001f));
            Assert.That(right.controller.enabled, Is.False, "The character controller is off while seated.");
            Assert.That(right.machine.CurrentState, Is.EqualTo(PlayerControlState.Seated));
            Assert.That(right.machine.CanMove, Is.False);
            Assert.That(right.machine.CanLook, Is.True, "The camera stays free.");
            Assert.That(right.machine.BeginInteraction(), Is.False, "Nothing else starts while seated.");
            Assert.That(right.seating.BlocksInteraction, Is.True);
            Assert.That(right.seating.TrySit(bench), Is.False, "Already seated.");
            Assert.That(bench.DetailText, Is.EqualTo("2 of 3 seats free"));

            var second = SpawnPlayer(Away + new Vector3(1.5f, 1.09f, 1.5f));
            var third = SpawnPlayer(Away + new Vector3(-1.5f, 1.09f, 1.5f));
            Assert.That(second.seating.TrySit(bench), Is.True);
            Assert.That(third.seating.TrySit(bench), Is.True);
            var taken = new[] { right.seating.SeatIndex, second.seating.SeatIndex, third.seating.SeatIndex };
            Assert.That(taken.Distinct().Count(), Is.EqualTo(3), "Nobody sits on anybody.");
            Assert.That(bench.CanInteract, Is.False, "Every seat is taken.");
            Assert.That(bench.PromptText, Is.EqualTo("Every seat is taken"));
            var fourth = SpawnPlayer(Away + new Vector3(0, 1.09f, 2f));
            Assert.That(fourth.seating.TrySit(bench), Is.False);
            Assert.That(fourth.machine.CurrentState, Is.EqualTo(PlayerControlState.Moving));

            int index = right.seating.SeatIndex;
            right.seating.StandUp();
            Assert.That(right.seating.IsSeated, Is.False);
            Assert.That(Vector3.Distance(right.seating.transform.position, bench.StandPoint(index)), Is.LessThan(.001f));
            Assert.That(right.controller.enabled, Is.True);
            Assert.That(right.machine.CurrentState, Is.EqualTo(PlayerControlState.Moving));
            Assert.That(right.machine.CanMove, Is.True);
            Assert.That(bench.IsSeatOccupied(index), Is.False, "The seat is free again.");
            Assert.That(fourth.seating.TrySit(bench), Is.True);
            Assert.That(fourth.seating.SeatIndex, Is.EqualTo(index));
        }

        [Test]
        public void UnfinishedBenches_CannotBeSatOn()
        {
            var (building, bench) = SpawnBench(ChunkAssetData.CompletedStage - 1);
            var player = SpawnPlayer(Away + new Vector3(0, 1.09f, 1.5f));
            Assert.That(player.seating.TrySit(bench), Is.False);
            building.ApplyStageImmediately(ChunkAssetData.CompletedStage);
            Assert.That(player.seating.TrySit(bench), Is.True);
            building.ApplyStageImmediately(5);
            Assert.That(bench.IsComplete, Is.False, "A rollback leaves the seat unsupported; the sitter stands on their next update.");
        }

        [Test]
        public void MovingJumpingOrInteracting_StandsUp()
        {
            Assert.That(PlayerSeating.WantsToStand(Vector2.zero, false, false), Is.False);
            Assert.That(PlayerSeating.WantsToStand(new Vector2(.05f, .05f), false, false), Is.False, "Stick drift keeps you seated.");
            Assert.That(PlayerSeating.WantsToStand(Vector2.up, false, false), Is.True);
            Assert.That(PlayerSeating.WantsToStand(Vector2.zero, true, false), Is.True);
            Assert.That(PlayerSeating.WantsToStand(Vector2.zero, false, true), Is.True);
        }

        [Test]
        public void SittingPose_IsHeldAndReplicated()
        {
            var go = new GameObject("Sitting visuals");
            made.Add(go);
            var visuals = go.AddComponent<PlayerVisuals>();
            visuals.SetSitting(true);
            Assert.That(visuals.IsSitting, Is.True);
            Assert.That(visuals.CurrentAnimationState, Is.EqualTo(PlayerAnimationState.Sit));
            visuals.SetMovement(false, false, true);
            Assert.That(visuals.CurrentAnimationState, Is.EqualTo(PlayerAnimationState.Sit), "Locked locomotion does not override the pose.");
            visuals.CancelAnimation();
            Assert.That(visuals.CurrentAnimationState, Is.EqualTo(PlayerAnimationState.Sit));
            visuals.SetSitting(false);
            Assert.That(visuals.CurrentAnimationState, Is.EqualTo(PlayerAnimationState.Idle));

            var remote = new GameObject("Remote sitter");
            made.Add(remote);
            var remoteVisuals = remote.AddComponent<PlayerVisuals>();
            remoteVisuals.ApplyNetworkAnimation(PlayerAnimationState.Sit, PlayerAnimationTrigger.None, 1);
            Assert.That(remoteVisuals.IsSitting, Is.True);
            Assert.That(remoteVisuals.CurrentAnimationState, Is.EqualTo(PlayerAnimationState.Sit));
            remoteVisuals.ApplyNetworkAnimation(PlayerAnimationState.Walk, PlayerAnimationTrigger.None, 1);
            Assert.That(remoteVisuals.IsSitting, Is.False);
            remoteVisuals.ApplyNetworkAnimation(PlayerAnimationState.Sit, PlayerAnimationTrigger.None, 1);
            remoteVisuals.ResetNetworkAnimation();
            Assert.That(remoteVisuals.IsSitting, Is.False);
            Assert.That((byte)PlayerAnimationState.Sit, Is.EqualTo(9), "Appended to the replicated states.");
        }

        /// <summary>Poses a humanoid avatar with <paramref name="clip"/> (SampleAnimation ignores muscle curves).</summary>
        private static void SampleHumanoid(Animator animator, AnimationClip clip, float time)
        {
            var graph = UnityEngine.Playables.PlayableGraph.Create("SitTest");
            try
            {
                graph.SetTimeUpdateMode(UnityEngine.Playables.DirectorUpdateMode.Manual);
                var output = UnityEngine.Animations.AnimationPlayableOutput.Create(graph, "Pose", animator);
                var playable = UnityEngine.Animations.AnimationClipPlayable.Create(graph, clip);
                playable.SetApplyFootIK(true);
                UnityEngine.Playables.PlayableExtensions.SetTime(playable, time);
                UnityEngine.Playables.PlayableExtensions.SetTime(playable, time);
                UnityEngine.Playables.PlayableOutputExtensions.SetSourcePlayable(output, playable);
                graph.Evaluate();
            }
            finally { graph.Destroy(); }
        }

        private static AnimatorState SitState =>
            AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath).layers[0].stateMachine.states.Select(s => s.state).Single(s => s.name == "Sit");

        [Test]
        public void SitClip_SeatsTheAvatarOnTheCushionWithFeetOnTheDeck()
        {
            var clip = (AnimationClip)SitState.motion;
            Assert.That(clip.isLooping, Is.True);
            Assert.That(AssetDatabase.GetAssetPath(clip), Does.Contain("Misc/Sit/"), "The pack's seated clip.");
            previewScene = EditorSceneManager.NewPreviewScene();
            var avatar = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath), previewScene);
            made.Add(avatar);
            var animator = avatar.GetComponent<Animator>();
            animator.runtimeAnimatorController = null;
            animator.Rebind();
            Vector3 Bone(HumanBodyBones b) => animator.GetBoneTransform(b).position;
            // Placed as PlayerSeating places it: the player root on the seat anchor, the avatar 1.09 m below and pushed
            // back by PlayerVisuals' seated offset so the hips rest on the cushion.
            var seat = new Vector3(0, SeatedRootHeight, -.05f);
            Vector3 offset = avatar.GetComponent<PlayerVisuals>().SeatedOffset;
            avatar.transform.SetPositionAndRotation(seat - Vector3.up * SeatedRootHeight + offset, Quaternion.identity);
            foreach (float time in new[] { 0f, clip.length * .5f })
            {
                SampleHumanoid(animator, clip, time);
                float hips = (Bone(HumanBodyBones.LeftUpperLeg).y + Bone(HumanBodyBones.RightUpperLeg).y) / 2;
                Assert.That(hips, Is.InRange(SeatTop + .05f, SeatTop + .14f), "The hips rest on the cushion.");
                Assert.That(Bone(HumanBodyBones.LeftUpperLeg).z, Is.EqualTo(seat.z - .03f).Within(.04f), "Hips over the seat anchor.");
                foreach (var (knee, foot, hand) in new[]
                         {
                             (HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftHand),
                             (HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightHand)
                         })
                {
                    Assert.That(Bone(knee).z, Is.GreaterThan(SeatFront), "Knees reach past the seat's front edge.");
                    Assert.That(Mathf.Abs(Bone(knee).y - hips), Is.LessThan(.1f), "Thighs lie level on the seat.");
                    Assert.That(Bone(foot).y, Is.InRange(.05f, .2f), "Feet on the deck.");
                    Assert.That(Bone(foot).z, Is.GreaterThan(SeatFront - .05f), "Feet at the bench's front, not inside it.");
                    Assert.That(Bone(hand).y, Is.InRange(hips - .05f, hips + .25f), "Hands rest at seat height.");
                }
                Assert.That(Bone(HumanBodyBones.Head).y, Is.InRange(1f, 1.3f), "Seated head height.");
            }
        }

        [Test]
        public void AvatarAnimator_SitsDownFromAnyStateWhileSitting()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            Assert.That(controller.parameters.Single(p => p.name == "Sitting").type, Is.EqualTo(AnimatorControllerParameterType.Bool));
            Assert.That(controller.parameters.Single(p => p.name == "SitDown").type, Is.EqualTo(AnimatorControllerParameterType.Trigger));
            var machine = controller.layers[0].stateMachine;
            var sit = SitState;
            var sitDown = machine.states.Select(s => s.state).Single(s => s.name == "SitDown");
            var enter = machine.anyStateTransitions.Single(t => t.destinationState == sitDown);
            Assert.That(enter.conditions.Select(c => (c.parameter, c.mode)),
                Is.EquivalentTo(new[] { ("SitDown", AnimatorConditionMode.If), ("Sitting", AnimatorConditionMode.If) }));
            Assert.That(enter.canTransitionToSelf, Is.False);
            Assert.That(sitDown.transitions.Any(t => t.destinationState == sit && t.hasExitTime), Is.True, "Settles into the seated loop.");
            foreach (var state in new[] { sitDown, sit })
            {
                var leave = state.transitions.Single(t => t.destinationState.name == "Idle");
                Assert.That(leave.conditions.Single().parameter, Is.EqualTo("Sitting"));
                Assert.That(leave.conditions.Single().mode, Is.EqualTo(AnimatorConditionMode.IfNot));
            }
            Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath).GetComponent<PlayerSeating>(), Is.Not.Null);
        }

        [Test]
        public void Placements_FurnishTheWalkwaysFacingTheTanks()
        {
            const float wall = 93, tile = 3.9f;
            var tanks = TowerGenerator.FishTankPlacements(Vector2.zero, wall, tile, .2f, 7);
            var benches = TowerGenerator.BenchPlacements(Vector2.zero, wall, tile, .2f, tanks);
            Assert.That(benches.Count, Is.EqualTo(80), "Twenty benches in each quarter, none lost to the river or the tanks.");
            Assert.That(benches, Is.EqualTo(TowerGenerator.BenchPlacements(Vector2.zero, wall, tile, .2f, tanks)));
            var tankSamples = tanks.SelectMany(t => TowerGenerator.FishTankFootprint(t.type)
                .Select(p => t.position + t.rotation * new Vector3(p.x, 0, p.y))).Select(v => new Vector2(v.x, v.z)).ToArray();
            var footprints = new List<Vector2[]>();
            int backToBack = 0;
            foreach (var (position, rotation) in benches)
            {
                Assert.That(position.y, Is.EqualTo(.2f));
                Vector3 front = rotation * Vector3.forward;
                Vector2 flat = new(position.x, position.z), forward = new(front.x, front.z);
                Assert.That(Mathf.Abs(Vector2.Dot(forward, flat.normalized)), Is.GreaterThan(.999f), "Faces straight across the walkway.");
                var samples = TowerGenerator.BenchFootprint()
                    .Select(p => position + rotation * new Vector3(p.x, 0, p.y)).Select(v => new Vector2(v.x, v.z)).ToArray();
                foreach (var s in samples)
                {
                    Assert.That(GlassWaterFloorLayout.IsChannel(s, wall, tile), Is.False, $"Bench at {flat} touches the river.");
                    Assert.That(tankSamples.Min(t => Vector2.Distance(t, s)), Is.GreaterThanOrEqualTo(TowerGenerator.BenchTankClearance - 1e-3f));
                }
                // Something to watch: a tank's footprint ahead of the bench, within a few metres.
                bool watching = tankSamples.Any(t =>
                {
                    Vector2 d = t - flat;
                    return d.magnitude < 8f && Vector2.Dot(d.normalized, forward) > .75f;
                });
                Assert.That(watching, Is.True, $"The bench at {flat} faces a tank.");
                if (benches.Any(o => o.position != position && Vector3.Distance(o.position, position) < 1f &&
                                     Vector3.Dot(o.rotation * Vector3.forward, front) < -.99f)) backToBack++;
                footprints.Add(samples);
            }
            Assert.That(backToBack, Is.EqualTo(64), "Back-to-back pairs where the walkway is wide.");
            for (int i = 0; i < footprints.Count; i++)
                for (int j = i + 1; j < footprints.Count; j++)
                    Assert.That(footprints[i].Min(a => footprints[j].Min(b => Vector2.Distance(a, b))), Is.GreaterThan(.05f), "Benches never overlap; back-to-back pairs keep a gap between their backrests.");
        }

        [Test]
        public void TowerScene_FurnishesTheFirstFloorWithBenches()
        {
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var chunks = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ChunkManager>(true)).Single();
                var generator = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<TowerGenerator>(true)).Single();
                Assert.That(generator.GetModelPrefab(TowerAssetType.Bench), Is.SameAs(Prefab));
                Assert.That(chunks.AssetPrefabs.GetPrefab(TowerAssetType.Bench), Is.SameAs(Prefab));
                var benches = chunks.CachedChunks.SelectMany(c => c.Assets.Where(a => a.AssetType == TowerAssetType.Bench).Select(a => (c.Key, a))).ToArray();
                Assert.That(benches.Length, Is.EqualTo(80));
                Assert.That(benches.All(b => b.Key.FloorIndex == 0), Is.True, "Only the aquarium floor has benches so far.");
                Assert.That(benches.Select(b => b.a.Position), Is.EquivalentTo(generator.BuildInteriorBenches().Select(b => b.Position)));
                Assert.That(chunks.CachedChunks.Sum(c => c.Assets.Count(a => a.AssetType.IsFishTank())), Is.EqualTo(92), "The tanks are kept.");
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }
    }
}
