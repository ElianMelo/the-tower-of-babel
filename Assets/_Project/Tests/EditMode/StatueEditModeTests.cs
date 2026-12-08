using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TowerOfBabel.Buildings;
using TowerOfBabel.Networking.Statues;
using TowerOfBabel.Statues;
using TowerOfBabel.World.Chunks;
using TowerOfBabel.World.Tower;
using UnityEditor;
using UnityEngine;

namespace TowerOfBabel.Resources.Tests
{
    public sealed class StatueEditModeTests
    {
        [Test]
        public void StatueTypes_AreAppendedInteriorTypesOneDesignEach()
        {
            Assert.That(TowerAssetTypeExtensions.StatueTypes.Select(t => (int)t), Is.EqualTo(new[] { 25, 26, 27, 28 }), "Appended, so cached values never shift.");
            Assert.That(TowerAssetTypeExtensions.StatueTypes.Select(t => t.StatueDesign()), Is.EqualTo(new[] { StatueDesign.Muse, StatueDesign.Amphora, StatueDesign.Spiral, StatueDesign.Orrery }));
            foreach (var type in TowerAssetTypeExtensions.StatueTypes)
            {
                Assert.That(type.IsStatue() && type.IsInterior() && type.IsGated(), Is.True, type.ToString());
                Assert.That(type.Phase(), Is.EqualTo(TowerConstructionPhase.Interior));
            }
            Assert.That(TowerAssetType.Bench.IsStatue(), Is.False);
        }

        [TestCase(StatueDesign.Muse)]
        [TestCase(StatueDesign.Amphora)]
        [TestCase(StatueDesign.Spiral)]
        [TestCase(StatueDesign.Orrery)]
        public void Design_IsACarvableShapeStandingOnItsPlinth(StatueDesign design)
        {
            bool[] target = StatueGrid.Target(design);
            int kept = target.Count(t => t);
            Assert.That(kept, Is.InRange(StatueGrid.Count / 20, StatueGrid.Count / 2), "The statue is a fraction of the block.");
            int[] order = StatueGrid.CarveOrder(design);
            Assert.That(order.Length, Is.EqualTo(StatueGrid.Count - kept), "Every concrete voxel gets carved, once.");
            Assert.That(order.Distinct().Count(), Is.EqualTo(order.Length));
            Assert.That(order.Any(i => target[i]), Is.False);
            Assert.That(Enumerable.Range(0, StatueGrid.SizeX * StatueGrid.SizeZ).Count(i => target[i]), Is.GreaterThan(0), "It stands on the bottom layer.");
            Assert.That(StatueGrid.DisplayName(design), Is.Not.Empty);
        }

        [Test]
        public void Stage_CountsTenthsAndIsTenOnlyWhenEveryVoxelIsGone()
        {
            Assert.That(StatueCarving.StageFor(0, 100), Is.EqualTo(0));
            Assert.That(StatueCarving.StageFor(55, 100), Is.EqualTo(5));
            Assert.That(StatueCarving.StageFor(99, 100), Is.EqualTo(9), "Almost done is still stage 9.");
            Assert.That(StatueCarving.StageFor(100, 100), Is.EqualTo(10));
            for (byte stage = 0; stage <= 10; stage++)
            {
                var carving = StatueCarving.FromStage(StatueDesign.Amphora, stage);
                Assert.That(carving.Stage, Is.EqualTo(stage), "A far stage rebuilds to the same stage.");
            }
            Assert.That(StatueCarving.FromStage(StatueDesign.Amphora, 10).IsFinished, Is.True);
        }

