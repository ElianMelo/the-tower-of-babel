using System;
using TowerOfBabel;
using UnityEngine;

public enum PlayerControlState : byte
{
    Locked,
    Interacting = 1,
    Gathering = Interacting,
    Moving = 2,
    /// <summary>Sitting on a bench: no walking, the camera stays free.</summary>
    Seated = 3
}

[DisallowMultipleComponent]
public sealed class PlayerControlStateMachine : MonoBehaviour
{
    [SerializeField] private PlayerController playerController;
    [SerializeField] private MouseRotator mouseRotator;
    [SerializeField] private PlayerVisuals playerVisuals;

    private bool connected;
    private bool interacting;
    private PlayerAnimationTrigger workAnimation;
    private bool modalInputLocked;
    private bool seated;

    public PlayerControlState CurrentState { get; private set; } = PlayerControlState.Locked;
    public bool CanScanConstruction => connected && !modalInputLocked;
    /// <summary>Walking and jumping: only while free, never during a timed action or with a menu open.</summary>
    public bool CanMove => CurrentState == PlayerControlState.Moving && !modalInputLocked;
    /// <summary>Turning and zooming the camera: also during gathering, processing and building.</summary>
    public bool CanLook => CurrentState != PlayerControlState.Locked && !modalInputLocked;
    public bool IsModalInputLocked => modalInputLocked;
    public bool IsSeated => seated;
    public event Action InteractionInterrupted;
    public event Action GatheringInterrupted
    {
        add => InteractionInterrupted += value;
        remove => InteractionInterrupted -= value;
    }
    public event Action<PlayerControlState> StateChanged;

    private void Awake()
    {
        if (playerVisuals == null)
            playerVisuals = GetComponentInChildren<PlayerVisuals>(true);
        ApplyState(PlayerControlState.Locked);
    }

    public void SetConnected(bool value)
    {
        if (connected == value)
            return;

        connected = value;
        if (!connected && interacting)
        {
            interacting = false;
            InteractionInterrupted?.Invoke();
        }

        EvaluateState();
    }

    public bool BeginGathering() => BeginInteraction(PlayerAnimationTrigger.GatherChest);

    public bool BeginInteraction(bool playGatheringAnimation = false) =>
        BeginInteraction(playGatheringAnimation ? PlayerAnimationTrigger.GatherChest : PlayerAnimationTrigger.None);

    /// <summary>Starts a timed action and plays <paramref name="animation"/> (a work animation, or None) on the avatar.</summary>
    public bool BeginInteraction(PlayerAnimationTrigger animation)
    {
        if (!connected || interacting || modalInputLocked || seated)
            return false;

        interacting = true;
        workAnimation = PlayerAnimationTriggers.IsWork(animation) ? animation : PlayerAnimationTrigger.None;
        EvaluateState();
        return true;
    }

    /// <summary>The work animation of the current (or last) interaction.</summary>
    public PlayerAnimationTrigger WorkAnimation => workAnimation;

    public void EndGathering() => EndInteraction();

    public void EndInteraction()
    {
        if (!interacting)
            return;

        interacting = false;
        EvaluateState();
    }

    /// <summary>Holds the player on a bench seat (see <see cref="TowerOfBabel.PlayerSeating"/>).</summary>
    public void SetSeated(bool value)
    {
        if (seated == value)
            return;

        seated = value;
        EvaluateState();
    }

    public void SetModalInputLocked(bool locked)
    {
        if (modalInputLocked == locked)
            return;

        modalInputLocked = locked;
        ApplyControlLocks();
    }

    private void EvaluateState()
    {
        PlayerControlState state = !connected
            ? PlayerControlState.Locked
            : interacting ? PlayerControlState.Interacting
            : seated ? PlayerControlState.Seated
            : PlayerControlState.Moving;
        ApplyState(state);
    }

    private void ApplyState(PlayerControlState state)
    {
        PlayerControlState previousState = CurrentState;
        CurrentState = state;
        ApplyControlLocks();

        if (state == PlayerControlState.Interacting && workAnimation != PlayerAnimationTrigger.None)
            playerVisuals?.PlayWork(workAnimation);
        else if (previousState == PlayerControlState.Interacting && state != PlayerControlState.Seated)
            // Sitting down hands over to the sitting pose; cancelling would blend through the idle first.
            playerVisuals?.CancelAnimation();

        StateChanged?.Invoke(state);
    }

    private void ApplyControlLocks()
    {
        // A timed action holds the player in place, but the camera stays free to look around and zoom.
        playerController?.SetControlLocked(!CanMove);
        mouseRotator?.SetControlLocked(!CanLook);
    }
}
