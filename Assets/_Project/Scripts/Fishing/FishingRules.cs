using System;
using UnityEngine;

namespace TowerOfBabel.Fishing
{
    /// <summary>Byte values are replicated: append new entries, never renumber.</summary>
    public enum FishRarity : byte { Common = 0, Uncommon = 1, Rare = 2, Epic = 3, Legendary = 4 }

    /// <summary>The five fish of the tower's lakes, one per rarity. Byte values are replicated.</summary>
    public enum FishSpecies : byte { BubbleMinnow = 0, GlassPerch = 1, PearlPuffer = 2, AuroraKoi = 3, HaloMoonfish = 4 }

    /// <summary>The skill check's outcome: the small perfect arc lands two fish, the regular arc one, a miss none.</summary>
    public enum FishingHit : byte { Miss = 0, Regular = 1, Perfect = 2 }

    /// <summary>One species: its rarity, real length (metres) and presentation.</summary>
    public readonly struct FishSpeciesInfo
    {
        public readonly FishSpecies Species;
        public readonly FishRarity Rarity;
        public readonly string Name;
        public readonly float RealLength;
        public readonly string Description;

        public FishSpeciesInfo(FishSpecies species, FishRarity rarity, string name, float realLength, string description)
        {
            Species = species; Rarity = rarity; Name = name; RealLength = realLength; Description = description;
        }
    }

    /// <summary>One landed fish: species and how big this one grew relative to its species' real length.</summary>
    [Serializable]
    public struct FishCatch
    {
        public FishSpecies Species;
        /// <summary>Length divided by the species' real length: 1 is true size.</summary>
        public float SizeFactor;

        public FishCatch(FishSpecies species, float sizeFactor) { Species = species; SizeFactor = sizeFactor; }

        public FishRarity Rarity => FishingRules.Info(Species).Rarity;
        public float Length => FishingRules.Info(Species).RealLength * SizeFactor;
        public int SizePoints => FishingRules.SizePoints(SizeFactor);
        public int RarityPoints => FishingRules.RarityPoints(Rarity);
        public int Value => SizePoints + RarityPoints;
        public string SizeLabel => FishingRules.SizeLabel(SizeFactor);
    }

    /// <summary>
    /// The skill check the server hands the client when a fish bites. Wheel angles are degrees clockwise from the top.
    /// The needle starts at <see cref="NeedleStart"/> and goes round <see cref="FishingRules.Spins"/> times; answers are
    /// the needle's travel (degrees since it started, 0 to <see cref="FishingRules.MaxTravel"/>), not its wheel angle.
    /// </summary>
    [Serializable]
    public struct FishingSkillCheck
    {
        /// <summary>Wheel angle where the needle starts sweeping.</summary>
        public float NeedleStart;
        /// <summary>Wheel angle where the regular arc starts; the perfect arc sits at its leading edge (the needle reaches it first).</summary>
        public float ZoneStart;
        public float RegularWidth;
        public float PerfectWidth;
        /// <summary>Seconds the needle takes for one turn of the wheel (it makes <see cref="FishingRules.Spins"/>).</summary>
        public float SweepDuration;
        /// <summary>Seconds of warning (bobber plunge, "!" and chime) before the needle starts.</summary>
        public float WarningDuration;
        /// <summary>Viewport position of the wheel's centre (0-1 each axis).</summary>
        public Vector2 ScreenPosition;

        public FishingHit Evaluate(float needleAngle) => FishingRules.Evaluate(this, needleAngle);
    }

    /// <summary>
    /// Every number of the fishing loop: species, rarity odds, size rolls, values and the skill check. Pure and
    /// deterministic for a given <see cref="System.Random"/>, so the server and tests agree. See
    /// Documentation/Fishing/FISHING.md.
    /// </summary>
    public static class FishingRules
    {
        /// <summary>Smallest and largest size factor a fish can roll (a quarter of real length to four times it).</summary>
        public const float MinSizeFactor = .25f, MaxSizeFactor = 4f;
        /// <summary>Spread of the size roll in units of the full range; most fish land near true size.</summary>
        public const float SizeSpread = .42f;
        public const int MaxSizePoints = 5, MaxRarityPoints = 5;

