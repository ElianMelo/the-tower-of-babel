using UnityEngine;
using TowerOfBabel;
using TowerOfBabel.Resources.Interaction;
using TowerOfBabel.Cheats;
using TowerOfBabel.Networking.Upgrades;
using TowerOfBabel.Settings;

[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour, IPlayerControlLock
{
    [Header("References")]
    [Tooltip("The camera used for looking around. If left empty, will try to find a child camera.")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private PlayerVisuals playerVisuals;

    [Header("Movement")]
    // Both speeds are the natural pace of the clips they play, so nothing looks sped up and the feet do not slide.
    // PlayerAnimatorBuilder writes the measured values into the player prefab.
    [Tooltip("Regular movement (m/s): the run clips' natural pace.")]
    [SerializeField] private float walkSpeed = 4.32f;
    [Tooltip("Forward movement while running is toggled on with Sprint (Shift) (m/s): the sprint clips' natural pace. " +
             "Strafing and backing up stay at the regular speed, which the side and back run clips cover.")]
    [SerializeField] private float sprintSpeed = 6.47f;
    [SerializeField] private float crouchSpeed = 1.2f;
    [SerializeField] private float acceleration = 12f;
    [SerializeField] private float airControlMultiplier = 0.5f;

    [Header("Jumping & Gravity")]
    [SerializeField] private float jumpHeight = 1.2f;
    [SerializeField] private float gravity = -19.62f;
    [SerializeField] private float groundedGravity = -2f;
    [SerializeField] private int extraJumps = 0;

    [Header("Ground Check")]
    [SerializeField] private LayerMask groundMask = ~0;
    [SerializeField] private float groundCheckDistance = 0.15f;
    [Tooltip("Radius offset for the ground check sphere. Slightly smaller than controller.radius prevents false positives on walls.")]
    [SerializeField] private float groundCheckRadiusOffset = 0.05f;

    [Header("Jump Feel")]
    [Tooltip("Time after leaving ground where you can still jump (seconds).")]
    [SerializeField] private float coyoteTime = 0.1f;
    [Tooltip("Time before landing where a jump press is buffered (seconds).")]
    [SerializeField] private float jumpBufferTime = 0.1f;

    [Header("Crouching")]
    [SerializeField] private bool allowCrouch = true;
    [SerializeField] private float standingHeight = 2f;
    [SerializeField] private float crouchingHeight = 1f;
    [SerializeField] private float crouchTransitionSpeed = 10f;

    [Header("Mouse Look")]
    [SerializeField] private float mouseSensitivity = 2f;
    [SerializeField] private float minPitch = -85f;
    [SerializeField] private float maxPitch = 85f;
    [SerializeField] private bool lockCursor = true;

    private CharacterController controller;
    private Vector3 velocity;
    private Vector3 currentHorizontalVelocity;
    private float pitch;
    private bool isCrouching;
    private int jumpsRemaining;
    private float targetHeight;
    private Vector3 originalCameraLocalPos;

    // Ground state
    private bool isGrounded;
    private float coyoteTimeCounter;
    private float jumpBufferCounter;
    private bool controlsLocked;
    private bool isSprinting;
    private bool runToggled;
    private MouseRotator freeLookCamera;
    private bool turningToCamera;

    /// <summary>Running is a toggle: each Sprint (Shift) press switches between walking and running.</summary>
    public bool IsRunToggled => runToggled;
    public void ToggleRun() => runToggled = !runToggled;
    private float Stat(CheatStat stat) => NetworkUpgradeService.Instance != null ? NetworkUpgradeService.Instance.GetLocalCheatStat(stat) : CheatProfile.Default(stat);
    /// <summary>The General board's movement speed bonus (1 without upgrades).</summary>
    private float GeneralSpeed => NetworkUpgradeService.Instance != null ? NetworkUpgradeService.Instance.LocalMoveSpeedMultiplier : 1f;
    private int EffectiveExtraJumps => extraJumps + (int)Stat(CheatStat.ExtraJumps);

    private void Awake()
    {
        controller = GetComponent<CharacterController>();

        if (playerCamera == null)
            playerCamera = GetComponentInChildren<Camera>();
        if (playerVisuals == null)
            playerVisuals = GetComponentInChildren<PlayerVisuals>(true);

        if (playerCamera != null)
            originalCameraLocalPos = playerCamera.transform.localPosition;

        targetHeight = standingHeight;
        controller.height = standingHeight;
        jumpsRemaining = EffectiveExtraJumps;
    }

    private void Start()
    {
        if (lockCursor)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void Update()
    {
        if (controlsLocked)
            return;

        // HandleMouseLook();
        // HandleCrouch();

        // Update ground state BEFORE movement
        UpdateGroundState();

        HandleJumpAndGravity();
        HandleMovement();

        // Apply combined movement in a single Move() call
        Vector3 finalMotion = currentHorizontalVelocity + velocity;
        controller.Move(finalMotion * Time.deltaTime);
        AlignForwardWithCamera(Time.deltaTime);
        UpdatePlayerVisuals();

        // Escape opens the settings; the mouse cursor has its own remappable key (the key left of 1 by default).
        if (GameInput.ToggleCursorPressed)
            ToggleCursorLock();
    }

    public void SetControlLocked(bool locked)
    {
        controlsLocked = locked;
        currentHorizontalVelocity = Vector3.zero;
        velocity = Vector3.zero;
        isSprinting = false;
        playerVisuals?.SetMovement(false, false, isGrounded);
    }

    private void UpdateGroundState()
    {
        // SphereCast from slightly above the bottom of the controller downward
        Vector3 sphereOrigin = transform.position + Vector3.up * (controller.radius - groundCheckRadiusOffset);
        float checkDistance = groundCheckDistance + groundCheckRadiusOffset;

        isGrounded = Physics.SphereCast(
            sphereOrigin,
            controller.radius - groundCheckRadiusOffset,
            Vector3.down,
            out _,
            checkDistance,
            groundMask,
            QueryTriggerInteraction.Ignore
        );

        // Also check if the controller itself thinks it's grounded as a fallback
        if (!isGrounded && controller.isGrounded)
            isGrounded = true;
    }

    private void HandleMouseLook()
    {
        if (playerCamera == null) return;

        float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
        float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;

        transform.Rotate(Vector3.up * mouseX);

        pitch -= mouseY;
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        playerCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    private void HandleMovement()
    {
        Vector2 move = GameInput.Move;
        float inputX = move.x;
        float inputZ = move.y;

        // Free look turns only the camera, so the keys then move the player the way it faces instead.
        Transform camTransform = IsFreeLooking ? transform
            : playerCamera != null ? playerCamera.transform : Camera.main.transform;
        Vector3 inputDirection = (camTransform.right * inputX + camTransform.forward * inputZ);
        inputDirection.y = 0f; // Flatten to XZ plane

        if (inputDirection.sqrMagnitude > 1f)
            inputDirection.Normalize();

        if (GameInput.SprintPressed)
            ToggleRun();

        float targetSpeed = walkSpeed * Stat(CheatStat.WalkSpeed) * GeneralSpeed;
        isSprinting = false;
        if (isCrouching)
            targetSpeed = crouchSpeed * Stat(CheatStat.CrouchSpeed);
        else if (runToggled)
        {
            // The sprint clips only face forward, so only the forward share of the input speeds up.
            float forward = inputDirection.sqrMagnitude > 1e-4f ? Mathf.Clamp01(inputZ / new Vector2(inputX, inputZ).magnitude) : 1f;
            targetSpeed = Mathf.Lerp(targetSpeed, sprintSpeed * Stat(CheatStat.SprintSpeed) * GeneralSpeed, forward);
            isSprinting = true;
        }

        Vector3 targetHorizontalVelocity = inputDirection * targetSpeed;

        // Smooth acceleration; less control while airborne
        float accel = acceleration * Stat(CheatStat.Acceleration) * (isGrounded ? 1f : airControlMultiplier * Stat(CheatStat.AirControl));

        // BUG FIX: Removed erroneous * targetSpeed multiplication
        currentHorizontalVelocity = Vector3.MoveTowards(
            currentHorizontalVelocity,
            targetHorizontalVelocity,
            accel * Time.deltaTime
        );
    }

    private void HandleJumpAndGravity()
    {
        // Decrement coyote time when airborne
        if (isGrounded)
            coyoteTimeCounter = coyoteTime;
        else
            coyoteTimeCounter -= Time.deltaTime;

        // Buffer jump input
        if (GameInput.JumpPressed)
            jumpBufferCounter = jumpBufferTime;
        else
            jumpBufferCounter -= Time.deltaTime;

        // Reset jumps when grounded
        if (isGrounded && velocity.y <= 0f)
        {
            jumpsRemaining = EffectiveExtraJumps;
            velocity.y = groundedGravity;
        }

        // Execute jump if buffered and we have coyote time or extra jumps
        bool canJump = (coyoteTimeCounter > 0f && jumpsRemaining == EffectiveExtraJumps) || (jumpsRemaining > 0);

        if (jumpBufferCounter > 0f && canJump)
        {
            velocity.y = Mathf.Sqrt(jumpHeight * Stat(CheatStat.JumpHeight) * -2f * gravity * Stat(CheatStat.Gravity));
            jumpBufferCounter = 0f; // Consume the buffer
            playerVisuals?.PlayJump();

            // Only consume extra jumps if we were actually airborne (coyote time expired)
            if (!isGrounded && coyoteTimeCounter <= 0f && jumpsRemaining > 0)
                jumpsRemaining--;
            else if (isGrounded)
                jumpsRemaining = EffectiveExtraJumps; // Reset on ground jump
        }

        // Apply gravity
        if (!isGrounded)
            velocity.y += gravity * Stat(CheatStat.Gravity) * Time.deltaTime;

        // Hard cap falling speed to prevent tunneling
        if (velocity.y < -50f)
            velocity.y = -50f;
    }

    private void UpdatePlayerVisuals()
    {
        bool isMoving = currentHorizontalVelocity.sqrMagnitude > 0.01f;
        playerVisuals?.SetMovement(isMoving, isMoving && isSprinting, isGrounded);
    }

    /// <summary>True while the mouse turns the camera without turning the player (see <see cref="MouseRotator.IsFreeLooking"/>).</summary>
    public bool IsFreeLooking
    {
        get
        {
            if (freeLookCamera == null)
                freeLookCamera = MouseRotator.For(transform);
            return freeLookCamera != null && freeLookCamera.IsFreeLooking;
        }
    }

    /// <summary>
    /// While aligned (align button held, or first person) the player faces the camera. Coming out of free look it turns
    /// there smoothly first, so it never snaps round; after that it follows the camera exactly.
    /// </summary>
    public void AlignForwardWithCamera(float deltaTime)
    {
        if (playerCamera == null)
            return;

        if (IsFreeLooking)
        {
            turningToCamera = true;
            return;
        }

        Vector3 cameraForward = playerCamera.transform.forward;
        cameraForward.y = 0f;
        if (cameraForward.sqrMagnitude < 0.0001f)
            return;

        float heading = Quaternion.LookRotation(cameraForward.normalized, Vector3.up).eulerAngles.y;
        if (turningToCamera && freeLookCamera != null)
        {
            float yaw = MouseRotator.TurnYaw(transform.eulerAngles.y, heading, freeLookCamera.alignTurnSharpness, deltaTime);
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, heading)) > freeLookCamera.alignTurnTolerance)
            {
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                return;
            }
        }

        turningToCamera = false;
        transform.rotation = Quaternion.Euler(0f, heading, 0f);
    }

    private void HandleCrouch()
    {
        if (!allowCrouch) return;

        if (Input.GetKeyDown(KeyCode.LeftControl) || Input.GetKeyDown(KeyCode.C))
            isCrouching = !isCrouching;

        targetHeight = isCrouching ? crouchingHeight : standingHeight;

        // Prevent standing up if something is above
        if (!isCrouching)
        {
            Vector3 sphereOrigin = transform.position + Vector3.up * controller.height;
            float checkDist = standingHeight - controller.height + 0.1f;
            if (Physics.SphereCast(sphereOrigin, controller.radius, Vector3.up, out _, checkDist, groundMask))
            {
                targetHeight = crouchingHeight;
                isCrouching = true;
            }
        }

        float previousHeight = controller.height;
        controller.height = Mathf.Lerp(controller.height, targetHeight, crouchTransitionSpeed * Time.deltaTime);

        // Keep feet anchored to ground
        float heightDelta = controller.height - previousHeight;
        transform.position += new Vector3(0f, heightDelta * 0.5f, 0f);

        // Adjust camera height proportionally
        if (playerCamera != null)
        {
            Vector3 camPos = originalCameraLocalPos;
            camPos.y *= controller.height / standingHeight;
            playerCamera.transform.localPosition = Vector3.Lerp(
                playerCamera.transform.localPosition,
                camPos,
                crouchTransitionSpeed * Time.deltaTime
            );
        }
    }

    private void ToggleCursorLock()
    {
        bool isLocked = Cursor.lockState == CursorLockMode.Locked;
        Cursor.lockState = isLocked ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = isLocked;
    }

    // Optional: visualize ground check in Scene view
    private void OnDrawGizmosSelected()
    {
        if (controller == null) return;

        Gizmos.color = isGrounded ? Color.green : Color.red;
        Vector3 origin = transform.position + Vector3.up * (controller.radius - groundCheckRadiusOffset);
        Gizmos.DrawLine(origin, origin + Vector3.down * (groundCheckDistance + groundCheckRadiusOffset));
        Gizmos.DrawWireSphere(origin + Vector3.down * (groundCheckDistance + groundCheckRadiusOffset), controller.radius - groundCheckRadiusOffset);
    }
}
