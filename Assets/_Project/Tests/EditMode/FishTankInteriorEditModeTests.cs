using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TowerOfBabel.Buildings;
using TowerOfBabel.Cheats;
using TowerOfBabel.Networking.Buildings;
using TowerOfBabel.World.Chunks;
using TowerOfBabel.World.Tower;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TowerOfBabel.World.Tests
{
    /// <summary>
    /// The interior phase follows the structure and the detail. The first floor's interior is an aquarium garden of
    /// six floor-to-ceiling tank shapes: steps 1-5 build a tank and steps 6-10 stock it with fish.
    /// </summary>
    public sealed class FishTankInteriorEditModeTests
    {
        private static readonly ChunkKey Ground = new(0, 0, 0);
        // Sorted by type inside the chunk: Floor 0, Pillar 1, Vine 2, FishTankColumn 3.
        private const int FloorIndex = 0, PillarIndex = 1, VineIndex = 2, TankIndex = 3;
        private const string ScenePath = "Assets/_Project/Scenes/Tower.unity";
        // Mirrors FishTankAuthoring (an Editor assembly the tests cannot reference) and build_fish_tank.py.
        private const float Ceiling = 5.74f, FirstFloorDeckUnderside = 5.95f - .2f;
        private static string PrefabPath(TowerAssetType type) =>
            $"Assets/_Project/Prefabs/Buildings/Interior_FishTank_{type.ToString().Substring("FishTank".Length)}.prefab";
        private static GameObject Prefab(TowerAssetType type) => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(type));
        private static IEnumerable<TowerAssetType> Shapes => TowerAssetTypeExtensions.FishTankTypes;

        private GameObject root;
        private ChunkManager manager;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Interior phase test");
            root.SetActive(false);
            manager = root.AddComponent<ChunkManager>();
            var tower = new GameObject("Authoring");
            tower.transform.SetParent(root.transform);
            AddAsset(tower.transform, Vector3.zero, TowerAssetType.Floor);
            AddAsset(tower.transform, new Vector3(1, 0, 0), TowerAssetType.Pillar);
            AddAsset(tower.transform, new Vector3(2, .5f, 0), TowerAssetType.Vine0);
            AddAsset(tower.transform, new Vector3(4, .2f, 2), TowerAssetType.FishTankColumn);
            AddAsset(tower.transform, new Vector3(0, 6, 0), TowerAssetType.Floor);
            Field("towerRoot").SetValue(manager, tower);
            manager.CacheChunks();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(root);

        [Test]
        public void FishTankShapes_AreAppendedInteriorTypes()
        {
            Assert.That(Shapes.Select(t => (int)t), Is.EqualTo(new[] { 18, 19, 20, 21, 22, 23 }), "Appended, so cached and saved values never shift.");
            Assert.That(TowerAssetTypeExtensions.FishTankCount, Is.EqualTo(6));
            Assert.That((byte)TowerConstructionPhase.Interior, Is.EqualTo(2));
            Assert.That(TowerAssetTypeExtensions.PhaseCount, Is.EqualTo(3));
            Assert.That(TowerAssetTypeExtensions.InteriorTypes, Is.EqualTo(Shapes.Append(TowerAssetType.Bench).Concat(TowerAssetTypeExtensions.StatueTypes)), "The viewing bench follows the tanks, then the statues.");
            Assert.That(TowerAssetTypeExtensions.GatedTypes,
                Is.EqualTo(TowerAssetTypeExtensions.DetailTypes.Concat(TowerAssetTypeExtensions.InteriorTypes)));
            Assert.That(TowerAssetType.Pillar.IsGated(), Is.False);
            Assert.That(TowerAssetType.LavaLamp.IsFishTank(), Is.False);
            var set = new TowerAssetPrefabSet();
            var models = Shapes.Select(t => new GameObject(t.ToString())).ToArray();
            try
            {
                foreach (var type in Shapes)
                {
                    Assert.That(type.Phase(), Is.EqualTo(TowerConstructionPhase.Interior));
                    Assert.That(type.IsDetail(), Is.False); Assert.That(type.IsGated(), Is.True);
                    Assert.That(type.FishTankIndex(), Is.EqualTo((int)type - 18));
                    set.SetPrefab(type, models[type.FishTankIndex()]);
                }
                foreach (var type in Shapes) Assert.That(set.GetPrefab(type), Is.SameAs(models[type.FishTankIndex()]));
            }
            finally { foreach (var m in models) Object.DestroyImmediate(m); }
        }

        [Test]
        public void Interior_UnlocksAfterStructureAndDetail_AndTheNextFloorAfterTheInterior()
        {
            var detail = new List<int>(); var interior = new List<int>();
            manager.DetailReleaseChanged += detail.Add; manager.InteriorReleaseChanged += interior.Add;
            Assert.That(manager.GetFloorPhase(0), Is.EqualTo(TowerConstructionPhase.Structure));
            Assert.That(manager.CanConstructAsset(Ground, TankIndex), Is.False);

            manager.SetAssetStage(Ground, FloorIndex, 10);
            manager.SetAssetStage(Ground, PillarIndex, 10);
            Assert.That(manager.GetFloorPhase(0), Is.EqualTo(TowerConstructionPhase.Detail));
            Assert.That(manager.CanConstructAsset(Ground, VineIndex), Is.True);
            Assert.That(manager.CanConstructAsset(Ground, TankIndex), Is.False, "The interior waits for the detail.");
            Assert.That(manager.TryAdvanceAssetStage(Ground, TankIndex, out _), Is.False);
            Assert.That(detail, Is.EqualTo(new[] { 0 })); Assert.That(interior, Is.Empty);

            manager.SetAssetStage(Ground, VineIndex, 10);
            Assert.That(manager.GetFloorPhase(0), Is.EqualTo(TowerConstructionPhase.Interior));
            Assert.That(manager.IsPhaseComplete(0, TowerConstructionPhase.Detail), Is.True);
            Assert.That(manager.CanConstructAsset(Ground, TankIndex), Is.True);
            Assert.That(interior, Is.EqualTo(new[] { 0 }));
            Assert.That(manager.IsFloorComplete(0), Is.False, "The floor is not done until its interior is.");
            Assert.That(manager.ActiveConstructionFloor, Is.Zero);

            for (int step = 1; step <= 10; step++)
            {
                Assert.That(manager.TryAdvanceAssetStage(Ground, TankIndex, out byte applied), Is.True);
                Assert.That(applied, Is.EqualTo(step));
            }
            Assert.That(manager.IsFloorComplete(0), Is.True);
            Assert.That(manager.ActiveConstructionFloor, Is.EqualTo(1));
        }

        [Test]
        public void StructureRollback_WithdrawsDetailAndInteriorOnce_AndDetailRollbackOnlyTheInterior()
        {
            manager.SetConstructionStage(0, 10);
            var detail = new List<int>(); var interior = new List<int>();
            manager.DetailReleaseChanged += detail.Add; manager.InteriorReleaseChanged += interior.Add;

            manager.SetAssetStage(Ground, VineIndex, 9);
            Assert.That(interior, Is.EqualTo(new[] { 0 })); Assert.That(detail, Is.Empty);
            Assert.That(manager.CanConstructAsset(Ground, TankIndex), Is.False);
            Assert.That(manager.CanConstructAsset(Ground, VineIndex), Is.True);

            manager.SetAssetStage(Ground, PillarIndex, 9);
            Assert.That(detail, Is.EqualTo(new[] { 0 })); Assert.That(interior, Is.EqualTo(new[] { 0 }), "Already withdrawn.");
            manager.SetAssetStage(Ground, PillarIndex, 10);
            manager.SetAssetStage(Ground, VineIndex, 10);
            Assert.That(detail, Is.EqualTo(new[] { 0, 0 })); Assert.That(interior, Is.EqualTo(new[] { 0, 0 }));

            // A whole-floor reset withdraws both phases in one go.
            manager.SetConstructionStage(0, 0);
            Assert.That(detail, Is.EqualTo(new[] { 0, 0, 0 })); Assert.That(interior, Is.EqualTo(new[] { 0, 0, 0 }));
        }

        [Test]
        public void NearPoolAndFarSnapshots_ShowTanksOnlyOnceTheInteriorIsReleased()
        {
            var pool = root.AddComponent<NearTowerAssetPool>();
            root.AddComponent<RecordingFarChunkRenderer>();
            var prefab = new GameObject("Model");
            prefab.transform.SetParent(root.transform);
            prefab.SetActive(false);
            foreach (TowerAssetType type in System.Enum.GetValues(typeof(TowerAssetType)))
                manager.AssetPrefabs.SetPrefab(type, prefab);
            var player = new GameObject("Player");
            player.transform.SetParent(root.transform);
            Field("player").SetValue(manager, player.transform);
            manager.RefreshTowerVisibility();
            bool TankActive() => pool.ActiveAssets.Any(a => a.GetComponent<TowerAsset>().AssetType == TowerAssetType.FishTankColumn);

            Assert.That(TankActive(), Is.False);
            manager.SetAssetStage(Ground, FloorIndex, 10);
            manager.SetAssetStage(Ground, PillarIndex, 10);
            Assert.That(TankActive(), Is.False, "The detail is released, the interior is not.");
            manager.SetAssetStage(Ground, VineIndex, 10);
            Assert.That(TankActive(), Is.True);
            manager.SetAssetStage(Ground, VineIndex, 3);
            Assert.That(TankActive(), Is.False);
        }

        [Test]
        public void FarSnapshots_LeaveOutBuiltTanksUntilTheInteriorIsReleased()
        {
            var far = root.AddComponent<SnapshotRecorder>();
            var player = new GameObject("Far player");
            player.transform.SetParent(root.transform);
            player.transform.position = new Vector3(500, 0, 500);
            Field("player").SetValue(manager, player.transform);
            manager.RefreshTowerVisibility();
            manager.SetAssetStage(Ground, TankIndex, 7);
            manager.SetAssetStage(Ground, FloorIndex, 10);
            manager.SetAssetStage(Ground, PillarIndex, 10);
            Assert.That(far.Last[Ground].Any(a => a.AssetType == TowerAssetType.FishTankColumn), Is.False);
            manager.SetAssetStage(Ground, VineIndex, 10);
            Assert.That(far.Last[Ground].Any(a => a.AssetType == TowerAssetType.FishTankColumn), Is.True);
        }

        [Test]
        public void FloorBuildCheat_BuildsTheInteriorOnlyAfterStructureAndDetail()
        {
            bool Run(CheatCommand command, out string failure)
            {
                if (!FloorBuildCheat.TryResolve(manager, command, out int floor, out failure)) return false;
                manager.SetConstructionStage(floor, ChunkAssetData.CompletedStage, FloorBuildCheat.PhaseOf(command));
                return true;
            }
            byte Stage(int index) { manager.TryGetAsset(Ground, index, out var a); return a.Stage; }

            Assert.That(FloorBuildCheat.IsFloorBuild(CheatCommand.BuildFloorInterior), Is.True);
            Assert.That(FloorBuildCheat.PhaseOf(CheatCommand.BuildFloorInterior), Is.EqualTo(TowerConstructionPhase.Interior));
            Assert.That((int)CheatCommand.BuildFloorInterior, Is.EqualTo(30), "Appended after the existing commands.");

            Assert.That(Run(CheatCommand.BuildFloorInterior, out string failure), Is.False);
            Assert.That(failure, Does.Contain("structure and detail first").And.Contain("Instantly build floor structure"));
            Assert.That(Run(CheatCommand.BuildFloorStructure, out _), Is.True);
            Assert.That(Run(CheatCommand.BuildFloorInterior, out failure), Is.False);
            Assert.That(failure, Does.Contain("Instantly build floor detail"));
            Assert.That(Run(CheatCommand.BuildFloorDetail, out _), Is.True);
            Assert.That(Stage(TankIndex), Is.Zero, "The detail cheat leaves the tanks to build.");
            Assert.That(Run(CheatCommand.BuildFloorDetail, out failure), Is.False);
            Assert.That(failure, Does.Contain("already built - use Instantly build floor interior"));

            Assert.That(Run(CheatCommand.BuildFloorInterior, out _), Is.True);
            Assert.That(Stage(TankIndex), Is.EqualTo(10));
            Assert.That(manager.IsFloorComplete(0), Is.True);
        }

        [Test]
        public void Prefabs_StandFloorToCeiling_BuildInFiveStepsAndStockFishInTheNextFive()
        {
            var footprints = new List<Vector2>();
            foreach (var type in Shapes)
            {
                var prefab = Prefab(type);
                Assert.That(prefab, Is.Not.Null, type.ToString());
                Assert.That(prefab.GetComponent<TowerAsset>().AssetType, Is.EqualTo(type));
                var building = prefab.GetComponent<Building>();
                var tank = prefab.GetComponent<FishTank>();
                Assert.That(building.ResourceType, Is.EqualTo(TowerOfBabel.Resources.ResourceType.Glass));
                Assert.That(building.ResourceCostPerStage, Is.EqualTo(1));
                Assert.That(prefab.GetComponent<MeshRenderer>().sharedMaterials, Has.Length.EqualTo(1), "One palette material, so tanks instance far away.");
                var collider = prefab.GetComponent<Collider>();
                Assert.That(collider, Is.Not.Null);
                float colliderHeight = collider switch
                {
                    CapsuleCollider c => c.height,
                    BoxCollider box => box.size.y,
                    MeshCollider mesh => mesh.sharedMesh.bounds.size.y,
                    _ => 0,
                };
                Assert.That(colliderHeight, Is.EqualTo(Ceiling).Within(.01f), $"{type} blocks the whole floor height.");
                if (type is TowerAssetType.FishTankArcInner or TowerAssetType.FishTankArcOuter)
                    Assert.That(collider, Is.InstanceOf<MeshCollider>(), "A curved wall collides with its own curve, not a box.");

                var near = Enumerable.Range(0, Building.StageCount).Select(s => tank.GetNearStageMesh((byte)s)).ToArray();
                var far = Enumerable.Range(0, Building.StageCount).Select(s => building.GetStageMesh((byte)s)).ToArray();
                Assert.That(near, Has.All.Not.Null); Assert.That(far, Has.All.Not.Null);
                foreach (var mesh in near.Concat(far).Distinct())
                {
                    // Compact stored layout: half-float normals and UVs, no tangents (no normal map), so the mesh files stay small.
                    Assert.That(mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent), Is.False, mesh.name);
                    Assert.That(mesh.GetVertexAttributeFormat(UnityEngine.Rendering.VertexAttribute.Normal),
                        Is.EqualTo(UnityEngine.Rendering.VertexAttributeFormat.Float16), mesh.name);
                    Assert.That(UnityEditor.AssetDatabase.GetAssetPath(mesh), Does.EndWith($"FishTank_{type.ToString().Replace("FishTank", "")}_Meshes.asset"),
                        "Each shape keeps its meshes in its own file.");
                }
                for (int s = 2; s <= FishTank.WaterStage; s++)
                    Assert.That(near[s].vertexCount, Is.GreaterThan(near[s - 1].vertexCount), $"{type} step {s} adds tank parts.");
                for (int s = 0; s < FishTank.WaterStage; s++) Assert.That(far[s], Is.SameAs(near[s]), $"{type} step {s} looks the same far away.");
                Assert.That(far[FishTank.WaterStage].vertexCount, Is.LessThan(near[FishTank.WaterStage].vertexCount),
                    $"{type}: far away the finished tank keeps its frame and sand bed, without the aquascape.");
                for (int s = FishTank.FirstFishStage; s < Building.StageCount; s++)
                {
                    Assert.That(near[s], Is.SameAs(near[FishTank.WaterStage]), "Fish steps keep the finished tank.");
                    Assert.That(far[s], Is.SameAs(far[FishTank.WaterStage]));
                }
                var bounds = near[FishTank.WaterStage].bounds;
                Assert.That(bounds.min.y, Is.EqualTo(0).Within(.01f), $"{type} stands on the deck.");
                Assert.That(bounds.max.y, Is.EqualTo(Ceiling).Within(.01f), $"{type} reaches the deck above.");
                Assert.That(Ceiling, Is.LessThanOrEqualTo(FirstFloorDeckUnderside), "...without poking through it.");
                Assert.That(near[0].bounds.max.y, Is.EqualTo(Ceiling).Within(.05f), "The blueprint's plumb threads run to the ceiling.");
                Assert.That(near[1].bounds.max.y, Is.LessThan(.6f), "Step 1 is only the plinth.");
                footprints.Add(new Vector2(bounds.size.x, bounds.size.z));

                Assert.That(tank.Glass, Is.Not.Null); Assert.That(tank.Water, Is.Not.Null); Assert.That(tank.Bubbles, Is.Not.Null);
                var counts = Enumerable.Range(0, Building.StageCount).Select(s => tank.VisibleFishCount((byte)s)).ToArray();
                Assert.That(counts.Take(FishTank.FirstFishStage), Has.All.EqualTo(0), "No fish until the tank is filled.");
                for (int s = FishTank.FirstFishStage; s < Building.StageCount; s++)
                    Assert.That(counts[s], Is.GreaterThan(counts[s - 1]), $"{type} step {s} adds a school.");
                Assert.That(counts[^1], Is.EqualTo(tank.FishCount));
                Assert.That(tank.FishCount, Is.EqualTo(21 * (type switch
                {
                    TowerAssetType.FishTankArcInner => 2, TowerAssetType.FishTankArcOuter => 3, _ => 1,
                })), "Long arc walls hold a pod of every school per bay.");
                Assert.That(Enumerable.Range(0, tank.FishCount).Select(i => tank.GetFish(i).stage).Distinct().Count(), Is.EqualTo(5));
            }
            for (int i = 0; i < footprints.Count; i++)
                for (int j = i + 1; j < footprints.Count; j++)
                    Assert.That((footprints[i] - footprints[j]).magnitude, Is.GreaterThan(.05f), "Every shape has its own footprint.");
        }

        // Plants per shape, as planted by build_fish_tank.py.
        private static int KelpPlants(TowerAssetType type) => type switch
        {
            TowerAssetType.FishTankColumn => 7, TowerAssetType.FishTankHex => 9, TowerAssetType.FishTankBubbleStack => 3,
            TowerAssetType.FishTankArcInner => 21, TowerAssetType.FishTankArcOuter => 29, _ => 11,
        };

        [Test]
        public void Kelp_IsAnAnimatedForestOfStipesFloatsAndBlades()
        {
            foreach (var type in Shapes)
            {
                var tank = Prefab(type).GetComponent<FishTank>();
                Assert.That(tank.Kelp, Is.Not.Null, type.ToString());
                Assert.That(tank.Kelp.sharedMaterial.shader.name, Is.EqualTo("TowerOfBabel/Interior/Aquarium Kelp"));
                Assert.That(tank.Kelp.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.On), "Kelp shades the sand.");
                var mesh = tank.Kelp.GetComponent<MeshFilter>().sharedMesh;
                foreach (var attribute in new[] { UnityEngine.Rendering.VertexAttribute.Color, UnityEngine.Rendering.VertexAttribute.Tangent,
                             UnityEngine.Rendering.VertexAttribute.TexCoord0, UnityEngine.Rendering.VertexAttribute.TexCoord1 })
                    Assert.That(mesh.HasVertexAttribute(attribute), Is.True, $"{type} kelp carries {attribute} for its shader.");
                Assert.That(mesh.GetVertexAttributeDimension(UnityEngine.Rendering.VertexAttribute.TexCoord1), Is.EqualTo(4));
                var vertices = mesh.vertices;
                Assert.That(vertices.All(v => !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z)), Is.True, $"{type} kelp has no broken vertices.");
                var colors = mesh.colors32; var motion = new List<Vector4>(); mesh.GetUVs(1, motion);
                // Colour R: 0 blade, 128 stipe, 255 gas float.
                Assert.That(colors.Count(c => c.r == 0), Is.GreaterThan(colors.Length / 3), $"{type}: mostly blades.");
                Assert.That(colors.Any(c => c.r == 128) && colors.Any(c => c.r == 255), Is.True, $"{type}: stipes and floats.");
                // Every plant has its own sway phase and height.
                int plants = motion.Where((m, i) => colors[i].r == 128).Select(m => (Mathf.Round(m.x * 100), Mathf.Round(m.w * 100))).Distinct().Count();
                Assert.That(plants, Is.EqualTo(KelpPlants(type)), $"{type} grows a plant at every anchor.");
                Assert.That(motion.Where((m, i) => colors[i].r == 0).Max(m => m.y), Is.EqualTo(1).Within(.01f), "Blade tips flex fully.");
                Assert.That(motion.Where((m, i) => colors[i].r != 0).All(m => m.y == 0), Is.True, "Stipes and floats do not flutter.");
                Assert.That(colors.Max(c => c.a), Is.GreaterThan(240), "Crowns sway fully...");
                Assert.That(colors.Min(c => c.a), Is.LessThan(10), "...while the holdfasts stay put.");

                var water = tank.Water.GetComponent<MeshFilter>().sharedMesh.bounds;
                Assert.That(vertices.Min(v => v.y), Is.GreaterThan(water.min.y - .05f), $"{type} kelp grows from the sand.");
                Assert.That(mesh.bounds.size.y, Is.GreaterThan(vertices.Max(v => v.y) - vertices.Min(v => v.y)), "Bounds leave room for the sway.");
                Assert.That(vertices.Max(v => v.y), Is.LessThan(water.max.y), $"{type} kelp stays under the water line.");
            }
        }

        [Test]
        public void Kelp_KeepsClearOfTheGlass()
        {
            // The convex shapes: every kelp vertex lies inside every side wall of the water, with room to sway.
            foreach (var type in new[] { TowerAssetType.FishTankColumn, TowerAssetType.FishTankHex, TowerAssetType.FishTankStadium })
            {
                var tank = Prefab(type).GetComponent<FishTank>();
                var water = tank.Water.GetComponent<MeshFilter>().sharedMesh;
                var wv = water.vertices; var wt = water.triangles;
                var walls = new List<(Vector3 point, Vector3 normal)>();
                Vector3 centre = water.bounds.center;
                for (int t = 0; t < wt.Length; t += 3)
                {
                    Vector3 a = wv[wt[t]], b = wv[wt[t + 1]], c = wv[wt[t + 2]];
                    var n = Vector3.Cross(b - a, c - a); n.y = 0;
                    if (n.sqrMagnitude < 1e-10f) continue;
                    n.Normalize();
                    if (Vector3.Dot(n, a - centre) < 0) n = -n;
                    walls.Add((a, n));
                }
                foreach (var v in tank.Kelp.GetComponent<MeshFilter>().sharedMesh.vertices)
                {
                    float clearance = walls.Min(w => Vector3.Dot(w.point - v, w.normal));
                    Assert.That(clearance, Is.GreaterThan(.04f), $"{type} kelp at {v} stays inside the glass.");
                }
            }
        }

        [Test]
        public void Kelp_CarriesBladesUpToEveryCrown()
        {
            // A stipe that leans into the glass used to end as a bare stalk: no blade could fit beside its crown.
            foreach (var type in Shapes)
            {
                var mesh = Prefab(type).GetComponent<FishTank>().Kelp.GetComponent<MeshFilter>().sharedMesh;
                var positions = mesh.vertices; var colors = mesh.colors32;
                var uv0 = new List<Vector2>(); mesh.GetUVs(0, uv0);
                var uv1 = new List<Vector4>(); mesh.GetUVs(1, uv1);
                var stipeTop = new Dictionary<(int, int), float>();
                var bladeTop = new Dictionary<(int, int), float>();
                for (int i = 0; i < positions.Length; i++)
                {
                    // Each plant has its own sway phase and height.
                    var plant = (Mathf.RoundToInt(uv1[i].x * 1000), Mathf.RoundToInt(uv1[i].w * 1000));
                    if (colors[i].r == 128)
                        stipeTop[plant] = Mathf.Max(stipeTop.TryGetValue(plant, out var s) ? s : float.MinValue, positions[i].y);
                    // Blade roots: the middle of a blade's first row.
                    else if (colors[i].r == 0 && Mathf.Abs(uv0[i].y) < 1e-3f && Mathf.Abs(uv0[i].x) < 1e-3f)
                        bladeTop[plant] = Mathf.Max(bladeTop.TryGetValue(plant, out var b) ? b : float.MinValue, positions[i].y);
                }
                Assert.That(stipeTop.Count, Is.EqualTo(KelpPlants(type)), $"{type}: one stipe per plant.");
                foreach (var plant in stipeTop)
                {
                    Assert.That(bladeTop.ContainsKey(plant.Key), $"{type}: every plant carries blades.");
                    Assert.That(plant.Value - bladeTop[plant.Key], Is.LessThan(.15f),
                        $"{type}: the stipe topping out at {plant.Value:F2} carries blades up to its crown, not a bare stalk.");
                }
            }
        }

        [Test]
        public void FarTower_DrawsSeeThroughWaterOverFinishedTanks()
        {
            foreach (var type in Shapes)
            {
                var layer = Prefab(type).GetComponent<FarRenderLayer>();
                Assert.That(layer, Is.Not.Null, type.ToString());
                Assert.That(layer.FirstStage, Is.EqualTo(FishTank.WaterStage), "The water layer appears with the water.");
                Assert.That(layer.Material.shader.name, Is.EqualTo("TowerOfBabel/Interior/Aquarium Far Water"));
                Assert.That(layer.Material.renderQueue, Is.GreaterThanOrEqualTo((int)UnityEngine.Rendering.RenderQueue.Transparent), "It blends.");
                var uv = new List<Vector2>(); layer.Mesh.GetUVs(0, uv);
                var waterTop = Prefab(type).GetComponent<FishTank>().Water.GetComponent<MeshFilter>().sharedMesh.bounds.max.y;
                Assert.That(uv[0].y, Is.EqualTo(waterTop).Within(.02f), $"{type}: the far water knows its water line.");
                Assert.That(uv[0].x, Is.InRange(.8f, 4.5f), $"{type}: rays run at most across the tank.");
            }
            var materials = Shapes.Select(t => Prefab(t).GetComponent<FarRenderLayer>().Material).ToArray();
            Assert.That(materials.Distinct().Count(), Is.EqualTo(materials.Length), "Each shape carries its own baked image.");
        }

        private static string ImpostorPath(TowerAssetType type) => $"Assets/_Project/Models/Interior/FishTank_{type.ToString().Substring(8)}_FarImpostor.png";

        [Test]
        public void FarTower_ShowsBakedKelpAndFishInsideFinishedTanks()
        {
            foreach (var type in Shapes)
            {
                var prefab = Prefab(type);
                var material = prefab.GetComponent<FarRenderLayer>().Material;
                Assert.That(AssetDatabase.GetAssetPath(material), Is.EqualTo($"Assets/_Project/Models/Interior/FishTank_{type.ToString().Substring(8)}_FarWater.mat"));
                var image = material.GetTexture("_Impostor") as Texture2D;
                Assert.That(image, Is.Not.Null, $"{type}: the far water carries its baked kelp and fish.");
                Assert.That(AssetDatabase.GetAssetPath(image), Is.EqualTo(ImpostorPath(type)));
                Assert.That(Mathf.Max(image.width, image.height), Is.LessThanOrEqualTo(2048), "Lightweight.");
                Assert.That(image.mipmapCount, Is.GreaterThan(1), "Mipmapped for distance.");

                // The baked volume holds the real kelp and every fish.
                Vector4 min = material.GetVector("_ImpostorMin"), max = material.GetVector("_ImpostorMax");
                var volume = new Bounds(); volume.SetMinMax(min, max);
                var tank = prefab.GetComponent<FishTank>();
                var kelp = tank.Kelp.GetComponent<MeshFilter>().sharedMesh.bounds;
                foreach (var corner in new[] { kelp.min, kelp.max })
                    Assert.That(volume.Contains(new Vector3(corner.x, Mathf.Clamp(corner.y, min.y, max.y), corner.z)), $"{type}: the bake frames the kelp.");
                foreach (var fish in prefab.transform.Find("Fish").GetComponentsInChildren<MeshRenderer>())
                    Assert.That(volume.Contains(fish.transform.position), $"{type}: the bake frames {fish.name}.");
                Assert.That(max.w, Is.InRange(.05f, .95f), "The front view ends inside the image.");
                Assert.That(min.w, Is.GreaterThan(max.w), "The side view starts after a gutter.");

                // Both views show a forest: green cover in each, and the fish's own colours somewhere in it.
                var pixels = new Texture2D(2, 2);
                pixels.LoadImage(System.IO.File.ReadAllBytes(ImpostorPath(type)));
                try
                {
                    var p = pixels.GetPixels32();
                    int w = pixels.width, h = pixels.height;
                    int frontEnd = Mathf.RoundToInt(max.w * w), sideStart = Mathf.RoundToInt(min.w * w);
                    float Cover(int x0, int x1)
                    {
                        int solid = 0;
                        for (int y = 0; y < h; y++) for (int x = x0; x < x1; x++) if (p[y * w + x].a > 128) solid++;
                        return solid / (float)((x1 - x0) * h);
                    }
                    Assert.That(Cover(0, frontEnd), Is.InRange(.04f, .8f), $"{type}: the front view is a see-through forest.");
                    Assert.That(Cover(sideStart, w), Is.InRange(.04f, .9f), $"{type}: the side view is a see-through forest.");
                    for (int x = frontEnd + 1; x < sideStart - 1; x++) Assert.That(p[h / 2 * w + x].a, Is.LessThan(8), "The gutter stays empty.");
                    // Premultiplied over black: no colour brighter than its coverage.
                    Assert.That(p.All(c => Mathf.Max(c.r, Mathf.Max(c.g, c.b)) <= c.a + 2 || c.a == 0 && c.r + c.g + c.b < 6), $"{type}: premultiplied.");
                    int green = p.Count(c => c.a > 128 && c.g > c.r + 10 && c.g > c.b);
                    int other = p.Count(c => c.a > 128 && (c.r > c.g + 20 || c.b > c.g + 20));
                    Assert.That(green, Is.GreaterThan(400), $"{type}: kelp.");
                    Assert.That(other, Is.GreaterThan(60), $"{type}: fish (and coral) colours.");
                }
                finally { Object.DestroyImmediate(pixels); }
            }
        }

        [Test]
        public void FarTower_RoutesFinishedTanksToTheirWaterLayer()
        {
            // The far renderer routes each finished tank to its stage mesh and to its water layer.
            bool culling = InstancedFarChunkRenderer.GpuCulling, resident = InstancedFarChunkRenderer.GpuResidentInstancing;
            var go = new GameObject("Far water test") { hideFlags = HideFlags.DontSave };
            go.SetActive(false);
            try
            {
                InstancedFarChunkRenderer.GpuCulling = false; InstancedFarChunkRenderer.GpuResidentInstancing = false;
                var farManager = go.AddComponent<ChunkManager>(); farManager.enabled = false;
                farManager.AssetPrefabs.SetPrefab(TowerAssetType.FishTankColumn, Prefab(TowerAssetType.FishTankColumn));
                var far = go.AddComponent<InstancedFarChunkRenderer>();
                typeof(InstancedFarChunkRenderer).GetField("chunkManager", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(far, farManager);
                typeof(InstancedFarChunkRenderer).GetField("useLightProbes", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(far, false);
                var assets = new List<ChunkAssetData>
                {
                    new(0, TowerAssetType.FishTankColumn, new Vector3(2, 0, 2), Quaternion.identity, Vector3.one, ChunkAssetData.CompletedStage),
                    new(1, TowerAssetType.FishTankColumn, new Vector3(6, 0, 2), Quaternion.identity, Vector3.one, 3),
                };
                far.LoadChunk(new FarChunkSnapshot(Ground, assets));
                Assert.That(far.DrawsFarLayer(TowerAssetType.FishTankColumn, ChunkAssetData.CompletedStage), Is.True);
                Assert.That(far.DrawsFarLayer(TowerAssetType.FishTankColumn, FishTank.WaterStage), Is.True);
                Assert.That(far.DrawsFarLayer(TowerAssetType.FishTankColumn, FishTank.GlassStage), Is.False, "No water before the water step.");
                Assert.That(far.FarLayerMaterial(TowerAssetType.FishTankColumn, ChunkAssetData.CompletedStage).shader.name,
                    Is.EqualTo("TowerOfBabel/Interior/Aquarium Far Water"));
                Assert.That(far.LoadedInstanceCount, Is.EqualTo(3), "The finished tank draws twice (frame and water), the step-3 tank once.");
                far.RemoveChunk(Ground);
                Assert.That(far.LoadedInstanceCount, Is.Zero);
            }
            finally
            {
                InstancedFarChunkRenderer.GpuCulling = culling; InstancedFarChunkRenderer.GpuResidentInstancing = resident;
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ArcTanks_CurveAroundTheTowerCentre()
        {
            foreach (var (type, radius) in new[] { (TowerAssetType.FishTankArcInner, TowerGenerator.FishTankArcInnerRadius),
                         (TowerAssetType.FishTankArcOuter, TowerGenerator.FishTankArcOuterRadius) })
            {
                var water = Prefab(type).GetComponent<FishTank>().Water.GetComponent<MeshFilter>().sharedMesh;
                var vertices = water.vertices; var b = water.bounds;
                // The centre line between front and back glass, away from the rounded ends (which tilt with the curve).
                float CentreZ(float x)
                {
                    var slice = vertices.Where(v => Mathf.Abs(v.x - x) < .3f).ToArray();
                    return (slice.Max(v => v.z) + slice.Min(v => v.z)) / 2;
                }
                float half = b.extents.x - 1.2f;
                float sagitta = half * half / (2 * radius);
                // The tank's back (-Z) faces the tower centre, so both ends bend back toward it by the arc's sagitta.
                Assert.That(CentreZ(0) - CentreZ(-half), Is.EqualTo(sagitta).Within(.15f * sagitta), $"{type} left end");
                Assert.That(CentreZ(0) - CentreZ(half), Is.EqualTo(sagitta).Within(.15f * sagitta), $"{type} right end");
            }
        }

        [Test]
        public void Tanks_ShowNearMeshesGlassWaterBubblesAndFishByStep()
        {
            foreach (var type in Shapes)
            {
                var tankObject = (GameObject)PrefabUtility.InstantiatePrefab(Prefab(type));
                try
                {
                    var building = tankObject.GetComponent<Building>();
                    var tank = tankObject.GetComponent<FishTank>();
                    int ActiveFish() => Enumerable.Range(0, tank.FishCount).Count(i => tank.GetFish(i).body.gameObject.activeSelf);
                    for (byte stage = 0; stage < Building.StageCount; stage++)
                    {
                        building.ApplyStageImmediately(stage);
                        Assert.That(tankObject.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(tank.GetNearStageMesh(stage)), "Up close the detailed mesh shows.");
                        Assert.That(tank.Stage, Is.EqualTo(stage));
                        Assert.That(tank.Glass.enabled, Is.EqualTo(stage >= FishTank.GlassStage), $"{type} glass at step {stage}");
                        Assert.That(tank.Water.enabled, Is.EqualTo(stage >= FishTank.WaterStage), $"{type} water at step {stage}");
                        Assert.That(tank.Kelp.enabled, Is.EqualTo(stage >= FishTank.KelpStage), $"{type} kelp at step {stage}");
                        Assert.That(tank.Bubbles.gameObject.activeSelf, Is.EqualTo(stage >= FishTank.WaterStage), $"{type} bubbles at step {stage}");
                        Assert.That(ActiveFish(), Is.EqualTo(tank.VisibleFishCount(stage)), $"{type} fish at step {stage}");
                    }
                    building.ApplyStageImmediately(2);
                    Assert.That(ActiveFish(), Is.Zero, "Rolling back empties the tank again.");
                    Assert.That(tank.Water.enabled, Is.False);
                }
                finally { Object.DestroyImmediate(tankObject); }
            }
        }

        [Test]
        public void Fish_FaceTheirHeadingAndSwimInsideTheWater()
        {
            bool backfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            foreach (var type in Shapes)
            {
                var tank = Prefab(type).GetComponent<FishTank>();
                var waterMesh = tank.Water.GetComponent<MeshFilter>().sharedMesh;
                var probe = new GameObject("Water probe");
                try
                {
                    probe.AddComponent<MeshCollider>().sharedMesh = waterMesh;
                    Physics.SyncTransforms();
                    var directions = new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back, Vector3.up };
                    bool Inside(Vector3 p) => directions.All(d => Physics.Raycast(p, d, 30f)); // Long enough to cross a 20 m arc wall.
                    for (int i = 0; i < tank.FishCount; i++)
                    {
                        var fish = tank.GetFish(i);
                        var bounds = fish.body.GetComponent<MeshFilter>().sharedMesh.bounds;
                        Assert.That(bounds.size.z, Is.GreaterThan(bounds.size.x * 2), $"{fish.body.name} is long along +Z, its heading.");
                        Assert.That(fish.tail.localPosition.z, Is.LessThan(0), "The tail trails behind.");
                        Assert.That(fish.tail.GetComponent<MeshFilter>().sharedMesh.bounds.max.z, Is.LessThanOrEqualTo(.005f), "The tail pivots where it meets the body.");
                        float reach = bounds.extents.z;
                        for (float t = 0; t < 60; t += .53f)
                        {
                            FishTank.SwimPose(fish, t, out var position, out var heading, out float tail, 24);
                            Assert.That(position.y, Is.GreaterThan(1.1f), $"{type} {fish.body.name} swims above the sand.");
                            foreach (var p in new[] { position, position + heading.normalized * reach, position - heading.normalized * reach })
                                Assert.That(Inside(p), Is.True, $"{type} {fish.body.name} stays in the water at {t}s ({p})");
                            Assert.That(Mathf.Abs(tail), Is.LessThanOrEqualTo(24.001f));
                        }
                    }
                }
                finally { Object.DestroyImmediate(probe); }
            }
            Physics.queriesHitBackfaces = backfaces;
        }

        [Test]
        public void FishMeshes_FaceOutward()
        {
            var tank = Prefab(TowerAssetType.FishTankColumn).GetComponent<FishTank>();
            var meshes = Enumerable.Range(0, tank.FishCount)
                .SelectMany(i => new[] { tank.GetFish(i).body, tank.GetFish(i).tail })
                .Select(t => (t.name, mesh: t.GetComponent<MeshFilter>().sharedMesh)).GroupBy(m => m.mesh).Select(g => g.First()).ToArray();
            Assert.That(meshes.Length, Is.EqualTo(10), "Five species, each a body and a tail.");
            foreach (var (name, mesh) in meshes)
            {
                var v = mesh.vertices; var n = mesh.normals; var t = mesh.triangles;
                Vector3 centroid = v.Aggregate(Vector3.zero, (s, x) => s + x) / v.Length;
                int agree = 0, outward = 0, judged = 0, count = t.Length / 3;
                for (int k = 0; k < t.Length; k += 3)
                {
                    Vector3 a = v[t[k]], b = v[t[k + 1]], c = v[t[k + 2]];
                    // Unity's front face is the one whose winding gives this normal. Fish triangles are tiny, so the
                    // cross product is kept unnormalised (Vector3.normalized returns zero below 1e-5).
                    Vector3 face = Vector3.Cross(b - a, c - a);
                    float area = face.magnitude;
                    if (area < 1e-12f) { count--; continue; }
                    if (Vector3.Dot(face, n[t[k]] + n[t[k + 1]] + n[t[k + 2]]) > 0) agree++;
                    Vector3 offset = (a + b + c) / 3 - centroid;
                    float d = Vector3.Dot(face, offset) / (area * Mathf.Max(offset.magnitude, 1e-9f));
                    if (Mathf.Abs(d) > .5f) { judged++; if (d > 0) outward++; }
                }
                Assert.That(agree, Is.GreaterThanOrEqualTo(count * .98f), $"{name}: winding and normals agree.");
                Assert.That(outward, Is.GreaterThanOrEqualTo(judged * .75f), $"{name}: faces point out of the fish, not into it (an inside-out body scores near zero).");
            }
        }

        [Test]
        public void Placements_LayOutTheAquariumGardenClearOfTheRiver()
        {
            const float wall = 93, tile = 3.9f;
            var tanks = TowerGenerator.FishTankPlacements(Vector2.zero, wall, tile, .2f, 7);
            Assert.That(tanks.Count, Is.EqualTo(92), "Twenty-three tanks in each quarter, none lost to the river.");
            Assert.That(tanks, Is.EqualTo(TowerGenerator.FishTankPlacements(Vector2.zero, wall, tile, .2f, 7)));
            var byShape = tanks.GroupBy(t => t.type).ToDictionary(g => g.Key, g => g.Count());
            Assert.That(byShape[TowerAssetType.FishTankColumn], Is.EqualTo(16));
            Assert.That(byShape[TowerAssetType.FishTankHex], Is.EqualTo(4));
            Assert.That(byShape[TowerAssetType.FishTankBubbleStack], Is.EqualTo(16));
            Assert.That(byShape[TowerAssetType.FishTankArcInner], Is.EqualTo(20));
            Assert.That(byShape[TowerAssetType.FishTankArcOuter], Is.EqualTo(32));
            Assert.That(byShape[TowerAssetType.FishTankStadium], Is.EqualTo(4));
            // Long walls of water do most of the covering: over 900 m of arc glass, 3 m deep, on the first floor.
            float arcGlass = byShape[TowerAssetType.FishTankArcInner] * TowerGenerator.FishTankArcInnerLength +
                             byShape[TowerAssetType.FishTankArcOuter] * TowerGenerator.FishTankArcOuterLength;
            Assert.That(arcGlass, Is.GreaterThanOrEqualTo(900f));
            // The garden covers the deck: the tanks' glass alone takes up a real share of the dry floor.
            var footprints = new List<Vector2[]>();
            foreach (var (type, position, rotation) in tanks)
            {
                Assert.That(position.y, Is.EqualTo(.2f));
                Vector2 flat = new(position.x, position.z);
                Vector3 front = rotation * Vector3.forward;
                Assert.That(Vector2.Dot(new Vector2(front.x, front.z), flat.normalized), Is.GreaterThan(.999f), "The front faces away from the centre.");
                // Arcs keep to their ring: close enough to the radius they are curved for that the curve still reads as the ring's.
                if (type == TowerAssetType.FishTankArcInner) Assert.That(flat.magnitude, Is.EqualTo(TowerGenerator.FishTankArcInnerRadius).Within(9f));
                if (type == TowerAssetType.FishTankArcOuter) Assert.That(flat.magnitude, Is.EqualTo(TowerGenerator.FishTankArcOuterRadius).Within(9.5f));
                Vector3 right = rotation * Vector3.right;
                var samples = TowerGenerator.FishTankFootprint(type)
                    .Select(p => flat + new Vector2(right.x, right.z) * p.x + new Vector2(front.x, front.z) * p.y).ToArray();
                foreach (var world in samples)
                    Assert.That(GlassWaterFloorLayout.IsChannel(world, wall, tile), Is.False, $"{type} at {flat} touches the river.");
                footprints.Add(samples);
            }
            float closest = float.MaxValue;
            for (int i = 0; i < footprints.Count; i++)
                for (int j = i + 1; j < footprints.Count; j++)
                    foreach (var a in footprints[i])
                        foreach (var b in footprints[j]) closest = Mathf.Min(closest, Vector2.Distance(a, b));
            Assert.That(closest, Is.GreaterThan(2.2f), "Footprints (with their clearance) leave walkways between tanks.");
        }

        [Test]
        public void TowerScene_FurnishesOnlyTheFirstFloorWithTheAquariumGarden()
        {
            var scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var chunks = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ChunkManager>(true)).Single();
                var generator = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<TowerGenerator>(true)).Single();
                foreach (var type in Shapes)
                {
                    Assert.That(generator.GetModelPrefab(type), Is.SameAs(Prefab(type)), type.ToString());
                    Assert.That(chunks.AssetPrefabs.GetPrefab(type), Is.SameAs(Prefab(type)), type.ToString());
                }
                var tanks = chunks.CachedChunks.SelectMany(c => c.Assets.Where(a => a.AssetType.IsFishTank()).Select(a => (c.Key, a))).ToArray();
                Assert.That(tanks.Length, Is.EqualTo(92));
                Assert.That(tanks.All(t => t.Key.FloorIndex == 0), Is.True, "Only the first floor has an interior so far.");
                Assert.That(tanks.Select(t => (t.a.AssetType, t.a.Position)),
                    Is.EquivalentTo(generator.BuildInteriorFishTanks().Select(t => (t.AssetType, t.Position))));
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }

        private static FieldInfo Field(string name) =>
            typeof(ChunkManager).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);

        private static void AddAsset(Transform parent, Vector3 position, TowerAssetType type)
        {
            var asset = new GameObject(type.ToString());
            asset.transform.SetParent(parent);
            asset.transform.position = position;
            asset.AddComponent<TowerAsset>().SetAssetType(type);
        }
    }
}
