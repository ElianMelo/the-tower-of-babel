using System;
using System.Linq;
using UnityEngine;

namespace TowerOfBabel.World.Tower
{
    public enum TowerAssetType : byte
    {
        Floor = 0,
        Stair = 1,
        Pillar = 2,
        Arch = 3,
        GlassWaterFloor = 4,
        // Detail phase: released only after every structure asset on the floor is complete.
        // Twelve procedural vine shapes on a pillar and its arches: climbing, draped, dense, sparse, pillar-only and arch-only.
        Vine0 = 5,
        Vine1 = 6,
        Vine2 = 7,
        Vine3 = 8,
        Vine4 = 9,
        Vine5 = 10,
        Vine6 = 11,
        Vine7 = 12,
        Vine8 = 13,
        Vine9 = 14,
        Vine10 = 15,
        Vine11 = 16,
        // A lava lamp sconce hung on a pillar, built from iron ingots. It lights up once complete.
        LavaLamp = 17,
        // Interior phase: released only after the floor's structure and detail are complete.
        // Six floor-to-ceiling aquarium shapes on the deck: steps 1-5 build the tank, steps 6-10 stock it with fish.
        FishTankColumn = 18,
        FishTankHex = 19,
        FishTankBubbleStack = 20,
        FishTankArcInner = 21,
        FishTankArcOuter = 22,
        FishTankStadium = 23,
        // A pearl viewing bench set in the walkways before the aquaria. Players can sit on it once it is complete.
        Bench = 24,
        // Second-floor interior: concrete blocks players chisel into statues. The stage is how much is carved (tenths),
        // which picks one of the far tower's ten carving LODs.
        Statue0 = 25,
        Statue1 = 26,
        Statue2 = 27,
        Statue3 = 28
    }

    /// <summary>
    /// Each floor is built in three phases, in order: the structure, the detail that dresses it, then the interior
    /// that furnishes it. A phase is released once every earlier phase on the floor is complete.
    /// </summary>
    public enum TowerConstructionPhase : byte
    {
        Structure = 0,
        Detail = 1,
        Interior = 2
    }

    [Serializable]
    public sealed class TowerAssetPrefabSet
    {
        [SerializeField] private GameObject floor;
        [SerializeField] private GameObject stair;
        [SerializeField] private GameObject pillar;
        [SerializeField] private GameObject arch;
        [SerializeField] private GameObject glassWaterFloor;
        [Tooltip("One prefab per detail vine shape, in TowerAssetType order.")]
        [SerializeField] private GameObject[] vines = new GameObject[TowerAssetTypeExtensions.VineCount];
        [Tooltip("The buildable lava lamp sconce of the detail phase.")]
        [SerializeField] private GameObject lavaLamp;
        [Tooltip("One prefab per interior aquarium shape, in TowerAssetType order.")]
        [SerializeField] private GameObject[] fishTanks = new GameObject[TowerAssetTypeExtensions.FishTankCount];
        [Tooltip("The buildable viewing bench of the interior phase.")]
        [SerializeField] private GameObject bench;
        [Tooltip("One prefab per statue design, in TowerAssetType order.")]
        [SerializeField] private GameObject[] statues = new GameObject[TowerAssetTypeExtensions.StatueCount];

        public bool IsComplete => floor != null && stair != null && pillar != null && arch != null;

        public GameObject GetPrefab(TowerAssetType assetType)
        {
            return assetType switch
            {
                TowerAssetType.Floor => floor,
                TowerAssetType.Stair => stair,
                TowerAssetType.Pillar => pillar,
                TowerAssetType.Arch => arch,
                TowerAssetType.GlassWaterFloor => glassWaterFloor,
                TowerAssetType.LavaLamp => lavaLamp,
                TowerAssetType.Bench => bench,
                _ when assetType.IsFishTank() => fishTanks != null && assetType.FishTankIndex() < fishTanks.Length ? fishTanks[assetType.FishTankIndex()] : null,
                _ when assetType.IsStatue() => statues != null && assetType.StatueIndex() < statues.Length ? statues[assetType.StatueIndex()] : null,
                _ when assetType.IsVine() => vines != null && assetType.VineIndex() < vines.Length ? vines[assetType.VineIndex()] : null,
                _ => null
            };
        }

