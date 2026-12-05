using System;
using TowerOfBabel.Players;
using TowerOfBabel.Resources.Interaction;
using TowerOfBabel.World.Chunks;
using UnityEngine;

namespace TowerOfBabel.Buildings
{
    /// <summary>
    /// The seating side of an interior viewing bench. It lives on the bench's "Seat" child, apart from the root's
    /// <see cref="Building"/>, so the crosshair finds the build prompt while the bench is under construction and this
    /// sit prompt once it is complete: its collider is only enabled at the completed stage. Each seat anchor is the
    /// pose a sitter's player root takes (feet on the deck, so it stands at the same height as a standing player).
    /// A seat is taken while the local player or any remote player in the sitting animation state occupies it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Bench : MonoBehaviour, IInteractable, IInteractionPresentation
    {
        /// <summary>A remote player this close to a seat anchor (metres, across the deck) and sitting occupies it.</summary>
        public const float OccupiedRadius = .35f;

        private static readonly Color FreeColor = new(.45f, .85f, 1f);
        private static readonly Color FullColor = new(1f, .55f, .3f);
        private static PlayersManager players;
        private static float nextPlayersLookup;

        [SerializeField] private Collider seatCollider;
        [Tooltip("The player root's pose on each seat, facing the bench's front.")]
        [SerializeField] private Transform[] seats = Array.Empty<Transform>();
        [Tooltip("How far in front of a seat anchor a player stands up, in metres.")]
        [SerializeField, Min(.3f)] private float standOffDistance = .8f;
        [SerializeField] private TowerOfBabel.Outline outline;

        private byte stage;
        private bool focused;

        public event Action InteractionPresentationChanged;

        public byte Stage => stage;
        public bool IsComplete => stage >= ChunkAssetData.CompletedStage && isActiveAndEnabled;
        public int SeatCount => seats?.Length ?? 0;
        public Collider SeatCollider => seatCollider;
        public float StandOffDistance => standOffDistance;
        public Transform GetSeat(int index) => seats[index];

        public void Configure(Collider collider, Transform[] seatAnchors, TowerOfBabel.Outline benchOutline)
        {
            seatCollider = collider;
            seats = seatAnchors ?? Array.Empty<Transform>();
            outline = benchOutline;
            ApplyStage(stage);
        }

        /// <summary>Called by the bench's <see cref="Building"/> on every stage change: seats open once it is complete.</summary>
        public void ApplyStage(byte buildStage)
        {
            stage = buildStage;
            if (seatCollider != null) seatCollider.enabled = buildStage >= ChunkAssetData.CompletedStage;
            RefreshOutline();
            InteractionPresentationChanged?.Invoke();
        }

        /// <summary>Where a player stands after leaving <paramref name="index"/>: in front of the seat, at the same height.</summary>
        public Vector3 StandPoint(int index)
        {
            Transform seat = seats[index];
            Vector3 forward = seat.forward; forward.y = 0;
            return seat.position + forward.normalized * standOffDistance;
        }

        public bool IsSeatOccupied(int index, PlayerSeating ignore = null)
        {
            if (PlayerSeating.IsSeatTakenLocally(this, index, ignore)) return true;
            PlayersManager manager = FindPlayers();
            if (manager == null) return false;
            Vector3 anchor = seats[index].position;
            var list = manager.Players;
            for (int i = 0; i < list.Count; i++)
            {
                PlayerInstance player = list[i];
                if (player == null || player.IsLocal || !player.IsConnected || player.AnimationState != PlayerAnimationState.Sit)
                    continue;
                Vector3 offset = player.Position - anchor;
                if (Mathf.Abs(offset.y) < 1f && offset.x * offset.x + offset.z * offset.z < OccupiedRadius * OccupiedRadius)
                    return true;
            }
            return false;
        }

        public int FreeSeatCount(PlayerSeating ignore = null)
        {
            int free = 0;
            for (int i = 0; i < SeatCount; i++)
                if (seats[i] != null && !IsSeatOccupied(i, ignore)) free++;
            return free;
        }

        /// <summary>The free seat nearest to <paramref name="position"/>, or -1 when every seat is taken.</summary>
        public int FindFreeSeat(Vector3 position, PlayerSeating sitter = null)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < SeatCount; i++)
            {
                if (seats[i] == null || IsSeatOccupied(i, sitter)) continue;
                float distance = (seats[i].position - position).sqrMagnitude;
                if (distance < bestDistance) { bestDistance = distance; best = i; }
            }
            return best;
        }

        // ---------------------------------------------------------------- interaction
        public string ObjectName => "Viewing bench";
        public string DetailText => $"{FreeSeatCount()} of {SeatCount} seats free";
        public Color DetailColor => FreeSeatCount() > 0 ? FreeColor : FullColor;
        public string PromptText => FreeSeatCount() > 0 ? "Press 'E' - sit" : "Every seat is taken";
        /// <summary>Sitting down is immediate: the interaction completes on the next frame.</summary>
        public float Duration => .01f;
        public bool CanInteract => IsComplete && FreeSeatCount() > 0;
        public bool ShouldShowInteraction => IsComplete;

        public void BeginInteraction(GameObject interactor) { }
        public void UpdateInteraction(float normalizedProgress) { }
        public void CancelInteraction() { }

        public void CompleteInteraction(GameObject interactor)
        {
            if (interactor == null) return;
            PlayerSeating.For(interactor).TrySit(this);
            InteractionPresentationChanged?.Invoke();
        }

        public void SetInteractionFocused(bool value)
        {
            focused = value;
            RefreshOutline();
        }

        private void RefreshOutline()
        {
            if (outline != null && (focused || stage >= ChunkAssetData.CompletedStage))
                outline.SetVisible(focused && IsComplete);
        }

        private void OnDisable()
        {
            focused = false;
        }

        private static PlayersManager FindPlayers()
        {
            if (players != null || !Application.isPlaying || Time.unscaledTime < nextPlayersLookup) return players;
            nextPlayersLookup = Time.unscaledTime + 1f;
            players = FindFirstObjectByType<PlayersManager>();
            return players;
        }
    }
}
