using System.Linq;
using NUnit.Framework;
using TowerOfBabel.Fishing;
using TowerOfBabel.Networking.Fishing;
using TowerOfBabel.Upgrades;
using UnityEditor;
using UnityEngine;

namespace TowerOfBabel.Resources.Tests
{
    public sealed class FishingEditModeTests
    {
        private const string ConfigPath = "Assets/_Project/Resources/UpgradeTreeConfig.asset";

        [TearDown]
        public void TearDown() => FishingWater.Override(null, null);

        // ------------------------------------------------------------------ points

        [TestCase(1f, 1, "True Size")]
        [TestCase(1.1f, 1, "True Size")]
        [TestCase(.25f, 5, "Super Tiny")]
        [TestCase(4f, 5, "Huge")]
        [TestCase(.1f, 5, "Super Tiny")]
        [TestCase(9f, 5, "Huge")]
        public void SizePoints_TrueSizeIsOneAndTheExtremesAreFive(float factor, int points, string label)
        {
            Assert.That(FishingRules.SizePoints(factor), Is.EqualTo(points));
            Assert.That(FishingRules.SizeLabel(factor), Is.EqualTo(label));
        }

        [Test]
        public void SizePoints_RiseMonotonicallyAwayFromTrueSizeOnBothSides()
        {
            int last = 1;
            for (float f = 1f; f <= 4f; f += .05f) { int p = FishingRules.SizePoints(f); Assert.That(p, Is.GreaterThanOrEqualTo(last)); last = p; }
            Assert.That(last, Is.EqualTo(5));
            last = 1;
            for (float f = 1f; f >= .25f; f -= .01f) { int p = FishingRules.SizePoints(f); Assert.That(p, Is.GreaterThanOrEqualTo(last)); last = p; }
            Assert.That(last, Is.EqualTo(5));
            Assert.That(Enumerable.Range(1, 5).All(p => Enumerable.Range(0, 400).Any(i => FishingRules.SizePoints(.25f * Mathf.Pow(16f, i / 399f)) == p)), Is.True,
                "Every size score from 1 to 5 is reachable.");
        }

        [Test]
        public void RarityPoints_CommonOneUpToLegendaryFive_AndValueIsTheirSum()
        {
            Assert.That(System.Enum.GetValues(typeof(FishRarity)).Cast<FishRarity>().Select(FishingRules.RarityPoints), Is.EqualTo(new[] { 1, 2, 3, 4, 5 }));
            var huge = new FishCatch(FishSpecies.HaloMoonfish, 4f);
            Assert.That(huge.Value, Is.EqualTo(10));
            var plain = new FishCatch(FishSpecies.BubbleMinnow, 1f);
            Assert.That(plain.Value, Is.EqualTo(2));
            Assert.That(FishingRules.TotalValue(new[] { huge, plain }), Is.EqualTo(12));
            Assert.That(new FishCatch(FishSpecies.AuroraKoi, 2f).Length, Is.EqualTo(1.6f).Within(1e-4f));
        }

        [Test]
        public void Species_AreFiveDistinctFishOnePerRarity()
        {
            Assert.That(FishingRules.SpeciesCount, Is.EqualTo(5));
            var names = System.Enum.GetValues(typeof(FishSpecies)).Cast<FishSpecies>().Select(s => FishingRules.Info(s).Name).ToArray();
            Assert.That(names, Is.Unique);
            foreach (FishRarity rarity in System.Enum.GetValues(typeof(FishRarity)))
                Assert.That(FishingRules.Info(FishingRules.SpeciesFor(rarity)).Rarity, Is.EqualTo(rarity));
        }

        // ------------------------------------------------------------------ rolls

        [Test]
        public void RarityLuck_NeverLowersARarerFishAndRaisesLegendary()
        {
            float[] base0 = FishingRules.RarityWeights(0f);
            Assert.That(base0, Is.EqualTo(FishingRules.BaseRarityWeights));
            float previous = FishingRules.RarityChance(FishRarity.Legendary, 0f);
            foreach (float luck in new[] { .25f, .5f, 1f, 2f })
            {
                float chance = FishingRules.RarityChance(FishRarity.Legendary, luck);
                Assert.That(chance, Is.GreaterThan(previous));
                previous = chance;
                Assert.That(FishingRules.RarityChance(FishRarity.Common, luck), Is.LessThan(FishingRules.RarityChance(FishRarity.Common, 0f)));
            }
            Assert.That(FishingRules.RarityWeights(-5f), Is.EqualTo(base0), "Negative luck is ignored.");
        }

        [Test]
        public void RollRarity_FollowsTheWeights()
        {
            var random = new System.Random(7);
            var counts = new int[5];
            const int rolls = 20000;
            for (int i = 0; i < rolls; i++) counts[(int)FishingRules.RollRarity(random, 0f)]++;
            for (int i = 0; i < 5; i++)
                Assert.That(counts[i] / (float)rolls, Is.EqualTo(FishingRules.RarityChance((FishRarity)i, 0f)).Within(.015f), ((FishRarity)i).ToString());
        }

        [Test]
        public void RollSize_StaysInRangeMostlyNearTrueSizeWithRareExtremes()
        {
            var random = new System.Random(11);
            var points = new int[6];
            const int rolls = 20000;
            for (int i = 0; i < rolls; i++)
            {
                float size = FishingRules.RollSize(random);
                Assert.That(size, Is.InRange(FishingRules.MinSizeFactor, FishingRules.MaxSizeFactor));
                points[FishingRules.SizePoints(size)]++;
            }
            Assert.That(points[1] / (float)rolls, Is.InRange(.3f, .6f), "Most fish are near true size.");
            Assert.That(points[5] / (float)rolls, Is.InRange(.02f, .15f), "Super tiny and huge fish are rare but happen.");
        }

        [Test]
        public void RollBiteDelay_ShortenedByBiteSpeedButNeverInstant()
        {
            var random = new System.Random(3);
            for (int i = 0; i < 200; i++)
            {
                Assert.That(FishingRules.RollBiteDelay(random, 0f), Is.InRange(FishingRules.MinBiteDelay, FishingRules.MaxBiteDelay));
                Assert.That(FishingRules.RollBiteDelay(random, 100f), Is.EqualTo(FishingRules.FastestBiteDelay));
            }
        }

