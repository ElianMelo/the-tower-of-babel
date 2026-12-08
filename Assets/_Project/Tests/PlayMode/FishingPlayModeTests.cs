#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using TowerOfBabel.Fishing;
using TowerOfBabel.Networking.Fishing;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace TowerOfBabel.Resources.Tests
{
    /// <summary>
    /// The fishing presentation driven offline through <see cref="NetworkFishingService.Publish"/>: the line flies and
    /// floats, a bite shows the fish fighting, a catch lands in the avatar's hands, an escape reels back to idle; and
    /// the skill-check wheel sweeps, answers and runs out.
    /// </summary>
    public sealed class FishingPlayModeTests
    {
        private const string AvatarPath = "Assets/_Project/Prefabs/Player/FrutigirGirl.prefab";
        private static readonly Vector3 Water = new(0f, 0f, 8f);

        [SetUp]
        public void SetUp() => FishingWater.Override(0f, _ => -4f);

        [TearDown]
        public void TearDown() => FishingWater.Override(null, null);

        private static FishingPresenter Avatar(uint id, Vector3 at)
        {
            var avatar = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPath), at, Quaternion.identity);
            var presenter = avatar.GetComponent<FishingPresenter>();
            Assert.That(presenter, Is.Not.Null);
            presenter.PlayerIdOverride = id;
            return presenter;
        }

        private static void Publish(uint id, FishingPhase phase, FishSpecies species = FishSpecies.AuroraKoi, FishingHit hit = FishingHit.Miss, params FishCatch[] fish) =>
            NetworkFishingService.Publish(new FishingBroadcast(id, phase, Water, species, hit, fish));

        private static IEnumerator Seconds(float seconds)
        {
            for (float end = Time.time + seconds; Time.time < end;) yield return null;
        }

        [UnityTest]
        public IEnumerator Catch_FliesFloatsFightsAndLandsInBothHands()
        {
            FishingPresenter mine = Avatar(7, Vector3.zero), other = Avatar(8, new Vector3(5f, 0f, 0f));
            try
            {
                yield return null;
                Publish(7, FishingPhase.Cast);
                Assert.That(mine.Current, Is.EqualTo(FishingPresenter.Stage.Casting));
                Assert.That(other.Current, Is.EqualTo(FishingPresenter.Stage.Idle), "Only the casting player's avatar reacts.");
                Assert.That(mine.Rod.gameObject.activeSelf, Is.True);
                yield return Seconds(1.3f);
                Assert.That(mine.Current, Is.EqualTo(FishingPresenter.Stage.Waiting));
                Assert.That(Vector3.Distance(mine.BaitTransform.position, Water), Is.LessThan(.05f), "The bobber floats where it was cast.");
                Assert.That(mine.Rod.GetComponentInChildren<Animation>().IsPlaying(FishingClips.RodWait), Is.True);

                Publish(7, FishingPhase.Nibble);
                Assert.That(mine.BaitTransform.GetComponentInChildren<Animation>().IsPlaying(FishingClips.BaitNibble), Is.True);
                Publish(7, FishingPhase.Bite);
                Assert.That(mine.Current, Is.EqualTo(FishingPresenter.Stage.Fighting));
                Assert.That(Object.FindObjectsByType<Animation>(FindObjectsSortMode.None), Has.Some.Matches<Animation>(a => a.name == "Fish_AuroraKoi" && a.IsPlaying(FishingClips.FishFight)));
                yield return Seconds(.3f);

                Publish(7, FishingPhase.Landed, FishSpecies.AuroraKoi, FishingHit.Perfect, new FishCatch(FishSpecies.AuroraKoi, 2.5f), new FishCatch(FishSpecies.AuroraKoi, .6f));
                Assert.That(mine.HeldFishCount, Is.EqualTo(2), "A perfect catch shows both fish.");
                yield return Seconds(.8f);
                Assert.That(mine.Current, Is.EqualTo(FishingPresenter.Stage.Showing));
                Assert.That(mine.Rod.gameObject.activeSelf, Is.False, "Both hands hold the catch.");
                var held = GameObject.Find("Fish_AuroraKoi");
                Assert.That(held, Is.Not.Null);
                Assert.That(held.GetComponentInChildren<Animation>().IsPlaying(FishingClips.FishFlap), Is.True);
                Assert.That(Vector3.Distance(held.transform.position, mine.transform.position + Vector3.up * 1.2f), Is.LessThan(1.2f), "The catch is in front of the avatar.");
                Assert.That(Object.FindFirstObjectByType<TMPro.TextMeshPro>().text, Does.Contain("Aurora Koi"));
                Assert.That(mine.LabelRenderQueue, Is.EqualTo(FishingAssets.OverWaterQueue), "The label draws after the lake, which would cover it.");
            }
            finally
            {
                Object.Destroy(mine.gameObject);
                Object.Destroy(other.gameObject);
            }
            yield return null;
            yield return null;
            Assert.That(GameObject.Find("Fish_AuroraKoi"), Is.Null, "Destroying the avatar cleans up its fish.");
        }

        [UnityTest]
        public IEnumerator Escape_ReelsTheLineBackToIdle()
        {
            FishingPresenter mine = Avatar(3, Vector3.zero);
            try
            {
                yield return null;
                Publish(3, FishingPhase.Cast);
                yield return Seconds(1.2f);
                Publish(3, FishingPhase.Bite, FishSpecies.BubbleMinnow);
                yield return Seconds(.2f);
                Publish(3, FishingPhase.Escaped, FishSpecies.BubbleMinnow);
                Assert.That(mine.Current, Is.EqualTo(FishingPresenter.Stage.Escaping));
                Assert.That(mine.Rod.GetComponentInChildren<Animation>().IsPlaying(FishingClips.RodRelease), Is.True);
                yield return Seconds(1.8f);
                Assert.That(mine.Current, Is.EqualTo(FishingPresenter.Stage.Idle));
                Assert.That(mine.Rod.gameObject.activeSelf, Is.False);
                Assert.That(mine.BaitTransform.gameObject.activeSelf, Is.False);

                Publish(3, FishingPhase.Cast);
                yield return Seconds(1.2f);
                Publish(3, FishingPhase.None);
                Assert.That(mine.Current, Is.EqualTo(FishingPresenter.Stage.Retracting), "Reeling in early takes the line back.");
                yield return Seconds(1.3f);
                Assert.That(mine.Current, Is.EqualTo(FishingPresenter.Stage.Idle));
            }
            finally { Object.Destroy(mine.gameObject); }
        }

        [UnityTest]
        public IEnumerator Prewarm_ThenTheFirstCastAndCatchStayWithinAFrameBudget()
        {
            var host = new GameObject("PrewarmPlayer");
            var fishing = host.AddComponent<PlayerFishing>();
            FishingPresenter mine = Avatar(11, Vector3.zero);
            var watch = new System.Diagnostics.Stopwatch();
            try
            {
                double worstPrewarmFrame = 0;
                var steps = new System.Collections.Generic.List<string>();
                var routine = fishing.Prewarm();
                while (true)
                {
                    watch.Restart();
                    bool more = routine.MoveNext();
                    worstPrewarmFrame = System.Math.Max(worstPrewarmFrame, watch.Elapsed.TotalMilliseconds);
                    steps.Add(watch.Elapsed.TotalMilliseconds.ToString("0.0"));
                    if (!more) break;
                    yield return null;
                }
                Assert.That(fishing.Prewarmed, Is.True);
                Assert.That(worstPrewarmFrame, Is.LessThan(40), "Prewarming is spread over frames: " + string.Join(" ", steps));

                watch.Restart();
                Publish(11, FishingPhase.Cast);
                Assert.That(watch.Elapsed.TotalMilliseconds, Is.LessThan(25), "The first cast.");
                yield return Seconds(1.2f);
                watch.Restart();
                Publish(11, FishingPhase.Bite, FishSpecies.HaloMoonfish);
                Assert.That(watch.Elapsed.TotalMilliseconds, Is.LessThan(25), "The first bite.");
                yield return null;
                watch.Restart();
                Publish(11, FishingPhase.Landed, FishSpecies.HaloMoonfish, FishingHit.Perfect, new FishCatch(FishSpecies.HaloMoonfish, 3.7f), new FishCatch(FishSpecies.HaloMoonfish, .3f));
                Assert.That(watch.Elapsed.TotalMilliseconds, Is.LessThan(25), "The first catch, label included.");
                yield return Seconds(.8f);
                Assert.That(mine.Current, Is.EqualTo(FishingPresenter.Stage.Showing));
                yield return Seconds(5f);
                Assert.That(mine.Current, Is.EqualTo(FishingPresenter.Stage.Showing), "The catch is still being shown off.");
            }
            finally
            {
                Object.Destroy(mine.gameObject);
                Object.Destroy(host);
            }
        }

        [Test]
        public void CatchLabel_ShrinksAndFadesInFirstPerson()
        {
            var player = new GameObject("Player");
            var avatar = new GameObject("Avatar"); avatar.transform.SetParent(player.transform);
            var presenter = avatar.AddComponent<FishingPresenter>();
            var camera = new GameObject("Camera");
            try
            {
                Assert.That(presenter.LabelSubtleForCamera, Is.False, "Remote avatars (no camera follows them) show it in full.");
                var follower = camera.AddComponent<PlayerFollower>();
                follower.SetupPlayer(player.transform);
                follower.SetDistanceImmediate(0f);
                Assert.That(presenter.LabelSubtleForCamera, Is.True, "In first person it would float huge right in front of the eyes.");
                Assert.That(FishingPresenter.FirstPersonLabelScale, Is.InRange(.3f, .7f), "Smaller, but still readable.");
                Assert.That(FishingPresenter.FirstPersonLabelAlpha, Is.InRange(.4f, .85f), "Fainter, but still shown.");
                follower.SetDistanceImmediate(follower.MinThirdPersonDistance + 1f);
                Assert.That(presenter.LabelSubtleForCamera, Is.False);
            }
            finally { Object.DestroyImmediate(camera); Object.DestroyImmediate(player); }
        }

        [UnityTest]
        public IEnumerator SkillCheck_SweepsAnswersAndRunsOut()
        {
            FishingHUD hud = FishingHUD.Create();
            try
            {
                var check = new FishingSkillCheck
                {
                    ZoneStart = 150f, RegularWidth = 52f, PerfectWidth = 12f, SweepDuration = .8f, WarningDuration = .2f,
                    ScreenPosition = new Vector2(.4f, .6f)
                };
                float answered = -2f;
                hud.BeginCheck(check, Color.cyan, angle => answered = angle);
                Assert.That(hud.State, Is.EqualTo(FishingHUD.WheelState.Warning));
                yield return Seconds(.35f);
                Assert.That(hud.State, Is.EqualTo(FishingHUD.WheelState.Sweeping));
                Assert.That(hud.Press(), Is.True);
                Assert.That(answered, Is.InRange(0f, 360f));
                Assert.That(hud.State, Is.EqualTo(FishingHUD.WheelState.Answered));
                Assert.That(hud.Press(), Is.False, "One answer per check.");
                hud.ShowVerdict(FishingHit.Perfect);
                Assert.That(hud.VerdictText, Is.EqualTo("PERFECT!"));

                hud.ShowCatch(new[] { new FishCatch(FishSpecies.PearlPuffer, 1f) }, FishingHit.Regular, 4, 9, 3);
                Assert.That(hud.CardVisible, Is.True);
                Assert.That(hud.CardTitleText, Is.EqualTo("True Size Pearl Puffer"));
                Assert.That(hud.CardPointsText, Is.EqualTo("Size 1 + Rarity 3 = 4 pts"));

                answered = -2f;
                hud.BeginCheck(check, Color.cyan, angle => answered = angle);
                yield return Seconds(1.2f);
                Assert.That(hud.State, Is.EqualTo(FishingHUD.WheelState.Sweeping), "The needle goes round twice before the fish escapes.");
                yield return Seconds(.9f);
                Assert.That(float.IsNaN(answered), Is.True, "Letting the needle run out answers a miss.");
                Assert.That(hud.VerdictText, Is.EqualTo("MISSED"));
            }
            finally { Object.Destroy(hud.gameObject); }
        }
    }
}
#endif
