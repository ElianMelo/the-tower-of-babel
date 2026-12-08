using System.Collections.Generic;
using TowerOfBabel.Resources;

namespace TowerOfBabel.Networking.Resources
{
    public sealed class ServerPlayerResourceStore
    {
        private readonly Dictionary<int, Dictionary<ResourceType, int>> resourcesByPlayer = new();
        private readonly Dictionary<int, int> capacities = new();
        private readonly Dictionary<int, int> capacityBonuses = new();

        /// <summary>Fish are counted in catch points, so the bag holds this many times more of them.</summary>
        public const int FishCapacityMultiplier = 4;

        public int CapacityPerResource { get; }

        public ServerPlayerResourceStore(int capacityPerResource)
        {
            CapacityPerResource = capacityPerResource;
        }

        public int GetAmount(int playerId, ResourceType resourceType)
        {
            return resourcesByPlayer.TryGetValue(playerId, out Dictionary<ResourceType, int> resources)
                && resources.TryGetValue(resourceType, out int amount)
                ? amount
                : 0;
        }

        /// <summary>The bag's capacity per resource: the base (or cheat) capacity plus the General board's bonus.</summary>
        public int GetCapacity(int playerId) =>
            (int)System.Math.Min(1000000L, (long)(capacities.TryGetValue(playerId, out int capacity) ? capacity : CapacityPerResource) +
                                            (capacityBonuses.TryGetValue(playerId, out int bonus) ? bonus : 0));

        /// <summary>Capacity for one resource: fish hold <see cref="FishCapacityMultiplier"/> times more.</summary>
        public int GetCapacity(int playerId, ResourceType type) =>
            type == ResourceType.Fish ? (int)System.Math.Min(4000000L, (long)GetCapacity(playerId) * FishCapacityMultiplier) : GetCapacity(playerId);

        public static int CapacityFor(int capacity, ResourceType type) =>
            type == ResourceType.Fish ? (int)System.Math.Min(4000000L, (long)capacity * FishCapacityMultiplier) : capacity;

        public void SetCapacity(int playerId, int capacity)
        {
            capacities[playerId] = System.Math.Clamp(capacity, 1, 1000000);
            ClampToCapacity(playerId);
        }

        public int GetCapacityBonus(int playerId) => capacityBonuses.TryGetValue(playerId, out int bonus) ? bonus : 0;

        public void SetCapacityBonus(int playerId, int bonus)
        {
            capacityBonuses[playerId] = System.Math.Clamp(bonus, 0, 1000000);
            ClampToCapacity(playerId);
        }

        private void ClampToCapacity(int playerId)
        {
            if (resourcesByPlayer.TryGetValue(playerId, out var amounts))
                foreach (var type in new List<ResourceType>(amounts.Keys)) amounts[type] = System.Math.Min(amounts[type], GetCapacity(playerId, type));
        }

        public void SetAmount(int playerId, ResourceType type, int amount)
        {
            if (!resourcesByPlayer.TryGetValue(playerId, out var amounts)) resourcesByPlayer[playerId] = amounts = new();
            amounts[type] = System.Math.Clamp(amount, 0, GetCapacity(playerId, type));
        }

        public bool TryAdd(int playerId, ResourceType resourceType, int amount, out int authoritativeAmount)
        {
            int current = GetAmount(playerId, resourceType);
            int capacity = GetCapacity(playerId, resourceType);
            if (amount <= 0 || current >= capacity)
            {
                authoritativeAmount = current;
                return false;
            }

            authoritativeAmount = (int)System.Math.Min(capacity, (long)current + amount);
            if (!resourcesByPlayer.TryGetValue(playerId, out Dictionary<ResourceType, int> resources))
            {
                resources = new Dictionary<ResourceType, int>();
                resourcesByPlayer.Add(playerId, resources);
            }

            resources[resourceType] = authoritativeAmount;
            return true;
        }

        public bool HasAtLeast(int playerId, ResourceType resourceType, int amount)
        {
            return amount >= 0 && GetAmount(playerId, resourceType) >= amount;
        }

        public bool TryConsume(int playerId, ResourceType resourceType, int amount, out int authoritativeAmount)
        {
            authoritativeAmount = GetAmount(playerId, resourceType);
            if (amount <= 0 || authoritativeAmount < amount)
                return false;

            authoritativeAmount -= amount;
            resourcesByPlayer[playerId][resourceType] = authoritativeAmount;
            return true;
        }

        public void RemovePlayer(int playerId) { resourcesByPlayer.Remove(playerId); capacities.Remove(playerId); capacityBonuses.Remove(playerId); }

        public bool CanExchange(int playerId, ResourceType source, int cost, ResourceType target, int production)
        {
            if (cost <= 0 || production <= 0 || !HasAtLeast(playerId, source, cost))
                return false;

            long targetAfter = (long)GetAmount(playerId, target) + production;
            if (source == target)
                targetAfter -= cost;
            return targetAfter <= GetCapacity(playerId, target);
        }

        // Validate the entire exchange before changing either balance. Never truncate production.
        public bool TryExchange(int playerId, ResourceType source, int cost, ResourceType target,
            int production, out int sourceAmount, out int targetAmount)
        {
            sourceAmount = GetAmount(playerId, source);
            targetAmount = GetAmount(playerId, target);
            if (!CanExchange(playerId, source, cost, target, production))
                return false;

            Dictionary<ResourceType, int> resources = resourcesByPlayer[playerId];
            resources[source] = sourceAmount - cost;
            resources[target] = (int)((long)resources.GetValueOrDefault(target) + production);
            sourceAmount = resources[source];
            targetAmount = resources[target];
            return true;
        }
    }
}