        // ------------------------------------------------------------------ the reel

        private static FishingReel TestReel(float barSize, int seed = 7, float warning = .2f) => new()
        {
            Seed = seed, Agility = 1f, Speed = .5f, BarSize = barSize, WarningDuration = warning,
            TimeLimit = FishingRules.ReelTimeLimit, ScreenPosition = new Vector2(.5f, .5f)
        };

        private static FishingReelState Run(FishingReel reel, System.Func<FishingReelState, bool> holding)
        {
            FishingReelState state = FishingReelState.Start;
            for (int i = 0; i < 20000 && !state.Finished; i++)
                state = FishingRules.Step(reel, state, holding(state), FishingHUD.StepSize);
            return state;
        }

        [Test]
        public void Reel_VelocityCalmsTheFishAndBarSizeWidensTheBar()
        {
            FishingReel wild = FishingRules.RollReel(new System.Random(4), FishRarity.Legendary, 0f, 0f);
            FishingReel calm = FishingRules.RollReel(new System.Random(4), FishRarity.Legendary, .3f, .1f);
            Assert.That(calm.Agility, Is.LessThan(wild.Agility), "Fish velocity slows how often the fish changes direction.");
            Assert.That(calm.Speed, Is.LessThan(wild.Speed));
            Assert.That(wild.BarSize, Is.EqualTo(FishingRules.BaseBarSize).Within(1e-5f));
            Assert.That(calm.BarSize, Is.EqualTo(FishingRules.BaseBarSize + .1f).Within(1e-5f));
            Assert.That(FishingRules.BarSize(100f), Is.EqualTo(FishingRules.MaxBarSize));
            Assert.That(FishingRules.Calm(100f), Is.EqualTo(FishingRules.MaxCalm));
            Assert.That(FishingRules.BaseAgility(FishRarity.Legendary), Is.GreaterThan(FishingRules.BaseAgility(FishRarity.Common)), "Rarer fish dart more.");
            Assert.That(wild.ScreenPosition.x, Is.InRange(.64f, .7f));
            Assert.That(wild.WarningDuration, Is.EqualTo(FishingRules.WarningDuration));
        }

        [Test]
        public void FishPosition_IsDeterministicStaysOnTheTrackAndGlides()
        {
            FishingReel reel = FishingRules.RollReel(new System.Random(9), FishRarity.Epic, 0f, 0f);
            float previous = FishingRules.FishPosition(reel, 0f);
            Assert.That(previous, Is.InRange(.3f, .7f), "The fish starts mid-track.");
            float min = 1f, max = 0f;
            const float dt = .02f;
            for (float t = dt; t < 30f; t += dt)
            {
                float p = FishingRules.FishPosition(reel, t);
                Assert.That(p, Is.InRange(.06f, .94f));
                Assert.That(Mathf.Abs(p - previous), Is.LessThanOrEqualTo(1.5f * reel.Speed * dt + 1e-3f), $"No teleport at {t:0.00}s.");
                Assert.That(FishingRules.FishPosition(reel, t), Is.EqualTo(p), "Same reel, same time, same spot.");
                min = Mathf.Min(min, p); max = Mathf.Max(max, p);
                previous = p;
            }
            Assert.That(max - min, Is.GreaterThan(.3f), "The fish moves up and down the bar.");
        }

        [Test]
        public void Step_HoldingLiftsTheBarAndReleasingDropsIt()
        {
            FishingReel reel = TestReel(.2f);
            FishingReelState state = FishingReelState.Start;
            for (int i = 0; i < 24; i++) state = FishingRules.Step(reel, state, true, FishingHUD.StepSize);
            Assert.That(state.BarPosition, Is.GreaterThan(0f));
            Assert.That(state.BarVelocity, Is.GreaterThan(0f));
            for (int i = 0; i < 240; i++) state = FishingRules.Step(reel, state, false, FishingHUD.StepSize);
            Assert.That(state.BarPosition, Is.EqualTo(0f).Within(.02f), "Gravity brings the bar back down.");
            for (int i = 0; i < 1200; i++) state = FishingRules.Step(reel, state, true, FishingHUD.StepSize);
            Assert.That(state.BarPosition, Is.LessThanOrEqualTo(1f - reel.BarSize + 1e-5f), "The bar stops at the top.");
        }

        [Test]
        public void Step_KeepingTheFishInTheBarCatchesItAndLosingItLetsItGo()
        {
            // A bar covering the whole track never loses the fish: flawless, as fast as possible.
            FishingReelState flawless = Run(TestReel(.94f), _ => false);
            Assert.That(flawless.Caught, Is.True);
            Assert.That(flawless.Flawless, Is.True);
            Assert.That(flawless.Elapsed, Is.EqualTo(FishingRules.MinCatchTime).Within(.05f));
            Assert.That(FishingRules.Outcome(flawless), Is.EqualTo(FishingHit.Perfect));

            // A tiny bar resting at the bottom never meets the fish: the meter drains.
            FishingReelState lost = Run(TestReel(.05f), _ => false);
            Assert.That(lost.Escaped, Is.True);
            Assert.That(lost.Flawless, Is.False);
            Assert.That(lost.Elapsed, Is.EqualTo(FishingRules.StartProgress / FishingRules.EscapeRate).Within(.05f));
            Assert.That(FishingRules.Outcome(lost), Is.EqualTo(FishingHit.Miss));

            Assert.That(FishingRules.Outcome(new FishingReelState { Progress = 1f, Flawless = false }), Is.EqualTo(FishingHit.Regular));
            Assert.That(FishingRules.ReelDuration(TestReel(.2f)), Is.EqualTo(.2f + FishingRules.ReelTimeLimit).Within(1e-4f));
        }

        [Test]
        public void Step_ChasingTheFishWithTheBarCanLandIt()
        {
            FishingReel reel = FishingRules.RollReel(new System.Random(21), FishRarity.Common, 0f, 0f);
            // A simple player: looks a moment ahead and holds while the bar's (still moving) centre is below the fish.
            FishingReelState state = Run(reel, s => s.BarPosition + reel.BarSize * .5f + s.BarVelocity * .18f < FishingRules.FishPosition(reel, s.Elapsed + .15f));
            Assert.That(state.Caught, Is.True, "A common fish can be caught by following it.");
        }

