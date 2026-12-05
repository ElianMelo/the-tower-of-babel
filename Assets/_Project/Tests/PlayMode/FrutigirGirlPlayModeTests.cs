#if UNITY_EDITOR
using System.Collections;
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
    }
}
#endif