        [Test]
        public void Chisel_RemovesOnlyConcreteAroundTheAimAndAlwaysMakesProgress()
        {
            var carving = new StatueCarving(StatueDesign.Muse);
            int corner = StatueGrid.Index(0, StatueGrid.SizeY - 1, 0);
            List<int> removed = carving.Chisel(corner, 2f);
            Assert.That(removed, Is.Not.Empty);
            Assert.That(removed.All(i => !carving.IsTarget(i) && carving.IsRemoved(i)), Is.True);
            Assert.That(removed.All(i => (StatueGrid.Coordinates(i) - StatueGrid.Coordinates(corner)).sqrMagnitude <= 4), Is.True);
            Assert.That(carving.RemovedCount, Is.EqualTo(removed.Count));
            Assert.That(carving.Chisel(corner, 2f), Is.Not.Empty, "Striking a cleared spot chips the nearest concrete instead.");

            var wider = new StatueCarving(StatueDesign.Muse);
            Assert.That(wider.Chisel(corner, 4f).Count, Is.GreaterThan(removed.Count), "A bigger chunk removes more.");

            int strikes = 0;
            var full = new StatueCarving(StatueDesign.Orrery);
            while (!full.IsFinished && strikes++ < 5000) full.Chisel(-1, 3f);
            Assert.That(full.IsFinished, Is.True, "Strikes carve the block down to the statue.");
            Assert.That(full.Stage, Is.EqualTo(10));
            Assert.That(full.Chisel(-1, 3f), Is.Empty);
        }

        [Test]
        public void Carving_SyncsThroughBitsAndStrikeLists()
        {
            var server = new StatueCarving(StatueDesign.Spiral);
            var strike = server.Chisel(StatueGrid.Index(3, 20, 3), 3f);
            var nearby = new StatueCarving(StatueDesign.Spiral);
            Assert.That(nearby.Apply(strike), Is.EqualTo(strike.Count));
            Assert.That(nearby.Apply(strike), Is.Zero, "Repeated strikes are ignored.");
            var arriving = new StatueCarving(StatueDesign.Spiral);
            arriving.FromBits(server.ToBits());
            Assert.That(arriving.RemovedCount, Is.EqualTo(server.RemovedCount));
            Assert.That(Enumerable.Range(0, StatueGrid.Count).All(i => arriving.IsRemoved(i) == server.IsRemoved(i)), Is.True);
        }

        [Test]
        public void Mesher_FacesOutwardAndMarksFinishedStone()
        {
            Mesh block = StatueMesher.BuildStage(StatueDesign.Muse, 0);
            Mesh done = StatueMesher.BuildStage(StatueDesign.Muse, 10);
            try
            {
                Vector3[] v = block.vertices; int[] t = block.triangles;
                int outward = 0;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 normal = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    Vector3 centre = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                    if (Vector3.Dot(normal, centre - block.bounds.center) > 0f) outward++;
                }
                Assert.That(outward, Is.EqualTo(t.Length / 3), "Every face of the block faces out.");
                var blockUv = new List<Vector2>(); block.GetUVs(0, blockUv);
                var doneUv = new List<Vector2>(); done.GetUVs(0, doneUv);
                Assert.That(blockUv.Count(u => u.x < .5f), Is.GreaterThan(blockUv.Count / 2), "The block is concrete.");
                Assert.That(doneUv.All(u => u.x > .5f), Is.True, "The finished statue is all marble.");
                Assert.That(done.vertexCount, Is.LessThan(block.vertexCount * 2));
            }
            finally { Object.DestroyImmediate(block); Object.DestroyImmediate(done); }
        }

        [Test]
        public void Upgrades_ChunkSizeAndSpeedAreClamped()
        {
            Assert.That(Statue.ChunkRadius(0f), Is.EqualTo(Statue.BaseChunkRadius));
            Assert.That(Statue.ChunkRadius(.5f), Is.GreaterThan(Statue.BaseChunkRadius));
            Assert.That(Statue.ChunkRadius(100f), Is.EqualTo(Statue.MaxChunkRadius));
            Assert.That(Statue.ChiselDuration(0f), Is.EqualTo(Statue.BaseChiselDuration).Within(1e-4f));
            Assert.That(Statue.ChiselDuration(.3f), Is.LessThan(Statue.BaseChiselDuration));
            Assert.That(Statue.ChiselDuration(100f), Is.EqualTo(Statue.MinChiselDuration).Within(1e-4f));
            Assert.That(NetworkStatueService.StrikeExperience(0), Is.EqualTo(1));
            Assert.That(NetworkStatueService.StrikeExperience(40), Is.EqualTo(10));
        }

