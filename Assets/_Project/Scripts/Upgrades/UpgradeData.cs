using System;
using System.Collections.Generic;
using UnityEngine;

namespace TowerOfBabel.Upgrades
{
    public enum UpgradeJob : byte
    {
        Gather,
        Process,
        Build,
        /// <summary>Fishing at the lakes. Its XP is the value of every fish landed.</summary>
        Fish,
        /// <summary>Every action also trains this: movement speed and bag capacity.</summary>
        General,
        /// <summary>Chiselling the second floor's statues out of their concrete blocks.</summary>
        Sculpt
    }

    public enum UpgradeEffectType : byte
    {
        Efficiency,
        Cost,
        Production,
        /// <summary>Fishing: raises rarer fish's chance weights (see FishingRules.RarityWeights).</summary>
        FishRarity,
        /// <summary>Fishing: seconds taken off the wait for a bite.</summary>
        FishBiteSpeed,
        /// <summary>Retired with the wheel skill check (kept so stored byte values stay valid).</summary>
        FishPerfectZone,
        /// <summary>Fishing: opens the size range toward super tiny and huge fish (0 none, 1 the full range).</summary>
        FishSize,
        /// <summary>Fishing: calms the fish on the reel (fraction of its agility and speed taken off).</summary>
        FishVelocity,
        /// <summary>Fishing: grows the reel's catch bar (fraction of the track height).</summary>
        FishBarSize,
        /// <summary>General: movement speed bonus (fraction, 0.1 is 10% faster).</summary>
        MoveSpeed,
        /// <summary>General: extra bag capacity per resource.</summary>
        InventoryCapacity,
        /// <summary>Sculpt: voxels added to the chisel's chunk radius.</summary>
        ChiselChunkSize,
        /// <summary>Sculpt: seconds taken off each chisel strike.</summary>
        ChiselSpeed
    }

    [Serializable]
    public sealed class UpgradeData
    {
        [SerializeField] private string id;
        [SerializeField] private string displayName;
        [SerializeField, Range(0, UpgradeTreeConfig.GridSize - 1)] private int row;
        [SerializeField, Range(0, UpgradeTreeConfig.GridSize - 1)] private int column;
        [SerializeField] private bool isLevelFiftyUpgrade;
        [SerializeField] private UpgradeEffectType effectType;
        [SerializeField] private float value;

        public string Id => id;
        public string DisplayName => displayName;
        public int Row => row;
        public int Column => column;
        public bool IsLevelFiftyUpgrade => isLevelFiftyUpgrade;
        public UpgradeEffectType EffectType => effectType;
        public float Value => value;

        public UpgradeData(string id, string displayName, int row, int column,
            UpgradeEffectType effectType, float value, bool isLevelFiftyUpgrade = false)
        {
            this.id = id;
            this.displayName = displayName;
            this.row = row;
            this.column = column;
            this.effectType = effectType;
            this.value = value;
            this.isLevelFiftyUpgrade = isLevelFiftyUpgrade;
        }
    }

    [Serializable]
    public sealed class UpgradeBoardData
    {
        [SerializeField] private UpgradeJob job;
        [SerializeField] private List<UpgradeData> upgrades = new();

        public UpgradeJob Job => job;
        public IReadOnlyList<UpgradeData> Upgrades => upgrades;

        public UpgradeBoardData(UpgradeJob job, List<UpgradeData> upgrades)
        {
            this.job = job;
            this.upgrades = upgrades ?? new List<UpgradeData>();
        }
    }

}