        public const float MinBiteDelay = 6f, MaxBiteDelay = 12f, FastestBiteDelay = 1.5f;
        public const float RegularZoneWidth = 52f, BasePerfectZoneWidth = 12f, MaxPerfectShare = .8f;
        public const float SweepDuration = 1.15f, WarningDuration = .55f;
        /// <summary>The arc may start no earlier than this, so the player always sees the needle coming.</summary>
        /// <summary>The needle never starts on the arc, nor this many degrees before it.</summary>
        public const float MinZoneGap = 20f;
        /// <summary>Full turns the needle makes before the fish gets away, so an arc just past the start still gets a fair pass.</summary>
        public const int Spins = 2;
        /// <summary>Degrees of needle travel before the check runs out.</summary>
        public const float MaxTravel = 360f * Spins;
        /// <summary>Maximum cast distance from the player's feet (metres, horizontal).</summary>
        public const float MaxCastDistance = 22f, MinCastDistance = 2.5f;
        /// <summary>Water must be at least this deep under the bobber.</summary>
        public const float MinWaterDepth = .35f;

        /// <summary>Base chance weights by rarity, Common first.</summary>
        public static readonly float[] BaseRarityWeights = { 50f, 27f, 14f, 7f, 2f };

        private static readonly FishSpeciesInfo[] Species =
        {
            new(FishSpecies.BubbleMinnow, FishRarity.Common, "Bubble Minnow", .5f,
                "A slim silver-aqua minnow that trails a string of pearl bubbles."),
            new(FishSpecies.GlassPerch, FishRarity.Uncommon, "Glass Perch", .6f,
                "A deep-bodied perch of clear aqua glass with azure stripes and a spiny crown."),
            new(FishSpecies.PearlPuffer, FishRarity.Rare, "Pearl Puffer", .5f,
                "A round lilac puffer studded with soft pearl spines; it inflates when caught."),
            new(FishSpecies.AuroraKoi, FishRarity.Epic, "Aurora Koi", .8f,
                "A koi whose silk fins shimmer green to violet like the tower's arches."),
            new(FishSpecies.HaloMoonfish, FishRarity.Legendary, "Halo Moonfish", .95f,
                "A disc-shaped pearl-gold moonfish crowned by a glowing halo fin.")
        };

        public static int SpeciesCount => Species.Length;
        public static FishSpeciesInfo Info(FishSpecies species) => Species[Mathf.Clamp((int)species, 0, Species.Length - 1)];
        public static FishSpecies SpeciesFor(FishRarity rarity) => (FishSpecies)(byte)rarity;
        public static bool IsValid(FishSpecies species) => (byte)species < Species.Length;

        /// <summary>Common is worth 1 point, each rarer tier one more, Legendary 5.</summary>
        public static int RarityPoints(FishRarity rarity) => Mathf.Clamp((int)rarity + 1, 1, MaxRarityPoints);

        /// <summary>How far a size factor is from true size, 0 (true size) to 1 (the smallest or largest possible).</summary>
        public static float SizeDeviation(float sizeFactor)
        {
            float factor = Mathf.Clamp(sizeFactor, MinSizeFactor, MaxSizeFactor);
            float log = Mathf.Log(factor);
            return Mathf.Clamp01(log < 0f ? log / Mathf.Log(MinSizeFactor) : log / Mathf.Log(MaxSizeFactor));
        }

        /// <summary>1 point near true size, rising in fifths of the range to 5 for super tiny or huge fish.</summary>
        public static int SizePoints(float sizeFactor) =>
            Mathf.Clamp(1 + Mathf.FloorToInt(SizeDeviation(sizeFactor) * MaxSizePoints + 1e-4f), 1, MaxSizePoints);

