#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TowerOfBabel.Players;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace TowerOfBabel.Resources.Tests
{
    /// <summary>The generated FrutigirGirl animator running on the real avatar: dances, work, jump, sitting and idle moves.</summary>
    public sealed class FrutigirGirlPlayModeTests
    {
        private const string PrefabPath = "Assets/_Project/Prefabs/Player/FrutigirGirl.prefab";

        private static void Step(Animator animator, float seconds)
        {
            for (float t = 0; t < seconds; t += .05f) animator.Update(.05f);
        }

        private static string Describe(Animator animator)
        {
            var info = animator.GetCurrentAnimatorClipInfo(0);
            return info.Length > 0 ? info[0].clip.name : "(no clip)";
        }

        private static void AssertState(Animator animator, string state) =>
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName(state), Is.True, $"Expected {state}, playing {Describe(animator)}.");

        [UnityTest]
        public IEnumerator DanceReplicatesWithItsOwnClipAndWalkingReturnsToLocomotion()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var local = Object.Instantiate(prefab); var remote = Object.Instantiate(prefab);
            try
            {
                yield return null;
                var visuals = local.GetComponent<PlayerVisuals>(); var replicated = remote.GetComponent<PlayerVisuals>();
                var animator = local.GetComponent<Animator>(); var remoteAnimator = remote.GetComponent<Animator>();
                Assert.That(animator.isHuman, Is.True);

                visuals.PlayEmote(PlayerAnimationTrigger.DanceSkyWave);
                Step(animator, .5f); yield return null;
                AssertState(animator, "DanceSkyWave");
                Assert.That(Describe(animator), Does.Contain("Dance07"));

                replicated.ApplyNetworkAnimation(PlayerAnimationState.Dance, visuals.LatestTrigger, visuals.TriggerSequence);
                Step(remoteAnimator, .5f); yield return null;
                AssertState(remoteAnimator, "DanceSkyWave");

                visuals.SetMovement(true, false, true);
                yield return null; yield return null;
                Step(animator, .5f);
                Assert.That(visuals.CurrentAnimationState, Is.EqualTo(PlayerAnimationState.Walk));
                AssertState(animator, "Locomotion");
                foreach (var skin in local.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var baked = new Mesh(); skin.BakeMesh(baked);
                    Assert.That(float.IsNaN(baked.bounds.size.x), Is.False, skin.name);
                    Assert.That(baked.vertexCount, Is.GreaterThan(0)); Object.Destroy(baked);
                }
            }
            finally { Object.Destroy(local); Object.Destroy(remote); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator WorkLoopsMirroredOnTheLeftAndCancelReturnsToIdle()
        {
            var avatar = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            try
            {
                yield return null;
                var visuals = avatar.GetComponent<PlayerVisuals>(); var animator = avatar.GetComponent<Animator>();
                visuals.PlayWork(PlayerAnimationTriggers.Mirrored(PlayerAnimationTrigger.BuildChest));
                Step(animator, 3f); yield return null;
                AssertState(animator, "BuildChest");
                Assert.That(animator.GetBool(PlayerVisuals.MirrorParameter), Is.True);
                Step(animator, 3f);
                AssertState(animator, "BuildChest"); // Still hammering: the loop holds until the interaction ends.

                visuals.CancelAnimation();
                Step(animator, .5f); yield return null;
                AssertState(animator, "Idle");

                visuals.PlayWork(PlayerAnimationTrigger.ProcessGrow);
                Step(animator, .5f); yield return null;
                AssertState(animator, "ProcessGrow");
                Assert.That(animator.GetBool(PlayerVisuals.MirrorParameter), Is.False);
            }
            finally { Object.Destroy(avatar); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ToolsAppearForBuildingAndMiningAndTheCrusherIsFedByHand()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var avatar = Object.Instantiate(prefab); var remote = Object.Instantiate(prefab);
            try
            {
                yield return null;
                var visuals = avatar.GetComponent<PlayerVisuals>(); var animator = avatar.GetComponent<Animator>();
                var tools = avatar.GetComponent<PlayerToolHolder>();
                Assert.That(tools.Hammer.gameObject.activeSelf || tools.Pickaxe.gameObject.activeSelf, Is.False);

                visuals.PlayWork(PlayerAnimationTrigger.BuildChest);
                yield return null; yield return null;
                Assert.That(tools.Current, Is.EqualTo(HeldTool.Hammer), "The hammer is in hand from the lead-in on.");
                Step(animator, 3f); yield return null; yield return null;
                AssertState(animator, "BuildChest");
                Assert.That(tools.Current, Is.EqualTo(HeldTool.Hammer));
                Assert.That(tools.Hammer.gameObject.activeSelf && !tools.Pickaxe.gameObject.activeSelf, Is.True);
                Assert.That(Vector3.Distance(tools.Hammer.position, animator.GetBoneTransform(HumanBodyBones.RightHand).position), Is.LessThan(.2f));

                visuals.PlayWork(PlayerWorkAnimations.Mine(ReachHeight.Chest, true));
                yield return null; Step(animator, .6f); yield return null; yield return null;
                AssertState(animator, "MineChest");
                Assert.That(tools.Current, Is.EqualTo(HeldTool.Pickaxe));
                Assert.That(tools.InLeftHand, Is.True, "Mirrored swings hold the pickaxe in the left hand.");
                Assert.That(Vector3.Distance(tools.Pickaxe.position, animator.GetBoneTransform(HumanBodyBones.LeftHand).position), Is.LessThan(.2f));

                // A remote copy shows the same tool from the replicated trigger.
                var replicated = remote.GetComponent<PlayerVisuals>();
                replicated.ApplyNetworkAnimation(PlayerAnimationState.Gather, visuals.LatestTrigger, visuals.TriggerSequence);
                yield return null; yield return null;
                Assert.That(remote.GetComponent<PlayerToolHolder>().Current, Is.EqualTo(HeldTool.Pickaxe));

                visuals.CancelAnimation();
                Step(animator, .4f); yield return null; yield return null;
                Assert.That(tools.Current, Is.EqualTo(HeldTool.None));
                Assert.That(tools.Hammer.gameObject.activeSelf || tools.Pickaxe.gameObject.activeSelf, Is.False);

                visuals.PlayWork(PlayerAnimationTrigger.ProcessCrush);
                Step(animator, .4f); yield return null;
                AssertState(animator, "ProcessCrush");
                Assert.That(Describe(animator), Does.Contain("Carry01_PickUp01"));
                Step(animator, 1.6f); yield return null;
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("ProcessCrush_Then") || animator.GetNextAnimatorStateInfo(0).IsName("ProcessCrush_Then"),
                    Is.True, $"After lifting the stone it is heaved in ({Describe(animator)}).");
                Assert.That(tools.Current, Is.EqualTo(HeldTool.None), "The crusher is fed by hand.");

                visuals.PlayWork(PlayerAnimationTrigger.ProcessSmelt);
                yield return null; Step(animator, 3f); yield return null; yield return null;
                AssertState(animator, "ProcessSmelt");
                Assert.That(tools.Current, Is.EqualTo(HeldTool.Hammer), "The smelter forges on the anvil with the hammer.");
                Assert.That(tools.InLeftHand, Is.False, "Machines are not mirrored.");
            }
            finally { Object.Destroy(avatar); Object.Destroy(remote); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator SittingHoldsThroughCancelAndIdleMovesPlay()
        {
            var avatar = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            try
            {
                yield return null;
                var visuals = avatar.GetComponent<PlayerVisuals>(); var animator = avatar.GetComponent<Animator>();
                visuals.SetSitting(true);
                Step(animator, 2f); yield return null;
                AssertState(animator, "Sit");
                visuals.CancelAnimation();
                Step(animator, .5f); yield return null;
                AssertState(animator, "Sit");
                visuals.SetSitting(false);
                Step(animator, .5f); yield return null;
                AssertState(animator, "Idle");

                int before = visuals.IdleBreaksPlayed;
                visuals.TickIdle(20f);
                Assert.That(visuals.IdleBreaksPlayed, Is.EqualTo(before + 1));
                Step(animator, .4f); yield return null;
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), Is.False, $"An idle move plays ({Describe(animator)}).");
                Assert.That(Describe(animator), Does.StartWith("HumanF@Idle0"));

                visuals.PlayJump();
                Step(animator, .15f); yield return null;
                Assert.That(Describe(animator), Does.Contain("Jump01 - Begin").Or.Contain("Fall01"));
            }
            finally { Object.Destroy(avatar); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator HairSpawnedInFirstPersonHangsWhenTheHeadIsShown()
        {
            var avatar = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            try
            {
                var hair = avatar.GetComponent<HairPhysics>();
                Transform head = avatar.GetComponentsInChildren<Transform>().First(t => t.name == "Bip001 Head");
                head.localScale = Vector3.zero; // As PlayerVisuals hides the local head for the first-person camera.
                for (int i = 0; i < 5; i++) yield return null;
                head.localScale = Vector3.one; // Zoomed out to third person.
                for (int i = 0; i < 5; i++) yield return null;

                float scale = avatar.transform.lossyScale.y, drop = 0;
                for (int s = 0; s < hair.StrandCount; s++)
                {
                    Transform[] joints = hair.Joints(s);
                    for (int j = 1; j < joints.Length; j++)
                    {
                        float authored = joints[j].localPosition.magnitude * scale;
                        Assert.That(Vector3.Distance(joints[j].position, joints[j - 1].position), Is.EqualTo(authored).Within(authored * .05f), joints[j].name);
                    }
                    drop += hair.StyledPosition(s, joints.Length - 1).y - hair.JointPosition(s, joints.Length - 1).y;
                }
                Assert.That(drop / hair.StrandCount, Is.GreaterThan(.05f), "The hair hangs once the head is shown.");
            }
            finally { Object.Destroy(avatar); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator HairSettlesOnSpawnAndTrailsWhenTheAvatarMoves()
        {
            var avatar = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            try
            {
                var hair = avatar.GetComponent<HairPhysics>();
                Assert.That(hair, Is.Not.Null);
                for (int i = 0; i < 5; i++) yield return null;
                float drop = 0;
                for (int s = 0; s < hair.StrandCount; s++)
                {
                    int tip = hair.Joints(s).Length - 1;
                    Vector3 p = hair.JointPosition(s, tip);
                    Assert.That(float.IsNaN(p.x + p.y + p.z), Is.False);
                    drop += hair.StyledPosition(s, tip).y - p.y;
                }
                Assert.That(drop / hair.StrandCount, Is.GreaterThan(.05f), "Spawned hair is already hanging, not in its T-pose styling.");

                // Run forward: the hair lags behind the head.
                Transform head = avatar.GetComponentsInChildren<Transform>().First(t => t.name == "Bip001 Head");
                Vector3 startTip = hair.JointPosition(0, hair.Joints(0).Length - 1) - head.position;
                for (int i = 0; i < 10; i++)
                {
                    avatar.transform.position += avatar.transform.forward * .1f;
                    yield return null;
                }
                Vector3 movedTip = hair.JointPosition(0, hair.Joints(0).Length - 1) - head.position;
                Assert.That(Vector3.Dot(movedTip - startTip, avatar.transform.forward), Is.LessThan(-.005f), "The strand trails behind.");
                foreach (var joint in hair.Joints(0)) Assert.That(float.IsNaN(joint.position.x), Is.False);
            }
            finally { Object.Destroy(avatar); }
            yield return null;
        }
    }
}
#endif