        public void SetPrefab(TowerAssetType assetType, GameObject prefab)
        {
            switch (assetType)
            {
                case TowerAssetType.Floor:
                    floor = prefab;
                    break;
                case TowerAssetType.Stair:
                    stair = prefab;
                    break;
                case TowerAssetType.Pillar:
                    pillar = prefab;
                    break;
                case TowerAssetType.Arch:
                    arch = prefab;
                    break;
                case TowerAssetType.GlassWaterFloor:
                    glassWaterFloor = prefab;
                    break;
                case TowerAssetType.LavaLamp:
                    lavaLamp = prefab;
                    break;
                case TowerAssetType.Bench:
                    bench = prefab;
                    break;
                case var statue when statue.IsStatue():
                    if (statues == null || statues.Length < TowerAssetTypeExtensions.StatueCount)
                        Array.Resize(ref statues, TowerAssetTypeExtensions.StatueCount);
                    statues[statue.StatueIndex()] = prefab;
                    break;
                case var tank when tank.IsFishTank():
                    if (fishTanks == null || fishTanks.Length < TowerAssetTypeExtensions.FishTankCount)
                        Array.Resize(ref fishTanks, TowerAssetTypeExtensions.FishTankCount);
                    fishTanks[tank.FishTankIndex()] = prefab;
                    break;
                case var vine when vine.IsVine():
                    if (vines == null || vines.Length < TowerAssetTypeExtensions.VineCount)
                        Array.Resize(ref vines, TowerAssetTypeExtensions.VineCount);
                    vines[vine.VineIndex()] = prefab;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(assetType), assetType, null);
            }
        }
    }

    public static class TowerAssetTypeExtensions
    {
        public static bool IsFloor(this TowerAssetType type) => type == TowerAssetType.Floor || type == TowerAssetType.GlassWaterFloor;
        public const int VineCount = TowerAssetType.Vine11 - TowerAssetType.Vine0 + 1;
        /// <summary>The twelve vine shapes, in order.</summary>
        public static readonly TowerAssetType[] VineTypes =
        {
            TowerAssetType.Vine0, TowerAssetType.Vine1, TowerAssetType.Vine2, TowerAssetType.Vine3,
            TowerAssetType.Vine4, TowerAssetType.Vine5, TowerAssetType.Vine6, TowerAssetType.Vine7,
            TowerAssetType.Vine8, TowerAssetType.Vine9, TowerAssetType.Vine10, TowerAssetType.Vine11
        };
        /// <summary>Every detail-phase type: the vines, then the lava lamp.</summary>
        public static readonly TowerAssetType[] DetailTypes =
        {
            TowerAssetType.Vine0, TowerAssetType.Vine1, TowerAssetType.Vine2, TowerAssetType.Vine3,
            TowerAssetType.Vine4, TowerAssetType.Vine5, TowerAssetType.Vine6, TowerAssetType.Vine7,
            TowerAssetType.Vine8, TowerAssetType.Vine9, TowerAssetType.Vine10, TowerAssetType.Vine11,
            TowerAssetType.LavaLamp
        };
        public const int FishTankCount = TowerAssetType.FishTankStadium - TowerAssetType.FishTankColumn + 1;
        /// <summary>The six aquarium shapes, in order.</summary>
        public static readonly TowerAssetType[] FishTankTypes =
        {
            TowerAssetType.FishTankColumn, TowerAssetType.FishTankHex, TowerAssetType.FishTankBubbleStack,
            TowerAssetType.FishTankArcInner, TowerAssetType.FishTankArcOuter, TowerAssetType.FishTankStadium
        };
        public const int StatueCount = TowerAssetType.Statue3 - TowerAssetType.Statue0 + 1;
        /// <summary>The four statue designs, in order.</summary>
        public static readonly TowerAssetType[] StatueTypes =
            { TowerAssetType.Statue0, TowerAssetType.Statue1, TowerAssetType.Statue2, TowerAssetType.Statue3 };
        /// <summary>Every interior-phase type: the aquarium shapes, the viewing bench, then the statues.</summary>
        public static readonly TowerAssetType[] InteriorTypes = FishTankTypes.Append(TowerAssetType.Bench).Concat(StatueTypes).ToArray();
        /// <summary>Every type withheld until an earlier phase completes: the detail types, then the interior types.</summary>
        public static readonly TowerAssetType[] GatedTypes = DetailTypes.Concat(InteriorTypes).ToArray();
        public const int PhaseCount = (int)TowerConstructionPhase.Interior + 1;
        public static bool IsVine(this TowerAssetType type) => type >= TowerAssetType.Vine0 && type <= TowerAssetType.Vine11;
        public static int VineIndex(this TowerAssetType type) => type - TowerAssetType.Vine0;
        public static bool IsDetail(this TowerAssetType type) => type.IsVine() || type == TowerAssetType.LavaLamp;
        public static bool IsFishTank(this TowerAssetType type) => type >= TowerAssetType.FishTankColumn && type <= TowerAssetType.FishTankStadium;
        public static int FishTankIndex(this TowerAssetType type) => type - TowerAssetType.FishTankColumn;
        public static bool IsStatue(this TowerAssetType type) => type >= TowerAssetType.Statue0 && type <= TowerAssetType.Statue3;
        public static int StatueIndex(this TowerAssetType type) => type - TowerAssetType.Statue0;
        public static TowerOfBabel.Statues.StatueDesign StatueDesign(this TowerAssetType type) =>
            (TowerOfBabel.Statues.StatueDesign)(byte)Math.Clamp(type.StatueIndex(), 0, StatueCount - 1);
        public static bool IsInterior(this TowerAssetType type) => type.IsFishTank() || type == TowerAssetType.Bench || type.IsStatue();
        /// <summary>True for every type that waits on an earlier phase: detail and interior.</summary>
        public static bool IsGated(this TowerAssetType type) => type.Phase() != TowerConstructionPhase.Structure;
        public static TowerConstructionPhase Phase(this TowerAssetType type) =>
            type.IsInterior() ? TowerConstructionPhase.Interior
            : type.IsDetail() ? TowerConstructionPhase.Detail
            : TowerConstructionPhase.Structure;
    }

    /// <summary>Marks one generated tower asset root with its structural model type.</summary>
    [DisallowMultipleComponent]
    public sealed class TowerAsset : MonoBehaviour
    {
        [SerializeField] private TowerAssetType assetType;

        public TowerAssetType AssetType => assetType;

        public void SetAssetType(TowerAssetType value)
        {
            assetType = value;
        }
    }
}