        public static string SizeLabel(float sizeFactor)
        {
            int points = SizePoints(sizeFactor);
            if (points == 1) return "True Size";
            bool small = sizeFactor < 1f;
            return points switch
            {
                2 => small ? "Petite" : "Hefty",
                3 => small ? "Small" : "Big",
                4 => small ? "Tiny" : "Large",
                _ => small ? "Super Tiny" : "Huge"
            };
        }

        public static string RarityName(FishRarity rarity) => rarity switch
        {
            FishRarity.Uncommon => "Uncommon",
            FishRarity.Rare => "Rare",
            FishRarity.Epic => "Epic",
            FishRarity.Legendary => "Legendary",
            _ => "Common"
        };

        /// <summary>Rarity colour used by the catch card, the wheel and the held fish's glow.</summary>
        public static Color RarityColor(FishRarity rarity) => rarity switch
        {
            FishRarity.Uncommon => new Color(.36f, .86f, .5f),
            FishRarity.Rare => new Color(.2f, .62f, 1f),
            FishRarity.Epic => new Color(.72f, .45f, 1f),
            FishRarity.Legendary => new Color(1f, .78f, .26f),
            _ => new Color(.86f, .93f, .98f)
        };

        /// <summary>
        /// Chance weights with <paramref name="luck"/> (the Fishing tree's rarity bonus): each tier's weight grows by
        /// <c>luck × tier</c>, so luck never lowers a rarer fish's odds and Common stays at its base weight.
        /// </summary>
        public static float[] RarityWeights(float luck)
        {
            var weights = new float[BaseRarityWeights.Length];
            float bonus = Mathf.Max(0f, luck);
            for (int i = 0; i < weights.Length; i++)
                weights[i] = BaseRarityWeights[i] * (1f + bonus * i);
            return weights;
        }

        public static float RarityChance(FishRarity rarity, float luck)
        {
            float[] weights = RarityWeights(luck);
            float total = 0f;
            foreach (float weight in weights) total += weight;
            return weights[(int)rarity] / total;
        }

        public static FishRarity RollRarity(System.Random random, float luck)
        {
            float[] weights = RarityWeights(luck);
            float total = 0f;
            foreach (float weight in weights) total += weight;
            double pick = random.NextDouble() * total;
            for (int i = 0; i < weights.Length; i++)
            {
                pick -= weights[i];
                if (pick < 0) return (FishRarity)i;
            }
            return FishRarity.Common;
        }

        /// <summary>
        /// A size factor from a log-normal roll around true size, clamped to the range: about half the fish are
        /// worth 1 size point and roughly one in twelve is super tiny or huge.
        /// </summary>
        public static float RollSize(System.Random random)
        {
            double u1 = 1.0 - random.NextDouble(), u2 = random.NextDouble();
            double normal = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
            float t = Mathf.Clamp((float)normal * SizeSpread, -1f, 1f);
            float log = t < 0f ? -t * Mathf.Log(MinSizeFactor) : t * Mathf.Log(MaxSizeFactor);
            return Mathf.Clamp(Mathf.Exp(log), MinSizeFactor, MaxSizeFactor);
        }

        /// <summary>Seconds until a fish bites, shortened by the Fishing tree's bite speed (seconds).</summary>
        public static float RollBiteDelay(System.Random random, float biteSpeed)
        {
            float delay = Mathf.Lerp(MinBiteDelay, MaxBiteDelay, (float)random.NextDouble());
            return Mathf.Max(FastestBiteDelay, delay - Mathf.Max(0f, biteSpeed));
        }

        /// <summary>The perfect arc's width (degrees) with the Fishing tree's bonus, never above 80% of the regular arc.</summary>
        public static float PerfectWidth(float perfectBonus) =>
            Mathf.Clamp(BasePerfectZoneWidth + Mathf.Max(0f, perfectBonus), 1f, RegularZoneWidth * MaxPerfectShare);

