using UnityEngine;
using System.Collections.Generic;
using TowerOfBabel.Buildings;
using TowerOfBabel.World.Chunks;

namespace TowerOfBabel.Resources.Interaction
{
    /// <summary>Displays the name of the object at the center of the local player's view.</summary>
    [DisallowMultipleComponent]
    public sealed class PlayerInteractionRaycaster : MonoBehaviour
    {
        [Header("Raycast")]
        [SerializeField] private Camera interactionCamera;
        [SerializeField, Min(0.1f)] private float interactionDistance = 5f;
        [SerializeField] private LayerMask interactionMask = ~0;
        [SerializeField] private QueryTriggerInteraction triggerInteraction = QueryTriggerInteraction.Ignore;

        [SerializeField] private string promptFormat = "{0}";
        [SerializeField] private PlayerControlStateMachine playerStateMachine;

        [Header("Construction scan")]
        [SerializeField, Min(0.1f)] private float constructionScanRadius = 15f;
        public const float ConstructionScanDuration = 2f;
        private readonly List<Building> scannedBuildings = new();
        private ChunkManager constructionChunks;
        private float scanExpiresAt;

        public GameObject CurrentTarget { get; private set; }

        private IInteractable currentInteractable;
        private MonoBehaviour currentInteractableBehaviour;
        private IInteractionPresentation currentPresentation;
        private IInteractable activeInteraction;
        private MonoBehaviour activeInteractionBehaviour;
        private float interactionElapsed;
        private float interactionDuration;
        private IServerInteractionCompletion serverCompletion;
        private IServerAuthoritativeInteractable authoritativeInteractable;
        private bool serverRejected;
        private InteractionMovementCancel movementCancel;
        private PlayerSeating seating;
        private readonly RaycastHit[] targetHits = new RaycastHit[16];

        private void Awake()
        {
            if (interactionCamera == null)
                interactionCamera = GetComponentInChildren<Camera>(true);

            if (interactionCamera == null)
                interactionCamera = Camera.main;

            if (playerStateMachine == null)
                playerStateMachine = GetComponent<PlayerControlStateMachine>();
            ClearTarget();
        }

        private void OnEnable()
        {
            if (playerStateMachine != null)
                playerStateMachine.InteractionInterrupted += HandleConnectionInterruptedInteraction;
        }

        private void Update()
        {
            RefreshConstructionScan();
            if (TowerOfBabel.Settings.GameInput.ScanPressed)
                ScanNearbyConstruction();
            // Seated on a bench: the seat owns the input (any move, jump or interact stands up), so nothing is targeted.
            if (activeInteraction == null && (seating != null || TryGetComponent(out seating)) && seating.BlocksInteraction)
            {
                ClearTarget();
                return;
            }
            if (activeInteraction != null)
            {
                UpdateActiveInteraction();
                return;
            }

            if (interactionCamera == null)
            {
                ClearTarget();
                return;
            }

            if (TryFindTarget(interactionCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f)), out GameObject target))
                SetTarget(target);
            else
                ClearTarget();

