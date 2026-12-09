using System;
using System.Collections.Generic;
using NUnit.Framework;
using TowerOfBabel.Resources.Interaction;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TowerOfBabel.Resources.Tests
{
    /// <summary>
    /// Which object the crosshair ray picks when surfaces lie flush on each other (the first stair step on its floor
    /// tile) or when the ray only just grazes past a collider (the rounded end of a pillar's capsule).
    /// </summary>
    public sealed class InteractionTargetingEditModeTests
    {
        // Far from anything a scene open in the Editor might contain.
        private static readonly Vector3 Origin = new(5000f, 3000f, 5000f);
        private readonly List<GameObject> created = new();
        private PlayerInteractionRaycaster raycaster;

        [SetUp]
        public void SetUp()
        {
            raycaster = Track(new GameObject("Test Player")).AddComponent<PlayerInteractionRaycaster>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject item in created)
                if (item != null) Object.DestroyImmediate(item);
            created.Clear();
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FlushStepOnFloorTile_TargetsTheStepWhateverOrderPhysXListsThem(bool floorFirst)
        {
            GameObject floor = null, step = null;
            if (floorFirst) floor = Tile("Floor", Vector3.zero, new Vector3(4f, .2f, 4f), true);
            step = Tile("Step", new Vector3(1.2f, 0f, .6f), new Vector3(1f, .2f, 1.4f), true);
            if (!floorFirst) floor = Tile("Floor", Vector3.zero, new Vector3(4f, .2f, 4f), true);
            Physics.SyncTransforms();

            for (int i = 0; i < 3; i++)
            {
                Assert.That(raycaster.TryFindTarget(Down(new Vector3(1.3f, 0f, .5f)), out GameObject found), Is.True);
                Assert.That(found, Is.SameAs(step), "The step lying on the tile is what the player aims at, every frame.");
            }
            Assert.That(raycaster.TryFindTarget(Down(new Vector3(-1f, 0f, -1f)), out GameObject beside), Is.True);
            Assert.That(beside, Is.SameAs(floor), "Away from the step the floor tile is still targeted.");
        }

        [Test]
        public void FlushSurfaces_PreferTheOneThatShowsAPrompt()
        {
            GameObject floor = Tile("Floor", Vector3.zero, new Vector3(4f, .2f, 4f), true);
            Tile("Finished step", new Vector3(1.2f, 0f, .6f), new Vector3(1f, .2f, 1.4f), false);
            Physics.SyncTransforms();

            Assert.That(raycaster.TryFindTarget(Down(new Vector3(1.3f, 0f, .5f)), out GameObject found), Is.True);
            Assert.That(found, Is.SameAs(floor), "A finished step must not hide the buildable tile it lies flush on.");
        }

        [Test]
        public void RaisedSurface_StillWinsOverAPromptBelowIt()
        {
            Tile("Floor", Vector3.zero, new Vector3(4f, .2f, 4f), true);
            GameObject step = Tile("Raised finished step", new Vector3(1.2f, .05f, .6f), new Vector3(1f, .2f, 1.4f), false);
            Physics.SyncTransforms();

            Assert.That(raycaster.TryFindTarget(Down(new Vector3(1.3f, 0f, .5f)), out GameObject found), Is.True);
            Assert.That(found, Is.SameAs(step), "Only flush surfaces are ranked; a surface on top blocks the one below.");
        }

        [Test]
        public void RayGrazingPastPillarCapsuleEnd_StillTargetsThePillar()
        {
            GameObject pillar = Pillar(Vector3.zero);
            Tile("Wall behind", new Vector3(0f, 1f, 3f), new Vector3(6f, 2f, .2f), null);
            Physics.SyncTransforms();

            // Just above the pillar's base the capsule is rounded and narrower than the drawn column.
            var ray = new Ray(Origin + new Vector3(.3f, .05f, -3f), Vector3.forward);
            Assert.That(raycaster.TryFindTarget(ray, out GameObject found), Is.True);
            Assert.That(found, Is.SameAs(pillar));
        }

        [Test]
        public void AimAssist_NeverReachesThroughWhatTheRayHit()
        {
            GameObject wall = Tile("Wall", new Vector3(0f, 1f, 0f), new Vector3(6f, 2f, .1f), null);
            // Within the sphere's reach of the ray, but behind the wall.
            Pillar(new Vector3(.3f, 0f, .6f));
            Physics.SyncTransforms();

            var ray = new Ray(Origin + new Vector3(0f, .05f, -3f), Vector3.forward);
            Assert.That(raycaster.TryFindTarget(ray, out GameObject found), Is.True);
            Assert.That(found, Is.SameAs(wall));
        }

        [Test]
        public void AimAssist_OnlyPicksSomethingThatShowsAPrompt()
        {
            Tile("Finished block", new Vector3(.13f, 1f, 0f), new Vector3(.2f, .2f, .2f), false);
            Physics.SyncTransforms();

            var ray = new Ray(Origin + new Vector3(0f, 1f, -3f), Vector3.forward);
            Assert.That(raycaster.TryFindTarget(ray, out GameObject found), Is.False, "Missing scenery is not aimed at.");
            Assert.That(found, Is.Null);
        }

        /// <summary>
        /// The glass stair step renders in the transparent queue; an outline pass limited to opaque renderers skipped
        /// it, so a focused step never lit up. Every outlined tower prefab must be inside the outline's queue range.
        /// </summary>
        [Test]
        public void EveryOutlinedBuildingPrefab_RendersInTheOutlinesQueueRange()
        {
            int checkedPrefabs = 0;
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/Buildings" }))
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
                TowerOfBabel.Outline outline = prefab != null ? prefab.GetComponentInChildren<TowerOfBabel.Outline>(true) : null;
                if (outline == null) continue;
                Assert.That(outline.Settings, Is.Not.Null, path);
                Assert.That(outline.Settings.Outlines, Is.Not.Empty, path);
                var queue = outline.Settings.Outlines[0].renderQueue;
                UnityEngine.Rendering.RenderQueueRange range = queue switch
                {
                    LineworkLite.Common.Utils.OutlineRenderQueue.Opaque => UnityEngine.Rendering.RenderQueueRange.opaque,
                    LineworkLite.Common.Utils.OutlineRenderQueue.Transparent => UnityEngine.Rendering.RenderQueueRange.transparent,
                    _ => UnityEngine.Rendering.RenderQueueRange.all
                };
                foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true))
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null) continue;
                    Assert.That(material.renderQueue, Is.InRange(range.lowerBound, range.upperBound),
                        $"{path}: {material.name} (queue {material.renderQueue}) would never show its outline.");
                }
                checkedPrefabs++;
            }
            Assert.That(checkedPrefabs, Is.GreaterThan(0));
        }

        /// <summary>
        /// Hidden authoring markers (1 m wide, 1000 m tall, renderer off) kept solid colliders: one stood beside a
        /// ground-floor pillar near spawn and swallowed the crosshair ray, so the pillar never showed its prompt or
        /// outline, and players bumped into an invisible wall. A solid collider in the Tower scene must be seen.
        /// </summary>
        [Test]
        public void TowerScene_HasNoInvisibleSolidColliders()
        {
            const string scenePath = "Assets/_Project/Scenes/Tower.unity";
            UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(scenePath);
            bool openedHere = !scene.isLoaded;
            if (openedHere)
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath, UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                var invisible = new List<string>();
                foreach (GameObject root in scene.GetRootGameObjects())
                foreach (Collider collider in root.GetComponentsInChildren<Collider>(false))
                {
                    if (!collider.enabled || collider.isTrigger || collider is TerrainCollider || collider is CharacterController)
                        continue;
                    bool visible = false;
                    foreach (Renderer renderer in collider.GetComponentsInChildren<Renderer>(false))
                        visible |= renderer.enabled;
                    if (!visible)
                        invisible.Add(UnityEditor.AnimationUtility.CalculateTransformPath(collider.transform, null));
                }
                Assert.That(invisible, Is.Empty, "Solid colliders nothing draws block the crosshair and the player.");
            }
            finally
            {
                if (openedHere)
                    UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static Ray Down(Vector3 offset) => new(Origin + offset + Vector3.up * 2f, Vector3.down);

        /// <summary>A box whose top face is at <paramref name="offset"/>.y; prompt: null for scenery.</summary>
        private GameObject Tile(string name, Vector3 offset, Vector3 size, bool? prompt)
        {
            GameObject tile = Track(new GameObject(name));
            tile.transform.position = Origin + offset + Vector3.down * (size.y * .5f);
            tile.AddComponent<BoxCollider>().size = size;
            if (prompt.HasValue) tile.AddComponent<FakeTarget>().Show = prompt.Value;
            return tile;
        }

        /// <summary>The pillar prefab's collider: a 4 m capsule of radius 0.41 standing on <paramref name="offset"/>.</summary>
        private GameObject Pillar(Vector3 offset)
        {
            GameObject pillar = Track(new GameObject("Pillar"));
            pillar.transform.position = Origin + offset;
            CapsuleCollider capsule = pillar.AddComponent<CapsuleCollider>();
            capsule.radius = .41f;
            capsule.height = 4f;
            capsule.center = new Vector3(0f, 2f, 0f);
            pillar.AddComponent<FakeTarget>().Show = true;
            return pillar;
        }

        private GameObject Track(GameObject item)
        {
            created.Add(item);
            return item;
        }

        private sealed class FakeTarget : MonoBehaviour, IInteractable, IInteractionPresentation
        {
            public bool Show;
            public string ObjectName => name;
            public string DetailText => string.Empty;
            public Color DetailColor => Color.white;
            public string PromptText => string.Empty;
            public float Duration => 1f;
            public bool CanInteract => Show;
            public bool ShouldShowInteraction => Show;
            public event Action InteractionPresentationChanged { add { } remove { } }
            public void SetInteractionFocused(bool focused) { }
            public void BeginInteraction(GameObject interactor) { }
            public void UpdateInteraction(float normalizedProgress) { }
            public void CancelInteraction() { }
            public void CompleteInteraction(GameObject interactor) { }
        }
    }
}