        [Test]
        public void Prefabs_AreBlocksWithElevenCarvingLodsAndTheStatueInteraction()
        {
            foreach (var type in TowerAssetTypeExtensions.StatueTypes)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/Buildings/Interior_Statue_{type.StatueDesign()}.prefab");
                Assert.That(prefab, Is.Not.Null, type.ToString());
                Assert.That(prefab.GetComponent<TowerAsset>().AssetType, Is.EqualTo(type));
                var building = prefab.GetComponent<Building>();
                var statue = prefab.GetComponent<Statue>();
                Assert.That(statue, Is.Not.Null);
                Assert.That(statue.Design, Is.EqualTo(type.StatueDesign()));
                Assert.That(building.InteractionOverride, Is.SameAs(statue), "The crosshair chisels instead of building.");
                var stages = new SerializedObject(building).FindProperty("stageMeshes");
                Assert.That(stages.arraySize, Is.EqualTo(Building.StageCount), "Ten carving LODs plus the block.");
                var meshes = Enumerable.Range(0, stages.arraySize).Select(i => stages.GetArrayElementAtIndex(i).objectReferenceValue as Mesh).ToArray();
                Assert.That(meshes.All(m => m != null && m.vertexCount > 0), Is.True);
                Assert.That(meshes.Distinct().Count(), Is.EqualTo(meshes.Length));
                Assert.That(meshes[0].vertexCount, Is.Not.EqualTo(meshes[10].vertexCount));
                Assert.That(prefab.GetComponent<BoxCollider>().size, Is.EqualTo(StatueGrid.BlockSize));
            }
        }

        [Test]
        public void Gallery_StandsOnTheSecondFloorClearOfTheStairsAndPillars()
        {
            const string path = "Assets/_Project/Scenes/Tower.unity";
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened) scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                var chunks = roots.SelectMany(r => r.GetComponentsInChildren<ChunkManager>(true)).Single();
                var generator = roots.SelectMany(r => r.GetComponentsInChildren<TowerGenerator>(true)).Single();
                Assert.That(roots.SelectMany(r => r.GetComponentsInChildren<NetworkStatueService>(true)).Count(), Is.EqualTo(1));
                Assert.That(roots.SelectMany(r => r.GetComponentsInChildren<TowerOfBabel.Networking.Statistics.NetworkStatisticsService>(true)).Count(), Is.EqualTo(1));
                Assert.That(generator.statueFloors, Is.EqualTo(new[] { 1 }), "The second floor (index 1) holds the gallery.");
                foreach (var type in TowerAssetTypeExtensions.StatueTypes)
                {
                    Assert.That(generator.GetModelPrefab(type), Is.Not.Null, type.ToString());
                    Assert.That(chunks.AssetPrefabs.GetPrefab(type), Is.SameAs(generator.GetModelPrefab(type)));
                }
                var statues = chunks.CachedChunks.SelectMany(c => c.Assets.Where(a => a.AssetType.IsStatue()).Select(a => (c.Key, a))).ToList();
                Assert.That(statues.Count, Is.GreaterThanOrEqualTo(8));
                Assert.That(statues.All(s => s.Key.FloorIndex == 1), Is.True);
                Assert.That(statues.Select(s => s.a.AssetType).Distinct().Count(), Is.EqualTo(TowerAssetTypeExtensions.StatueCount), "Every design appears.");
                var blockers = chunks.CachedChunks.SelectMany(c => c.Assets)
                    .Where(a => a.AssetType is TowerAssetType.Stair or TowerAssetType.Pillar).Select(a => a.Position).ToList();
                foreach (var (_, statue) in statues)
                    Assert.That(blockers.All(b => new Vector2(b.x - statue.Position.x, b.z - statue.Position.z).magnitude > 1.2f || Mathf.Abs(b.y - statue.Position.y) > 3f), Is.True,
                        $"Statue at {statue.Position} is clear of stairs and pillars.");
            }
            finally { if (opened) UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true); }
        }
    }
}
