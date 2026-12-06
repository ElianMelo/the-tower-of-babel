using UnityEngine;
using UnityEngine.AI;
using TowerOfBabel.Resources.Interaction;

public class MouseRotator : MonoBehaviour, IPlayerControlLock
{
    private NavMeshAgent _agent;
    public Vector2 _move;
    public Vector2 _look;
    public float aimValue;
    public float fireValue;

    public Vector3 nextPosition;
    public Quaternion nextRotation;

    public float rotationPower = 3f;
    public float rotationLerp = 0.5f;

    public float speed = 1f;

    [Header("Free look")]
    [Tooltip("How quickly the camera swings back behind the player after the free-look button is released.")]
    [Min(0.1f)] public float freeLookReturnSharpness = 10f;
    [Tooltip("Degrees from the player's heading at which the swing back counts as finished.")]
    [Min(0.01f)] public float freeLookReturnTolerance = 0.5f;
    // public Transform playerTransform;

    private Vector2 _inputDir;
    private bool controlsLocked;
    private PlayerFollower follower;

    /// <summary>False while menus are open or the player is disconnected; timed actions keep the camera free.</summary>
    public bool CanLook => !controlsLocked;

    /// <summary>
    /// True while the free-look button is held and while the camera swings back afterwards: the mouse turns only the
    /// camera, and the player keeps its heading and walks the way it faces (as in classic MMO cameras).
    /// </summary>
    public bool IsFreeLooking { get; private set; }

    /// <summary>The free-look camera of <paramref name="playerTransform"/>, if one follows it.</summary>
    public static MouseRotator For(Transform playerTransform)
    {
        PlayerFollower playerFollower = PlayerFollower.For(playerTransform);
        return playerFollower != null ? playerFollower.GetComponent<MouseRotator>() : null;
    }

    private void Awake()
    {
        follower = GetComponent<PlayerFollower>();
    }

    private void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
    }

    // Once per rendered frame: a mouse delta read in FixedUpdate is dropped on frames without a physics step and
    // applied twice on frames with two, so the look speed changed with the frame rate.
    private void Update()
    {
        if (controlsLocked)
            return;

        // The wheel moves the camera between the first-person eyes and the third-person orbit behind them.
        if (follower != null)
            follower.Zoom(TowerOfBabel.Settings.GameInput.ZoomScroll);
        UpdateFreeLook(TowerOfBabel.Settings.GameInput.FreeLookHeld, Time.deltaTime);

        //if (GameManager.Instance.currentGameState == GameManager.GameState.Drawing) return;
        //if (PlayerController.Instance == null) return;
        //if (Input.GetKeyDown(KeyCode.F))
        //{
        //    Cursor.lockState = Cursor.lockState == CursorLockMode.Locked ? CursorLockMode.None : CursorLockMode.Locked;
        //}
        var settings = TowerOfBabel.Settings.GameSettings.Current;
        float mouseX = Input.GetAxis("Mouse X") * (settings.invertX ? -1f : 1f);
        float mouseY = Input.GetAxis("Mouse Y") * (settings.invertY ? -1f : 1f);
        float sensitivity = TowerOfBabel.Networking.Upgrades.NetworkUpgradeService.Instance != null
            ? TowerOfBabel.Networking.Upgrades.NetworkUpgradeService.Instance.GetLocalCheatStat(TowerOfBabel.Cheats.CheatStat.MouseSensitivity) : 1;
        sensitivity *= settings.lookSensitivity;
        _look = new Vector2(mouseX, mouseY * -1) * sensitivity;
        #region Player Based Rotation

        //Move the player based on the X input on the controller
        //transform.rotation *= Quaternion.AngleAxis(_look.x * rotationPower, Vector3.up);

        #endregion

        #region Follow Transform Rotation

        //Rotate the Follow Target transform based on the input
        transform.rotation *= Quaternion.AngleAxis(_look.x * rotationPower, Vector3.up);

        #endregion

        #region Vertical Rotation
        transform.rotation *= Quaternion.AngleAxis(_look.y * rotationPower, Vector3.right);

        var angles = transform.localEulerAngles;
        angles.z = 0;

        var angle = transform.localEulerAngles.x;

        //Clamp the Up/Down rotation
        if (angle > 180 && angle < 280)
        {
            angles.x = 280;
        }
        else if (angle < 180 && angle > 80)
        {
            angles.x = 80;
        }


        transform.localEulerAngles = angles;
        #endregion


        nextRotation = Quaternion.Lerp(transform.rotation, nextRotation, Time.deltaTime * rotationLerp);

        if (_move.x == 0 && _move.y == 0)
        {
            nextPosition = transform.position;

            if (aimValue == 1)
            {
                //Set the player rotation based on the look transform
                transform.rotation = Quaternion.Euler(0, transform.rotation.eulerAngles.y, 0);
                //reset the y rotation of the look transform
                transform.localEulerAngles = new Vector3(angles.x, 0, 0);
            }

            return;
        }
        float moveSpeed = speed / 100f;
        Vector3 position = (transform.forward * _move.y * moveSpeed) + (transform.right * _move.x * moveSpeed);
        nextPosition = transform.position + position;


        //Set the player rotation based on the look transform
        // playerTransform.rotation = Quaternion.Euler(0, transform.rotation.eulerAngles.y, 0);
        //reset the y rotation of the look transform
        transform.localEulerAngles = new Vector3(angles.x, 0, 0);
    }

    /// <summary>
    /// Holding starts free look. After release the camera's yaw glides back to the player's heading (pitch is kept)
    /// and free look ends once it is there, so the player never snaps to where the camera was pointing.
    /// </summary>
    public void UpdateFreeLook(bool held, float deltaTime)
    {
        if (held)
        {
            IsFreeLooking = true;
            return;
        }

        if (!IsFreeLooking)
            return;

        Transform body = follower != null ? follower.Target : null;
        if (body == null)
        {
            IsFreeLooking = false;
            return;
        }

        Vector3 angles = transform.eulerAngles;
        float heading = body.eulerAngles.y;
        float yaw = ReturnYaw(angles.y, heading, freeLookReturnSharpness, deltaTime);
        if (Mathf.Abs(Mathf.DeltaAngle(yaw, heading)) <= freeLookReturnTolerance)
        {
            yaw = heading;
            IsFreeLooking = false;
        }

        transform.rotation = Quaternion.Euler(angles.x, yaw, 0f);
    }

    /// <summary>One frame of the camera's swing back from <paramref name="yaw"/> to <paramref name="heading"/>.</summary>
    public static float ReturnYaw(float yaw, float heading, float sharpness, float deltaTime) =>
        deltaTime <= 0f ? heading : Mathf.LerpAngle(yaw, heading, 1f - Mathf.Exp(-sharpness * deltaTime));

    public void SetControlLocked(bool locked)
    {
        controlsLocked = locked;
        _move = Vector2.zero;
        _look = Vector2.zero;
    }

}