        public static FishingSkillCheck RollSkillCheck(System.Random random, float perfectBonus)
        {
            // The needle starts anywhere; the arc lies anywhere ahead of it that isn't right under it.
            float needle = (float)random.NextDouble() * 360f;
            float gap = Mathf.Lerp(MinZoneGap, 360f - RegularZoneWidth - MinZoneGap, (float)random.NextDouble());
            return new FishingSkillCheck
            {
                NeedleStart = needle,
                ZoneStart = Mathf.Repeat(needle + gap, 360f),
                RegularWidth = RegularZoneWidth,
                PerfectWidth = PerfectWidth(perfectBonus),
                SweepDuration = SweepDuration,
                WarningDuration = WarningDuration,
                // Anywhere in the middle of the screen, clear of the edges and the HUD.
                ScreenPosition = new Vector2(Mathf.Lerp(.28f, .72f, (float)random.NextDouble()),
                    Mathf.Lerp(.3f, .7f, (float)random.NextDouble()))
            };
        }

        /// <summary>Needle travel (degrees since it started) <paramref name="elapsed"/> seconds after the sweep started.</summary>
        public static float NeedleAngle(FishingSkillCheck check, float elapsed) =>
            check.SweepDuration > 0f ? Mathf.Max(0f, elapsed) / check.SweepDuration * 360f : MaxTravel;

        /// <summary>Where on the wheel (degrees clockwise from the top) the needle is after <paramref name="travel"/> degrees.</summary>
        public static float WheelAngle(FishingSkillCheck check, float travel) => Mathf.Repeat(check.NeedleStart + travel, 360f);

        /// <summary>Seconds from the bite to the needle running out: the warning plus every turn.</summary>
        public static float CheckDuration(FishingSkillCheck check) => check.WarningDuration + check.SweepDuration * Spins;

        /// <summary>The hit for a press after <paramref name="needleTravel"/> degrees of needle travel.</summary>
        public static FishingHit Evaluate(FishingSkillCheck check, float needleTravel)
        {
            if (float.IsNaN(needleTravel) || needleTravel < 0f || needleTravel >= MaxTravel) return FishingHit.Miss;
            float into = Mathf.Repeat(WheelAngle(check, needleTravel) - check.ZoneStart, 360f);
            if (into >= check.RegularWidth) return FishingHit.Miss;
            return into < check.PerfectWidth ? FishingHit.Perfect : FishingHit.Regular;
        }

        /// <summary>A regular hit lands one fish, a perfect hit two, a miss none.</summary>
        public static int FishCount(FishingHit hit) => hit switch { FishingHit.Perfect => 2, FishingHit.Regular => 1, _ => 0 };

        /// <summary>Rolls the fish for a hit: same species, each with its own size, the biggest first.</summary>
        public static FishCatch[] RollCatch(System.Random random, FishSpecies species, FishingHit hit)
        {
            var fish = new FishCatch[FishCount(hit)];
            for (int i = 0; i < fish.Length; i++)
                fish[i] = new FishCatch(species, RollSize(random));
            Array.Sort(fish, (a, b) => b.SizeFactor.CompareTo(a.SizeFactor));
            return fish;
        }

        public static int TotalValue(FishCatch[] fish)
        {
            int total = 0;
            if (fish != null) foreach (FishCatch one in fish) total += one.Value;
            return total;
        }

        /// <summary>
        /// True when a cast landing point is fishable: on open water at least <see cref="MinWaterDepth"/> deep, within
        /// reach of the player's feet. <paramref name="groundHeight"/> is the terrain under the point.
        /// </summary>
        public static bool IsFishable(Vector3 feet, Vector3 point, float waterElevation, float groundHeight)
        {
            Vector2 flat = new(point.x - feet.x, point.z - feet.z);
            float distance = flat.magnitude;
            return distance >= MinCastDistance && distance <= MaxCastDistance + .01f &&
                   Mathf.Abs(point.y - waterElevation) < .25f && waterElevation - groundHeight >= MinWaterDepth;
        }
    }
}
