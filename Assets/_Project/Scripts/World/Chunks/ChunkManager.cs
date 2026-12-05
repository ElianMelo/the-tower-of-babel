using System;
using System.Collections.Generic;
using NaughtyAttributes;
using TowerOfBabel.Buildings;
using TowerOfBabel.Players;
using TowerOfBabel.World.Tower;
using UnityEngine;

namespace TowerOfBabel.World.Chunks
{
    [Serializable]
    public sealed class ChunkSceneCache
    {
        [SerializeField] private ChunkKey key;
        [SerializeField] private List<ChunkAssetData> assets = new();
        [NonSerialized] private int version;

        public ChunkKey Key => key;
        public IReadOnlyList<ChunkAssetData> Assets => assets;
        public int Version => version;

        internal ChunkSceneCache(ChunkKey key, List<ChunkAssetData> assets)
        {
            this.key = key;
            this.assets = assets;
        }

        internal bool TrySetStage(int localIndex, byte stage, out byte appliedStage, out bool changed)
        {
            appliedStage = 0;
            changed = false;
            if ((uint)localIndex >= (uint)assets.Count)
                return false;

            ChunkAssetData asset = assets[localIndex];
            asset.SetStage(stage);
            appliedStage = asset.Stage;
            if (assets[localIndex].Stage == appliedStage)
                return true;
            assets[localIndex] = asset;
            version++;
            changed = true;
            return true;
        }

        internal bool TryGetAsset(int localIndex, out ChunkAssetData asset)
        {
            if ((uint)localIndex < (uint)assets.Count)
            {
                asset = assets[localIndex];
                return true;
            }

            asset = default;
            return false;
        }
    }

    /// <summary>Owns tower visibility and the chunk-keyed spatial index.</summary>
    [DisallowMultipleComponent]
    public sealed class ChunkManager : MonoBehaviour
    {
        public const int NearChunkRadius = 1;
        public const int NearChunkSlotCount = 27;

        [Header("Tower Chunk Cache")]
        [Tooltip("Temporary authoring assets under this object are scanned, cached as data, then destroyed.")]
        [SerializeField] private GameObject towerRoot;
        [SerializeField, Min(0.01f)] private float chunkSizeMeters = ChunkGrid.DefaultChunkSizeMeters;
        [SerializeField, Min(0.01f)] private float floorHeight = 6f;
        [SerializeField] private List<ChunkSceneCache> cachedChunks = new();
        [SerializeField] private TowerAssetPrefabSet assetPrefabs = new();
        [SerializeField] private bool radialFloors;
        [SerializeField] private Vector2 floorCenter;
        [SerializeField] private float floorRadialDepth = 3.9f;
        [SerializeField] private float floorArcLength = 3.351032f;
        [Tooltip("Component implementing IFarChunkRenderer. Defaults to one on this GameObject.")]
        [SerializeField] private MonoBehaviour farChunkRendererComponent;
        [Tooltip("Growable per-type pool used for the 3x3x3 near neighborhood.")]
        [SerializeField] private NearTowerAssetPool nearAssetPool;

        [Header("Local Player")]
        [Tooltip("Defaults to the active scene object named Player when left empty.")]
        [SerializeField] private Transform player;

        private readonly Dictionary<ChunkKey, ChunkSceneCache> chunkLookup = new();
        private readonly HashSet<ChunkKey> loadedChunks = new();
        private readonly HashSet<ChunkKey> desiredChunks = new();
        private readonly Dictionary<ChunkKey, HashSet<PlayerInstance>> playersByChunk = new();
        private readonly Dictionary<uint, PlayerInstance> trackedPlayers = new();
        private readonly Dictionary<int, int> unfinishedAssetsByFloor = new();
        // Unfinished assets per floor, split by construction phase. A phase is released once every earlier one is zero.
        private readonly Dictionary<int, int[]> unfinishedByPhase = new();
        // Floors that hold at least one asset of each gated phase (detail, interior); others have nothing to release.
        private readonly HashSet<int>[] floorsWithPhase = { new(), new(), new() };
        private int? activeConstructionFloor;

        private ChunkKey currentChunk;
        private bool hasCurrentChunk;
        private bool visibilityInitialized;
        private IFarChunkRenderer farChunkRenderer;
        // The far renderer culls against the solid decks of every visible floor, near chunks included.
        private IFarOccluderSink occluderSink;

