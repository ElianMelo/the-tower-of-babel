using System;
using System.Collections.Generic;
using TowerOfBabel.Fishing;
using TowerOfBabel.Resources;
using TowerOfBabel.World.Tower;
using UnityEngine;

namespace TowerOfBabel.Statistics
{
    /// <summary>One species' page in the fish catalogue: how many, the smallest and biggest, and the rarest catch.</summary>
    public sealed class FishRecord
    {
        public FishSpecies Species { get; }
        public int Count { get; private set; }
        public FishCatch Smallest { get; private set; }
        public FishCatch Biggest { get; private set; }
        /// <summary>The most valuable catch (size points + rarity points): the most extreme size of this species seen.</summary>
        public FishCatch Rarest { get; private set; }

        public FishRecord(FishSpecies species) { Species = species; }

        public void Add(FishCatch fish)
        {
            if (Count == 0 || fish.SizeFactor < Smallest.SizeFactor) Smallest = fish;
            if (Count == 0 || fish.SizeFactor > Biggest.SizeFactor) Biggest = fish;
            if (Count == 0 || fish.Value > Rarest.Value) Rarest = fish;
            Count++;
        }
    }

    /// <summary>
    /// The local player's statistics: resources gathered (per type), metres travelled, construction stages built,
    /// assets completed (per type) and the fish catalogue. Fed by the server's receipts
    /// (<see cref="TowerOfBabel.Networking.Statistics.NetworkStatisticsService"/>) and the local travel meter.
    /// </summary>
    public sealed class PlayerStatistics
    {
        /// <summary>The local player's statistics, shown by the Statistics menu.</summary>
        public static PlayerStatistics Local { get; } = new();

        private readonly Dictionary<ResourceType, long> gathered = new();
        private readonly Dictionary<TowerAssetType, int> completed = new();
        private readonly Dictionary<FishSpecies, FishRecord> catalogue = new();

        public event Action Changed;

        public double MetresTravelled { get; private set; }
        public long StagesBuilt { get; private set; }
        public long ChunksChiselled { get; private set; }
        public long FishCaught { get; private set; }

        public IReadOnlyDictionary<ResourceType, long> Gathered => gathered;
        public IReadOnlyDictionary<TowerAssetType, int> Completed => completed;

        public long TotalGathered
        {
            get { long total = 0; foreach (long value in gathered.Values) total += value; return total; }
        }

        public int TotalCompleted
        {
            get { int total = 0; foreach (int value in completed.Values) total += value; return total; }
        }

        public long GetGathered(ResourceType type) => gathered.TryGetValue(type, out long value) ? value : 0;
        public int GetCompleted(TowerAssetType type) => completed.TryGetValue(type, out int value) ? value : 0;
        public FishRecord GetFish(FishSpecies species) => catalogue.TryGetValue(species, out FishRecord record) ? record : null;

        public void AddGathered(ResourceType type, long amount)
        {
            if (amount <= 0) return;
            gathered[type] = GetGathered(type) + amount;
            Changed?.Invoke();
        }

        /// <summary>Stages raised on an asset; <paramref name="completedAsset"/> when that raise finished it.</summary>
        public void AddBuilt(TowerAssetType type, int stages, bool completedAsset)
        {
            if (stages <= 0 && !completedAsset) return;
            StagesBuilt += Math.Max(0, stages);
            if (completedAsset) completed[type] = GetCompleted(type) + 1;
            Changed?.Invoke();
        }

        public void AddChisel(TowerAssetType type, int chunks, bool finishedStatue)
        {
            if (chunks <= 0 && !finishedStatue) return;
            ChunksChiselled += Math.Max(0, chunks);
            if (finishedStatue) completed[type] = GetCompleted(type) + 1;
            Changed?.Invoke();
        }

        public void AddFish(FishCatch fish)
        {
            if (!FishingRules.IsValid(fish.Species)) return;
            if (!catalogue.TryGetValue(fish.Species, out FishRecord record)) catalogue[fish.Species] = record = new FishRecord(fish.Species);
            record.Add(fish);
            FishCaught++;
            Changed?.Invoke();
        }

        /// <summary>
        /// Adds the distance between two positions of the player. Steps longer than <paramref name="maxStep"/> metres
        /// (a teleport or a respawn) don't count.
        /// </summary>
        public bool AddTravel(Vector3 from, Vector3 to, float maxStep = 25f)
        {
            float step = Vector3.Distance(from, to);
            if (step <= 1e-4f || step > maxStep || float.IsNaN(step)) return false;
            MetresTravelled += step;
            return true;
        }

        /// <summary>Raises <see cref="Changed"/> for travel, which is too frequent to announce every frame.</summary>
        public void NotifyChanged() => Changed?.Invoke();

        public void Reset()
        {
            gathered.Clear();
            completed.Clear();
            catalogue.Clear();
            MetresTravelled = 0;
            StagesBuilt = 0;
            ChunksChiselled = 0;
            FishCaught = 0;
            Changed?.Invoke();
        }

        /// <summary>"1.2 km" or "340 m".</summary>
        public static string FormatDistance(double metres) =>
            metres >= 1000 ? (metres / 1000).ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture) + " km"
                           : Math.Floor(metres).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " m";
    }
}
