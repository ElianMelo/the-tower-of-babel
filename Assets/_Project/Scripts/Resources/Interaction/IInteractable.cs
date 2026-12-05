using System;
using UnityEngine;

namespace TowerOfBabel.Resources.Interaction
{
    public interface IInteractable
    {
        string ObjectName { get; }
        string DetailText { get; }
        Color DetailColor { get; }
        string PromptText { get; }
        float Duration { get; }
        bool CanInteract { get; }

        void BeginInteraction(GameObject interactor);
        void UpdateInteraction(float normalizedProgress);
        void CancelInteraction();
        void CompleteInteraction(GameObject interactor);
    }

    /// <summary>Interactables that animate the player while they work on them.</summary>
    public interface IInteractionAnimation
    {
        /// <summary>
        /// The work animation for <paramref name="actor"/> (the player root) whose feet are at <paramref name="feet"/>,
        /// chosen from where this target is, or <see cref="PlayerAnimationTrigger.None"/> for no animation.
        /// </summary>
        PlayerAnimationTrigger SelectInteractionAnimation(Transform actor, Vector3 feet);
    }

    /// <summary>The resource shown alongside a gather, recipe, or construction prompt.</summary>
    public interface IInteractionResource
    {
        ResourceType InteractionResourceType { get; }
        InteractionResourceData InteractionResources { get; }
    }

    /// <summary>Timed interactions that remain active until the server confirms completion.</summary>
    public interface IServerInteractionCompletion
    {
        event Action ServerCompleted;
    }

    /// <summary>
    /// Optional presentation hooks for interactables whose prompt and local feedback can change
    /// while they remain under the player's crosshair.
    /// </summary>
    public interface IInteractionPresentation
    {
        bool ShouldShowInteraction { get; }
        event Action InteractionPresentationChanged;

        void SetInteractionFocused(bool focused);
    }
}