            if (currentInteractable != null && currentInteractable.CanInteract && TowerOfBabel.Settings.GameInput.InteractPressed)
                TryBeginCurrentInteraction();
        }

        /// <summary>
        /// The object under the crosshair within reach of the player, skipping the player's own body. A third-person
        /// camera's ray starts where it passes the player's eyes, so the reach matches first person.
        /// <para>
        /// Surfaces hit at (almost) the same distance are one surface to the player: the first stair step lies flush on
        /// the floor tile beneath it, and a built tile lies flush on the ground. PhysX lists such hits in arbitrary
        /// order, so they are ranked instead: something that shows a prompt now beats an interactable that does not,
        /// which beats plain scenery; then the collider whose centre is nearest the hit point (the step lying on the
        /// tile, not the tile around it); then a stable id, so the target never flickers between frames.
        /// </para>
        /// <para>
        /// When the centre ray finds nothing to prompt, a thin sphere along it picks up a promptable collider the ray
        /// only just grazed past (the rounded end of a pillar's capsule, the inset edge of a step), as long as it is
        /// not behind what the ray hit.
        /// </para>
        /// </summary>
        public bool TryFindTarget(Ray cameraRay, out GameObject target)
        {
            PlayerFollower follower = PlayerFollower.For(transform);
            Ray ray = follower != null && follower.CameraDistance > 0f
                ? PlayerCameraZoom.StartNear(cameraRay, follower.Pivot)
                : cameraRay;
            int count = Physics.RaycastNonAlloc(ray, targetHits, interactionDistance, interactionMask, triggerInteraction);
            target = PickTarget(targetHits, count, out float nearest, out TargetRank rank);
            if (rank == TargetRank.Presentable)
                return true;

            // The sphere's own nearest surface decides, so it never reaches through or under what it touched first.
            float assistReach = target != null ? Mathf.Min(interactionDistance, nearest + CoplanarHitTolerance) : interactionDistance;
            count = Physics.SphereCastNonAlloc(ray, AimAssistRadius, targetHits, assistReach, interactionMask, triggerInteraction);
            GameObject assisted = PickTarget(targetHits, count, out _, out TargetRank assistedRank);
            if (assisted != null && assistedRank == TargetRank.Presentable)
                target = assisted;
            return target != null;
        }

        /// <summary>Hits this much farther than the nearest one still count as the same surface.</summary>
        public const float CoplanarHitTolerance = .005f;
        /// <summary>Radius of the fallback sphere that catches a promptable collider the centre ray just missed.</summary>
        public const float AimAssistRadius = .08f;

        private enum TargetRank { None = -1, Scenery = 0, Interactable = 1, Presentable = 2 }

        /// <summary>The best of the nearest hits (see <see cref="TryFindTarget"/>).</summary>
        private GameObject PickTarget(RaycastHit[] hits, int count, out float nearest, out TargetRank bestRank)
        {
            nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
                if (IsCandidate(hits[i]))
                    nearest = Mathf.Min(nearest, hits[i].distance);

            GameObject best = null;
            bestRank = TargetRank.None;
            float bestCentre = float.MaxValue;
            int bestId = int.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (!IsCandidate(hit) || hit.distance > nearest + CoplanarHitTolerance) continue;
                Collider hitCollider = hit.collider;
                TargetRank hitRank = RankOf(hitCollider.gameObject);
                float centre = (hitCollider.bounds.center - hit.point).sqrMagnitude;
                int id = hitCollider.GetInstanceID();
                bool better = hitRank != bestRank ? hitRank > bestRank
                    : !Mathf.Approximately(centre, bestCentre) ? centre < bestCentre
                    : id < bestId;
                if (!better) continue;
                best = hitCollider.gameObject;
                bestRank = hitRank;
                bestCentre = centre;
                bestId = id;
            }
            return best;
        }

        // A sphere cast reports colliders it starts inside at distance 0 with no hit point; those are not aimed at.
        private bool IsCandidate(RaycastHit hit) =>
            hit.collider != null && hit.distance > 0f && !hit.collider.transform.IsChildOf(transform);

        private static TargetRank RankOf(GameObject candidate)
        {
            if (!TryResolveInteractable(candidate, out IInteractable interactable, out MonoBehaviour behaviour))
                return TargetRank.Scenery;
            return behaviour.isActiveAndEnabled &&
                   (interactable is not IInteractionPresentation presentation || presentation.ShouldShowInteraction)
                ? TargetRank.Presentable
                : TargetRank.Interactable;
        }

        /// <summary>The interactable a collider belongs to; a statue is a Building that is chiselled, not built.</summary>
        private static bool TryResolveInteractable(GameObject candidate, out IInteractable interactable, out MonoBehaviour behaviour)
        {
            interactable = candidate != null ? candidate.GetComponentInParent<IInteractable>(true) : null;
            if (interactable is Building building && building.InteractionOverride != null)
                interactable = building.InteractionOverride;
            behaviour = interactable as MonoBehaviour;
            if (behaviour == null) interactable = null;
            return interactable != null;
        }

        public bool ScanNearbyConstruction()
        {
            if (playerStateMachine == null || !playerStateMachine.CanScanConstruction)
                return false;
            ClearConstructionScan();
            if (constructionChunks == null)
                constructionChunks = FindFirstObjectByType<ChunkManager>();
            if (constructionChunks == null) return false;
            constructionChunks.GetNearbyConstruction(transform.position, constructionScanRadius, scannedBuildings);
            scanExpiresAt = Time.unscaledTime + ConstructionScanDuration;
            foreach (Building building in scannedBuildings) building.SetScanHighlighted(true);
            return true;
        }

        private void RefreshConstructionScan()
        {
            if (Time.unscaledTime >= scanExpiresAt || playerStateMachine == null ||
                !playerStateMachine.CanScanConstruction)
            {
                ClearConstructionScan();
                return;
            }
            for (int i = scannedBuildings.Count - 1; i >= 0; i--)
            {
                Building building = scannedBuildings[i];
                if (building != null && building.IsConstructionAvailable) continue;
                if (building != null) building.SetScanHighlighted(false);
                scannedBuildings.RemoveAt(i);
            }
        }

        private void ClearConstructionScan()
        {
            foreach (Building building in scannedBuildings)
                if (building != null) building.SetScanHighlighted(false);
            scannedBuildings.Clear();
        }

        private void SetTarget(GameObject target)
        {
            // The same object under the crosshair as last frame, with its interactable still alive: nothing to look up.
            // (The lookup used to run every frame and allocated an array, a delegate and an enumerator each time.)
            if (CurrentTarget == target && (currentInteractable == null || currentInteractableBehaviour != null))
            {
                RefreshCurrentPresentation();
                return;
            }

            TryResolveInteractable(target, out IInteractable interactable, out MonoBehaviour interactableBehaviour);

            ReleaseCurrentPresentation();

            CurrentTarget = target;
            currentInteractable = interactable;
            currentInteractableBehaviour = interactableBehaviour;
            currentPresentation = interactable as IInteractionPresentation;
            if (currentPresentation != null)
                currentPresentation.InteractionPresentationChanged += HandleInteractionPresentationChanged;

            RefreshCurrentPresentation();
        }

        private void RefreshCurrentPresentation()
        {
            if (currentInteractable == null ||
                currentInteractableBehaviour == null ||
                !currentInteractableBehaviour.isActiveAndEnabled ||
                currentPresentation != null && !currentPresentation.ShouldShowInteraction)
            {
                currentPresentation?.SetInteractionFocused(false);
                InterfaceManager.Instance?.HideInteraction();
                return;
            }

            currentPresentation?.SetInteractionFocused(true);
            InterfaceManager.Instance?.ShowInteraction(
                string.Format(promptFormat, currentInteractable.ObjectName),
                currentInteractable.DetailText,
                currentInteractable.DetailColor,
                currentInteractable.PromptText,
                (currentInteractable as IInteractionResource)?.InteractionResources ?? default);
        }

        private void ClearTarget()
        {
            if (CurrentTarget == null && currentInteractable == null && currentPresentation == null)
                return;

            ReleaseCurrentPresentation();
            CurrentTarget = null;
            currentInteractable = null;
            currentInteractableBehaviour = null;
            InterfaceManager.Instance?.HideInteraction();
        }

        private void ReleaseCurrentPresentation()
        {
            if (currentPresentation == null)
                return;

            currentPresentation.InteractionPresentationChanged -= HandleInteractionPresentationChanged;
            currentPresentation.SetInteractionFocused(false);
            currentPresentation = null;
        }

        private void HandleInteractionPresentationChanged()
        {
            RefreshCurrentPresentation();
        }

        private void OnDisable()
        {
            ClearConstructionScan();
            if (activeInteraction != null)
                CancelCurrentInteraction();
            else
                ClearTarget();

            if (playerStateMachine != null)
                playerStateMachine.InteractionInterrupted -= HandleConnectionInterruptedInteraction;
        }

        public bool TryBeginCurrentInteraction()
        {
            if (activeInteraction != null || currentInteractable == null || !currentInteractable.CanInteract)
                return false;

            PlayerAnimationTrigger workAnimation = currentInteractable is IInteractionAnimation animation
                ? animation.SelectInteractionAnimation(transform, PlayerWorkAnimations.FeetOf(transform))
                : PlayerAnimationTrigger.None;
            if (playerStateMachine == null || !playerStateMachine.BeginInteraction(workAnimation))
                return false;

            activeInteraction = currentInteractable;
            activeInteractionBehaviour = currentInteractableBehaviour;
            interactionElapsed = 0f;
            interactionDuration = activeInteraction.Duration;
            movementCancel.Begin(TowerOfBabel.Settings.GameInput.Move);
            activeInteraction.BeginInteraction(gameObject);
            serverCompletion = activeInteraction as IServerInteractionCompletion;
            if (serverCompletion != null)
                serverCompletion.ServerCompleted += HandleServerCompleted;
            authoritativeInteractable = activeInteraction as IServerAuthoritativeInteractable;
            if (authoritativeInteractable != null)
            {
                authoritativeInteractable.ServerRejected += HandleServerRejected;
                if (!authoritativeInteractable.RequestServerStart(gameObject))
                {
                    HandleServerRejected();
                    return false;
                }
            }
            InterfaceManager.Instance?.SetInteractionProgress(0f);
            return true;
        }

        private void UpdateActiveInteraction()
        {
            if (activeInteractionBehaviour == null || !activeInteractionBehaviour.isActiveAndEnabled)
            {
                CancelCurrentInteraction();
                return;
            }

            if (TowerOfBabel.Settings.GameInput.InteractPressed ||
                MovementCancelsInteraction(TowerOfBabel.Settings.GameInput.Move, TowerOfBabel.Settings.GameInput.JumpPressed))
            {
                CancelCurrentInteraction();
                return;
            }

            interactionElapsed += Time.deltaTime;
            float normalizedProgress = Mathf.Clamp01(interactionElapsed / Mathf.Max(0.01f, interactionDuration));
            activeInteraction.UpdateInteraction(normalizedProgress);
            InterfaceManager.Instance?.SetInteractionProgress(normalizedProgress);

            if (normalizedProgress >= 1f && serverCompletion == null)
                CompleteInteraction();
        }

        /// <summary>
        /// Moving or jumping cancels the active action; looking around does not. Input typed into an open menu is
        /// ignored, and keys still held when the menu closes count as already held.
        /// </summary>
        public bool MovementCancelsInteraction(Vector2 move, bool jumpPressed)
        {
            if (activeInteraction == null)
                return false;
            if (playerStateMachine != null && playerStateMachine.IsModalInputLocked)
            {
                movementCancel.Begin(move);
                return false;
            }

            return movementCancel.ShouldCancel(move, jumpPressed);
        }

        private void CompleteInteraction()
        {
            activeInteraction.CompleteInteraction(gameObject);
            FinishInteraction();
            RefreshCurrentPresentation();
        }

        public void CancelCurrentInteraction()
        {
            if (activeInteraction == null)
                return;

            if (!serverRejected)
                authoritativeInteractable?.RequestServerCancel();
            activeInteraction?.CancelInteraction();
            FinishInteraction();
            ClearTarget();
        }

        private void FinishInteraction()
        {
            if (serverCompletion != null)
                serverCompletion.ServerCompleted -= HandleServerCompleted;
            serverCompletion = null;
            if (authoritativeInteractable != null)
                authoritativeInteractable.ServerRejected -= HandleServerRejected;
            authoritativeInteractable = null;
            serverRejected = false;
            activeInteraction = null;
            activeInteractionBehaviour = null;
            interactionElapsed = 0f;
            playerStateMachine?.EndInteraction();
            InterfaceManager.Instance?.HideInteractionProgress();
        }

        private void HandleServerRejected()
        {
            serverRejected = true;
            CancelCurrentInteraction();
        }

        private void HandleServerCompleted()
        {
            if (activeInteraction != null)
                CompleteInteraction();
        }

        private void HandleConnectionInterruptedInteraction()
        {
            if (activeInteraction != null)
                CancelCurrentInteraction();
        }

        private void OnDrawGizmosSelected()
        {
            Camera sourceCamera = interactionCamera != null ? interactionCamera : GetComponentInChildren<Camera>(true);
            if (sourceCamera == null)
                return;

            Gizmos.color = Color.cyan;
            Gizmos.DrawRay(sourceCamera.transform.position, sourceCamera.transform.forward * interactionDistance);
        }
    }
}
