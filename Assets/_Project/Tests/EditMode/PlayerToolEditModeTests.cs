using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TowerOfBabel.Resources.Tests
{
    /// <summary>
    /// The builders' hand tools (Tools/BuildingAero/build_tools.py): the pearl hammer and pickaxe models, the avatar
    /// carrying both hidden, and <see cref="PlayerToolHolder"/> posing the held one in the gripping hand.
    /// </summary>
    public sealed class PlayerToolEditModeTests
    {
        private const string Models = "Assets/_Project/Models/Tools/";
        private const string AvatarPrefabPath = "Assets/_Project/Prefabs/Player/FrutigirGirl.prefab";
        private const string PackRoot = "Assets/Kevin Iglesias/Human Animations/Animations/Female/";

        private readonly List<Object> made = new();
        private UnityEngine.SceneManagement.Scene previewScene;

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
            if (previewScene.IsValid()) EditorSceneManager.ClosePreviewScene(previewScene);
        }

        // Tool space: origin at the grip, +Y up the handle to the head, +Z the striking direction.
        [TestCase("Hammer", .32f, .40f, .13f, .17f)]
        [TestCase("Pickaxe", .62f, .74f, .40f, .46f)]
        public void Model_IsALoftedPearlToolWithItsGripAtTheOrigin(string name, float minLength, float maxLength, float minHead, float maxHead)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Models + name + ".fbx");
            Assert.That(model, Is.Not.Null, name);
            var filter = model.GetComponentInChildren<MeshFilter>();
            var renderer = model.GetComponentInChildren<MeshRenderer>();
            var bounds = filter.sharedMesh.bounds;
            Assert.That(filter.transform.localPosition.sqrMagnitude, Is.LessThan(1e-8f));
            Assert.That(bounds.size.y, Is.InRange(minLength, maxLength), "Overall length along the handle.");
            Assert.That(bounds.size.z, Is.InRange(minHead, maxHead), "Head length across the handle.");
            Assert.That(bounds.max.y, Is.GreaterThan(-bounds.min.y * 1.5f), "The head is at the far end from the grip.");
            Assert.That(bounds.min.y, Is.LessThan(-.08f), "The fist closes above the butt, not at it.");
            Assert.That(bounds.size.x, Is.LessThan(bounds.size.z * .5f), "Heads are thin across and long in the striking plane.");
            if (name == "Pickaxe")
                Assert.That(bounds.max.z, Is.GreaterThan(-bounds.min.z), "The point (+Z) is longer than the chisel.");
            else
                Assert.That(bounds.max.z, Is.InRange(.06f, .09f), "The striking face leads (+Z); the claw trails.");

            int triangles = filter.sharedMesh.triangles.Length / 3;
            Assert.That(triangles, Is.InRange(2000, 15000), "Smooth enough to lose the blocky look, light enough to carry.");
            var paths = renderer.sharedMaterials.Select(AssetDatabase.GetAssetPath).ToArray();
            Assert.That(paths, Has.All.StartsWith(Models + "Materials/Tool_"), "Every part uses the tool palette.");
            Assert.That(renderer.sharedMaterials.Select(m => m.name), Has.Member("Tool_Pearl").And.Member("Tool_Chrome").And.Member("Tool_AquaGlass"));
        }

        [Test]
        public void ToolMaterials_ArePearlChromeAndClearAquaGlass()
        {
            Material Mat(string n) => AssetDatabase.LoadAssetAtPath<Material>(Models + "Materials/" + n + ".mat");
            Assert.That(Mat("Tool_Chrome").GetFloat("_Metallic"), Is.EqualTo(1f));
            Assert.That(Mat("Tool_Pearl").GetFloat("_Smoothness"), Is.GreaterThan(.8f), "Glossy pearl.");
            Assert.That(Mat("Tool_AquaGlass").GetFloat("_Surface"), Is.EqualTo(1f), "The glass is see-through.");
            Assert.That(Mat("Tool_AquaGlass").renderQueue, Is.GreaterThanOrEqualTo(3000));
            var azure = Mat("Tool_Azure").GetColor("_BaseColor");
            Assert.That(azure.b, Is.GreaterThan(azure.r * 4f), "Azure enamel is blue.");
        }

        [Test]
        public void Avatar_CarriesBothToolsHiddenOnEveryPlayerPrefab()
        {
            foreach (string path in new[] { AvatarPrefabPath, "Assets/_Project/Prefabs/Player/Player.prefab", "Assets/_Project/Prefabs/Player/RemotePlayer.prefab" })
            {
                var holder = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<PlayerToolHolder>(true);
                Assert.That(holder, Is.Not.Null, path);
                Assert.That(holder.Hammer, Is.Not.Null); Assert.That(holder.Pickaxe, Is.Not.Null);
                Assert.That(holder.Hammer.gameObject.activeSelf || holder.Pickaxe.gameObject.activeSelf, Is.False, "Tools stay away until an action needs one.");
                Assert.That(holder.Hammer.parent, Is.SameAs(holder.transform));
                Assert.That(holder.GetComponent<PlayerVisuals>(), Is.Not.Null);
            }
        }

        [TestCase(HeldTool.Hammer, false, "Work/Hammering/HumanF@HammeringTable01_R - Loop.fbx")]
        [TestCase(HeldTool.Hammer, false, "Work/Hammering/HumanF@HammeringAnvil01_R - Loop.fbx")]
        [TestCase(HeldTool.Pickaxe, false, "Work/Mining/HumanF@MiningOneHand01_R - Wall.fbx")]
        [TestCase(HeldTool.Pickaxe, true, "Work/Mining/HumanF@Mining01 - Loop Ground.fbx")]
        public void Hold_ShowsOnlyThatToolAndPosesItInTheGrippingHand(HeldTool tool, bool leftHand, string clip)
        {
            previewScene = EditorSceneManager.NewPreviewScene();
            var avatar = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath), previewScene);
            made.Add(avatar);
            avatar.transform.SetPositionAndRotation(new Vector3(3, 1, -2), Quaternion.Euler(0, 40, 0));
            var animator = avatar.GetComponent<Animator>();
            animator.runtimeAnimatorController = null;
            animator.Rebind();
            Sample(animator, AssetDatabase.LoadAssetAtPath<AnimationClip>(PackRoot + clip), .45f);

            var holder = avatar.GetComponent<PlayerToolHolder>();
            holder.Hold(tool, leftHand);
            Transform held = tool == HeldTool.Hammer ? holder.Hammer : holder.Pickaxe;
            Transform other = tool == HeldTool.Hammer ? holder.Pickaxe : holder.Hammer;
            Assert.That(held.gameObject.activeSelf, Is.True);
            Assert.That(other.gameObject.activeSelf, Is.False);
            Assert.That(holder.Current, Is.EqualTo(tool)); Assert.That(holder.InLeftHand, Is.EqualTo(leftHand));

            Transform Bone(HumanBodyBones right, HumanBodyBones left) => animator.GetBoneTransform(leftHand ? left : right);
            var hand = Bone(HumanBodyBones.RightHand, HumanBodyBones.LeftHand);
            var index = Bone(HumanBodyBones.RightIndexProximal, HumanBodyBones.LeftIndexProximal);
            var little = Bone(HumanBodyBones.RightLittleProximal, HumanBodyBones.LeftLittleProximal);
            float scale = avatar.transform.lossyScale.y;
            Vector3 knuckles = (index.position + little.position) * .5f;
            Assert.That(Vector3.Distance(held.position, knuckles), Is.LessThan(.05f * scale), "The grip is inside the fist.");
            Assert.That(Vector3.Distance(held.position, hand.position), Is.LessThan(.15f * scale));
            Assert.That(Vector3.Dot(held.up, (index.position - little.position).normalized), Is.GreaterThan(.999f),
                "The handle runs through the fist, head on the thumb side.");
            Assert.That(Vector3.Dot(held.forward, held.up), Is.EqualTo(0f).Within(1e-4f));
            Assert.That(held.lossyScale.y, Is.EqualTo(scale).Within(1e-4f), "Tools scale with the avatar.");

            holder.Hold(HeldTool.None, false);
            Assert.That(holder.Hammer.gameObject.activeSelf || holder.Pickaxe.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void TryGetGrip_FailsSafelyWithoutAHumanoid()
        {
            Assert.That(PlayerToolHolder.TryGetGrip(null, false, .02f, .01f, out _, out _), Is.False);
            var go = new GameObject("No avatar"); made.Add(go);
            Assert.That(PlayerToolHolder.TryGetGrip(go.AddComponent<Animator>(), true, .02f, .01f, out _, out _), Is.False);
        }

        /// <summary>Poses a humanoid avatar with <paramref name="clip"/> at <paramref name="fraction"/> of its length.</summary>
        private static void Sample(Animator animator, AnimationClip clip, float fraction)
        {
            Assert.That(clip, Is.Not.Null);
            var graph = UnityEngine.Playables.PlayableGraph.Create("ToolTest");
            try
            {
                graph.SetTimeUpdateMode(UnityEngine.Playables.DirectorUpdateMode.Manual);
                var output = UnityEngine.Animations.AnimationPlayableOutput.Create(graph, "Pose", animator);
                var playable = UnityEngine.Animations.AnimationClipPlayable.Create(graph, clip);
                UnityEngine.Playables.PlayableExtensions.SetTime(playable, clip.length * fraction);
                UnityEngine.Playables.PlayableExtensions.SetTime(playable, clip.length * fraction);
                UnityEngine.Playables.PlayableOutputExtensions.SetSourcePlayable(output, playable);
                graph.Evaluate();
            }
            finally { graph.Destroy(); }
        }
    }
}
