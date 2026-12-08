using System;
using UnityEngine;

namespace TowerOfBabel.Fishing
{
    /// <summary>Byte values are replicated: append new entries, never renumber.</summary>
    public enum FishRarity : byte { Common = 0, Uncommon = 1, Rare = 2, Epic = 3, Legendary = 4 }

    /// <summary>The five fish of the tower's lakes, one per rarity. Byte values are replicated.</summary>
    public enum FishSpecies : byte { BubbleMinnow = 0, GlassPerch = 1, PearlPuffer = 2, AuroraKoi = 3, HaloMoonfish = 4 }

    /// <summary>The reel's outcome: a flawless reel (the fish never left the bar) lands two fish, a catch one, an escape none.</summary>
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
    /// The reel the server hands the client when a fish bites: a vertical track where the fish darts up and down
    /// (deterministic from <see cref="Seed"/>, so client and server agree) and the player holds the catch bar over it
    /// to fill the catch meter. All positions are fractions of the track height, 0 at the bottom.
    /// </summary>
    [Serializable]
    public struct FishingReel
    {
        public int Seed;
        /// <summary>Times per second the fish picks a new spot (lowered by the Fishing tree's fish velocity).</summary>
        public float Agility;
        /// <summary>Fastest the fish moves, in track heights per second.</summary>
        public float Speed;
        /// <summary>Height of the catch bar as a fraction of the track (raised by the Fishing tree's bar size).</summary>
        public float BarSize;
        /// <summary>Seconds of warning (bobber plunge, "!" and chime) before the fish starts moving.</summary>
        public float WarningDuration;
        /// <summary>Seconds after the warning before the fish gets away whatever the meter says.</summary>
        public float TimeLimit;
        /// <summary>Viewport position of the reel's centre (0-1 each axis).</summary>
        public Vector2 ScreenPosition;
    }

    /// <summary>The client's reel simulation for one frame: the bar, its velocity, the meter and whether the fish ever slipped.</summary>
    public struct FishingReelState
    {
        /// <summary>Bottom of the catch bar, 0 to 1 - bar size.</summary>
        public float BarPosition;
        public float BarVelocity;
        /// <summary>The catch meter, 0 (the fish gets away) to 1 (landed).</summary>
        public float Progress;
        /// <summary>Seconds since the fish started moving.</summary>
        public float Elapsed;
        /// <summary>False once the fish has left the bar: only a flawless reel is perfect.</summary>
        public bool Flawless;
        public bool Caught => Progress >= 1f;
        public bool Escaped => Progress <= 0f;
        public bool Finished => Caught || Escaped;

        public static FishingReelState Start => new() { BarPosition = 0f, Progress = FishingRules.StartProgress, Flawless = true };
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

        /// <summary>
        /// Size factors a fish can roll before any Fish Size upgrade: close to true size. The Fishing tree's fish size
        /// widens this toward the full <see cref="MinSizeFactor"/>-<see cref="MaxSizeFactor"/> range.
        /// </summary>
        public const float BaseMinSizeFactor = .8f, BaseMaxSizeFactor = 1.25f;

        public const float MinBiteDelay = 6f, MaxBiteDelay = 12f, FastestBiteDelay = 1.5f;
        public const float WarningDuration = .7f;

        // The reel (see FishingReel).
        /// <summary>Catch bar height (fraction of the track) before any Bar Size upgrade, and the most it can grow to.</summary>
        public const float BaseBarSize = .22f, MaxBarSize = .5f;
        /// <summary>How much the Fish Velocity upgrades can calm a fish at most (fraction of its agility and speed).</summary>
        public const float MaxCalm = .6f;
        /// <summary>The meter starts here, fills at <see cref="CatchRate"/> per second while the fish is in the bar and drains at <see cref="EscapeRate"/>.</summary>
        public const float StartProgress = .3f, CatchRate = .4f, EscapeRate = .28f;
        /// <summary>Holding lifts the bar at this acceleration (track heights / s²); letting go it falls at <see cref="BarGravity"/>.</summary>
        public const float BarLift = 3.4f, BarGravity = 2.6f, BarMaxSpeed = 1.6f, BarBounce = .35f;
        /// <summary>Seconds after the warning before the fish gets away regardless.</summary>
        public const float ReelTimeLimit = 30f;
        /// <summary>Seconds the fastest possible catch takes: the meter filling non-stop from its start.</summary>
        public const float MinCatchTime = (1f - StartProgress) / CatchRate;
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
        /// How far toward the extremes sizes may roll with the Fishing tree's fish size bonus: 0 keeps fish close to
        /// true size (<see cref="BaseMinSizeFactor"/>-<see cref="BaseMaxSizeFactor"/>), 1 opens the full range.
        /// </summary>
        public static float SizeReach(float sizeBonus) => Mathf.Clamp01(sizeBonus);