        [Test]
        public void SizeRange_StartsCloseToTrueSizeAndOpensWithTheFishSizeUpgrade()
        {
            Assert.That(FishingRules.MinRollableSize(0f), Is.EqualTo(FishingRules.BaseMinSizeFactor).Within(1e-4f));
            Assert.That(FishingRules.MaxRollableSize(0f), Is.EqualTo(FishingRules.BaseMaxSizeFactor).Within(1e-4f));
            Assert.That(FishingRules.MinRollableSize(1f), Is.EqualTo(FishingRules.MinSizeFactor).Within(1e-4f));
            Assert.That(FishingRules.MaxRollableSize(1f), Is.EqualTo(FishingRules.MaxSizeFactor).Within(1e-4f));
            Assert.That(FishingRules.MaxRollableSize(.5f), Is.InRange(FishingRules.BaseMaxSizeFactor, FishingRules.MaxSizeFactor));
            var random = new System.Random(2);
            for (int i = 0; i < 2000; i++)
                Assert.That(FishingRules.RollSize(random, 0f), Is.InRange(FishingRules.BaseMinSizeFactor - 1e-4f, FishingRules.BaseMaxSizeFactor + 1e-4f));
            var full = Enumerable.Range(0, 4000).Select(_ => FishingRules.RollSize(random, 1f)).ToArray();
            Assert.That(full.Max(), Is.GreaterThan(2f), "With the full range, huge fish appear.");
            Assert.That(FishingRules.RollCatch(random, FishSpecies.GlassPerch, FishingHit.Regular, 0f)[0].SizeFactor,
                Is.InRange(FishingRules.BaseMinSizeFactor - 1e-4f, FishingRules.BaseMaxSizeFactor + 1e-4f));
        }

        [Test]
        public void JudgeReel_ChecksTheClaimAgainstTheServerClock()
        {
            FishingReel reel = TestReel(.2f, warning: .7f);
            float earliest = .7f + FishingRules.MinCatchTime;
            Assert.That(NetworkFishingService.JudgeReel(reel, false, false, 5f, .25f), Is.EqualTo(FishingHit.Miss));
            Assert.That(NetworkFishingService.JudgeReel(reel, true, true, earliest - 1f, .25f), Is.EqualTo(FishingHit.Miss), "No catch before the meter could have filled.");
            Assert.That(NetworkFishingService.JudgeReel(reel, true, true, earliest + .1f, .25f), Is.EqualTo(FishingHit.Perfect));
            Assert.That(NetworkFishingService.JudgeReel(reel, true, true, earliest + 4f, .25f), Is.EqualTo(FishingHit.Regular), "A slow 'flawless' claim is only a catch.");
            Assert.That(NetworkFishingService.JudgeReel(reel, true, false, earliest + 4f, .25f), Is.EqualTo(FishingHit.Regular));
            Assert.That(NetworkFishingService.JudgeReel(reel, true, false, FishingRules.ReelDuration(reel) + 5f, .25f), Is.EqualTo(FishingHit.Miss), "Too late.");
        }

        [Test]
        public void Catch_RegularLandsOneFishPerfectTwoMissNone()
        {
            var random = new System.Random(9);
            Assert.That(FishingRules.RollCatch(random, FishSpecies.GlassPerch, FishingHit.Miss), Is.Empty);
            Assert.That(FishingRules.RollCatch(random, FishSpecies.GlassPerch, FishingHit.Regular), Has.Length.EqualTo(1));
            for (int i = 0; i < 50; i++)
            {
                FishCatch[] two = FishingRules.RollCatch(random, FishSpecies.AuroraKoi, FishingHit.Perfect);
                Assert.That(two, Has.Length.EqualTo(2));
                Assert.That(two.All(f => f.Species == FishSpecies.AuroraKoi), Is.True);
                Assert.That(two[0].SizeFactor, Is.GreaterThanOrEqualTo(two[1].SizeFactor), "The biggest fish comes first.");
            }
        }

        [Test]
        public void CatchLabel_NamesTheCatch()
        {
            Assert.That(NetworkFishingService.CatchLabel(new FishCatch[0], FishingHit.Miss), Is.EqualTo("The fish got away"));
            Assert.That(NetworkFishingService.CatchLabel(new[] { new FishCatch(FishSpecies.PearlPuffer, 4f) }, FishingHit.Regular), Is.EqualTo("Caught a Huge Pearl Puffer"));
            Assert.That(NetworkFishingService.CatchLabel(new[] { new FishCatch(FishSpecies.PearlPuffer, 1f), new FishCatch(FishSpecies.PearlPuffer, 1f) }, FishingHit.Perfect),
                Is.EqualTo("Perfect! Caught 2 Pearl Puffer"));
        }

        // ------------------------------------------------------------------ water

        [Test]
        public void IsFishable_NeedsDeepOpenWaterWithinReach()
        {
            Vector3 feet = new(0f, 10f, 0f);
            Assert.That(FishingRules.IsFishable(feet, new Vector3(8f, 9f, 0f), 9f, 7f), Is.True);
            Assert.That(FishingRules.IsFishable(feet, new Vector3(1f, 9f, 0f), 9f, 7f), Is.False, "Too close.");
            Assert.That(FishingRules.IsFishable(feet, new Vector3(30f, 9f, 0f), 9f, 7f), Is.False, "Out of reach.");
            Assert.That(FishingRules.IsFishable(feet, new Vector3(8f, 9f, 0f), 9f, 8.9f), Is.False, "Too shallow.");
            Assert.That(FishingRules.IsFishable(feet, new Vector3(8f, 11f, 0f), 9f, 7f), Is.False, "Not on the surface.");
            Assert.That(FishingRules.IsFishable(feet, new Vector3(8f, 9f, 0f), 9f, float.NegativeInfinity), Is.True, "Open ocean counts as deep.");
        }

