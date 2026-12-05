using System.Collections.Generic;
using TowerOfBabel.Buildings;
using TowerOfBabel.Settings;
using UnityEngine;

namespace TowerOfBabel
{
    /// <summary>
    /// Sits the local player on a <see cref="Bench"/> seat and stands them up again. While seated the character
    /// controller is off, the player root eases onto the seat anchor and stays there, the avatar plays the sitting
    /// pose (which replicates as <see cref="Players.PlayerAnimationState.Sit"/>), walking is locked and the camera
    /// stays free. Moving, jumping or pressing interact stands the player up in front of the seat. Leaving also
    /// happens on its own if the bench stops being complete or is unloaded.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerSeating : MonoBehaviour
    {
        private static readonly List<PlayerSeating> SeatedPlayers = new();

        [Tooltip("Seconds the player root takes to settle onto the seat.")]
        [SerializeField, Min(0f)] private float settleDuration = .3f;
        [Tooltip("Stick or key travel that counts as moving off the seat.")]
        [SerializeField, Range(.05f, 1f)] private float standUpMoveThreshold = .2f;

        private CharacterController characterController;
        private PlayerControlStateMachine stateMachine;
        private PlayerVisuals visuals;
        private Bench bench;
        private int seatIndex = -1;
        private Vector3 settleFromPosition;
        private Quaternion settleFromRotation;
        private float settleElapsed;
        private int stoodUpFrame = -1;

        public bool IsSeated => bench != null && seatIndex >= 0;
        public Bench Bench => bench;
        public int SeatIndex => seatIndex;
        /// <summary>True while seated and on the frame the player stood up, so that key press starts nothing else.</summary>
        public bool BlocksInteraction => IsSeated || stoodUpFrame == Time.frameCount;

        /// <summary>The seating of the player that owns <paramref name="interactor"/>, added on first use.</summary>
        public static PlayerSeating For(GameObject interactor)
        {
            var controller = interactor.GetComponentInParent<PlayerController>();
            GameObject owner = controller != null ? controller.gameObject : interactor;
            return owner.TryGetComponent(out PlayerSeating seating) ? seating : owner.AddComponent<PlayerSeating>();
        }

        /// <summary>True when a local player other than <paramref name="ignore"/> sits on that seat.</summary>
        public static bool IsSeatTakenLocally(Bench bench, int index, PlayerSeating ignore = null)
        {
            foreach (PlayerSeating seated in SeatedPlayers)
                if (seated != null && seated != ignore && seated.bench == bench && seated.seatIndex == index)
                    return true;
            return false;
        }

        /// <summary>Whether this frame's input asks a seated player to get up.</summary>
        public static bool WantsToStand(Vector2 move, bool jumpPressed, bool interactPressed, float moveThreshold = .2f) =>
            interactPressed || jumpPressed || move.sqrMagnitude >= moveThreshold * moveThreshold;

        private void Awake() => ResolveReferences();

        private void ResolveReferences()
        {
            if (characterController == null) characterController = GetComponent<CharacterController>();
            if (stateMachine == null) stateMachine = GetComponent<PlayerControlStateMachine>();
            if (visuals == null) visuals = GetComponentInChildren<PlayerVisuals>(true);
        }

        /// <summary>Sits on the free seat of <paramref name="target"/> nearest to the player. False if none is free.</summary>
        public bool TrySit(Bench target)
        {
            if (IsSeated || target == null || !target.IsComplete) return false;
            int index = target.FindFreeSeat(transform.position, this);
            if (index < 0) return false;
            ResolveReferences();

            bench = target;
            seatIndex = index;
            if (!SeatedPlayers.Contains(this)) SeatedPlayers.Add(this);
            settleFromPosition = transform.position;
            settleFromRotation = transform.rotation;
            settleElapsed = 0f;
            if (characterController != null) characterController.enabled = false;
            stateMachine?.SetSeated(true);
            visuals?.SetSitting(true);
            PlayerFollower.For(transform)?.SetFollowHeadBone(true);
            if (settleDuration <= 0f || !Application.isPlaying) SnapToSeat();
            return true;
        }

        /// <summary>Gets up and steps in front of the seat. Does nothing when not seated.</summary>
        public void StandUp()
        {
            if (bench == null && seatIndex < 0) return;
            Bench left = bench;
            int index = seatIndex;
            bench = null;
            seatIndex = -1;
            SeatedPlayers.Remove(this);
            stoodUpFrame = Time.frameCount;

            if (left != null && index >= 0 && index < left.SeatCount)
            {
                Transform seat = left.GetSeat(index);
                Vector3 forward = seat.forward; forward.y = 0f;
                transform.SetPositionAndRotation(left.StandPoint(index),
                    forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward, Vector3.up) : transform.rotation);
            }
            if (characterController != null) characterController.enabled = true;
            visuals?.SetSitting(false);
            PlayerFollower.For(transform)?.SetFollowHeadBone(false);
            stateMachine?.SetSeated(false);
        }

        private void Update()
        {
            if (!IsSeated)
            {
                if (bench != null || seatIndex >= 0) StandUp();
                return;
            }
            if (!bench.IsComplete)
            {
                StandUp();
                return;
            }
            bool modal = stateMachine != null && stateMachine.IsModalInputLocked;
            if (!modal && WantsToStand(GameInput.Move, GameInput.JumpPressed, GameInput.InteractPressed, standUpMoveThreshold))
            {
                StandUp();
                return;
            }

            settleElapsed += Time.deltaTime;
            if (settleElapsed >= settleDuration) { SnapToSeat(); return; }
            float t = Mathf.SmoothStep(0f, 1f, settleElapsed / settleDuration);
            Transform seat = bench.GetSeat(seatIndex);
            transform.SetPositionAndRotation(Vector3.Lerp(settleFromPosition, seat.position, t),
                Quaternion.Slerp(settleFromRotation, SeatRotation(seat), t));
        }

        private void SnapToSeat()
        {
            Transform seat = bench.GetSeat(seatIndex);
            transform.SetPositionAndRotation(seat.position, SeatRotation(seat));
        }

        private static Quaternion SeatRotation(Transform seat)
        {
            Vector3 forward = seat.forward; forward.y = 0f;
            return forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward, Vector3.up) : seat.rotation;
        }

        private void OnDisable()
        {
            if (IsSeated) StandUp();
            SeatedPlayers.Remove(this);
        }
    }
}