        public float ChunkSizeMeters => chunkSizeMeters;
        public float FloorHeight => floorHeight;
        public Transform PlayerTransform => player;
        public GameObject TowerRoot => towerRoot;
        public ChunkKey CurrentChunk => currentChunk;
        public bool HasCurrentChunk => hasCurrentChunk;
        public IReadOnlyList<ChunkSceneCache> CachedChunks => cachedChunks;
        public int CachedAssetCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < cachedChunks.Count; i++)
                    count += cachedChunks[i]?.Assets.Count ?? 0;
                return count;
            }
        }
        public TowerAssetPrefabSet AssetPrefabs => assetPrefabs;
        public bool RadialFloors => radialFloors;
        public Vector2 FloorCenter => floorCenter;
        public float FloorRadialDepth => floorRadialDepth;
        public float FloorArcLength => floorArcLength;
        public int TrackedPlayerCount => trackedPlayers.Count;
        public int? ActiveConstructionFloor
        {
            get
            {
                if (chunkLookup.Count == 0) RebuildChunkLookup();
                return activeConstructionFloor;
            }
        }

        public event Action<ChunkKey, ChunkKey> CurrentChunkChanged;
        public event Action<ChunkKey, int, byte> AssetStageChanged;
        public event Action ConstructionFloorChanged;
        /// <summary>Raised with the floor index when its detail phase is released or withdrawn again.</summary>
        public event Action<int> DetailReleaseChanged;
        /// <summary>Raised with the floor index when its interior phase is released or withdrawn again.</summary>
        public event Action<int> InteriorReleaseChanged;

        // Pooled buildings listen here instead of ConstructionFloorChanged +=: a multicast
        // delegate copies its whole invocation list on every subscribe/unsubscribe, which made a
        // floor change O(n^2) and allocated tens of MB (Documentation/Performance/LAG_SPIKES.md).
        private readonly List<Building> floorListeners = new();
        public int FloorListenerCount => floorListeners.Count;

        public void AddFloorListener(Building building)
        {
            if (building == null || building.FloorListenerIndex >= 0) return;
            building.FloorListenerIndex = floorListeners.Count;
            floorListeners.Add(building);
        }

        public void RemoveFloorListener(Building building)
        {
            if (building == null) return;
            int index = building.FloorListenerIndex;
            building.FloorListenerIndex = -1;
            if (index < 0 || index >= floorListeners.Count || floorListeners[index] != building) return;
            int last = floorListeners.Count - 1;
            if (index != last)
            {
                Building moved = floorListeners[last];
                floorListeners[index] = moved;
                moved.FloorListenerIndex = index;
            }
            floorListeners.RemoveAt(last);
        }

        private void OnEnable()
        {
#if UNITY_SERVER
            enabled = false;
            return;
#else
            if (!Application.isPlaying)
                return;
            RebuildChunkLookup();
            ResolveFarChunkRenderer();
            ResolveNearAssetPool();
            farChunkRenderer?.SetVisible(true);
            ResolveScenePlayer();
            RefreshFromPlayer(true);
#endif
        }

        private void Update()
        {
            if (player == null)
            {
                ResolveScenePlayer();
                if (player == null)
                    return;
            }
            RefreshFromPlayer(false);
        }

        [Button]
        public void CacheChunks()
        {
            cachedChunks.Clear();
            if (towerRoot == null)
            {
                Debug.LogWarning("ChunkManager cannot cache chunks without a Tower Root.", this);
                RebuildChunkLookup();
                return;
            }

            Dictionary<ChunkKey, List<TowerAsset>> groupedAssets = new();
            TowerAsset[] towerAssets = towerRoot.GetComponentsInChildren<TowerAsset>(true);
            for (int i = 0; i < towerAssets.Length; i++)
            {
                TowerAsset asset = towerAssets[i];
                ChunkKey key = WorldToChunk(asset.transform.position);
                if (!groupedAssets.TryGetValue(key, out List<TowerAsset> assetsInChunk))
                {
                    assetsInChunk = new List<TowerAsset>();
                    groupedAssets.Add(key, assetsInChunk);
                }
                assetsInChunk.Add(asset);
            }

            List<ChunkKey> keys = new(groupedAssets.Keys);
            keys.Sort();
            for (int i = 0; i < keys.Count; i++)
            {
                ChunkKey key = keys[i];
                List<TowerAsset> assetsInChunk = groupedAssets[key];
                assetsInChunk.Sort(CompareTowerAssets);
                List<ChunkAssetData> assetData = new(assetsInChunk.Count);
                for (int assetIndex = 0; assetIndex < assetsInChunk.Count; assetIndex++)
                {
                    TowerAsset asset = assetsInChunk[assetIndex];
                    Transform assetTransform = asset.transform;
                    assetData.Add(new ChunkAssetData(
                        assetIndex,
                        asset.AssetType,
                        assetTransform.position,
                        assetTransform.rotation,
                        assetTransform.lossyScale));
                }
                cachedChunks.Add(new ChunkSceneCache(key, assetData));
            }

            RebuildChunkLookup();
            visibilityInitialized = false;
            occluderSink?.ClearOccluders();
            if (Application.isPlaying && hasCurrentChunk)
                ApplyTowerVisibility(currentChunk, true);

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
            if (gameObject.scene.IsValid())
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
            Debug.Log($"Cached {towerAssets.Length} typed tower assets into {cachedChunks.Count} chunks.", this);
        }

        public void ConfigureAssetPrefabs(TowerGenerator generator)
        {
            if (generator == null)
                throw new ArgumentNullException(nameof(generator));

            assetPrefabs.SetPrefab(TowerAssetType.Floor, generator.GetModelPrefab(TowerAssetType.Floor));
            assetPrefabs.SetPrefab(TowerAssetType.Stair, generator.GetModelPrefab(TowerAssetType.Stair));
            assetPrefabs.SetPrefab(TowerAssetType.Pillar, generator.GetModelPrefab(TowerAssetType.Pillar));
            assetPrefabs.SetPrefab(TowerAssetType.Arch, generator.GetModelPrefab(TowerAssetType.Arch));
            assetPrefabs.SetPrefab(TowerAssetType.GlassWaterFloor, generator.GetModelPrefab(TowerAssetType.GlassWaterFloor));
            foreach (TowerAssetType gated in TowerAssetTypeExtensions.GatedTypes)
                assetPrefabs.SetPrefab(gated, generator.GetModelPrefab(gated));
            radialFloors = TowerFloorLayout.SupportsRadialFloor(generator.GetModelPrefab(TowerAssetType.Floor));
            floorCenter = generator.center;
            floorRadialDepth = generator.tileDecreaseRate;
            floorArcLength = generator.radius * generator.tileAngle * Mathf.Deg2Rad;
        }

