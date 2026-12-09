using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace TowerOfBabel.Resources.Tests
{
    /// <summary>
    /// The first-person camera: eyes that ride the animated head (so the run's lean never leaves the neck in view) and
    /// the procedural sway on top (<see cref="FirstPersonSway"/>, applied by <see cref="FirstPersonCameraSway"/>).
    /// </summary>
    public sealed class FirstPersonCameraEditModeTests
    {
        private const string AvatarPrefabPath = "Assets/_Project/Prefabs/Player/FrutigirGirl.prefab";
        private const string ClipPack = "Assets/Kevin Iglesias/Human Animations/Animations/Female/";
        private const float Frame = 1f / 60f;

        // ---- Eyes ----

        [Test]
        public void FollowEyes_SmoothsButNeverTrailsFurtherThanTheCap()
        {
            Vector3 target = new(0f, 0f, .3f);
            Vector3 next = PlayerCameraZoom.FollowEyes(Vector3.zero, target, 8f, 10f, Frame);
            Assert.That(next.z, Is.GreaterThan(0f).And.LessThan(.1f), "Smoothed.");
            next = PlayerCameraZoom.FollowEyes(Vector3.zero, target, 8f, .06f, Frame);
            Assert.That(Vector3.Distance(next, target), Is.EqualTo(.06f).Within(1e-4f), "Capped.");
            Assert.That(PlayerCameraZoom.FollowEyes(Vector3.zero, target, 8f, .06f, 0f), Is.EqualTo(target), "Snaps without time.");
        }

        // Poses the avatar on a clip in first person and hands each sampled frame to the check.
        private static void InFirstPerson(string clipPath, bool movementCamera, int samples,
            System.Action<PlayerFollower, Animator, string> check)
        {
            var avatar = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath));
            var cameraRoot = new GameObject("First person eyes test camera");
            var animator = avatar.GetComponent<Animator>();
            var graph = PlayableGraph.Create("FirstPersonEyes");
            try
            {
                avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var follower = cameraRoot.AddComponent<PlayerFollower>();
                follower.MovementCameraOverride = movementCamera;
                follower.SetupPlayer(avatar.transform); // Standing eyes, measured from the rest pose.

                animator.runtimeAnimatorController = null; animator.applyRootMotion = false;
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                var output = AnimationPlayableOutput.Create(graph, "Pose", animator);
                var clip = AssetDatabase.LoadAllAssetsAtPath(ClipPack + clipPath).OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview"));
                for (int k = 0; k < samples; k++)
                {
                    var playable = AnimationClipPlayable.Create(graph, clip);
                    playable.SetTime(clip.length * k / samples);
                    output.SetSourcePlayable(playable);
                    animator.enabled = true; graph.Evaluate(); animator.enabled = false;
                    avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    LateUpdate(follower);
                    check(follower, animator, $"{clip.name} at {k}/{samples}");
                    playable.Destroy();
                }
            }
            finally
            {
                graph.Destroy();
                Object.DestroyImmediate(cameraRoot);
                Object.DestroyImmediate(avatar);
            }
        }

        // True when the point is drawn by a camera at eye looking along the player's heading at this pitch.
        private static bool InView(Vector3 eye, float pitch, Vector3 point, float near, float verticalFov, float aspect)
        {
            Vector3 local = Quaternion.Inverse(Quaternion.Euler(pitch, 0f, 0f)) * (point - eye);
            float tan = Mathf.Tan(verticalFov * .5f * Mathf.Deg2Rad);
            return local.z > near && Mathf.Abs(local.y) < local.z * tan && Mathf.Abs(local.x) < local.z * tan * aspect;
        }

        // Regression: in the run (and more in the sprint) the head leans up to 0.3 m forward and 0.2 m down, while the
        // first-person camera stayed at the standing eye height: the neck stood in front of the camera and was drawn.
        // Riding the lean puts the neck behind and below the eyes, out of view at any pitch the mouse allows, even
        // with the close first-person near plane and a 10° margin on the default field of view.
        [TestCase("Movement/Run/HumanF@Run01_Forward.fbx", false)]
        [TestCase("Movement/Sprint/HumanF@Sprint01_Forward.fbx", false)]
        [TestCase("Idles/HumanF@Idle01.fbx", false)]
        [TestCase("Movement/Sprint/HumanF@Sprint01_Forward.fbx", true)]
        public void FirstPersonEyes_RideTheLeaningHeadSoTheNeckIsNeverInView(string clipPath, bool movementCamera)
        {
            float fov = new Settings.GameSettingsData().cameraFov + 10f;
            InFirstPerson(clipPath, movementCamera, 4, (follower, animator, frame) =>
            {
                Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck), head = animator.GetBoneTransform(HumanBodyBones.Head);
                Vector3 eye = follower.transform.position;
                Assert.That(eye.z, Is.GreaterThan(head.position.z), $"{frame}: the eyes are in front of the head bone.");
                foreach (Vector3 point in new[] { neck.position, Vector3.Lerp(neck.position, head.position, .5f), head.position })
                    for (float pitch = 0f; pitch <= 80f; pitch += 10f)
                        Assert.That(InView(eye, pitch, point, follower.NearClipLimit, fov, 16f / 9f), Is.False,
                            $"{frame}: neck in view looking down {pitch}°.");
            });
        }

        // Regression: gathering and hammering bring the forearms within ~0.15 m of the eyes; the default 0.3 m near
        // plane sliced them open. First person caps the near plane well inside that.
        [TestCase("Work/Gathering/HumanF@Gathering01.fbx")]
        [TestCase("Work/Gathering/HumanF@Gathering03.fbx")]
        [TestCase("Work/Hammering/HumanF@HammeringGround01_R - Loop.fbx")]
        public void FirstPersonNearPlane_DoesNotSliceTheArmsDuringActions(string clipPath)
        {
            float closest = float.MaxValue, near = 0f;
            var arms = new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightHand };
            InFirstPerson(clipPath, false, 12, (follower, animator, frame) =>
            {
                near = follower.NearClipLimit;
                Vector3 eye = follower.transform.position;
                foreach (var bone in arms)
                {
                    Transform t = animator.GetBoneTransform(bone), child = t.GetChild(0);
                    for (int s = 0; s <= 4; s++) closest = Mathf.Min(closest, Vector3.Distance(eye, Vector3.Lerp(t.position, child.position, s / 4f)));
                }
            });
            Assert.That(closest, Is.LessThan(new Settings.GameSettingsData().cameraNear), "The default near plane would cut this arm.");
            Assert.That(near, Is.LessThan(closest - .06f), $"Closest arm bone {closest:0.000} m; the arm's surface is ~5 cm nearer.");
        }

        [Test]
        public void SteadyEyes_IgnoreTheStridesSideSwayUnlessMovementCameraIsOn()
        {
            var avatar = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath));
            var cameraRoot = new GameObject("Steady eyes test camera");
            try
            {
                avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var follower = cameraRoot.AddComponent<PlayerFollower>();
                follower.MovementCameraOverride = false;
                follower.SetupPlayer(avatar.transform);
                Transform head = avatar.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                LateUpdate(follower);
                float standingX = follower.Pivot.x;
                Assert.That(follower.NearClipLimit, Is.EqualTo(.05f).Within(1e-4f), "First person draws close to the eyes.");

                head.position += new Vector3(.04f, 0f, .2f); // A stride's side sway and the run's lean.
                LateUpdate(follower);
                Assert.That(follower.Pivot.x, Is.EqualTo(standingX).Within(1e-4f), "No side sway by default.");
                Assert.That(follower.Pivot.z, Is.GreaterThan(.2f), "It still rides the lean.");

                follower.MovementCameraOverride = true;
                LateUpdate(follower);
                Assert.That(follower.Pivot.x - standingX, Is.EqualTo(.04f).Within(1e-3f), "Movement camera follows the head fully.");

                follower.SetDistanceImmediate(follower.MinThirdPersonDistance);
                LateUpdate(follower);
                Assert.That(follower.NearClipLimit, Is.EqualTo(float.PositiveInfinity), "Third person keeps the player's near plane.");
            }
            finally
            {
                Object.DestroyImmediate(cameraRoot);
                Object.DestroyImmediate(avatar);
            }
        }

        [Test]
        public void Sway_IsOffUnlessMovementCameraIsOn()
        {
            Assert.That(new Settings.GameSettingsData().movementCamera, Is.False, "The steady camera is the default.");
            var cameraRoot = new GameObject("Sway setting test camera");
            try
            {
                var follower = cameraRoot.AddComponent<PlayerFollower>();
                Assert.That(follower.MovementCamera, Is.EqualTo(Settings.GameSettings.Current.movementCamera));
                follower.MovementCameraOverride = true;
                Assert.That(follower.MovementCamera, Is.True);
            }
            finally { Object.DestroyImmediate(cameraRoot); }
        }

        [Test]
        public void ThirdPerson_StillOrbitsTheSteadyStandingEyes()
        {
            var avatar = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath));
            var cameraRoot = new GameObject("Third person eyes test camera");
            try
            {
                avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var follower = cameraRoot.AddComponent<PlayerFollower>();
                follower.SetupPlayer(avatar.transform);
                follower.SetDistanceImmediate(follower.MinThirdPersonDistance);
                LateUpdate(follower);
                Assert.That(follower.ThirdPersonAmount, Is.EqualTo(1f));
                Vector3 standing = follower.Pivot;
                Transform head = avatar.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                head.position += new Vector3(0f, -.2f, .3f); // A sprinting lean.

                LateUpdate(follower);
                Assert.That(Vector3.Distance(follower.Pivot, standing), Is.LessThan(.001f),
                    "The orbit pivot ignores the lean, so the third-person view does not pitch with every stride.");

                follower.SetDistanceImmediate(0f);
                LateUpdate(follower);
                Assert.That(follower.ThirdPersonAmount, Is.EqualTo(0f));
                Assert.That(follower.Pivot.z - standing.z, Is.GreaterThan(.25f), "First person rides the lean.");
            }
            finally
            {
                Object.DestroyImmediate(cameraRoot);
                Object.DestroyImmediate(avatar);
            }
        }

        // ---- Sway ----

        private static FirstPersonSway Run(float speed, float seconds, out float maxHeight, out float maxRoll, out int footfalls,
            float weight = 1f, FirstPersonSway sway = null)
        {
            sway ??= new FirstPersonSway();
            maxHeight = maxRoll = 0f; footfalls = 0;
            float before = 0f, last = 0f;
            for (float t = 0f; t < seconds; t += Frame)
            {
                sway.Tick(Frame, new Vector2(0f, speed), true, weight);
                float y = sway.Offset.y;
                if (t > .5f)
                {
                    maxHeight = Mathf.Max(maxHeight, Mathf.Abs(y));
                    maxRoll = Mathf.Max(maxRoll, Mathf.Abs(sway.Euler.z));
                    if (last < before && last < y) footfalls++; // A trough: one step.
                }
                before = last; last = y;
            }
            return sway;
        }

        [Test]
        public void Sway_StandingStillDoesNotMove()
        {
            var sway = new FirstPersonSway();
            for (int i = 0; i < 120; i++) sway.Tick(Frame, Vector2.zero, true, 1f);
            Assert.That(sway.Offset, Is.EqualTo(Vector3.zero));
            Assert.That(sway.Euler, Is.EqualTo(Vector3.zero));
            Assert.That(sway.FieldOfView, Is.EqualTo(0f));
        }

        [Test]
        public void Sway_BobsOncePerFootstepOfTheRunClip()
        {
            // The run clip covers 4.32 m/s × 0.6 s = 2.59 m in two steps.
            Assert.That(FirstPersonSway.StrideLength(FirstPersonSway.RunSpeed), Is.EqualTo(4.32f * .6f).Within(.03f));
            Assert.That(FirstPersonSway.StrideLength(FirstPersonSway.SprintSpeed), Is.EqualTo(6.47f * .533f).Within(.03f));
            Assert.That(FirstPersonSway.StrideLength(FirstPersonSway.WalkSpeed), Is.EqualTo(2.16f * .8f).Within(.03f));

            Run(FirstPersonSway.RunSpeed, 2.5f, out _, out _, out int footfalls);
            float expected = 2f * FirstPersonSway.RunSpeed / FirstPersonSway.StrideLength(FirstPersonSway.RunSpeed) * 2f; // Two seconds measured.
            Assert.That(footfalls, Is.InRange(Mathf.FloorToInt(expected) - 1, Mathf.CeilToInt(expected) + 1));
        }

        [Test]
        public void Sway_IsSubtleRunningAndStrongerSprinting()
        {
            Run(FirstPersonSway.RunSpeed, 2f, out float runHeight, out float runRoll, out _);
            Run(FirstPersonSway.SprintSpeed, 2f, out float sprintHeight, out float sprintRoll, out _);
            Run(FirstPersonSway.WalkSpeed, 2f, out float walkHeight, out _, out _);
            Assert.That(runHeight, Is.InRange(.006f, .02f), "A centimetre or so: felt, not seen as shaking.");
            Assert.That(runRoll, Is.InRange(.2f, 1f));
            Assert.That(sprintHeight, Is.GreaterThan(runHeight * 1.4f).And.LessThan(.03f));
            Assert.That(sprintRoll, Is.GreaterThan(runRoll).And.LessThan(1.5f));
            Assert.That(walkHeight, Is.LessThan(runHeight));
        }

        [Test]
        public void Sway_ScalesWithTheSettingAndFirstPersonShare()
        {
            Run(FirstPersonSway.RunSpeed, 2f, out float full, out _, out _);
            Run(FirstPersonSway.RunSpeed, 2f, out float half, out _, out _, .5f);
            Run(FirstPersonSway.RunSpeed, 2f, out float off, out float offRoll, out _, 0f);
            Assert.That(half, Is.EqualTo(full * .5f).Within(full * .05f));
            Assert.That(off, Is.EqualTo(0f)); Assert.That(offRoll, Is.EqualTo(0f));
        }

        [Test]
        public void Sway_FadesOutAfterStopping()
        {
            var sway = Run(FirstPersonSway.RunSpeed, 1f, out _, out _, out _);
            for (int i = 0; i < 30; i++) sway.Tick(Frame, Vector2.zero, true, 1f);
            Assert.That(sway.Offset.magnitude, Is.LessThan(.001f), "Half a second after stopping the view is still.");
            Assert.That(sway.Euler.magnitude, Is.LessThan(.05f));
        }

        [Test]
        public void Sway_RollsIntoStrafesAndWidensTheViewOnlyWhenSprinting()
        {
            var sway = new FirstPersonSway();
            for (int i = 0; i < 60; i++) sway.Tick(Frame, new Vector2(FirstPersonSway.RunSpeed, 0f), true, 1f);
            float right = 0f;
            for (int i = 0; i < 60; i++) { sway.Tick(Frame, new Vector2(FirstPersonSway.RunSpeed, 0f), true, 1f); right += sway.Euler.z; }
            Assert.That(right / 60f, Is.LessThan(-.8f), "Strafing right rolls the view right on average.");
            Assert.That(sway.FieldOfView, Is.EqualTo(0f), "Running keeps the chosen field of view.");

            for (int i = 0; i < 60; i++) sway.Tick(Frame, new Vector2(0f, FirstPersonSway.SprintSpeed), true, 1f);
            Assert.That(sway.FieldOfView, Is.EqualTo(sway.sprintFovKick).Within(.2f));
            Assert.That(sway.sprintFovKick, Is.InRange(2f, 6f), "A small widening, kept within comfort guidance.");
        }

        [Test]
        public void Sway_NoFootstepsInTheAirAndASpringDipOnLanding()
        {
            var sway = new FirstPersonSway();
            for (int i = 0; i < 36; i++) sway.Tick(Frame, new Vector2(0f, FirstPersonSway.RunSpeed), false, 1f); // 0.6 s airborne.
            Assert.That(Mathf.Abs(sway.Offset.y), Is.LessThan(.002f), "No footstep bob in the air.");

            float deepest = 0f, pitch = 0f;
            for (int i = 0; i < 12; i++)
            {
                sway.Tick(Frame, Vector2.zero, true, 1f);
                deepest = Mathf.Min(deepest, sway.LandingDip);
                pitch = Mathf.Max(pitch, sway.Euler.x);
            }
            Assert.That(deepest, Is.LessThan(-.015f).And.GreaterThanOrEqualTo(-sway.maxLandingDip), "A short dip, never deeper than the cap.");
            Assert.That(pitch, Is.GreaterThan(.3f), "The view nods down with it.");
            for (int i = 0; i < 30; i++) sway.Tick(Frame, Vector2.zero, true, 1f);
            Assert.That(Mathf.Abs(sway.LandingDip), Is.LessThan(.003f), "Back up within about half a second, without bouncing.");
        }

        [Test]
        public void Sway_IgnoresBrokenInputAndHitches()
        {
            var sway = new FirstPersonSway();
            sway.Tick(Frame, new Vector2(float.NaN, 3f), true, 1f);
            sway.Tick(float.NaN, Vector2.up, true, 1f);
            sway.Tick(5f, new Vector2(0f, 100f), true, float.NaN);
            sway.Tick(Frame, new Vector2(0f, 100f), true, 1f);
            Assert.That(float.IsNaN(sway.Offset.x + sway.Offset.y + sway.Euler.x + sway.Euler.z + sway.FieldOfView), Is.False);
            Assert.That(sway.Offset.magnitude, Is.LessThan(.1f));
        }

        [Test]
        public void TowerScene_PlayerCameraHasTheSway()
        {
            string guid = AssetDatabase.FindAssets("FirstPersonCameraSway t:MonoScript").Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith("/FirstPersonCameraSway.cs")).Select(AssetDatabase.AssetPathToGUID).Single();
            string scene = File.ReadAllText("Assets/_Project/Scenes/Tower.unity");
            Assert.That(scene, Does.Contain("guid: " + guid), "The CinemachineCamera following the player carries FirstPersonCameraSway.");
        }

        private static void LateUpdate(PlayerFollower follower) =>
            typeof(PlayerFollower).GetMethod("LateUpdate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(follower, null);
    }
}