        public static float MinRollableSize(float sizeBonus) =>
            Mathf.Exp(Mathf.Lerp(Mathf.Log(BaseMinSizeFactor), Mathf.Log(MinSizeFactor), SizeReach(sizeBonus)));

        public static float MaxRollableSize(float sizeBonus) =>
            Mathf.Exp(Mathf.Lerp(Mathf.Log(BaseMaxSizeFactor), Mathf.Log(MaxSizeFactor), SizeReach(sizeBonus)));

        /// <summary>
        /// A size factor from a log-normal roll around true size, clamped to the range the fish size bonus opens.
        /// With the full range about half the fish are worth 1 size point and roughly one in twelve is super tiny or
        /// huge; without any bonus every fish stays near true size.
        /// </summary>
        public static float RollSize(System.Random random, float sizeBonus = 1f)
        {
            double u1 = 1.0 - random.NextDouble(), u2 = random.NextDouble();
            double normal = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
            float t = Mathf.Clamp((float)normal * SizeSpread, -1f, 1f);
            float low = MinRollableSize(sizeBonus), high = MaxRollableSize(sizeBonus);
            float log = t < 0f ? -t * Mathf.Log(low) : t * Mathf.Log(high);
            return Mathf.Clamp(Mathf.Exp(log), low, high);
        }

        /// <summary>Seconds until a fish bites, shortened by <paramref name="biteSpeed"/> seconds.</summary>
        public static float RollBiteDelay(System.Random random, float biteSpeed)
        {
            float delay = Mathf.Lerp(MinBiteDelay, MaxBiteDelay, (float)random.NextDouble());
            return Mathf.Max(FastestBiteDelay, delay - Mathf.Max(0f, biteSpeed));
        }

        // ------------------------------------------------------------------ the reel

        /// <summary>How restless each rarity's fish is: times per second it picks a new spot, and its top speed.</summary>
        public static float BaseAgility(FishRarity rarity) => rarity switch
        {
            FishRarity.Uncommon => 1.05f, FishRarity.Rare => 1.3f, FishRarity.Epic => 1.6f, FishRarity.Legendary => 2f, _ => .85f
        };

        public static float BaseSpeed(FishRarity rarity) => rarity switch
        {
            FishRarity.Uncommon => .55f, FishRarity.Rare => .68f, FishRarity.Epic => .82f, FishRarity.Legendary => 1f, _ => .45f
        };

        /// <summary>The catch bar's height with the Fishing tree's bar size bonus (fraction of the track).</summary>
        public static float BarSize(float barBonus) => Mathf.Clamp(BaseBarSize + Mathf.Max(0f, barBonus), .05f, MaxBarSize);

        /// <summary>The fraction of agility and speed the Fishing tree's fish velocity takes off, capped at <see cref="MaxCalm"/>.</summary>
        public static float Calm(float velocityBonus) => Mathf.Clamp(velocityBonus, 0f, MaxCalm);

        public static FishingReel RollReel(System.Random random, FishRarity rarity, float velocityBonus, float barBonus)
        {
            float keep = 1f - Calm(velocityBonus);
            return new FishingReel
            {
                Seed = random.Next(1, int.MaxValue),
                Agility = BaseAgility(rarity) * keep,
                Speed = BaseSpeed(rarity) * Mathf.Lerp(1f, keep, .7f),
                BarSize = BarSize(barBonus),
                WarningDuration = WarningDuration,
                TimeLimit = ReelTimeLimit,
                // Right of the crosshair, clear of the player and the line.
                ScreenPosition = new Vector2(Mathf.Lerp(.64f, .7f, (float)random.NextDouble()), .5f)
            };
        }