#if UNITY_EDITOR
        /// <summary>Rebuild only floor data while retaining the other assets and their stages.</summary>
        public void ReplaceCachedFloors(IEnumerable<ChunkAssetData> floors) =>
            ReplaceCachedAssets(type => type.IsFloor(), floors);

        /// <summary>Replaces every cached asset whose type matches <paramref name="replaced"/>; all other assets are kept.</summary>
        public void ReplaceCachedAssets(Predicate<TowerAssetType> replaced, IEnumerable<ChunkAssetData> assets)
        {
            if (Application.isPlaying) throw new InvalidOperationException("Rebuild tower data in Edit Mode.");
            var grouped = new Dictionary<ChunkKey, List<ChunkAssetData>>();
            void Add(ChunkAssetData asset)
            {
                ChunkKey key = WorldToChunk(asset.Position);
                if (!grouped.TryGetValue(key, out var list)) grouped.Add(key, list = new List<ChunkAssetData>());
                list.Add(asset);
            }
            foreach (var chunk in cachedChunks)
                foreach (var asset in chunk.Assets)
                    if (!replaced(asset.AssetType)) Add(asset);
            foreach (var asset in assets) Add(asset);
            var keys = new List<ChunkKey>(grouped.Keys); keys.Sort(); cachedChunks.Clear();
            foreach (var key in keys)
            {
                var list = grouped[key];
                list.Sort((a, b) =>
                {
                    int value = a.AssetType.CompareTo(b.AssetType);
                    if (value == 0) value = CompareVector(a.Position, b.Position);
                    return value;
                });
                for (int i = 0; i < list.Count; i++) { var asset = list[i]; asset.SetLocalIndex(i); list[i] = asset; }
                cachedChunks.Add(new ChunkSceneCache(key, list));
            }
            RebuildChunkLookup(); visibilityInitialized = false;
            occluderSink?.ClearOccluders();
            UnityEditor.EditorUtility.SetDirty(this);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }
