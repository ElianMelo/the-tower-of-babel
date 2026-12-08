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

        // ------------------------------------------------------------------ skill check

        [Test]
        public void SkillCheck_PerfectArcSitsAtTheLeadingEdgeOfTheRegularArc()
        {
            var check = new FishingSkillCheck { ZoneStart = 200f, RegularWidth = 52f, PerfectWidth = 12f, SweepDuration = 1f, WarningDuration = .5f };
            Assert.That(check.Evaluate(199.9f), Is.EqualTo(FishingHit.Miss));
            Assert.That(check.Evaluate(200f), Is.EqualTo(FishingHit.Perfect));
            Assert.That(check.Evaluate(211.9f), Is.EqualTo(FishingHit.Perfect));
            Assert.That(check.Evaluate(212f), Is.EqualTo(FishingHit.Regular));
            Assert.That(check.Evaluate(251.9f), Is.EqualTo(FishingHit.Regular));
            Assert.That(check.Evaluate(252f), Is.EqualTo(FishingHit.Miss));
            Assert.That(check.Evaluate(float.NaN), Is.EqualTo(FishingHit.Miss));
            Assert.That(check.Evaluate(360f), Is.EqualTo(FishingHit.Miss));
            Assert.That(FishingRules.NeedleAngle(check, .5f), Is.EqualTo(180f).Within(1e-3f));
        }

        [Test]
        public void SkillCheck_RollsAReachableZoneAndAScreenSpotAwayFromTheEdges()
        {
            var random = new System.Random(5);
            for (int i = 0; i < 500; i++)
            {
                FishingSkillCheck check = FishingRules.RollSkillCheck(random, 0f);
                Assert.That(check.ZoneStart, Is.GreaterThanOrEqualTo(FishingRules.EarliestZoneStart));
                Assert.That(check.ZoneStart + check.RegularWidth, Is.LessThan(360f));
                Assert.That(check.ScreenPosition.x, Is.InRange(.28f, .72f));
                Assert.That(check.ScreenPosition.y, Is.InRange(.3f, .7f));
                Assert.That(check.PerfectWidth, Is.EqualTo(FishingRules.BasePerfectZoneWidth));
            }
            Assert.That(FishingRules.PerfectWidth(10f), Is.EqualTo(22f));
            Assert.That(FishingRules.PerfectWidth(1000f), Is.EqualTo(FishingRules.RegularZoneWidth * FishingRules.MaxPerfectShare), "The perfect arc never swallows the regular one.");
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
        public void JudgeAnswer_RejectsClaimsAheadOfTheServerClock()
        {
            var check = new FishingSkillCheck { ZoneStart = 180f, RegularWidth = 52f, PerfectWidth = 12f, SweepDuration = 1f, WarningDuration = .5f };
            // Needle at 185° is .5 + .514 s after the check was sent.
            Assert.That(NetworkFishingService.JudgeAnswer(check, 185f, 1.1f, .25f), Is.EqualTo(FishingHit.Perfect));
            Assert.That(NetworkFishingService.JudgeAnswer(check, 185f, .5f, .25f), Is.EqualTo(FishingHit.Miss), "A press cannot come before the needle got there.");
            Assert.That(NetworkFishingService.JudgeAnswer(check, 220f, 1.4f, .25f), Is.EqualTo(FishingHit.Regular));
            Assert.That(NetworkFishingService.JudgeAnswer(check, -1f, 2f, .25f), Is.EqualTo(FishingHit.Miss), "Running out is a miss.");
            Assert.That(NetworkFishingService.JudgeAnswer(check, 10f, 2f, .25f), Is.EqualTo(FishingHit.Miss));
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
                hud.ShowHint("Waiting for a bite...   <color=#9FE8FF>[E]</color> reel in");
                foreach (var text in hud.GetComponentsInChildren<TMPro.TMP_Text>(true))
                {
                    text.ForceMeshUpdate();
                    string shown = text.GetParsedText().Replace("\n", "").Replace("\r", "");
                    Assert.That(text.font.HasCharacters(shown, out System.Collections.Generic.List<char> missing), Is.True,
                        $"{text.name} '{shown}' misses {string.Join(",", missing ?? new System.Collections.Generic.List<char>())}");
                }
            }
            finally { Object.DestroyImmediate(hud.gameObject); }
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
        public void UpgradeTree_FishingBoardHasLuckBiteSpeedAndPerfectArc()
        {
            var config = AssetDatabase.LoadAssetAtPath<UpgradeTreeConfig>(ConfigPath);
            var fish = config.GetUpgrades(UpgradeJob.Fish);
            Assert.That(fish, Has.Count.EqualTo(50));
            Assert.That(fish.Select(u => u.Id), Is.Unique);
            Assert.That(fish.All(u => u.Id.StartsWith("fish_")), Is.True);
            Assert.That(config.GetGridUpgrade(UpgradeJob.Fish, 3, 3), Is.Not.Null);
            Assert.That(config.GetLevelFiftyUpgrade(UpgradeJob.Fish), Is.Not.Null);
            Assert.That(fish.Select(u => u.EffectType).Distinct(), Is.EquivalentTo(new[]
                { UpgradeEffectType.FishRarity, UpgradeEffectType.FishBiteSpeed, UpgradeEffectType.FishPerfectZone }));
            Assert.That(fish.All(u => u.Value > 0f), Is.True);
            Assert.That(fish.Where(u => u.DisplayName.Contains(",")).Select(u => u.Id), Is.Empty, "Labels never use the machine's decimal comma.");
            foreach (UpgradeJob other in new[] { UpgradeJob.Gather, UpgradeJob.Process, UpgradeJob.Build })
                Assert.That(config.GetUpgrades(other).Any(u => u.EffectType >= UpgradeEffectType.FishRarity), Is.False, other.ToString());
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
