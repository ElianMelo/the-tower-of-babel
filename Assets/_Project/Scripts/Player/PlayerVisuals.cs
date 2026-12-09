using System.Collections.Generic;
using TowerOfBabel.Players;
using UnityEngine;

namespace TowerOfBabel
{
    /// <summary>
    /// Drives the avatar's humanoid animator for the local player and for remote players alike.
    /// <list type="bullet">
    /// <item>Locomotion: the avatar's own planar velocity (from its motion, so remote avatars match) feeds a
    /// directional blend tree of walk, strafe, run and sprint clips.</item>
    /// <item>Actions: work, dances and the jump are <see cref="PlayerAnimationTrigger"/>s, replicated with a sequence
    /// number. Their byte is the animator's <c>ActionId</c>; bit 7 mirrors the clip for left-side targets.</item>
    /// <item>Idle life: while idle the avatar shifts weight and looks around now and then, sits on the ground after a
    /// while and lies down after longer. Each client runs this from the replicated idle state, so it is not sent.</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public class PlayerVisuals : MonoBehaviour
    {
        public const string WalkingParameter = "Walking", RunningParameter = "Running", SittingParameter = "Sitting",
            SitDownParameter = "SitDown", GroundedParameter = "Grounded", MoveXParameter = "MoveX", MoveZParameter = "MoveZ",
            MoveSpeedScaleParameter = "MoveSpeedScale", MirrorParameter = "Mirror", ActionIdParameter = "ActionId",
            ActionParameter = "Action", CancelParameter = "CancelAnimation", JumpParameter = "Jump",
            IdleBreakParameter = "IdleBreak", IdleVariantParameter = "IdleVariant", RelaxParameter = "Relax";
        public const int IdleVariantCount = 4;

        private static readonly int WalkingHash = Animator.StringToHash(WalkingParameter);
        private static readonly int RunningHash = Animator.StringToHash(RunningParameter);
        private static readonly int SittingHash = Animator.StringToHash(SittingParameter);
        private static readonly int SitDownHash = Animator.StringToHash(SitDownParameter);
        private static readonly int GroundedHash = Animator.StringToHash(GroundedParameter);
        private static readonly int MoveXHash = Animator.StringToHash(MoveXParameter);
        private static readonly int MoveZHash = Animator.StringToHash(MoveZParameter);
        private static readonly int MoveSpeedScaleHash = Animator.StringToHash(MoveSpeedScaleParameter);
        private static readonly int MirrorHash = Animator.StringToHash(MirrorParameter);
        private static readonly int ActionIdHash = Animator.StringToHash(ActionIdParameter);
        private static readonly int ActionHash = Animator.StringToHash(ActionParameter);
        private static readonly int CancelHash = Animator.StringToHash(CancelParameter);
        private static readonly int JumpHash = Animator.StringToHash(JumpParameter);
        private static readonly int IdleBreakHash = Animator.StringToHash(IdleBreakParameter);
        private static readonly int IdleVariantHash = Animator.StringToHash(IdleVariantParameter);
        private static readonly int RelaxHash = Animator.StringToHash(RelaxParameter);

        private static readonly (string name, AnimatorControllerParameterType type)[] RequiredParameters =
        {
            (WalkingParameter, AnimatorControllerParameterType.Bool), (RunningParameter, AnimatorControllerParameterType.Bool),
            (SittingParameter, AnimatorControllerParameterType.Bool), (SitDownParameter, AnimatorControllerParameterType.Trigger),
            (GroundedParameter, AnimatorControllerParameterType.Bool), (MoveXParameter, AnimatorControllerParameterType.Float),
            (MoveZParameter, AnimatorControllerParameterType.Float), (MoveSpeedScaleParameter, AnimatorControllerParameterType.Float),
            (MirrorParameter, AnimatorControllerParameterType.Bool), (ActionIdParameter, AnimatorControllerParameterType.Int),
            (ActionParameter, AnimatorControllerParameterType.Trigger), (CancelParameter, AnimatorControllerParameterType.Trigger),
            (JumpParameter, AnimatorControllerParameterType.Trigger), (IdleBreakParameter, AnimatorControllerParameterType.Trigger),
            (IdleVariantParameter, AnimatorControllerParameterType.Int), (RelaxParameter, AnimatorControllerParameterType.Int)
        };

        [SerializeField] private Animator animator;
        [Tooltip("Collapses the head bone only for the locally controlled first-person avatar.")]
        [SerializeField] private bool hideHeadForLocalPlayer = true;

        [Header("Locomotion")]
        [Tooltip("World speed (m/s) of the blend tree's fastest ring (the sprint clips). Moving faster plays the clips faster.")]
        [SerializeField, Min(.1f)] private float fastestBlendSpeed = 6.47f;
        [Tooltip("Seconds the blend velocity takes to follow the avatar's real velocity.")]
        [SerializeField, Min(0f)] private float velocityDamping = .08f;
        [Tooltip("Seconds without ground, when not jumping, before the fall pose plays.")]
        [SerializeField, Min(0f)] private float airborneDelay = .25f;

        [Header("Seated")]
        [Tooltip("Avatar offset in the player root's space while seated, so the sitting clip's hips rest on the seat.")]
        [SerializeField] private Vector3 seatedOffset = new(0f, 0f, .32f);
        [SerializeField, Min(.01f)] private float seatedOffsetBlend = .45f;

        [Header("Idle life")]
        [Tooltip("Seconds between spontaneous idle moves (look around, shift weight), picked at random in this range.")]
        [SerializeField] private Vector2 idleBreakInterval = new(9f, 18f);
        [Tooltip("Idle seconds before the avatar sits down on the ground to relax.")]
        [SerializeField, Min(1f)] private float relaxSitDelay = 45f;
        [Tooltip("Idle seconds before the relaxing avatar lies down for a nap.")]
        [SerializeField, Min(1f)] private float relaxSleepDelay = 150f;

        [Header("Reach")]
        [Tooltip("Seconds the work-reach hand lift takes to blend in and out.")]
        [SerializeField, Min(.01f)] private float handLiftBlend = .3f;

        private Transform hiddenHead;
        private Vector3 hiddenHeadScale = Vector3.one;
        private bool walking;
        private bool running;
        private bool sitting;
        private bool grounded = true;
        private float airborneTime;
        private bool actionActive;
        private bool actionCancelableByMovement;
        private PlayerAnimationTrigger pendingTrigger;
        private PlayerAnimationState pendingState;
        private bool pendingCancelableByMovement;
        private int pendingAfterFrame;
        private uint lastAppliedRemoteTriggerSequence;
        private bool hasAppliedRemoteTriggerSequence;
        private Vector3 restLocalPosition;
        private float seatedBlend;
        private Vector3 lastPosition;
        private bool hasLastPosition;
        private Vector2 blendVelocity;
        private float handLift;
        private float idleTime;
        private float nextIdleBreak;
        private int lastIdleVariant;
        private bool jumpLeftGround;
        private float jumpElapsed;
        private const float MaxGroundedJump = .4f;

        public PlayerAnimationState CurrentAnimationState { get; private set; } = PlayerAnimationState.Idle;
        public PlayerAnimationTrigger LatestTrigger { get; private set; }
        public uint TriggerSequence { get; private set; }
        /// <summary>The action now playing (work, dance or jump), or None.</summary>
        public PlayerAnimationTrigger CurrentAction { get; private set; }
        /// <summary>True while the avatar holds the sitting pose on a bench.</summary>
        public bool IsSitting => sitting;
        /// <summary>0 standing, 1 sitting on the ground, 2 lying down. Local to each client.</summary>
        public int RelaxStage { get; private set; }
        /// <summary>Spontaneous idle moves started since this avatar spawned.</summary>
        public int IdleBreaksPlayed { get; private set; }
        public int LastIdleVariant => lastIdleVariant;
        /// <summary>Planar velocity (x right, y forward, m/s) fed to the locomotion blend tree.</summary>
        public Vector2 BlendVelocity => blendVelocity;
        /// <summary>On the ground for the animator: false from a jump's take-off, or after a short time airborne.</summary>
        public bool IsGrounded => grounded;
        public float FastestBlendSpeed => fastestBlendSpeed;
        public Vector3 SeatedOffset => seatedOffset;

        private bool HasAnimator => animator != null && animator.runtimeAnimatorController != null;

        private void Awake()
        {
            if (animator == null)
                animator = GetComponent<Animator>();
            restLocalPosition = transform.localPosition;
            ScheduleNextIdleBreak();
            HideLocalPlayerHead();
            ValidateAnimatorParameters();
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (pendingTrigger != PlayerAnimationTrigger.None && Time.frameCount > pendingAfterFrame)
            {
                PlayerAnimationTrigger trigger = pendingTrigger;
                PlayerAnimationState state = pendingState;
                bool cancelableByMovement = pendingCancelableByMovement;
                ClearPendingTrigger();
                FireTrigger(trigger);
                BeginAction(trigger, state, cancelableByMovement);
            }

            UpdateBlendVelocity(deltaTime);
            UpdateSeatedOffset(deltaTime);
            TickIdle(deltaTime);
        }

        /// <summary>Local player: the controller reports movement flags and ground contact every frame.</summary>
        public void SetMovement(bool isWalking, bool isRunning, bool isGrounded)
        {
            bool nextRunning = isRunning;
            bool nextWalking = isWalking && !nextRunning;
            bool movementStarted = (nextWalking || nextRunning) && !walking && !running;

            walking = nextWalking;
            running = nextRunning;
            SetBool(WalkingHash, walking);
            SetBool(RunningHash, running);

            airborneTime = isGrounded ? 0f : airborneTime + Time.deltaTime;
            bool jumping = CurrentAnimationState == PlayerAnimationState.Jump && actionActive;
            if (jumping)
            {
                // The take-off frame still reads grounded; the jump ends on the first landing after leaving the ground.
                jumpElapsed += Time.deltaTime;
                if (!isGrounded) jumpLeftGround = true;
                if (isGrounded && (jumpLeftGround || jumpElapsed > MaxGroundedJump))
                {
                    jumping = false;
                    actionActive = false;
                    actionCancelableByMovement = false;
                    CurrentAction = PlayerAnimationTrigger.None;
                }
            }
            SetGrounded(!jumping && (isGrounded || airborneTime < airborneDelay));

            if (movementStarted && actionActive && actionCancelableByMovement)
                CancelAnimation();

            if (!actionActive && pendingTrigger == PlayerAnimationTrigger.None)
                CurrentAnimationState = GetLocomotionState();
        }

        /// <summary>
        /// Holds or releases the sitting pose. Sitting ends any action, stops the walk cycle and reports
        /// <see cref="PlayerAnimationState.Sit"/> until released; the network copies that state to remote avatars.
        /// </summary>
        public void SetSitting(bool value)
        {
            if (sitting == value)
                return;

            ClearPendingTrigger();
            sitting = value;
            walking = false;
            running = false;
            actionActive = false;
            actionCancelableByMovement = false;
            CurrentAction = PlayerAnimationTrigger.None;
            SetBool(WalkingHash, false);
            SetBool(RunningHash, false);
            SetBool(SittingHash, value);
            if (value) SetTrigger(SitDownHash);
            else ResetTrigger(SitDownHash);
            SetRelax(0);
            CurrentAnimationState = GetLocomotionState();
        }

        public void PlayJump() => PlayAction(PlayerAnimationTrigger.Jump, PlayerAnimationState.Jump, false);

        /// <summary>Plays a dance from the emote wheel. Moving ends it.</summary>
        public void PlayEmote(PlayerAnimationTrigger trigger)
        {
            if (!IsEmote(trigger))
            {
                Debug.LogWarning($"{trigger} is not an emote animation.", this);
                return;
            }

            PlayAction(trigger, PlayerAnimationState.Dance, true);
        }

        /// <summary>Plays a build, gather or process loop until <see cref="CancelAnimation"/>.</summary>
        public void PlayWork(PlayerAnimationTrigger trigger)
        {
            if (!PlayerAnimationTriggers.IsWork(trigger))
            {
                Debug.LogWarning($"{trigger} is not a work animation.", this);
                return;
            }

            PlayAction(trigger, PlayerAnimationTriggers.StateFor(trigger), true);
        }

        /// <summary>Plays a fishing action (see <see cref="PlayerAnimationTrigger.FishCast"/>). Moving ends it.</summary>
        public void PlayFishing(PlayerAnimationTrigger trigger)
        {
            if (!PlayerAnimationTriggers.IsFishing(trigger))
            {
                Debug.LogWarning($"{trigger} is not a fishing animation.", this);
                return;
            }

            PlayAction(trigger, PlayerAnimationState.Fish, true);
        }

        public void CancelAnimation()
        {
            CancelWithoutRecording();
            RecordTrigger(PlayerAnimationTrigger.CancelAnimation);
        }

        public void ApplyNetworkAnimation(PlayerAnimationState state, PlayerAnimationTrigger trigger, uint triggerSequence)
        {
            bool nextSitting = state == PlayerAnimationState.Sit;
            if (nextSitting != sitting)
                SetSitting(nextSitting);
            walking = state == PlayerAnimationState.Walk;
            running = state == PlayerAnimationState.Run;
            SetBool(WalkingHash, walking);
            SetBool(RunningHash, running);
            SetGrounded(state != PlayerAnimationState.Jump);

            if (!hasAppliedRemoteTriggerSequence || triggerSequence != lastAppliedRemoteTriggerSequence)
            {
                hasAppliedRemoteTriggerSequence = true;
                lastAppliedRemoteTriggerSequence = triggerSequence;
                if (trigger == PlayerAnimationTrigger.CancelAnimation)
                {
                    CancelWithoutRecording();
                    LatestTrigger = trigger;
                }
                else if (trigger != PlayerAnimationTrigger.None && !sitting && state == PlayerAnimationTriggers.StateFor(trigger))
                {
                    PlayActionInternal(trigger, state, PlayerAnimationTriggers.IsCancelableByMovement(trigger));
                    LatestTrigger = trigger;
                }
            }

            if (!actionActive && pendingTrigger == PlayerAnimationTrigger.None)
                CurrentAnimationState = state;
        }

        public void ResetNetworkAnimation()
        {
            ClearPendingTrigger();
            walking = false;
            running = false;
            sitting = false;
            actionActive = false;
            actionCancelableByMovement = false;
            CurrentAction = PlayerAnimationTrigger.None;
            CurrentAnimationState = PlayerAnimationState.Idle;
            LatestTrigger = PlayerAnimationTrigger.None;
            hasAppliedRemoteTriggerSequence = false;
            lastAppliedRemoteTriggerSequence = 0u;
            hasLastPosition = false;
            blendVelocity = Vector2.zero;
            seatedBlend = 0f;
            transform.localPosition = restLocalPosition;
            SetBool(WalkingHash, false);
            SetBool(RunningHash, false);
            SetBool(SittingHash, false);
            SetGrounded(true);
            SetRelax(0);
            idleTime = 0f;
            SetTrigger(CancelHash);
        }

        public static bool IsEmote(PlayerAnimationTrigger trigger) => PlayerAnimationTriggers.IsDance(trigger);

        /// <summary>
        /// Advances the idle life: spontaneous idle moves at random intervals, then sitting on the ground and lying
        /// down after long idling. Anything but standing idle resets it. Runs every frame; public for tests.
        /// </summary>
        public void TickIdle(float deltaTime)
        {
            bool idle = CurrentAnimationState == PlayerAnimationState.Idle && !actionActive && !sitting && grounded &&
                        pendingTrigger == PlayerAnimationTrigger.None;
            if (!idle)
            {
                if (idleTime > 0f || RelaxStage != 0)
                {
                    idleTime = 0f;
                    SetRelax(0);
                    ResetTrigger(IdleBreakHash);
                    ScheduleNextIdleBreak();
                }
                return;
            }

            idleTime += deltaTime;
            int stage = idleTime >= relaxSleepDelay ? 2 : idleTime >= relaxSitDelay ? 1 : 0;
            if (stage != RelaxStage)
                SetRelax(stage);
            if (stage == 0 && idleTime >= nextIdleBreak)
            {
                int variant = Random.Range(1, IdleVariantCount + 1);
                if (variant == lastIdleVariant) variant = variant % IdleVariantCount + 1;
                lastIdleVariant = variant;
                SetInteger(IdleVariantHash, variant);
                SetTrigger(IdleBreakHash);
                IdleBreaksPlayed++;
                nextIdleBreak = idleTime + Random.Range(idleBreakInterval.x, Mathf.Max(idleBreakInterval.x, idleBreakInterval.y));
            }
        }

        private void ScheduleNextIdleBreak() =>
            nextIdleBreak = Random.Range(idleBreakInterval.x, Mathf.Max(idleBreakInterval.x, idleBreakInterval.y));

        private void SetRelax(int stage)
        {
            RelaxStage = stage;
            SetInteger(RelaxHash, stage);
        }

        private void UpdateBlendVelocity(float deltaTime)
        {
            Vector3 position = transform.position;
            Vector2 target = Vector2.zero;
            if (hasLastPosition && deltaTime > 1e-5f && (walking || running))
            {
                Vector3 local = transform.InverseTransformDirection(position - lastPosition) / deltaTime;
                // InverseTransformDirection ignores scale, so this stays in metres per second.
                target = new Vector2(local.x, local.z);
                if (target.sqrMagnitude > 900f) target = Vector2.zero; // A teleport, not a step.
            }
            lastPosition = position;
            hasLastPosition = true;

            float blend = velocityDamping <= 0f ? 1f : 1f - Mathf.Exp(-deltaTime / velocityDamping);
            blendVelocity = Vector2.Lerp(blendVelocity, target, blend);
            float speed = blendVelocity.magnitude;
            SetFloat(MoveXHash, blendVelocity.x);
            SetFloat(MoveZHash, blendVelocity.y);
            SetFloat(MoveSpeedScaleHash, Mathf.Max(1f, speed / fastestBlendSpeed));
        }

        private void UpdateSeatedOffset(float deltaTime)
        {
            if (!sitting && seatedBlend == 0f)
                return;
            // Leaving a seat teleports the player in front of it, so the offset drops at once.
            seatedBlend = sitting ? Mathf.MoveTowards(seatedBlend, 1f, deltaTime / seatedOffsetBlend) : 0f;
            transform.localPosition = restLocalPosition + seatedOffset * Mathf.SmoothStep(0f, 1f, seatedBlend);
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (!HasAnimator || !animator.isHuman) return;
            float target = actionActive ? PlayerAnimationTriggers.HandLift(CurrentAction) : 0f;
            handLift = Mathf.MoveTowards(handLift, target, Time.deltaTime * .5f / handLiftBlend);
            if (handLift <= 1e-4f) return;
            foreach (AvatarIKGoal goal in new[] { AvatarIKGoal.LeftHand, AvatarIKGoal.RightHand })
            {
                animator.SetIKPosition(goal, animator.GetIKPosition(goal) + Vector3.up * handLift);
                animator.SetIKPositionWeight(goal, 1f);
            }
        }

        private void PlayAction(PlayerAnimationTrigger trigger, PlayerAnimationState state, bool cancelableByMovement)
        {
            PlayActionInternal(trigger, state, cancelableByMovement);
            RecordTrigger(trigger);
        }

        private void PlayActionInternal(PlayerAnimationTrigger trigger, PlayerAnimationState state,
            bool cancelableByMovement)
        {
            bool replacesAction = actionActive || pendingTrigger != PlayerAnimationTrigger.None || walking || running;
            if (replacesAction && trigger != PlayerAnimationTrigger.Jump)
            {
                CancelWithoutRecording();
                walking = false;
                running = false;
                SetBool(WalkingHash, false);
                SetBool(RunningHash, false);
                pendingTrigger = trigger;
                pendingState = state;
                pendingCancelableByMovement = cancelableByMovement;
                pendingAfterFrame = Time.frameCount;
                BeginAction(trigger, state, cancelableByMovement);
                return;
            }

            FireTrigger(trigger);
            BeginAction(trigger, state, cancelableByMovement);
        }

        private void BeginAction(PlayerAnimationTrigger trigger, PlayerAnimationState state, bool cancelableByMovement)
        {
            if (trigger == PlayerAnimationTrigger.Jump)
            {
                jumpLeftGround = false;
                jumpElapsed = 0f;
            }
            CurrentAnimationState = state;
            CurrentAction = trigger;
            actionActive = true;
            actionCancelableByMovement = cancelableByMovement;
        }

        private void CancelWithoutRecording()
        {
            ClearPendingTrigger();
            SetTrigger(CancelHash);
            ResetTrigger(ActionHash);
            actionActive = false;
            actionCancelableByMovement = false;
            CurrentAction = PlayerAnimationTrigger.None;
            CurrentAnimationState = GetLocomotionState();
        }

        private void RecordTrigger(PlayerAnimationTrigger trigger)
        {
            LatestTrigger = trigger;
            TriggerSequence++;
        }

        private void FireTrigger(PlayerAnimationTrigger trigger)
        {
            switch (trigger)
            {
                case PlayerAnimationTrigger.None:
                    return;
                case PlayerAnimationTrigger.CancelAnimation:
                    SetTrigger(CancelHash);
                    return;
                case PlayerAnimationTrigger.Jump:
                    ResetTrigger(CancelHash);
                    SetGrounded(false);
                    SetTrigger(JumpHash);
                    return;
                default:
                    ResetTrigger(CancelHash);
                    SetBool(MirrorHash, PlayerAnimationTriggers.IsMirrored(trigger));
                    SetInteger(ActionIdHash, (byte)PlayerAnimationTriggers.WithoutMirror(trigger));
                    SetTrigger(ActionHash);
                    return;
            }
        }

        private void SetGrounded(bool value)
        {
            grounded = value;
            SetBool(GroundedHash, value);
        }

        private void SetBool(int parameterHash, bool value)
        {
            if (HasAnimator) animator.SetBool(parameterHash, value);
        }

        private void SetFloat(int parameterHash, float value)
        {
            if (HasAnimator) animator.SetFloat(parameterHash, value);
        }

        private void SetInteger(int parameterHash, int value)
        {
            if (HasAnimator) animator.SetInteger(parameterHash, value);
        }

        private void SetTrigger(int parameterHash)
        {
            if (HasAnimator) animator.SetTrigger(parameterHash);
        }

        private void ResetTrigger(int parameterHash)
        {
            if (HasAnimator) animator.ResetTrigger(parameterHash);
        }

        private PlayerAnimationState GetLocomotionState()
        {
            if (sitting)
                return PlayerAnimationState.Sit;
            if (running)
                return PlayerAnimationState.Run;
            return walking ? PlayerAnimationState.Walk : PlayerAnimationState.Idle;
        }

        private void ClearPendingTrigger()
        {
            pendingTrigger = PlayerAnimationTrigger.None;
            pendingState = PlayerAnimationState.Idle;
            pendingCancelableByMovement = false;
            pendingAfterFrame = 0;
        }

        private void ValidateAnimatorParameters()
        {
            if (!HasAnimator)
                return;

            Dictionary<string, AnimatorControllerParameterType> parameters = new();
            foreach (AnimatorControllerParameter parameter in animator.parameters)
                parameters[parameter.name] = parameter.type;

            foreach ((string parameterName, AnimatorControllerParameterType expectedType) in RequiredParameters)
                if (!parameters.TryGetValue(parameterName, out AnimatorControllerParameterType actualType) || actualType != expectedType)
                    Debug.LogError($"Animator on {name} must contain a {expectedType} parameter named '{parameterName}'.", this);
        }

        private void HideLocalPlayerHead()
        {
            if (!hideHeadForLocalPlayer || GetComponentInParent<PlayerController>() == null)
                return;

            Transform head = FindHeadTransform();
            if (head != null)
            {
                hiddenHead = head;
                hiddenHeadScale = head.localScale;
                head.localScale = Vector3.zero;
            }
            else
                Debug.LogWarning("Could not find the local player's head bone to hide it.", this);
        }

        /// <summary>True unless the local avatar's head is collapsed for the first-person camera.</summary>
        public bool IsLocalHeadVisible => hiddenHead == null || hiddenHead.localScale != Vector3.zero;

        /// <summary>The head bone collapsed for the first-person camera (null when it never was), and its shown scale.</summary>
        public Transform HiddenHead => hiddenHead;
        public Vector3 ShownHeadScale => hiddenHeadScale;

        /// <summary>
        /// Shows the local avatar's head while the camera is behind it (third person) and collapses it again in first
        /// person. Does nothing for avatars whose head was never hidden.
        /// </summary>
        public void SetLocalHeadVisible(bool visible)
        {
            if (hiddenHead != null)
                hiddenHead.localScale = visible ? hiddenHeadScale : Vector3.zero;
        }

        private Transform FindHeadTransform()
        {
            if (animator != null && animator.isHuman)
            {
                Transform humanoidHead = animator.GetBoneTransform(HumanBodyBones.Head);
                if (humanoidHead != null)
                    return humanoidHead;
            }

            foreach (Transform candidate in GetComponentsInChildren<Transform>(true))
            {
                if (candidate.name == "mixamorig:Head" || candidate.name == "Head" || candidate.name == "Bip001 Head")
                    return candidate;
            }

            return null;
        }
    }
}