#endif

        public bool SetAssetStage(ChunkKey key, int localIndex, byte stage)
        {
            if (!TryGetAsset(key, localIndex, out ChunkAssetData previous))
                return false;
            if (!chunkLookup.TryGetValue(key, out ChunkSceneCache chunk) ||
                !chunk.TrySetStage(localIndex, stage, out byte appliedStage, out bool changed))
                return false;

            if (!changed)
                return true;

            bool wasComplete = previous.Stage >= ChunkAssetData.CompletedStage;
            bool isComplete = appliedStage >= ChunkAssetData.CompletedStage;
            int releasedBefore = 0;
            if (wasComplete != isComplete)
            {
                releasedBefore = ReleasedPhaseLevel(key.FloorIndex);
                unfinishedAssetsByFloor[key.FloorIndex] += isComplete ? -1 : 1;
                UnfinishedPhases(key.FloorIndex)[(int)previous.AssetType.Phase()] += isComplete ? -1 : 1;
                RefreshConstructionFloor();
            }

            if (loadedChunks.Contains(key))
            {
                ResolveNearAssetPool();
                nearAssetPool?.ApplyAssetStage(chunk, localIndex);
            }
            else
            {
                SetFarChunkVisible(chunk, false);
                SetFarChunkVisible(chunk, true);
            }
            FeedOccluders(chunk);
            if (wasComplete != isComplete) ApplyPhaseReleases(key.FloorIndex, releasedBefore);
            AssetStageChanged?.Invoke(key, localIndex, appliedStage);
            return true;
        }

        public bool TryGetAsset(ChunkKey key, int localIndex, out ChunkAssetData asset)
        {
            if (chunkLookup.Count == 0)
                RebuildChunkLookup();
            if (chunkLookup.TryGetValue(key, out ChunkSceneCache chunk))
                return chunk.TryGetAsset(localIndex, out asset);

            asset = default;
            return false;
        }

        public bool TryAdvanceAssetStage(ChunkKey key, int localIndex, out byte appliedStage)
        {
            appliedStage = 0;
            if (!CanConstructAsset(key, localIndex) ||
                !TryGetAsset(key, localIndex, out ChunkAssetData asset) ||
                asset.Stage >= ChunkAssetData.CompletedStage)
                return false;

            appliedStage = (byte)(asset.Stage + 1);
            return SetAssetStage(key, localIndex, appliedStage);
        }

        public bool CanConstructAsset(ChunkKey key, int localIndex) =>
            TryGetAsset(key, localIndex, out ChunkAssetData asset) &&
            asset.Stage < ChunkAssetData.CompletedStage && activeConstructionFloor == key.FloorIndex &&
            IsAssetReleased(key.FloorIndex, asset.AssetType);

        /// <summary>True once every structure asset on the floor reaches the final stage.</summary>
        public bool IsStructureComplete(int floorIndex) => IsPhaseComplete(floorIndex, TowerConstructionPhase.Structure);

        /// <summary>True once every asset of <paramref name="phase"/> on the floor reaches the final stage.</summary>
        public bool IsPhaseComplete(int floorIndex, TowerConstructionPhase phase)
        {
            if (chunkLookup.Count == 0) RebuildChunkLookup();
            return !unfinishedByPhase.TryGetValue(floorIndex, out int[] unfinished) || unfinished[(int)phase] == 0;
        }

        /// <summary>A phase is released once every earlier phase on the floor is complete; structure always is.</summary>
        public bool IsPhaseReleased(int floorIndex, TowerConstructionPhase phase) => ReleasedPhaseLevel(floorIndex) >= (int)phase;

        /// <summary>Structure is always released; detail after the structure; interior after the structure and detail.</summary>
        public bool IsAssetReleased(int floorIndex, TowerAssetType assetType) =>
            IsPhaseReleased(floorIndex, assetType.Phase());

        /// <summary>The earliest phase with unfinished work; the last phase once the floor is complete.</summary>
        public TowerConstructionPhase GetFloorPhase(int floorIndex) =>
            (TowerConstructionPhase)ReleasedPhaseLevel(floorIndex);

        // The highest released phase: the first phase that still has unfinished assets, or the last one.
        private int ReleasedPhaseLevel(int floorIndex)
        {
            if (chunkLookup.Count == 0) RebuildChunkLookup();
            if (!unfinishedByPhase.TryGetValue(floorIndex, out int[] unfinished)) return TowerAssetTypeExtensions.PhaseCount - 1;
            for (int phase = 0; phase < unfinished.Length - 1; phase++)
                if (unfinished[phase] > 0) return phase;
            return unfinished.Length - 1;
        }

        private int[] UnfinishedPhases(int floorIndex)
        {
            if (!unfinishedByPhase.TryGetValue(floorIndex, out int[] unfinished))
                unfinishedByPhase.Add(floorIndex, unfinished = new int[TowerAssetTypeExtensions.PhaseCount]);
            return unfinished;
        }

        public bool IsFloorVisible(int floorIndex)
        {
            int? unlockedFloor = ActiveConstructionFloor;
            return !unlockedFloor.HasValue || floorIndex <= unlockedFloor.Value;
        }

        public bool IsFloorComplete(int floorIndex)
        {
            if (chunkLookup.Count == 0) RebuildChunkLookup();
            return unfinishedAssetsByFloor.TryGetValue(floorIndex, out int unfinished) && unfinished == 0;
        }

        public int SetConstructionStage(int? floorIndex, byte stage) => SetConstructionStage(floorIndex, stage, null);

        /// <summary>Sets every asset of one floor (or the whole tower) to a stage; a phase limits it to that phase's assets.</summary>
        public int SetConstructionStage(int? floorIndex, byte stage, TowerConstructionPhase? phase)
        {
            if (chunkLookup.Count == 0) RebuildChunkLookup();
            var releasedBefore = new Dictionary<int, int>();
            foreach (int floor in unfinishedByPhase.Keys) releasedBefore[floor] = ReleasedPhaseLevel(floor);
            var changedChunks = new List<ChunkSceneCache>();
            var changes = new List<(ChunkKey key, int index, byte stage)>();
            foreach (var chunk in cachedChunks)
            {
                if (floorIndex.HasValue && chunk.Key.FloorIndex != floorIndex.Value) continue;
                bool dirty = false;
                for (int i = 0; i < chunk.Assets.Count; i++)
                    if ((!phase.HasValue || chunk.Assets[i].AssetType.Phase() == phase.Value) &&
                        chunk.TrySetStage(i, stage, out byte applied, out bool changed) && changed)
                    { changes.Add((chunk.Key, i, applied)); dirty = true; }
                if (dirty) changedChunks.Add(chunk);
            }
            // Recompute progression once for a whole floor/tower, then update only affected chunks.
            RebuildChunkLookup();
            foreach (var chunk in changedChunks)
            {
                if (loadedChunks.Contains(chunk.Key))
                {
                    for (int i = 0; i < chunk.Assets.Count; i++) nearAssetPool?.ApplyAssetStage(chunk, i, false);
                }
                else { SetFarChunkVisible(chunk, false); SetFarChunkVisible(chunk, true); }
                FeedOccluders(chunk);
            }
            foreach (var pair in releasedBefore) ApplyPhaseReleases(pair.Key, pair.Value);
            foreach (var change in changes) AssetStageChanged?.Invoke(change.key, change.index, change.stage);
            return changes.Count;
        }

        // Query the materialized neighborhood, never instantiate distant assets for a scan.
        public void GetNearbyConstruction(Vector3 origin, float radius, List<Building> results)
        {
            results.Clear();
            if (nearAssetPool == null) return;
            float squaredRadius = Mathf.Max(0f, radius) * Mathf.Max(0f, radius);
            foreach (GameObject asset in nearAssetPool.ActiveAssets)
            {
                if (asset == null || !asset.TryGetComponent(out Building building) ||
                    !building.IsConstructionAvailable) continue;
                if ((asset.transform.position - origin).sqrMagnitude <= squaredRadius)
                    results.Add(building);
            }
        }

        public ChunkKey WorldToChunk(Vector3 worldPosition) =>
            ChunkGrid.WorldToChunk(worldPosition, chunkSizeMeters, floorHeight);

        public int CalculateChunkDistance(Vector3 first, Vector3 second) =>
            ChunkGrid.ChebyshevDistance(WorldToChunk(first), WorldToChunk(second));

        public int CalculateChunkDistance(ChunkKey first, ChunkKey second) =>
            ChunkGrid.ChebyshevDistance(first, second);

        public bool IsChunkLoaded(ChunkKey key) => loadedChunks.Contains(key);

        public void RefreshTowerVisibility()
        {
            if (player == null)
                ResolveScenePlayer();
            if (player != null)
                RefreshFromPlayer(true);
        }

        public void TrackPlayer(PlayerInstance instance)
        {
            if (instance == null)
                throw new ArgumentNullException(nameof(instance));
            if (trackedPlayers.TryGetValue(instance.PlayerId, out PlayerInstance previous))
                UntrackPlayer(previous);

            trackedPlayers.Add(instance.PlayerId, instance);
            MoveTrackedPlayer(instance, WorldToChunk(instance.Position));
        }

        public bool RefreshTrackedPlayer(PlayerInstance instance)
        {
            if (instance == null || !trackedPlayers.TryGetValue(instance.PlayerId, out PlayerInstance tracked)
                || !ReferenceEquals(instance, tracked))
                return false;

            ChunkKey nextChunk = WorldToChunk(instance.Position);
            if (instance.HasChunk && instance.CurrentChunk == nextChunk)
                return false;
            MoveTrackedPlayer(instance, nextChunk);
            return true;
        }

        public bool UntrackPlayer(PlayerInstance instance)
        {
            if (instance == null || !trackedPlayers.Remove(instance.PlayerId))
                return false;

            RemoveFromCurrentBucket(instance);
            instance.ClearChunk();
            return true;
        }

        public int GetPlayersInChunk(ChunkKey key, List<PlayerInstance> results, uint? excludedPlayerId = null)
        {
            if (results == null)
                throw new ArgumentNullException(nameof(results));
            results.Clear();
            if (!playersByChunk.TryGetValue(key, out HashSet<PlayerInstance> bucket))
                return 0;

            foreach (PlayerInstance instance in bucket)
            {
                if (instance.IsConnected && (!excludedPlayerId.HasValue || instance.PlayerId != excludedPlayerId.Value))
                    results.Add(instance);
            }
            return results.Count;
        }

        public int GetPlayersWithinChunkDistance(ChunkKey center, int maximumDistance,
            List<PlayerInstance> results, uint? excludedPlayerId = null)
        {
            if (maximumDistance < 0)
                throw new ArgumentOutOfRangeException(nameof(maximumDistance));
            if (results == null)
                throw new ArgumentNullException(nameof(results));

            results.Clear();
            foreach (KeyValuePair<ChunkKey, HashSet<PlayerInstance>> pair in playersByChunk)
            {
                if (CalculateChunkDistance(center, pair.Key) > maximumDistance)
                    continue;
                foreach (PlayerInstance instance in pair.Value)
                {
                    if (instance.IsConnected && (!excludedPlayerId.HasValue || instance.PlayerId != excludedPlayerId.Value))
                        results.Add(instance);
                }
            }
            return results.Count;
        }

        public int GetNearestPlayers(PlayerInstance context, int maximumCount,
            int maximumChunkDistance, List<PlayerInstance> results)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));
            if (!context.HasChunk)
                throw new InvalidOperationException("The context player must be tracked before querying nearby players.");

            GetPlayersWithinChunkDistance(context.CurrentChunk, maximumChunkDistance, results, context.PlayerId);
            results.Sort((first, second) =>
            {
                int firstDistance = CalculateChunkDistance(context.CurrentChunk, first.CurrentChunk);
                int secondDistance = CalculateChunkDistance(context.CurrentChunk, second.CurrentChunk);
                return firstDistance.CompareTo(secondDistance);
            });

            // Distance is intentionally chunk-only. Randomize each equal-distance band so
            // players sharing the context chunk are never selected by physical proximity.
            int bandStart = 0;
            while (bandStart < results.Count)
            {
                int bandDistance = CalculateChunkDistance(context.CurrentChunk, results[bandStart].CurrentChunk);
                int bandEnd = bandStart + 1;
                while (bandEnd < results.Count &&
                       CalculateChunkDistance(context.CurrentChunk, results[bandEnd].CurrentChunk) == bandDistance)
                    bandEnd++;
                ShuffleRange(results, bandStart, bandEnd);
                bandStart = bandEnd;
            }

            if (maximumCount >= 0 && results.Count > maximumCount)
                results.RemoveRange(maximumCount, results.Count - maximumCount);
            return results.Count;
        }

        public void ClearTrackedPlayers()
        {
            foreach (PlayerInstance instance in trackedPlayers.Values)
                instance.ClearChunk();
            trackedPlayers.Clear();
            playersByChunk.Clear();
        }

        private static void ShuffleRange(List<PlayerInstance> instances, int startInclusive, int endExclusive)
        {
            for (int i = endExclusive - 1; i > startInclusive; i--)
            {
                int swapIndex = UnityEngine.Random.Range(startInclusive, i + 1);
                PlayerInstance temporary = instances[i];
                instances[i] = instances[swapIndex];
                instances[swapIndex] = temporary;
            }
        }

        private void MoveTrackedPlayer(PlayerInstance instance, ChunkKey nextChunk)
        {
            RemoveFromCurrentBucket(instance);
            if (!playersByChunk.TryGetValue(nextChunk, out HashSet<PlayerInstance> nextBucket))
            {
                nextBucket = new HashSet<PlayerInstance>();
                playersByChunk.Add(nextChunk, nextBucket);
            }
            nextBucket.Add(instance);
            instance.SetChunk(nextChunk);
        }

        private void RemoveFromCurrentBucket(PlayerInstance instance)
        {
            if (!instance.HasChunk || !playersByChunk.TryGetValue(instance.CurrentChunk, out HashSet<PlayerInstance> bucket))
                return;
            bucket.Remove(instance);
            if (bucket.Count == 0)
                playersByChunk.Remove(instance.CurrentChunk);
        }

        private void ResolveScenePlayer()
        {
            if (player != null)
                return;
            GameObject playerObject = GameObject.Find("Player");
            if (playerObject != null)
                player = playerObject.transform;
        }

        private void RefreshFromPlayer(bool force)
        {
            if (player == null)
                return;
            ChunkKey nextChunk = WorldToChunk(player.position);
            if (!force && hasCurrentChunk && nextChunk == currentChunk)
                return;

            ChunkKey previousChunk = currentChunk;
            bool hadPreviousChunk = hasCurrentChunk;
            currentChunk = nextChunk;
            hasCurrentChunk = true;
            ApplyTowerVisibility(currentChunk, force);
            if (!hadPreviousChunk || previousChunk != currentChunk)
                CurrentChunkChanged?.Invoke(previousChunk, currentChunk);
        }

        private void ApplyTowerVisibility(ChunkKey center, bool force)
        {
            ResolveFarChunkRenderer();
            ChunkGrid.GetNeighborhood(center, NearChunkRadius, desiredChunks);
            // Locked floors have neither visible near objects nor interaction/walking colliders.
            desiredChunks.RemoveWhere(key => !IsFloorVisible(key.FloorIndex));
            if (!visibilityInitialized || force)
            {
                for (int i = 0; i < cachedChunks.Count; i++)
                {
                    ChunkSceneCache chunk = cachedChunks[i];
                    bool isNear = desiredChunks.Contains(chunk.Key);
                    SetFarChunkVisible(chunk, !isNear);
                    FeedOccluders(chunk);
                }
            }
            else
            {
                foreach (ChunkKey loaded in loadedChunks)
                {
                    if (!desiredChunks.Contains(loaded) && chunkLookup.TryGetValue(loaded, out ChunkSceneCache chunk))
                    {
                        SetFarChunkVisible(chunk, true);
                    }
                }
                foreach (ChunkKey desired in desiredChunks)
                {
                    if (!loadedChunks.Contains(desired) && chunkLookup.TryGetValue(desired, out ChunkSceneCache chunk))
                    {
                        SetFarChunkVisible(chunk, false);
                    }
                }
            }

            loadedChunks.Clear();
            foreach (ChunkKey desired in desiredChunks)
            {
                if (chunkLookup.ContainsKey(desired))
                    loadedChunks.Add(desired);
            }
            RefreshNearPool();
            visibilityInitialized = true;
        }

        private void RebuildChunkLookup()
        {
            chunkLookup.Clear();
            unfinishedAssetsByFloor.Clear();
            unfinishedByPhase.Clear();
            foreach (var floors in floorsWithPhase) floors.Clear();
            for (int i = 0; i < cachedChunks.Count; i++)
            {
                ChunkSceneCache chunk = cachedChunks[i];
                if (chunk == null) continue;
                chunkLookup[chunk.Key] = chunk;
                unfinishedAssetsByFloor.TryGetValue(chunk.Key.FloorIndex, out int unfinished);
                int[] phases = UnfinishedPhases(chunk.Key.FloorIndex);
                foreach (ChunkAssetData asset in chunk.Assets)
                {
                    int phase = (int)asset.AssetType.Phase();
                    floorsWithPhase[phase].Add(chunk.Key.FloorIndex);
                    if (asset.Stage >= ChunkAssetData.CompletedStage) continue;
                    unfinished++;
                    phases[phase]++;
                }
                unfinishedAssetsByFloor[chunk.Key.FloorIndex] = unfinished;
            }
            RefreshConstructionFloor();
        }

        private void RefreshConstructionFloor()
        {
            int? nextFloor = null;
            foreach (var pair in unfinishedAssetsByFloor)
                if (pair.Value > 0 && (!nextFloor.HasValue || pair.Key < nextFloor.Value))
                    nextFloor = pair.Key;
            if (nextFloor == activeConstructionFloor) return;
            activeConstructionFloor = nextFloor;
            if (visibilityInitialized && hasCurrentChunk)
                ApplyTowerVisibility(currentChunk, true);
            ConstructionFloorChanged?.Invoke();
            for (int i = floorListeners.Count - 1; i >= 0; i--)
                if (i < floorListeners.Count && floorListeners[i] != null) floorListeners[i].NotifyConstructionFloorChanged();
        }

        // Release or withdraw every gated phase whose state changed since the floor's earlier released level.
        private void ApplyPhaseReleases(int floorIndex, int releasedBefore)
        {
            int releasedNow = ReleasedPhaseLevel(floorIndex);
            if (releasedNow == releasedBefore) return;
            int low = Mathf.Min(releasedBefore, releasedNow) + 1, high = Mathf.Max(releasedBefore, releasedNow);
            for (int phase = low; phase <= high; phase++) ApplyPhaseRelease(floorIndex, (TowerConstructionPhase)phase);
        }

        // Show or withdraw one floor's phase in the near pool and distant batches, then refresh prompts.
        private void ApplyPhaseRelease(int floorIndex, TowerConstructionPhase phase)
        {
            // Floors without this phase have nothing to release; avoid a redundant presentation refresh.
            if (!floorsWithPhase[(int)phase].Contains(floorIndex)) return;
            foreach (ChunkSceneCache chunk in cachedChunks)
            {
                if (chunk == null || chunk.Key.FloorIndex != floorIndex) continue;
                if (loadedChunks.Contains(chunk.Key))
                {
                    ResolveNearAssetPool();
                    for (int i = 0; i < chunk.Assets.Count; i++)
                        if (chunk.Assets[i].AssetType.Phase() == phase) nearAssetPool?.ApplyAssetStage(chunk, i, false);
                }
                else if (visibilityInitialized)
                {
                    SetFarChunkVisible(chunk, false);
                    SetFarChunkVisible(chunk, true);
                }
            }
            for (int i = floorListeners.Count - 1; i >= 0; i--)
                if (i < floorListeners.Count && floorListeners[i] != null) floorListeners[i].NotifyConstructionFloorChanged();
            if (phase == TowerConstructionPhase.Detail) DetailReleaseChanged?.Invoke(floorIndex);
            else InteriorReleaseChanged?.Invoke(floorIndex);
        }

        private void ResolveFarChunkRenderer()
        {
            if (farChunkRenderer != null)
                return;

            if (farChunkRendererComponent != null)
            {
                farChunkRenderer = farChunkRendererComponent as IFarChunkRenderer;
                if (farChunkRenderer == null)
                    Debug.LogError($"{farChunkRendererComponent.GetType().Name} does not implement IFarChunkRenderer.", this);
                return;
            }

            MonoBehaviour[] components = GetComponents<MonoBehaviour>();
            for (int i = 0; i < components.Length; i++)
            {
                if (components[i] is IFarChunkRenderer renderer)
                {
                    farChunkRendererComponent = components[i];
                    farChunkRenderer = renderer;
                    return;
                }
            }
        }

        /// <summary>
        /// The solid deck maps the far renderer culls with, while it keeps them current (GPU culling with deck
        /// occlusion on); null otherwise.
        /// </summary>
        public FarOccluderSet FarOccluders =>
            InstancedFarChunkRenderer.OcclusionCulling && farChunkRenderer is InstancedFarChunkRenderer far && far != null && far.IsGpuCulled
                ? far.Occluders : null;

        // Solid decks hide what lies behind them. Hidden floors occlude nothing; the sink ignores unchanged chunks.
        private void FeedOccluders(ChunkSceneCache chunk)
        {
            occluderSink ??= farChunkRenderer as IFarOccluderSink;
            if (occluderSink == null || chunk == null) return;
            occluderSink.SetOccluderChunk(chunk.Key, IsFloorVisible(chunk.Key.FloorIndex) ? chunk.Assets : null, chunk.Version);
        }

        private void ResolveNearAssetPool()
        {
            if (nearAssetPool == null)
                nearAssetPool = GetComponent<NearTowerAssetPool>();
            if (nearAssetPool != null)
                nearAssetPool.Configure(assetPrefabs, this);
        }

        private void RefreshNearPool()
        {
            ResolveNearAssetPool();
            if (nearAssetPool == null)
                return;

            nearAssetPool.BeginUpdate();
            foreach (ChunkKey loaded in loadedChunks)
            {
                if (chunkLookup.TryGetValue(loaded, out ChunkSceneCache chunk))
                    nearAssetPool.AddChunk(chunk);
            }
            nearAssetPool.EndUpdate();
        }

        private void SetFarChunkVisible(ChunkSceneCache chunk, bool visible)
        {
            if (farChunkRenderer == null)
                return;

            if (visible && IsFloorVisible(chunk.Key.FloorIndex))
            {
                // Withheld detail and interior never draw at distance, even if a rollback left them partly built.
                int released = ReleasedPhaseLevel(chunk.Key.FloorIndex);
                IReadOnlyList<ChunkAssetData> assets = chunk.Assets;
                if (HasBuiltWithheld(assets, released))
                {
                    var releasedAssets = new List<ChunkAssetData>(assets.Count);
                    foreach (ChunkAssetData asset in assets)
                        if ((int)asset.AssetType.Phase() <= released) releasedAssets.Add(asset);
                    assets = releasedAssets;
                }
                FarChunkSnapshot snapshot = new(chunk.Key, assets,
                    unchecked(chunk.Version * TowerAssetTypeExtensions.PhaseCount + released));
                farChunkRenderer.LoadChunk(in snapshot);
            }
            else
            {
                farChunkRenderer.RemoveChunk(chunk.Key);
            }
        }

        private static bool HasBuiltWithheld(IReadOnlyList<ChunkAssetData> assets, int releasedPhase)
        {
            for (int i = 0; i < assets.Count; i++)
                if ((int)assets[i].AssetType.Phase() > releasedPhase && assets[i].Stage > 0) return true;
            return false;
        }

        private static int CompareTowerAssets(TowerAsset first, TowerAsset second)
        {
            int comparison = first.AssetType.CompareTo(second.AssetType);
            if (comparison != 0)
                return comparison;

            comparison = CompareVector(first.transform.position, second.transform.position);
            if (comparison != 0)
                return comparison;

            comparison = CompareQuaternion(first.transform.rotation, second.transform.rotation);
            if (comparison != 0)
                return comparison;

            comparison = CompareVector(first.transform.lossyScale, second.transform.lossyScale);
            if (comparison != 0)
                return comparison;

            comparison = string.CompareOrdinal(first.name, second.name);
            return comparison != 0
                ? comparison
                : first.transform.GetSiblingIndex().CompareTo(second.transform.GetSiblingIndex());
        }

        private static int CompareVector(Vector3 first, Vector3 second)
        {
            int comparison = first.x.CompareTo(second.x);
            if (comparison != 0)
                return comparison;
            comparison = first.y.CompareTo(second.y);
            return comparison != 0 ? comparison : first.z.CompareTo(second.z);
        }

        private static int CompareQuaternion(Quaternion first, Quaternion second)
        {
            int comparison = first.x.CompareTo(second.x);
            if (comparison != 0)
                return comparison;
            comparison = first.y.CompareTo(second.y);
            if (comparison != 0)
                return comparison;
            comparison = first.z.CompareTo(second.z);
            return comparison != 0 ? comparison : first.w.CompareTo(second.w);
        }

        private void OnDisable()
        {
            farChunkRenderer?.SetVisible(false);
            nearAssetPool?.ClearVisibleAssets();
        }

        private void OnValidate()
        {
            chunkSizeMeters = Mathf.Max(0.01f, chunkSizeMeters);
            floorHeight = Mathf.Max(0.01f, floorHeight);
        }

        private void OnDrawGizmosSelected()
        {
            if (chunkSizeMeters <= 0f || floorHeight <= 0f)
                return;
            Vector3 position = player != null ? player.position : transform.position;
            ChunkKey center = WorldToChunk(position);
            Gizmos.color = new Color(0.2f, 0.75f, 1f, 0.35f);
            for (int floor = center.FloorIndex - NearChunkRadius; floor <= center.FloorIndex + NearChunkRadius; floor++)
            for (int x = center.X - NearChunkRadius; x <= center.X + NearChunkRadius; x++)
            for (int z = center.Z - NearChunkRadius; z <= center.Z + NearChunkRadius; z++)
            {
                Bounds bounds = ChunkGrid.GetWorldBounds(new ChunkKey(floor, x, z), chunkSizeMeters, floorHeight);
                Gizmos.DrawWireCube(bounds.center, bounds.size);
            }
        }
    }
}
