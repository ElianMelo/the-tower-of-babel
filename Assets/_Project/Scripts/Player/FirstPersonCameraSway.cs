using Unity.Cinemachine;
using UnityEngine;

namespace TowerOfBabel
{
    /// <summary>
    /// Adds <see cref="FirstPersonSway"/> to the player's Cinemachine camera after it has been placed on the eyes. It
    /// lives on the camera, not on the follow target, because <see cref="MouseRotator"/> integrates the target's
    /// rotation every frame and would take the sway in as mouse look. Only first person moves: the motion fades out
    /// as the camera eases into the third-person orbit.
    /// </summary>
    [AddComponentMenu("Tower of Babel/First Person Camera Sway")]
    public sealed class FirstPersonCameraSway : CinemachineExtension
    {
        [SerializeField] private FirstPersonSway sway = new();

        private PlayerFollower follower;
        private int lastFrame = -1;

        /// <summary>Degrees the sway adds to the field of view; the settings applier puts it on the camera.</summary>
        public static float FieldOfViewOffset { get; private set; }

        public FirstPersonSway Sway => sway;

        private void OnDisable()
        {
            FieldOfViewOffset = 0f;
            sway.Reset();
        }

        protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage,
            ref CameraState state, float deltaTime)
        {
            if (stage != CinemachineCore.Stage.Finalize || !Application.isPlaying) return;
            // The pipeline can run more than once a frame (blends): simulate once, apply every time.
            if (lastFrame != Time.frameCount)
            {
                lastFrame = Time.frameCount;
                Simulate(vcam.Follow);
            }
            state.PositionCorrection += state.GetCorrectedOrientation() * sway.Offset;
            state.OrientationCorrection *= Quaternion.Euler(sway.Euler);
        }

        private void Simulate(Transform target)
        {
            if (follower == null || follower.transform != target)
                follower = target != null ? target.GetComponent<PlayerFollower>() : null;
            PlayerVisuals visuals = follower != null ? follower.Visuals : null;
            float weight = follower != null ? (1f - follower.ThirdPersonAmount) * (follower.MovementCamera ? 1f : 0f) : 0f;
            Vector2 velocity = visuals != null ? visuals.BlendVelocity : Vector2.zero;
            bool grounded = visuals == null || visuals.IsGrounded;
            sway.Tick(Time.deltaTime, velocity, grounded, weight);
            FieldOfViewOffset = sway.FieldOfView;
        }
    }
}