        [Test]
        public void TryFindCastPoint_HitsTheWaterPlaneAndPullsLongCastsBackIntoReach()
        {
            FishingWater.Override(0f, _ => -3f);
            Vector3 feet = new(0f, 1f, 0f);
            var aim = new Ray(new Vector3(0f, 3f, 0f), new Vector3(0f, -1f, 2f).normalized);
            Assert.That(FishingWater.TryFindCastPoint(aim, feet, null, out Vector3 point), Is.True);
            Assert.That(point.y, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(point.z, Is.EqualTo(6f).Within(1e-3f));

            var far = new Ray(new Vector3(0f, 3f, 0f), new Vector3(0f, -.01f, 1f).normalized);
            Assert.That(FishingWater.TryFindCastPoint(far, feet, null, out point), Is.True);
            Assert.That(new Vector2(point.x, point.z).magnitude, Is.EqualTo(FishingRules.MaxCastDistance).Within(1e-3f));

            Assert.That(FishingWater.TryFindCastPoint(new Ray(Vector3.up * 3f, Vector3.forward + Vector3.up), feet, null, out _), Is.False, "Aiming at the sky.");
            FishingWater.Override(0f, _ => .5f);
            Assert.That(FishingWater.TryFindCastPoint(aim, feet, null, out _), Is.False, "Dry land.");
        }

        // ------------------------------------------------------------------ presentation helpers

        [Test]
        public void CatchCard_SpellsOutSizePlusRarity()
        {
            var huge = new FishCatch(FishSpecies.HaloMoonfish, 4f);
            Assert.That(FishingHUD.PointsLine(new[] { huge }, huge.Value), Is.EqualTo("Size 5 + Rarity 5 = 10 pts"));
            var pair = new[] { new FishCatch(FishSpecies.BubbleMinnow, 1f), new FishCatch(FishSpecies.BubbleMinnow, .25f) };
            Assert.That(FishingHUD.PointsLine(pair, FishingRules.TotalValue(pair)), Is.EqualTo("(1+1) + (5+1) = 8 pts"));
            Assert.That(FishingPresenter.FormatLength(.123f), Is.EqualTo("12.3 cm"));
            Assert.That(FishingPresenter.FormatLength(1.5f), Is.EqualTo("1.50 m"));
            foreach (FishSpecies species in System.Enum.GetValues(typeof(FishSpecies)))
                Assert.That(FishingPresenter.DisplayLength(new FishCatch(species, 1f)), Is.InRange(.45f, 1f), $"A true-size {species} is a fish held in both hands.");
            Assert.That(FishingPresenter.DisplayLength(new FishCatch(FishSpecies.BubbleMinnow, .25f)), Is.InRange(.1f, .15f), "A super tiny fish is the small version.");
            Assert.That(FishingPresenter.DisplayLength(new FishCatch(FishSpecies.HaloMoonfish, 4f)), Is.EqualTo(2f), "Huge fish are capped so they don't swallow the screen.");
        }

        // ------------------------------------------------------------------ performance and reach

        [Test]
        public void Text_UsesStaticFontAtlasesThatHoldEveryGlyphShown()
        {
            FishingAssets assets = UnityEngine.Resources.Load<FishingAssets>(FishingAssets.ResourcePath);
            Assert.That(assets.Font.atlasPopulationMode, Is.EqualTo(TMPro.AtlasPopulationMode.Static), "A dynamic atlas rasterises glyphs on first use (a long hitch).");
            Assert.That(assets.BoldFont.atlasPopulationMode, Is.EqualTo(TMPro.AtlasPopulationMode.Static));
            FishingHUD hud = FishingHUD.Create(assets.Font, assets.BoldFont);
            try
            {
                Assert.That(hud.Card.anchorMin, Is.EqualTo(new Vector2(.5f, 1f)), "The catch card hangs from the top centre, away from the held fish.");
                Assert.That(hud.Card.anchorMax, Is.EqualTo(new Vector2(.5f, 1f)));
                Assert.That(hud.Card.sizeDelta.x, Is.LessThanOrEqualTo(440f));
                Assert.That(hud.Card.sizeDelta.y, Is.LessThanOrEqualTo(150f));
                hud.ShowCatch(new[] { new FishCatch(FishSpecies.HaloMoonfish, 3.2f), new FishCatch(FishSpecies.HaloMoonfish, .3f) }, FishingHit.Perfect, 17, 40, 6);
                hud.ShowVerdict(FishingHit.Perfect);
                hud.ShowHint(PlayerFishing.WaitingHint);
                CheckGlyphs(hud);
                hud.ShowHint(PlayerFishing.RejectedHint, FishingHUD.HintTone.Warning);
                hud.ShowCatch(null, FishingHit.Miss, 0, 40, 6);
                Assert.That(assets.Font.HasCharacters(PlayerFishing.PromptName + PlayerFishing.PromptDetail + PlayerFishing.PromptAction), Is.True);
                CheckGlyphs(hud);
            }
            finally { Object.DestroyImmediate(hud.gameObject); }
        }

        private static void CheckGlyphs(FishingHUD hud)
        {
            {
                foreach (var text in hud.GetComponentsInChildren<TMPro.TMP_Text>(true))
                {
                    text.ForceMeshUpdate();
                    string shown = text.GetParsedText().Replace("\n", "").Replace("\r", "");
                    Assert.That(text.font.HasCharacters(shown, out System.Collections.Generic.List<char> missing), Is.True,
                        $"{text.name} '{shown}' misses {string.Join(",", missing ?? new System.Collections.Generic.List<char>())}");
                }
            }
        }

        // ------------------------------------------------------------------ Frutiger Aero look

        private const string AeroRoot = "Assets/_Project/UI/FrutigerAero";

        [Test]
        public void LineAndSplashes_DrawAfterTheLakeWater()
        {
            // The lake is transparent but writes depth; anything transparent queued before it was painted over.
            var water = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Environment/AeroLakeWater.mat");
            Assert.That(water, Is.Not.Null);
            Assert.That(FishingAssets.OverWaterQueue, Is.GreaterThan(water.renderQueue));
            Assert.That(FishingAssets.OverWaterQueue, Is.LessThan(4000), "Still a transparent (depth-tested) queue, not an overlay.");
            FishingAssets assets = FishingAssets.Load();
            Assert.That(assets.Line.renderQueue, Is.EqualTo(FishingAssets.OverWaterQueue));
            Assert.That(assets.Fx.renderQueue, Is.EqualTo(FishingAssets.OverWaterQueue));
            Assert.That(assets.Shadow.renderQueue, Is.LessThan(water.renderQueue), "The fish shadow stays under the water.");
        }

        [Test]
        public void Assets_PointAtTheSharedAeroInterfaceKit()
        {
            FishingAssets assets = UnityEngine.Resources.Load<FishingAssets>(FishingAssets.ResourcePath);
            Assert.That(assets.Glass, Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>(AeroRoot + "/Materials/FrostedGlass.mat")), "The panels' glass.");
            Assert.That(assets.PearlGlass, Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>(AeroRoot + "/Materials/PearlGlass.mat")), "The icon wells' glass.");
            Assert.That(assets.Caption, Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>(AeroRoot + "/Materials/ExperienceCaption.mat")), "The XP captions' text material.");
            Assert.That(assets.Icon, Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>(AeroRoot + "/Art/FishSmall.png")));
            var gather = (TextureImporter)AssetImporter.GetAtPath(AeroRoot + "/Art/GatherSmall.png");
            var fish = (TextureImporter)AssetImporter.GetAtPath(AeroRoot + "/Art/FishSmall.png");
            Assert.That(fish.textureType, Is.EqualTo(gather.textureType));
            Assert.That(fish.maxTextureSize, Is.EqualTo(gather.maxTextureSize), "Imported like the rest of the small icon family.");
            Assert.That(fish.textureCompression, Is.EqualTo(gather.textureCompression));
            var xp = AssetDatabase.LoadAssetAtPath<GameObject>(AeroRoot + "/Prefabs/Screens/ActionExperience.prefab").GetComponentInChildren<TowerOfBabel.Interface.ActionExperienceUI>(true);
            Assert.That(new SerializedObject(xp).FindProperty("fishIcon").objectReferenceValue, Is.SameAs(assets.Icon), "Fishing XP shows the fish, not the pickaxe.");
        }

        [Test]
        public void Hud_IsBuiltFromTheSharedGlassFontsAndColours()
        {
            FishingAssets assets = UnityEngine.Resources.Load<FishingAssets>(FishingAssets.ResourcePath);
            FishingHUD hud = FishingHUD.Create();
            try
            {
                var glass = hud.GetComponentsInChildren<TowerOfBabel.Interface.AeroGlassGeometry>(true);
                Assert.That(glass.Select(g => g.name), Is.SupersetOf(new[] { "Plate", "KeyOrb", "Glass", "IconWell" }));
                foreach (var g in glass)
                {
                    Material material = g.GetComponent<UnityEngine.UI.Image>().material;
                    Assert.That(material, Is.SameAs(assets.Glass).Or.SameAs(assets.PearlGlass), $"{g.name} uses the shared glass.");
                }
                var cardGlass = hud.Card.Find("Glass").GetComponent<TowerOfBabel.Interface.AeroGlassGeometry>();
                Assert.That(cardGlass.CornerRadius, Is.EqualTo(FishingHUD.CardRadius), "Rounded like the interaction popup.");
                Assert.That(hud.ReelPanel.Find("Body/Plate"), Is.Not.Null, "The reel sits on a glass plate.");
                Assert.That(hud.ReelPanel.Find("Body/Track/CatchBar"), Is.Not.Null);
                Assert.That(hud.ReelPanel.Find("Body/Track/Fish"), Is.Not.Null);
                Assert.That(hud.CardIcon, Is.SameAs(assets.Icon));
                foreach (var text in hud.GetComponentsInChildren<TMPro.TMP_Text>(true))
                    Assert.That(text.font, Is.SameAs(assets.Font).Or.SameAs(assets.BoldFont), $"{text.name} uses a Frutiger face.");
                Assert.That(hud.ReelPanel.Find("Verdict").GetComponent<TMPro.TMP_Text>().fontSharedMaterial, Is.SameAs(assets.Caption), "The verdict floats like the XP captions.");
                Assert.That(hud.Card.Find("Title").GetComponent<TMPro.TMP_Text>().color, Is.EqualTo(FishingHUD.Ink));
                Assert.That(hud.Card.Find("Points").GetComponent<TMPro.TMP_Text>().color, Is.EqualTo(FishingHUD.Azure));
            }
            finally { Object.DestroyImmediate(hud.gameObject); }
        }

        [Test]
        public void Hud_CanBeBuiltAPartAtATimeAndFinishesWhenShownEarly()
        {
            FishingHUD hud = FishingHUD.Create(deferBuild: true);
            try
            {
                Assert.That(hud.Built, Is.False);
                Assert.That(hud.ReelPanel, Is.Null);
                Assert.That(hud.BuildStep(), Is.False, "The reel comes first");
                Assert.That(hud.ReelPanel, Is.Not.Null);
                Assert.That(hud.Hint, Is.Null);
                hud.ShowHint(PlayerFishing.WaitingHint);
                Assert.That(hud.Built, Is.True, "Showing anything finishes the build");
                Assert.That(hud.HintVisible, Is.True);
                Assert.That(hud.Card, Is.Not.Null);
                Assert.That(hud.BuildStep(), Is.True);
            }
            finally { Object.DestroyImmediate(hud.gameObject); }
        }

        [Test]
        public void Hint_IsAGlassPillThatHugsItsText()
        {
            FishingHUD hud = FishingHUD.Create();
            try
            {
                hud.ShowHint(PlayerFishing.WaitingHint);
                Assert.That(hud.HintVisible, Is.True);
                Assert.That(hud.HintColor, Is.EqualTo(FishingHUD.Ink), "Dark ink on glass, not white text over the world.");
                Assert.That(hud.Hint.anchorMin, Is.EqualTo(new Vector2(.5f, 1f)), "At the top of the screen, not in front of the player.");
                Assert.That(hud.Hint.anchorMax, Is.EqualTo(new Vector2(.5f, 1f)));
                Assert.That(hud.Hint.anchoredPosition.y, Is.EqualTo(FishingHUD.HintTop));
                Assert.That(PlayerFishing.WaitingHint, Does.Contain("Press E to reel in"), "Worded like the interaction prompts.");
                float shortWidth = hud.Hint.sizeDelta.x;
                Assert.That(hud.Hint.sizeDelta.y, Is.EqualTo(FishingHUD.HintHeight));
                Assert.That(hud.Hint.Find("Glass").GetComponent<TowerOfBabel.Interface.AeroGlassGeometry>().CornerRadius, Is.EqualTo(FishingHUD.HintHeight * .5f), "A pill.");
                hud.ShowHint(PlayerFishing.RejectedHint, FishingHUD.HintTone.Warning);
                Assert.That(hud.HintColor, Is.EqualTo(FishingHUD.CoralInk));
                Assert.That(PlayerFishing.RejectedHint, Does.Not.Contain("<color"), "The tone sets the colour.");
                hud.ShowHint("Hi");
                Assert.That(hud.Hint.sizeDelta.x, Is.LessThan(shortWidth), "Shorter text, narrower pill.");
                Assert.That(hud.Hint.sizeDelta.x, Is.GreaterThanOrEqualTo(200f));
                hud.SampleEditor(1f);
                Assert.That(hud.Hint.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f).Within(.001f));
                Assert.That(Mathf.Abs(hud.Hint.anchoredPosition.y - FishingHUD.HintTop), Is.LessThanOrEqualTo(4.01f), "Stays at the top, floating gently.");
                hud.ShowCatch(new[] { new FishCatch(FishSpecies.PearlPuffer, 1f) }, FishingHit.Regular, 4, 9, 3);
                hud.ShowHint(PlayerFishing.WaitingHint);
                Assert.That(hud.CardVisible, Is.False, "A new cast's hint replaces the last catch card at the top.");
            }
            finally { Object.DestroyImmediate(hud.gameObject); }
        }

        [Test]
        public void Card_RevealsFloatsAndLeavesLikeThePopups()
        {
            FishingHUD hud = FishingHUD.Create();
            try
            {
                hud.ShowCatch(new[] { new FishCatch(FishSpecies.PearlPuffer, 1f) }, FishingHit.Regular, 4, 9, 3);
                var group = hud.Card.GetComponent<CanvasGroup>();
                Assert.That(group.alpha, Is.EqualTo(0f));
                hud.SampleEditor(.1f);
                Assert.That(group.alpha, Is.InRange(.2f, .99f), "Eases in over the panel reveal time.");
                Assert.That(hud.Card.anchoredPosition.y, Is.LessThan(FishingHUD.CardTop), "Rises into place from below.");
                hud.SampleEditor(1f);
                Assert.That(group.alpha, Is.EqualTo(1f).Within(.001f));
                Assert.That(hud.Card.localScale.x, Is.EqualTo(1f).Within(.001f), "No overshoot bounce once revealed.");
                Assert.That(Mathf.Abs(hud.Card.anchoredPosition.y - FishingHUD.CardTop), Is.LessThanOrEqualTo(4.01f), "Only the popup's gentle float.");
                Assert.That(hud.CardBadgeText, Is.EqualTo("RARE"));
                hud.SampleEditor(FishingHUD.CardLife);
                Assert.That(hud.CardVisible, Is.False);

                hud.ShowCatch(null, FishingHit.Miss, 0, 9, 3);
                Assert.That(hud.CardTitleText, Is.EqualTo("It got away..."));
                Assert.That(hud.CardBadgeText, Is.EqualTo("THE LINE WENT SLACK"));
            }
            finally { Object.DestroyImmediate(hud.gameObject); }
        }

        [Test]
        public void Reel_RunsThroughItsStatesOnTheEditorClock()
        {
            FishingHUD hud = FishingHUD.Create();
            try
            {
                FishingReel reel = TestReel(.94f);
                bool? caught = null, flawless = null;
                hud.BeginReel(reel, FishingRules.RarityColor(FishRarity.Rare), () => false, (c, f) => { caught = c; flawless = f; });
                Assert.That(hud.State, Is.EqualTo(FishingHUD.ReelPhase.Warning));
                Assert.That(hud.ReelPanel.gameObject.activeSelf, Is.True);
                Assert.That(hud.ReelPanel.sizeDelta, Is.EqualTo(FishingHUD.ReelSize));
                Assert.That(hud.ReelPanel.sizeDelta.y, Is.GreaterThan(hud.ReelPanel.sizeDelta.x), "A vertical bar, not a wheel.");
                Assert.That(hud.Bar.sizeDelta.y, Is.EqualTo(reel.BarSize * FishingHUD.TrackHeight).Within(.01f), "The catch bar is as tall as the reel says.");
                Assert.That(hud.FishMarker, Is.Not.Null);
                hud.SampleEditor(.3f);
                Assert.That(hud.State, Is.EqualTo(FishingHUD.ReelPhase.Reeling));
                Assert.That(hud.ReelPanel.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f).Within(.001f));
                hud.SampleEditor(FishingRules.MinCatchTime + .2f);
                Assert.That(caught, Is.True);
                Assert.That(flawless, Is.True);
                Assert.That(hud.State, Is.EqualTo(FishingHUD.ReelPhase.Answered));
                Assert.That(hud.VerdictText, Is.EqualTo("PERFECT!"));
                Assert.That(hud.ReelPanel.Find("Verdict").GetComponent<TMPro.TMP_Text>().color, Is.EqualTo(FishingHUD.Meadow), "The XP level-up green, not gold.");
                hud.SampleEditor(2.2f);
                Assert.That(hud.State, Is.EqualTo(FishingHUD.ReelPhase.Hidden));
                Assert.That(hud.ReelPanel.gameObject.activeSelf, Is.False);

                caught = null;
                hud.BeginReel(TestReel(.05f), Color.white, () => false, (c, f) => caught = c);
                hud.SampleEditor(.3f);
                Assert.That(hud.State, Is.EqualTo(FishingHUD.ReelPhase.Reeling));
                Assert.That(hud.Simulation.Progress, Is.LessThan(FishingRules.StartProgress), "Losing the fish drains the meter.");
                hud.SampleEditor(FishingRules.StartProgress / FishingRules.EscapeRate + .2f);
                Assert.That(caught, Is.False, "An empty meter lets the fish go.");
                Assert.That(hud.VerdictText, Is.EqualTo("GOT AWAY"));

                caught = null;
                hud.BeginReel(TestReel(.2f), Color.white, () => true, (c, f) => caught = c);
                Assert.That(hud.Abandon(), Is.True);
                Assert.That(caught, Is.False, "Abandoning reports an escape.");
                Assert.That(hud.Abandon(), Is.False);
            }
            finally { Object.DestroyImmediate(hud.gameObject); }
        }

        [Test]
        public void CatchLabel_HasASmallerNameAndSaysHowBigTheFishIs()
        {
            string text = FishingPresenter.LabelText(new[] { new FishCatch(FishSpecies.BubbleMinnow, 4f) }, FishingHit.Regular);
            string[] lines = text.Split('\n');
            Assert.That(lines, Has.Length.EqualTo(3));
            Assert.That(lines[0], Does.Contain("COMMON"));
            Assert.That(lines[1], Does.Contain("Bubble Minnow").And.Not.Contain("Huge"), "The name line is just the species.");
            Assert.That(lines[1], Does.StartWith($"<size={FishingPresenter.LabelNameSize}%>"));
            Assert.That(FishingPresenter.LabelNameSize, Is.LessThan(100), "Smaller than the label's base size.");
            Assert.That(lines[2], Does.Contain("Huge").And.Contain(FishingPresenter.FormatLength(new FishCatch(FishSpecies.BubbleMinnow, 4f).Length)), "The length line says how tiny or huge it is.");
            string pair = FishingPresenter.LabelText(new[] { new FishCatch(FishSpecies.AuroraKoi, 1.6f), new FishCatch(FishSpecies.AuroraKoi, 1f) }, FishingHit.Perfect);
            Assert.That(pair, Does.Contain(new FishCatch(FishSpecies.AuroraKoi, 1.6f).SizeLabel).And.Contain("True Size").And.Contain("PERFECT").And.Contain("x2"));
            FishingAssets assets = UnityEngine.Resources.Load<FishingAssets>(FishingAssets.ResourcePath);
            Assert.That(assets.BoldFont.HasCharacters(System.Text.RegularExpressions.Regex.Replace(pair, "<[^>]+>", "").Replace("\n", "")), Is.True);
        }

        [Test]
        public void CastPrompt_UsesTheSharedPopupWithTheFishIcon()
        {
            FishingAssets assets = UnityEngine.Resources.Load<FishingAssets>(FishingAssets.ResourcePath);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(AeroRoot + "/Prefabs/Screens/Interaction.prefab"));
            try
            {
                var ui = instance.GetComponent<InteractionUI>();
                Sprite pickaxe = ui.ActionArtwork;
                Assert.That(pickaxe, Is.Not.Null);
                PlayerFishing.ShowCastPrompt(ui);
                Assert.That(ui.ActionArtwork, Is.SameAs(assets.Icon), "Fishing shows the fish, not the gather pickaxe.");
                var texts = instance.GetComponentsInChildren<TMPro.TMP_Text>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
                Assert.That(texts["ObjectName"].text, Is.EqualTo(PlayerFishing.PromptName));
                Assert.That(texts["Detail"].color, Is.EqualTo(PlayerFishing.PromptDetailColor), "The dark detail ink other targets use, readable on glass.");
                Assert.That(texts["Prompt"].text, Is.EqualTo("Press E to cast"), "Worded like 'Press E to gather'.");
                ui.Show("Stone", "Ready", Color.blue, "Press E to gather", TowerOfBabel.Resources.Interaction.InteractionResourceData.Gather(TowerOfBabel.Resources.ResourceType.Stone, 1));
                Assert.That(ui.ActionArtwork, Is.SameAs(pickaxe), "Other targets get their own icon back.");
                ui.Show("Other", "Other", Color.blue, "Press E", default(TowerOfBabel.Resources.Interaction.InteractionResourceData));
                Assert.That(ui.ActionArtwork, Is.SameAs(pickaxe));
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [Test]
        public void Broadcasts_GoToTheCasterAndPlayersWhoHaveTheCasterLoaded()
        {
            System.Func<int, bool> observes = id => id == 4;
            Assert.That(NetworkFishingService.ShouldReceive(2, 2, observes), Is.True, "The caster always sees its own line.");
            Assert.That(NetworkFishingService.ShouldReceive(4, 2, observes), Is.True, "A nearby player with the avatar loaded.");
            Assert.That(NetworkFishingService.ShouldReceive(9, 2, observes), Is.False, "Far players never get the catch showcase.");
            Assert.That(NetworkFishingService.ShouldReceive(9, 2, null), Is.True, "Without a player service everyone hears it.");
        }

        [Test]
        public void Showcase_LastsTenSecondsOnBothPrefabs()
        {
            Assert.That(FishingPresenter.ShowDuration, Is.EqualTo(10f));
            Assert.That(FishingHUD.CardLife, Is.GreaterThanOrEqualTo(8f));
            var avatar = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Player/FrutigirGirl.prefab").GetComponent<FishingPresenter>();
            Assert.That(new SerializedObject(avatar).FindProperty("showDuration").floatValue, Is.EqualTo(FishingPresenter.ShowDuration));
            var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Player/Player.prefab").GetComponentInChildren<PlayerFishing>(true);
            Assert.That(new SerializedObject(player).FindProperty("showDuration").floatValue, Is.EqualTo(FishingPresenter.ShowDuration));
        }

        // ------------------------------------------------------------------ content and wiring

        [Test]
        public void Assets_HaveTheRodBaitAndFiveFishWithTheirAnimations()
        {
            FishingAssets assets = UnityEngine.Resources.Load<FishingAssets>(FishingAssets.ResourcePath);
            Assert.That(assets, Is.Not.Null);
            AssertClips(assets.Rod, FishingClips.RodIdle, FishingClips.RodCast, FishingClips.RodWait, FishingClips.RodFight, FishingClips.RodReel, FishingClips.RodRelease);
            AssertClips(assets.Bait, FishingClips.BaitFly, FishingClips.BaitFloat, FishingClips.BaitNibble, FishingClips.BaitBite);
            Assert.That(assets.Fish, Has.Length.EqualTo(FishingRules.SpeciesCount));
            Assert.That(assets.Fish.Distinct().Count(), Is.EqualTo(FishingRules.SpeciesCount), "Five distinct fish.");
            foreach (FishSpecies species in System.Enum.GetValues(typeof(FishSpecies)))
            {
                GameObject fish = assets.FishModel(species);
                Assert.That(fish.name, Is.EqualTo("Fish_" + species));
                AssertClips(fish, FishingClips.FishSwim, FishingClips.FishFlap, FishingClips.FishFight);
                Assert.That(fish.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).All(m => m != null), Is.True, species.ToString());
            }
            Assert.That(assets.Line, Is.Not.Null);
            Assert.That(assets.Shadow, Is.Not.Null);
            Assert.That(assets.Fx, Is.Not.Null);
            Assert.That(assets.Font, Is.Not.Null);
            Assert.That(assets.Rod.GetComponentsInChildren<Transform>(true).Any(t => t.name == "RodTip"), Is.True);
        }

        private static void AssertClips(GameObject model, params string[] names)
        {
            Assert.That(model, Is.Not.Null);
            var animation = model.GetComponentInChildren<Animation>(true);
            Assert.That(animation, Is.Not.Null, model.name + " is imported with legacy clips.");
            var clips = AnimationUtility.GetAnimationClips(animation.gameObject).Where(c => c != null).Select(c => c.name).ToArray();
            Assert.That(clips, Is.EquivalentTo(names), model.name);
        }

        [Test]
        public void Prefabs_CarryTheFishingComponents()
        {
            var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Player/Player.prefab");
            Assert.That(player.GetComponentInChildren<PlayerFishing>(true), Is.Not.Null);
            Assert.That(player.GetComponentInChildren<FishingPresenter>(true), Is.Not.Null, "The local avatar shows its own line.");
            var remote = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Player/RemotePlayer.prefab");
            Assert.That(remote.GetComponentInChildren<FishingPresenter>(true), Is.Not.Null, "Remote avatars show other players' lines.");
            Assert.That(remote.GetComponentInChildren<PlayerFishing>(true), Is.Null, "Only the local player reads fishing input.");
            string scene = System.IO.File.ReadAllText("Assets/_Project/Scenes/Tower.unity");
            Assert.That(scene, Does.Contain("TowerOfBabel.Networking.Fishing.NetworkFishingService"));
        }

        [Test]
        public void UpgradeTree_FishingBoardHasSizeRarityVelocityAndBar()
        {
            var config = AssetDatabase.LoadAssetAtPath<UpgradeTreeConfig>(ConfigPath);
            var fish = config.GetUpgrades(UpgradeJob.Fish);
            Assert.That(fish, Has.Count.EqualTo(50));
            Assert.That(fish.Select(u => u.Id), Is.Unique);
            Assert.That(fish.All(u => u.Id.StartsWith("fish_")), Is.True);
            Assert.That(config.GetGridUpgrade(UpgradeJob.Fish, 3, 3), Is.Not.Null);
            Assert.That(config.GetLevelFiftyUpgrade(UpgradeJob.Fish), Is.Not.Null);
            Assert.That(fish.Select(u => u.EffectType).Distinct(), Is.EquivalentTo(new[]
                { UpgradeEffectType.FishSize, UpgradeEffectType.FishRarity, UpgradeEffectType.FishVelocity, UpgradeEffectType.FishBarSize }));
            Assert.That(fish.All(u => u.Value > 0f), Is.True);
            Assert.That(fish.Where(u => u.DisplayName.Contains(",")).Select(u => u.Id), Is.Empty, "Labels never use the machine's decimal comma.");
            foreach (UpgradeJob other in new[] { UpgradeJob.Gather, UpgradeJob.Process, UpgradeJob.Build })
                Assert.That(config.GetUpgrades(other).Any(u => u.EffectType is UpgradeEffectType.FishRarity or UpgradeEffectType.FishSize or UpgradeEffectType.FishVelocity or UpgradeEffectType.FishBarSize), Is.False, other.ToString());
            Assert.That(PlayerUpgradeProgress.AllJobs, Does.Contain(UpgradeJob.Fish));
            Assert.That(new PlayerUpgradeProgress().Get(UpgradeJob.Fish), Is.Not.Null);
        }

        [Test]
        public void UpgradeTree_FishEffectsAddUpWhenPurchased()
        {
            var config = AssetDatabase.LoadAssetAtPath<UpgradeTreeConfig>(ConfigPath);
            var progress = new UpgradeJobProgress(UpgradeJob.Fish);
            progress.ApplySnapshot(new UpgradeJobSnapshot(UpgradeJob.Fish, 5, 0, 5, System.Array.Empty<string>()));
            UpgradeData centre = config.GetGridUpgrade(UpgradeJob.Fish, 3, 3);
            Assert.That(progress.TryPurchase(config, centre.Id), Is.True);
            Assert.That(progress.GetEffectTotal(config, centre.EffectType), Is.EqualTo(centre.Value).Within(1e-5f));
        }

        [Test]
        public void UpgradeWindow_HasAFishingTabAndBoard()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/UI/FrutigerAero/Prefabs/Screens/Upgrade.prefab");
            var ui = prefab.GetComponent<UpgradeUI>();
            var so = new SerializedObject(ui);
            var button = so.FindProperty("fishingButton").objectReferenceValue as UnityEngine.UI.Button;
            var board = so.FindProperty("fishingBoard").objectReferenceValue as GameObject;
            Assert.That(button, Is.Not.Null);
            Assert.That(board, Is.Not.Null);
            Assert.That(button.GetComponentInChildren<TMPro.TMP_Text>(true).text, Is.EqualTo("Fishing"));
            Assert.That(button.GetComponentInChildren<TowerOfBabel.Interface.AeroIcon>(true).Kind, Is.EqualTo(TowerOfBabel.Interface.AeroIconKind.Fish));
            Assert.That(board, Is.Not.EqualTo(so.FindProperty("builderBoard").objectReferenceValue));
        }
    }
}