        /// <summary>
        /// Where the fish is (centre, 0-1 of the track) <paramref name="time"/> seconds after it started moving. It
        /// glides between spots picked from the reel's seed, easing in and out, never faster than its speed allows.
        /// Pure: the same reel and time always give the same answer.
        /// </summary>
        public static float FishPosition(FishingReel reel, float time)
        {
            var random = new System.Random(reel.Seed);
            float from = .3f + .4f * (float)random.NextDouble(), at = 0f;
            float agility = Mathf.Max(.05f, reel.Agility), speed = Mathf.Max(.02f, reel.Speed);
            time = Mathf.Max(0f, time);
            for (int guard = 0; guard < 10000; guard++)
            {
                float hold = (.6f + .8f * (float)random.NextDouble()) / agility;
                // A darting fish sometimes jumps far, a calm one drifts.
                float reach = Mathf.Min(speed * hold, .85f) * (.35f + .65f * (float)random.NextDouble());
                float direction = random.NextDouble() < .5 ? -1f : 1f;
                float to = from + direction * reach;
                if (to < .06f || to > .94f) to = from - direction * reach;
                to = Mathf.Clamp(to, .06f, .94f);
                if (time < at + hold)
                {
                    float t = (time - at) / hold;
                    return Mathf.Lerp(from, to, t * t * (3f - 2f * t));
                }
                at += hold;
                from = to;
            }
            return from;
        }

        /// <summary>True when the fish's centre lies on the catch bar.</summary>
        public static bool FishInBar(FishingReel reel, float barPosition, float fishPosition) =>
            fishPosition >= barPosition && fishPosition <= barPosition + reel.BarSize;

        /// <summary>One frame of the reel: the bar rises while <paramref name="holding"/>, falls otherwise, and the meter fills or drains.</summary>
        public static FishingReelState Step(FishingReel reel, FishingReelState state, bool holding, float deltaTime)
        {
            if (state.Finished || deltaTime <= 0f) return state;
            float top = 1f - reel.BarSize;
            state.BarVelocity = Mathf.Clamp(state.BarVelocity + (holding ? BarLift : -BarGravity) * deltaTime, -BarMaxSpeed, BarMaxSpeed);
            state.BarPosition += state.BarVelocity * deltaTime;
            if (state.BarPosition < 0f) { state.BarPosition = 0f; state.BarVelocity = -state.BarVelocity * BarBounce; }
            if (state.BarPosition > top) { state.BarPosition = top; state.BarVelocity = 0f; }
            state.Elapsed += deltaTime;
            bool inside = FishInBar(reel, state.BarPosition, FishPosition(reel, state.Elapsed));
            if (!inside) state.Flawless = false;
            state.Progress = Mathf.Clamp01(state.Progress + (inside ? CatchRate : -EscapeRate) * deltaTime);
            if (state.Elapsed >= reel.TimeLimit && !state.Caught) state.Progress = 0f;
            return state;
        }

        /// <summary>The hit for a finished reel: flawless is perfect (two fish), caught is regular, escaped is a miss.</summary>
        public static FishingHit Outcome(FishingReelState state) =>
            state.Caught ? state.Flawless ? FishingHit.Perfect : FishingHit.Regular : FishingHit.Miss;

        /// <summary>Seconds from the bite to the reel running out: the warning plus the time limit.</summary>
        public static float ReelDuration(FishingReel reel) => reel.WarningDuration + reel.TimeLimit;

        /// <summary>A regular hit lands one fish, a perfect hit two, a miss none.</summary>
        public static int FishCount(FishingHit hit) => hit switch { FishingHit.Perfect => 2, FishingHit.Regular => 1, _ => 0 };

        /// <summary>Rolls the fish for a hit: same species, each with its own size, the biggest first.</summary>
        public static FishCatch[] RollCatch(System.Random random, FishSpecies species, FishingHit hit, float sizeBonus = 1f)
        {
            var fish = new FishCatch[FishCount(hit)];
            for (int i = 0; i < fish.Length; i++)
                fish[i] = new FishCatch(species, RollSize(random, sizeBonus));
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
