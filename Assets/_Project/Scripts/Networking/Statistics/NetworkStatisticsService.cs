using FishNet;
using FishNet.Connection;
using FishNet.Object;
using TowerOfBabel.Fishing;
using TowerOfBabel.Resources;
using TowerOfBabel.Statistics;
using TowerOfBabel.World.Tower;
using UnityEngine;

namespace TowerOfBabel.Networking.Statistics
{
    /// <summary>
    /// Sends each player the receipts of their own actions (resources gathered, stages built and assets completed,
    /// fish landed, chunks chiselled) as the server authorizes them, so the Statistics menu only counts what really
    /// happened. Distance travelled is measured on the client from its own avatar.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkStatisticsService : NetworkBehaviour
    {
        public static NetworkStatisticsService Instance { get; private set; }

        [Tooltip("Steps longer than this in one frame (metres) are teleports and don't count as travel.")]
        [SerializeField, Min(1f)] private float maxTravelStep = 25f;

        private Transform localPlayer;
        private Vector3 lastPosition;
        private bool hasLastPosition;
        private float announceAt;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogError("Only one NetworkStatisticsService can be active at a time.", this);
                enabled = false;
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            PlayerStatistics.Local.Reset();
        }

        // ------------------------------------------------------------------ server receipts

        public void ServerRecordGathered(NetworkConnection connection, ResourceType type, int amount)
        {
            if (IsServerStarted && connection != null && amount > 0) GatheredTargetRpc(connection, type, amount);
        }

        public void ServerRecordBuilt(NetworkConnection connection, TowerAssetType type, int stages, bool completed)
        {
            if (IsServerStarted && connection != null && (stages > 0 || completed)) BuiltTargetRpc(connection, type, stages, completed);
        }

        public void ServerRecordChisel(NetworkConnection connection, TowerAssetType type, int chunks, bool finished)
        {
            if (IsServerStarted && connection != null) ChiselTargetRpc(connection, type, chunks, finished);
        }

        public void ServerRecordFish(NetworkConnection connection, FishCatch[] fish)
        {
            if (!IsServerStarted || connection == null || fish == null || fish.Length == 0) return;
            var species = new byte[fish.Length];
            var sizes = new float[fish.Length];
            for (int i = 0; i < fish.Length; i++) { species[i] = (byte)fish[i].Species; sizes[i] = fish[i].SizeFactor; }
            FishTargetRpc(connection, species, sizes);
        }

        [TargetRpc] private void GatheredTargetRpc(NetworkConnection connection, ResourceType type, int amount) => PlayerStatistics.Local.AddGathered(type, amount);
        [TargetRpc] private void BuiltTargetRpc(NetworkConnection connection, TowerAssetType type, int stages, bool completed) => PlayerStatistics.Local.AddBuilt(type, stages, completed);
        [TargetRpc] private void ChiselTargetRpc(NetworkConnection connection, TowerAssetType type, int chunks, bool finished) => PlayerStatistics.Local.AddChisel(type, chunks, finished);

        [TargetRpc]
        private void FishTargetRpc(NetworkConnection connection, byte[] species, float[] sizes)
        {
            int count = Mathf.Min(species?.Length ?? 0, sizes?.Length ?? 0);
            for (int i = 0; i < count; i++)
            {
                if (!FishingRules.IsValid((FishSpecies)species[i])) continue;
                PlayerStatistics.Local.AddFish(new FishCatch((FishSpecies)species[i], sizes[i]));
            }
        }

        // ------------------------------------------------------------------ travel

        private void Update()
        {
            if (!InstanceFinder.IsClientStarted) { hasLastPosition = false; return; }
            if (localPlayer == null)
            {
                hasLastPosition = false;
                PlayerController controller = FindFirstObjectByType<PlayerController>();
                if (controller == null) return;
                localPlayer = controller.transform;
            }
            Vector3 position = localPlayer.position;
            if (hasLastPosition && PlayerStatistics.Local.AddTravel(lastPosition, position, maxTravelStep) && Time.unscaledTime >= announceAt)
            {
                announceAt = Time.unscaledTime + .5f;
                PlayerStatistics.Local.NotifyChanged();
            }
            lastPosition = position;
            hasLastPosition = true;
        }
    }
}
