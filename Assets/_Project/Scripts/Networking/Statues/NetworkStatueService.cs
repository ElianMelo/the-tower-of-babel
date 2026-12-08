using System.Collections;
using System.Collections.Generic;
using FishNet;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Transporting;
using TowerOfBabel.Networking.Upgrades;
using TowerOfBabel.Statues;
using TowerOfBabel.Upgrades;
using TowerOfBabel.World.Chunks;
using TowerOfBabel.World.Tower;
using UnityEngine;

namespace TowerOfBabel.Networking.Statues
{
    /// <summary>
    /// Server-authoritative statue carving. The server owns every statue's <see cref="StatueCarving"/>. A strike is
    /// validated (reach, the floor's interior phase, one strike at a time), timed by the Sculpting tree's chisel speed,
    /// then removes a chunk sized by its chunk size. The removed voxels go only to the players who have that statue
    /// loaded near them (they subscribe while it is bound, see <see cref="Statue"/>), so each chunk is synced with
    /// nearby players; everyone else hears only the stage, which picks one of the far tower's ten carving LODs.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkStatueService : NetworkBehaviour
    {
        private readonly struct StatueId : System.IEquatable<StatueId>
        {
            public readonly ChunkKey Key;
            public readonly int Index;
            public StatueId(ChunkKey key, int index) { Key = key; Index = index; }
            public bool Equals(StatueId other) => Key == other.Key && Index == other.Index;
            public override bool Equals(object obj) => obj is StatueId other && Equals(other);
            public override int GetHashCode() => Key.GetHashCode() * 397 ^ Index;
        }

        private sealed class ActiveStrike
        {
            public StatueId Statue;
            public int Aim;
            public Coroutine Routine;
        }

        public static NetworkStatueService Instance { get; private set; }

        [SerializeField] private ChunkManager chunkManager;
        [SerializeField, Min(.5f)] private float maximumChiselDistance = 6.5f;
        [Tooltip("Sculpting XP for finishing a statue (the last strike), on top of the strike's own.")]
        [SerializeField, Min(0)] private int completionExperience = 40;

        private readonly Dictionary<StatueId, StatueCarving> carvings = new();
        private readonly Dictionary<StatueId, HashSet<int>> subscribers = new();
        private readonly Dictionary<int, ActiveStrike> strikes = new();
        private readonly Dictionary<StatueId, Statue> localStatues = new();
        private readonly List<int> removedBuffer = new();
        private Statue localActiveStatue;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogError("Only one NetworkStatueService can be active at a time.", this);
                enabled = false;
                return;
            }
            Instance = this;
            ResolveChunkManager();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ResolveChunkManager();
            ServerManager.OnRemoteConnectionState += HandleRemoteConnectionState;
        }

        public override void OnStopServer()
        {
            ServerManager.OnRemoteConnectionState -= HandleRemoteConnectionState;
            StopAllCoroutines();
            strikes.Clear();
            carvings.Clear();
            subscribers.Clear();
            base.OnStopServer();
        }

        public override void OnStopClient()
        {
            localStatues.Clear();
            localActiveStatue = null;
            base.OnStopClient();
        }

        // ------------------------------------------------------------------ client API

        /// <summary>Subscribes to a statue's carving while it is loaded near the local player; false when offline.</summary>
        public bool Observe(Statue statue)
        {
            if (statue == null || !InstanceFinder.IsClientStarted || statue.LocalIndex < 0) return false;
            var id = new StatueId(statue.ChunkKey, statue.LocalIndex);
            localStatues[id] = statue;
            ObserveServerRpc(id.Key.FloorIndex, id.Key.X, id.Key.Z, id.Index);
            return true;
        }

        /// <summary>Asks again for a statue's full carving (its stage moved without the voxels that explain it).</summary>
        public void Resync(Statue statue)
        {
            if (statue == null || !InstanceFinder.IsClientStarted || statue.LocalIndex < 0) return;
            ChunkKey key = statue.ChunkKey;
            ObserveServerRpc(key.FloorIndex, key.X, key.Z, statue.LocalIndex);
        }

        public void StopObserving(Statue statue, ChunkKey key, int index)
        {
            var id = new StatueId(key, index);
            if (localStatues.TryGetValue(id, out Statue current) && current == statue) localStatues.Remove(id);
            if (InstanceFinder.IsClientStarted && index >= 0) StopObservingServerRpc(key.FloorIndex, key.X, key.Z, index);
        }

        public bool RequestChisel(Statue statue, int aimVoxel, Vector3 playerPosition)
        {
            if (!InstanceFinder.IsClientStarted || statue == null || !statue.CanInteract || localActiveStatue != null) return false;
            localActiveStatue = statue;
            ChunkKey key = statue.ChunkKey;
            ChiselServerRpc(key.FloorIndex, key.X, key.Z, statue.LocalIndex, aimVoxel, playerPosition);
            return true;
        }

        public void RequestChiselCancel(Statue statue)
        {
            if (statue == null) return;
            if (InstanceFinder.IsClientStarted) ChiselCancelServerRpc();
            if (localActiveStatue == statue) localActiveStatue = null;
        }

        public void NotifyLocalChiselFinished(Statue statue)
        {
            if (localActiveStatue == statue) localActiveStatue = null;
        }

        // ------------------------------------------------------------------ server

        /// <summary>The server's carving of a statue, created from its stage the first time it is needed.</summary>
        private bool TryGetCarving(StatueId id, out StatueCarving carving, out ChunkAssetData asset)
        {
            carving = null;
            ResolveChunkManager();
            if (chunkManager == null || !chunkManager.TryGetAsset(id.Key, id.Index, out asset) || !asset.AssetType.IsStatue())
            {
                asset = default;
                return false;
            }
            StatueDesign design = asset.AssetType.StatueDesign();
            if (!carvings.TryGetValue(id, out carving) || carving.Design != design)
                carvings[id] = carving = StatueCarving.FromStage(design, asset.Stage);
            // Cheats (build or reset the floor) move the stage without carving: follow them.
            if (carving.Stage != asset.Stage) carving.ResetToStage(asset.Stage);
            return true;
        }

        [ServerRpc(RequireOwnership = false)]
        private void ObserveServerRpc(int floor, int x, int z, int index, NetworkConnection sender = null)
        {
            var id = new StatueId(new ChunkKey(floor, x, z), index);
            if (sender == null || !TryGetCarving(id, out StatueCarving carving, out _)) return;
            if (!subscribers.TryGetValue(id, out HashSet<int> set)) subscribers[id] = set = new HashSet<int>();
            set.Add(sender.ClientId);
            SnapshotTargetRpc(sender, floor, x, z, index, carving.ToBits());
        }

        [ServerRpc(RequireOwnership = false)]
        private void StopObservingServerRpc(int floor, int x, int z, int index, NetworkConnection sender = null)
        {
            if (sender == null) return;
            var id = new StatueId(new ChunkKey(floor, x, z), index);
            if (subscribers.TryGetValue(id, out HashSet<int> set) && set.Remove(sender.ClientId) && set.Count == 0) subscribers.Remove(id);
        }

        [ServerRpc(RequireOwnership = false)]
        private void ChiselServerRpc(int floor, int x, int z, int index, int aim, Vector3 claimedPosition, NetworkConnection sender = null)
        {
            var id = new StatueId(new ChunkKey(floor, x, z), index);
            if (sender == null || strikes.ContainsKey(sender.ClientId) ||
                !TryGetCarving(id, out StatueCarving carving, out ChunkAssetData asset) || carving.IsFinished ||
                !chunkManager.CanConstructAsset(id.Key, id.Index) ||
                Vector3.Distance(claimedPosition, asset.Position + Vector3.up * StatueGrid.BlockSize.y * .4f) > maximumChiselDistance)
            {
                RejectTargetRpc(sender, floor, x, z, index);
                return;
            }
            NetworkUpgradeService upgrades = NetworkUpgradeService.Instance;
            float speed = upgrades != null ? upgrades.GetServerEffect(sender, UpgradeJob.Sculpt, UpgradeEffectType.ChiselSpeed) : 0f;
            float multiplier = upgrades != null ? upgrades.GetServerCheatStat(sender, NetworkUpgradeService.SpeedStatFor(UpgradeJob.Sculpt)) : 1f;
            var strike = new ActiveStrike { Statue = id, Aim = aim };
            strike.Routine = StartCoroutine(CompleteStrike(sender, strike, Statue.ChiselDuration(speed, multiplier)));
            strikes[sender.ClientId] = strike;
        }

        [ServerRpc(RequireOwnership = false)]
        private void ChiselCancelServerRpc(NetworkConnection sender = null)
        {
            if (sender == null || !strikes.TryGetValue(sender.ClientId, out ActiveStrike strike)) return;
            if (strike.Routine != null) StopCoroutine(strike.Routine);
            strikes.Remove(sender.ClientId);
        }

        private IEnumerator CompleteStrike(NetworkConnection connection, ActiveStrike strike, float duration)
        {
            yield return new WaitForSeconds(duration);
            strikes.Remove(connection.ClientId);
            StatueId id = strike.Statue;
            if (!TryGetCarving(id, out StatueCarving carving, out ChunkAssetData asset) || carving.IsFinished ||
                !chunkManager.CanConstructAsset(id.Key, id.Index))
            {
                RejectTargetRpc(connection, id.Key.FloorIndex, id.Key.X, id.Key.Z, id.Index);
                yield break;
            }
            NetworkUpgradeService upgrades = NetworkUpgradeService.Instance;
            float chunk = upgrades != null ? upgrades.GetServerEffect(connection, UpgradeJob.Sculpt, UpgradeEffectType.ChiselChunkSize) : 0f;
            List<int> removed = carving.Chisel(strike.Aim, Statue.ChunkRadius(chunk), removedBuffer);
            if (removed.Count == 0)
            {
                RejectTargetRpc(connection, id.Key.FloorIndex, id.Key.X, id.Key.Z, id.Index);
                yield break;
            }
            ServerApplyStrike(id, carving, asset, removed, connection);
        }

        /// <summary>Applies a strike's result: nearby players get the voxels, everyone the stage if it moved, the striker XP.</summary>
        private void ServerApplyStrike(StatueId id, StatueCarving carving, ChunkAssetData asset, List<int> removed, NetworkConnection striker)
        {
            int[] voxels = removed.ToArray();
            if (subscribers.TryGetValue(id, out HashSet<int> set))
                foreach (int clientId in set)
                    if (ServerManager.Clients.TryGetValue(clientId, out NetworkConnection client) && client.IsActive)
                        RemovedTargetRpc(client, id.Key.FloorIndex, id.Key.X, id.Key.Z, id.Index, voxels);

            byte stage = carving.Stage;
            if (stage != asset.Stage)
            {
                chunkManager.SetAssetStage(id.Key, id.Index, stage);
                StageObserversRpc(id.Key.FloorIndex, id.Key.X, id.Key.Z, id.Index, stage);
            }

            bool finished = carving.IsFinished;
            int experience = StrikeExperience(voxels.Length) + (finished ? completionExperience : 0);
            Vector3 at = asset.Position + Vector3.up * (StatueGrid.BlockSize.y * .6f);
            NetworkUpgradeService.Instance?.ServerGrantActionExperience(striker, UpgradeJob.Sculpt, experience, at,
                finished ? $"Finished the {StatueGrid.DisplayName(carving.Design)}!" : $"Chiselled {voxels.Length} chunks · {Mathf.FloorToInt(carving.Progress * 100f)}%");
            TowerOfBabel.Networking.Statistics.NetworkStatisticsService.Instance?.ServerRecordChisel(striker, asset.AssetType, voxels.Length, finished);
        }

        /// <summary>Sculpting XP for a strike: one per four voxels removed, at least one.</summary>
        public static int StrikeExperience(int voxels) => Mathf.Max(1, voxels / 4);

        private void HandleRemoteConnectionState(NetworkConnection connection, RemoteConnectionStateArgs args)
        {
            if (connection == null || args.ConnectionState != RemoteConnectionState.Stopped) return;
            if (strikes.Remove(connection.ClientId, out ActiveStrike strike) && strike.Routine != null) StopCoroutine(strike.Routine);
            var empty = new List<StatueId>();
            foreach (KeyValuePair<StatueId, HashSet<int>> pair in subscribers)
                if (pair.Value.Remove(connection.ClientId) && pair.Value.Count == 0) empty.Add(pair.Key);
            foreach (StatueId id in empty) subscribers.Remove(id);
        }

        /// <summary>Clients observing a statue (tests and review tools).</summary>
        public int SubscriberCount(ChunkKey key, int index) =>
            subscribers.TryGetValue(new StatueId(key, index), out HashSet<int> set) ? set.Count : 0;

        // ------------------------------------------------------------------ client receivers

        [TargetRpc]
        private void SnapshotTargetRpc(NetworkConnection connection, int floor, int x, int z, int index, byte[] bits)
        {
            if (localStatues.TryGetValue(new StatueId(new ChunkKey(floor, x, z), index), out Statue statue) && statue != null)
                statue.ApplySnapshot(bits);
        }

        [TargetRpc]
        private void RemovedTargetRpc(NetworkConnection connection, int floor, int x, int z, int index, int[] voxels)
        {
            if (localStatues.TryGetValue(new StatueId(new ChunkKey(floor, x, z), index), out Statue statue) && statue != null)
                statue.ApplyRemoved(voxels);
        }

        [TargetRpc]
        private void RejectTargetRpc(NetworkConnection connection, int floor, int x, int z, int index)
        {
            if (localActiveStatue == null) return;
            if (localActiveStatue.ChunkKey == new ChunkKey(floor, x, z) && localActiveStatue.LocalIndex == index)
            {
                Statue rejected = localActiveStatue;
                localActiveStatue = null;
                rejected.RejectByServer();
            }
        }

        [ObserversRpc(ExcludeServer = true)]
        private void StageObserversRpc(int floor, int x, int z, int index, byte stage)
        {
            ResolveChunkManager();
            chunkManager?.SetAssetStage(new ChunkKey(floor, x, z), index, stage);
        }

        private void ResolveChunkManager()
        {
            if (chunkManager == null) chunkManager = FindFirstObjectByType<ChunkManager>(FindObjectsInactive.Include);
        }
    }
}
