using System;
using TMPro;
using TowerOfBabel.Interface;
using UnityEngine;
using UnityEngine.UI;

namespace TowerOfBabel.Fishing
{
    /// <summary>
    /// The local player's fishing screen: the "waiting for a bite" hint, the skill-check wheel (a ring placed somewhere
    /// on screen with a regular arc and a smaller perfect arc at its leading edge, swept by a needle) and the catch
    /// card. Built at runtime, but from the shared Frutiger Aero kit: the FrostedGlass and PearlGlass materials with
    /// <see cref="AeroGlassGeometry"/>, the Frutiger faces, the interface's Ink/Azure text colours, the floating
    /// caption material, the small Fishing icon and the panel reveal/float timings, so it matches the interaction
    /// popup, the XP bar and the menus. The cast prompt itself is the shared interaction popup
    /// (<see cref="PlayerFishing.ShowCastPrompt"/>). <see cref="PlayerFishing"/> drives it.
    /// </summary>
    public sealed class FishingHUD : MonoBehaviour
    {
        public enum WheelState { Hidden, Warning, Sweeping, Answered, Closing }
        public enum HintTone { Normal, Warning }

        public const float WheelSize = 240f;
        /// <summary>Seconds the catch card stays up.</summary>
        public const float CardLife = 8f;
        /// <summary>The catch card: a compact glass plate hanging from the top centre of the screen.</summary>
        public static readonly Vector2 CardSize = new(430f, 140f);
        public const float CardTop = -28f;
        /// <summary>Corner radius of the card, as on the 560 x 140 interaction popup.</summary>
        public const float CardRadius = 22f;
        public const float HintHeight = 46f;
        /// <summary>The hint hangs from the top centre like the catch card, out of the way of the player and the line.</summary>
        public const float HintTop = -28f;

        // The interface's own palette (InteractionUI prefab and SettingsMenuUI).
        public static readonly Color Ink = new(.035f, .22f, .34f, 1f);
        public static readonly Color Soft = new(.14f, .37f, .47f, 1f);
        public static readonly Color Azure = new(.06f, .58f, .91f, 1f);
        /// <summary>The XP bar's level-up caption green: the perfect arc and the PERFECT verdict.</summary>
        public static readonly Color Meadow = new(.81f, 1f, .62f, 1f);
        public static readonly Color MeadowArc = new(.36f, .86f, .42f, 1f);
        /// <summary>Soft coral for a miss over the world, and its darker ink on glass.</summary>
        public static readonly Color Coral = new(1f, .71f, .66f, 1f);
        public static readonly Color CoralInk = new(.72f, .27f, .22f, 1f);
        private static readonly Color Track = new(.80f, .93f, 1f, .95f);

        private static Sprite ringSprite, bandSprite, glowSprite, cardSprite, capsuleSprite, discSprite;

        private RectTransform canvasRect, wheel, wheelBody, needle, card, hint, orb;
        private Image track, regular, perfect, glow, flash, cardIcon, hintBack;
        private TextMeshProUGUI centre, verdict, hintText, cardTitle, cardDetail, cardPoints, cardTotals, cardBadge;
        private CanvasGroup wheelGroup, cardGroup, hintGroup;
        private AudioSource audioSource;
        private TMP_FontAsset font, boldFont;
        private Material glassMaterial, pearlMaterial, captionMaterial;
        private Sprite fishIcon;
        private FishingSkillCheck check;
        private float checkStartedAt, stateAt, cardAt, hintAt, shake, answeredAngle;
        private int lastTick = -1;
        private Color tint = Color.white;
        private Action<float> answer;

        public WheelState State { get; private set; }
        public bool CardVisible => card != null && card.gameObject.activeSelf;
        public bool HintVisible => hint != null && hint.gameObject.activeSelf;
        public FishingSkillCheck Check => check;
        public RectTransform Card => card;
        public RectTransform Hint => hint;
        public RectTransform Wheel => wheel;
        public string VerdictText => verdict != null ? verdict.text : string.Empty;
        public string HintText => hintText != null ? hintText.text : string.Empty;
        public Color HintColor => hintText != null ? hintText.color : Color.clear;
        public string CardTitleText => cardTitle != null ? cardTitle.text : string.Empty;
        public string CardPointsText => cardPoints != null ? cardPoints.text : string.Empty;
        public string CardBadgeText => cardBadge != null ? cardBadge.text : string.Empty;
        public Sprite CardIcon => cardIcon != null ? cardIcon.sprite : null;

        /// <summary>
        /// Creates the HUD. With <paramref name="deferBuild"/> only the canvas exists until <see cref="BuildStep"/> has
        /// built the wheel, the hint and the card one per call (prewarming over frames); anything shown earlier finishes
        /// the build at once.
        /// </summary>
        public static FishingHUD Create(TMP_FontAsset regularFont = null, TMP_FontAsset bold = null, bool deferBuild = false)
        {
            var go = new GameObject("FishingHUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            var hud = go.AddComponent<FishingHUD>();
            FishingAssets assets = FishingAssets.Load();
            hud.font = regularFont != null ? regularFont : assets != null ? assets.Font : null;
            hud.boldFont = bold != null ? bold : assets != null && assets.BoldFont != null ? assets.BoldFont : hud.font;
            if (assets != null)
            {
                hud.glassMaterial = assets.Glass;
                hud.pearlMaterial = assets.PearlGlass;
                hud.captionMaterial = assets.Caption;
                hud.fishIcon = assets.Icon;
            }
            hud.canvasRect = (RectTransform)hud.transform;
            hud.audioSource = go.AddComponent<AudioSource>();
            hud.audioSource.playOnAwake = false;
            hud.audioSource.spatialBlend = 0f;
            if (!deferBuild) hud.EnsureBuilt();
            return hud;
        }

        private int built;
        public bool Built => built >= 3;

        /// <summary>Builds the next part (wheel, hint, card); true once everything is built.</summary>
        public bool BuildStep()
        {
            switch (built)
            {
                case 0: BuildWheel(); break;
                case 1: BuildHint(); break;
                case 2: BuildCard(); break;
            }
            built = Mathf.Min(built + 1, 3);
            return Built;
        }

        private void EnsureBuilt()
        {
            while (!BuildStep()) { }
        }

        private void BuildWheel()
        {
            wheel = Rect("SkillCheck", canvasRect, new Vector2(WheelSize, WheelSize));
            wheelGroup = wheel.gameObject.AddComponent<CanvasGroup>();
            wheelGroup.blocksRaycasts = wheelGroup.interactable = false;
            wheelBody = Rect("Body", wheel, new Vector2(WheelSize, WheelSize));
            glow = NewImage("Glow", wheelBody, GlowSprite, new Color(1f, 1f, 1f, .3f), WheelSize * 1.4f);
            // A round FrostedGlass plate, like every other panel, instead of a dark disc.
            Glass("Plate", wheelBody, glassMaterial, WheelSize * .5f, new Vector2(WheelSize, WheelSize));
            track = NewImage("Track", wheelBody, RingSprite, Track, WheelSize);
            regular = NewImage("Regular", wheelBody, BandSprite, Azure, WheelSize);
            Radial(regular);
            // Both arcs lie exactly on the track: the perfect one over the regular one's leading edge.
            perfect = NewImage("Perfect", wheelBody, BandSprite, MeadowArc, WheelSize);
            Radial(perfect);
            needle = Rect("Needle", wheelBody, new Vector2(WheelSize, WheelSize));
            // A rounded capsule from the key orb out across the track, with a round knob where it crosses the arcs.
            Image stem = NewImage("Stem", needle, CapsuleSprite, Ink, 0f);
            stem.type = Image.Type.Sliced;
            stem.pixelsPerUnitMultiplier = 32f / NeedleWidth; // caps exactly as round as the bar is wide
            stem.rectTransform.sizeDelta = new Vector2(NeedleWidth, NeedleReach - 30f);
            stem.rectTransform.anchoredPosition = new Vector2(0f, 30f + (NeedleReach - 30f) * .5f);
            Image knob = NewImage("Knob", needle, DiscSprite, Ink, 16f);
            knob.rectTransform.anchoredPosition = new Vector2(0f, WheelSize * TrackMiddle);
            Image shine = NewImage("Shine", knob.rectTransform, DiscSprite, new Color(1f, 1f, 1f, .75f), 6f);
            shine.rectTransform.anchoredPosition = new Vector2(-2f, 2f);
            // The key sits on a pearl orb, like the action well of the interaction popup.
            orb = Glass("KeyOrb", wheelBody, pearlMaterial, 41f, new Vector2(82f, 82f)).rectTransform;
            centre = Text("Key", wheelBody, 42, true, Ink);
            centre.rectTransform.sizeDelta = new Vector2(82f, 82f);
            verdict = Text("Verdict", wheel, 40, true, Color.white);
            if (captionMaterial != null) verdict.fontSharedMaterial = captionMaterial;
            verdict.rectTransform.anchoredPosition = new Vector2(0f, -WheelSize * .72f);
            verdict.rectTransform.sizeDelta = new Vector2(520f, 70f);
            flash = NewImage("Flash", wheelBody, GlowSprite, new Color(1f, 1f, 1f, 0f), WheelSize * 1.7f);
            wheel.gameObject.SetActive(false);
        }

        private void BuildHint()
        {
            // A small glass pill under the crosshair.
            hint = Rect("Hint", canvasRect, new Vector2(520f, HintHeight));
            hint.anchorMin = hint.anchorMax = hint.pivot = new Vector2(.5f, 1f);
            hint.anchoredPosition = new Vector2(0f, HintTop);
            hintGroup = hint.gameObject.AddComponent<CanvasGroup>();
            hintGroup.blocksRaycasts = hintGroup.interactable = false;
            hintBack = Glass("Glass", hint, glassMaterial, HintHeight * .5f, Vector2.zero);
            Stretch(hintBack.rectTransform);
            hintText = Text("Text", hint, 18, true, Ink);
            Stretch(hintText.rectTransform);
            hint.gameObject.SetActive(false);
        }

        private void BuildCard()
        {
            // Catch card, top centre, clear of the avatar and the fish it holds up. Laid out like the interaction
            // popup: a pearl icon well on the left, text left-aligned beside it.
            card = Rect("CatchCard", canvasRect, CardSize);
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(.5f, 1f);
            card.anchoredPosition = new Vector2(0f, CardTop);
            cardGroup = card.gameObject.AddComponent<CanvasGroup>();
            cardGroup.blocksRaycasts = cardGroup.interactable = false;
            Image back = Glass("Glass", card, glassMaterial, CardRadius, Vector2.zero);
            Stretch(back.rectTransform);

            Image well = Glass("IconWell", card, pearlMaterial, 100f, new Vector2(64f, 64f));
            TopLeft(well.rectTransform, new Vector2(22f, -38f), new Vector2(64f, 64f));
            cardIcon = NewImage("Icon", well.rectTransform, fishIcon, Color.white, 48f);
            cardIcon.preserveAspect = true;

            const float x = 104f, width = 430f - 104f - 22f;
            cardBadge = Text("Badge", card, 13, true, Azure);
            TopLeft(cardBadge.rectTransform, new Vector2(x, -16f), new Vector2(width, 18f));
            cardTotals = Text("Totals", card, 13, false, Soft);
            TopLeft(cardTotals.rectTransform, new Vector2(x, -16f), new Vector2(width, 18f));
            cardTotals.alignment = TextAlignmentOptions.Right;
            cardTitle = Text("Title", card, 24, true, Ink);
            TopLeft(cardTitle.rectTransform, new Vector2(x, -36f), new Vector2(width, 32f));
            cardDetail = Text("Detail", card, 15, false, Soft);
            TopLeft(cardDetail.rectTransform, new Vector2(x, -70f), new Vector2(width, 22f));
            cardPoints = Text("Points", card, 16, true, Azure);
            TopLeft(cardPoints.rectTransform, new Vector2(x, -96f), new Vector2(width, 24f));
            foreach (TMP_Text text in new TMP_Text[] { cardBadge, cardTitle, cardDetail, cardPoints, cardTotals })
            {
                if (text != cardTotals && text != cardBadge) text.alignment = TextAlignmentOptions.Left;
                text.enableAutoSizing = true;
                text.fontSizeMax = text.fontSize;
                text.fontSizeMin = text.fontSize * .7f;
            }
            cardBadge.alignment = TextAlignmentOptions.Left;
            card.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ hint

        public void ShowHint(string text, HintTone tone = HintTone.Normal)
        {
            EnsureBuilt();
            // The hint takes the top of the screen; a card from the last catch makes way for the new cast.
            HideCard();
            if (!hint.gameObject.activeSelf)
            {
                hint.gameObject.SetActive(true);
                hintGroup.alpha = 0f;
                hintAt = Now;
            }
            hintText.text = text;
            hintText.color = tone == HintTone.Warning ? CoralInk : Ink;
            // The pill hugs its text.
            float width = Mathf.Clamp(hintText.GetPreferredValues(text, 2000f, HintHeight).x + 56f, 200f, 900f);
            hint.sizeDelta = new Vector2(width, HintHeight);
        }

        public void HideHint()
        {
            if (hint != null) hint.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ skill check

        /// <summary>Shows the wheel; <paramref name="onAnswer"/> gets the needle's travel at the press (NaN if it ran out).</summary>
        public void BeginCheck(FishingSkillCheck skillCheck, Color rarityTint, Action<float> onAnswer)
        {
            EnsureBuilt();
            check = skillCheck;
            answer = onAnswer;
            tint = rarityTint;
            checkStartedAt = Now;
            lastTick = -1;
            HideHint();
            Vector2 size = canvasRect.rect.size;
            wheel.anchorMin = wheel.anchorMax = Vector2.zero;
            wheel.anchoredPosition = new Vector2(skillCheck.ScreenPosition.x * size.x, skillCheck.ScreenPosition.y * size.y);
            regular.fillAmount = skillCheck.RegularWidth / 360f;
            regular.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -skillCheck.ZoneStart);
            // Azure arc, nudged toward the fish's rarity so a rare bite reads differently.
            regular.color = Color.Lerp(Azure, rarityTint, .25f);
            perfect.fillAmount = skillCheck.PerfectWidth / 360f;
            perfect.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -skillCheck.ZoneStart);
            glow.color = new Color(rarityTint.r, rarityTint.g, rarityTint.b, .3f);
            // The needle waits at its (random) start through the warning, so the player can read the gap.
            needle.localRotation = Quaternion.Euler(0f, 0f, -skillCheck.NeedleStart);
            needle.gameObject.SetActive(true);
            centre.text = "!";
            centre.color = Azure;
            verdict.text = string.Empty;
            verdict.rectTransform.localScale = Vector3.one;
            flash.color = new Color(1f, 1f, 1f, 0f);
            wheel.gameObject.SetActive(true);
            SetState(WheelState.Warning);
            shake = 1f;
            Sound(FishingSound.Bite, .55f, 1.2f);
        }

        /// <summary>The press: freezes the needle where it is and reports its angle.</summary>
        public bool Press()
        {
            if (State is not (WheelState.Warning or WheelState.Sweeping)) return false;
            float angle = State == WheelState.Warning ? 0f : NeedleAngleNow();
            Answer(angle);
            return true;
        }

        public float NeedleAngleNow() => FishingRules.NeedleAngle(check, Now - checkStartedAt - check.WarningDuration);

        // Outside Play Mode the review tools drive the HUD with their own clock (see SampleEditor).
        private float editorClock = 1000f;
        private float Now => Application.isPlaying ? Time.unscaledTime : editorClock;
        private const float FrameDelta = 1f / 60f;
        private float Delta => Application.isPlaying ? Time.unscaledDeltaTime : FrameDelta;

        /// <summary>Advances the HUD's animation by <paramref name="seconds"/> outside Play Mode (review tools and tests).</summary>
        public void SampleEditor(float seconds)
        {
            if (Application.isPlaying) return;
            for (float t = 0f; t < seconds - 1e-4f; t += FrameDelta)
            {
                editorClock += FrameDelta;
                Tick(editorClock);
            }
        }

        private void Answer(float angle)
        {
            answeredAngle = angle;
            FishingHit predicted = float.IsNaN(angle) ? FishingHit.Miss : FishingRules.Evaluate(check, angle);
            ShowVerdict(predicted, provisional: true);
            SetState(WheelState.Answered);
            Action<float> callback = answer;
            answer = null;
            callback?.Invoke(angle);
        }

        /// <summary>Shows the server's verdict (it can differ from the local guess) and closes the wheel shortly.</summary>
        public void ShowVerdict(FishingHit hit, bool provisional = false)
        {
            EnsureBuilt();
            (string text, Color caption, Color onGlass) = hit switch
            {
                FishingHit.Perfect => ("PERFECT!", Meadow, new Color(.16f, .55f, .2f)),
                FishingHit.Regular => ("GOOD!", Color.white, Azure),
                _ => ("MISSED", Coral, CoralInk)
            };
            verdict.text = text;
            verdict.color = caption;
            centre.text = hit == FishingHit.Miss ? "X" : hit == FishingHit.Perfect ? "x2" : "x1";
            centre.color = onGlass;
            Color burst = hit == FishingHit.Perfect ? Meadow : hit == FishingHit.Regular ? Color.white : Coral;
            flash.color = new Color(burst.r, burst.g, burst.b, hit == FishingHit.Miss ? .2f : .65f);
            if (!provisional) return;
            shake = hit == FishingHit.Miss ? 1f : .4f;
            Sound(hit switch { FishingHit.Perfect => FishingSound.Perfect, FishingHit.Regular => FishingSound.Good, _ => FishingSound.Miss }, .8f);
        }

        public void CloseWheel()
        {
            if (State == WheelState.Hidden || State == WheelState.Closing) return;
            SetState(WheelState.Closing);
        }

        private void SetState(WheelState state)
        {
            State = state;
            stateAt = Now;
        }

        // ------------------------------------------------------------------ catch card

        public void ShowCatch(FishCatch[] fish, FishingHit hit, int points, int totalPoints, int totalFish)
        {
            EnsureBuilt();
            string totals = totalFish > 0 ? $"Today: {totalFish} fish  |  {totalPoints} pts" : string.Empty;
            if (fish == null || fish.Length == 0)
            {
                cardBadge.text = "THE LINE WENT SLACK";
                cardBadge.color = CoralInk;
                cardTitle.text = "It got away...";
                cardDetail.text = "Press E as the needle crosses the arc";
                cardPoints.text = string.Empty;
                cardIcon.color = new Color(1f, 1f, 1f, .4f);
            }
            else
            {
                FishCatch first = fish[0];
                FishSpeciesInfo info = FishingRules.Info(first.Species);
                Color rarity = FishingRules.RarityColor(first.Rarity);
                cardBadge.text = FishingRules.RarityName(first.Rarity).ToUpperInvariant() + (hit == FishingHit.Perfect ? "  |  PERFECT x2" : string.Empty);
                // Rarity hues are bright; pull them toward the interface ink so they read on white glass.
                cardBadge.color = Color.Lerp(rarity, Ink, .4f);
                cardTitle.text = fish.Length > 1 ? $"2 x {info.Name}" : $"{first.SizeLabel} {info.Name}";
                cardDetail.text = Detail(fish);
                cardPoints.text = PointsLine(fish, points);
                cardIcon.color = Color.white;
                if (Application.isPlaying) AeroUIAudio.Play(AeroUICue.Success);
            }
            cardTotals.text = totals;
            card.gameObject.SetActive(true);
            cardAt = Now;
            cardGroup.alpha = 0f;
        }

        public void HideCard()
        {
            if (card != null) card.gameObject.SetActive(false);
        }

        /// <summary>"Size 4 + Rarity 2 = 6 pts", one term pair per fish.</summary>
        public static string PointsLine(FishCatch[] fish, int points)
        {
            if (fish == null || fish.Length == 0) return string.Empty;
            if (fish.Length == 1) return $"Size {fish[0].SizePoints} + Rarity {fish[0].RarityPoints} = {points} pts";
            var parts = new string[fish.Length];
            for (int i = 0; i < fish.Length; i++) parts[i] = $"({fish[i].SizePoints}+{fish[i].RarityPoints})";
            return string.Join(" + ", parts) + $" = {points} pts";
        }

        private static string Detail(FishCatch[] fish)
        {
            var parts = new string[fish.Length];
            for (int i = 0; i < fish.Length; i++) parts[i] = $"{fish[i].SizeLabel} {FishingPresenter.FormatLength(fish[i].Length)}";
            return string.Join("  |  ", parts);
        }

        // ------------------------------------------------------------------ frame

        private void Update() => Tick(Now);

        private void Tick(float now)
        {
            UpdateHint(now);
            UpdateWheel(now);
            UpdateCard(now);
        }

        /// <summary>The interface's panel reveal (cubic ease, 10-unit rise, .985 scale) plus the popup float.</summary>
        private static void Reveal(RectTransform rect, CanvasGroup group, Vector2 rest, float age, float alpha)
        {
            float eased = 1f - Mathf.Pow(1f - Mathf.Clamp01(age / .24f), 3f);
            group.alpha = eased * alpha;
            float t = age;
            rect.anchoredPosition = rest + Vector2.down * (10f * (1f - eased)) + new Vector2(Mathf.Sin(t * .85f) * 1.1f, Mathf.Sin(t * 1.35f) * 4f);
            rect.localScale = Vector3.one * Mathf.Lerp(.985f, 1f, eased);
        }

        private void UpdateHint(float now)
        {
            if (hint == null || !hint.gameObject.activeSelf) return;
            Reveal(hint, hintGroup, new Vector2(0f, HintTop), now - hintAt, 1f);
        }

        private void UpdateWheel(float now)
        {
            if (wheel == null || State == WheelState.Hidden) return;
            float inState = now - stateAt;
            // A short damped sway, not a random jitter: outlines stay steady.
            shake = Mathf.MoveTowards(shake, 0f, Delta * 3f);
            wheelBody.anchoredPosition = new Vector2(Mathf.Sin(now * 38f) * shake * shake * 7f, 0f);
            float flashAlpha = Mathf.MoveTowards(flash.color.a, 0f, Delta * 2f);
            flash.color = new Color(flash.color.r, flash.color.g, flash.color.b, flashAlpha);
            switch (State)
            {
                case WheelState.Warning:
                {
                    // Reveal like a panel, the "!" breathing on its orb, then the needle starts.
                    float eased = 1f - Mathf.Pow(1f - Mathf.Clamp01(inState / .24f), 3f);
                    wheelBody.localScale = Vector3.one * Mathf.Lerp(.9f, 1f, eased);
                    wheelGroup.alpha = eased;
                    float pulse = 1f + .12f * Mathf.Abs(Mathf.Sin(inState * 12f));
                    centre.rectTransform.localScale = orb.localScale = Vector3.one * pulse;
                    if (now - checkStartedAt >= check.WarningDuration)
                    {
                        centre.text = "E";
                        centre.color = Ink;
                        centre.rectTransform.localScale = orb.localScale = Vector3.one;
                        SetState(WheelState.Sweeping);
                    }
                    break;
                }
                case WheelState.Sweeping:
                {
                    wheelGroup.alpha = 1f;
                    float angle = NeedleAngleNow();
                    needle.localRotation = Quaternion.Euler(0f, 0f, -FishingRules.WheelAngle(check, Mathf.Min(angle, FishingRules.MaxTravel)));
                    int tick = Mathf.FloorToInt(angle / 45f);
                    if (tick != lastTick && tick < 8 * FishingRules.Spins) { lastTick = tick; Sound(FishingSound.Tick, .35f, 1f + tick * .03f); }
                    bool inZone = FishingRules.Evaluate(check, angle) != FishingHit.Miss;
                    float swell = inZone ? 1.03f : 1f;
                    wheelBody.localScale = Vector3.one * Mathf.Lerp(wheelBody.localScale.x, swell, .3f);
                    glow.color = new Color(tint.r, tint.g, tint.b, inZone ? .6f : .3f);
                    if (angle >= FishingRules.MaxTravel) Answer(float.NaN);
                    break;
                }
                case WheelState.Answered:
                {
                    if (!float.IsNaN(answeredAngle)) needle.localRotation = Quaternion.Euler(0f, 0f, -FishingRules.WheelAngle(check, answeredAngle));
                    // A soft press/release ripple on the orb, like the interface's click feedback.
                    float ripple = 1f + .12f * Mathf.Exp(-inState * 7f) * Mathf.Cos(inState * 22f);
                    orb.localScale = centre.rectTransform.localScale = Vector3.one * ripple;
                    wheelBody.localScale = Vector3.one * Mathf.Lerp(wheelBody.localScale.x, 1f, .3f);
                    float rise = 1f - Mathf.Pow(1f - Mathf.Clamp01(inState / .24f), 3f);
                    verdict.alpha = rise;
                    verdict.rectTransform.anchoredPosition = new Vector2(0f, -WheelSize * .72f + 12f * rise);
                    if (inState > 1.6f) CloseWheel();
                    break;
                }
                case WheelState.Closing:
                {
                    float t = Mathf.Clamp01(inState / .14f);
                    wheelGroup.alpha = 1f - t;
                    wheelBody.localScale = Vector3.one * Mathf.Lerp(1f, .985f, t);
                    if (t >= 1f) { wheel.gameObject.SetActive(false); State = WheelState.Hidden; }
                    break;
                }
            }
        }

        private void UpdateCard(float now)
        {
            if (card == null || !card.gameObject.activeSelf) return;
            float age = now - cardAt;
            float fade = Mathf.Clamp01((CardLife - age) / .4f);
            Reveal(card, cardGroup, new Vector2(0f, CardTop), age, fade);
            if (age >= CardLife) card.gameObject.SetActive(false);
        }

        public void HideAll()
        {
            HideHint();
            if (wheel != null) wheel.gameObject.SetActive(false);
            State = WheelState.Hidden;
            answer = null;
        }

        private void Sound(FishingSound sound, float volume, float pitch = 1f)
        {
            if (audioSource == null || !Application.isPlaying) return;
            audioSource.pitch = pitch;
            audioSource.PlayOneShot(FishingAudio.Clip(sound), volume * TowerOfBabel.Rendering.AeroAudio.Ui);
        }

        // ------------------------------------------------------------------ building blocks

        private static RectTransform Rect(string name, Transform parent, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = size;
            return rect;
        }

        private static Image NewImage(string name, Transform parent, Sprite sprite, Color color, float size)
        {
            RectTransform rect = Rect(name, parent, new Vector2(size, size));
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>
        /// A panel of the shared Aero glass: the material plus <see cref="AeroGlassGeometry"/> for the rounded shape,
        /// fixed border and travelling border light (as SettingsMenuUI.Panel). Without the kit it falls back to a
        /// pale rounded plate.
        /// </summary>
        private static Image Glass(string name, Transform parent, Material material, float radius, Vector2 size)
        {
            RectTransform rect = Rect(name, parent, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            if (material != null)
            {
                image.material = material;
                image.color = Color.white;
                rect.gameObject.AddComponent<AeroGlassGeometry>().CornerRadius = radius;
            }
            else
            {
                image.sprite = CardSprite;
                image.type = Image.Type.Sliced;
                image.color = new Color(.78f, .92f, .98f, .96f);
            }
            return image;
        }

        private static void Radial(Image image)
        {
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Radial360;
            image.fillOrigin = (int)Image.Origin360.Top;
            image.fillClockwise = true;
        }

        private TextMeshProUGUI Text(string name, Transform parent, float size, bool bold, Color color)
        {
            RectTransform rect = Rect(name, parent, new Vector2(200f, 60f));
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            TMP_FontAsset chosen = bold ? boldFont : font;
            if (chosen != null) text.font = chosen;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
            return text;
        }

        private static void TopLeft(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        // ------------------------------------------------------------------ procedural sprites

        /// <summary>Bakes the wheel sprites one per step (a few ms each), for prewarming over frames.</summary>
        public static System.Collections.Generic.IEnumerable<Sprite> PrewarmSprites()
        {
            yield return RingSprite;
            yield return BandSprite;
            yield return GlowSprite;
            yield return DiscSprite;
            yield return CapsuleSprite;
            yield return CardSprite;
        }

        // The track and both arcs share one band inside the round glass plate's rim (radius .5 of the wheel).
        public const float TrackInner = .385f, TrackOuter = .445f, TrackMiddle = (TrackInner + TrackOuter) * .5f;
        private const float NeedleWidth = 8f;
        /// <summary>How far (UI units) the needle reaches from the centre: just past the track's outer edge.</summary>
        private const float NeedleReach = WheelSize * (TrackOuter + .01f);
        private static Sprite RingSprite => ringSprite ??= Bake("FishingRing", 256, (r, _) => Band(r, TrackInner, TrackOuter) * .55f + Band(r, TrackOuter - .01f, TrackOuter) * .45f);
        private static Sprite BandSprite => bandSprite ??= Bake("FishingBand", 256, (r, _) => Band(r, TrackInner, TrackOuter) * (.82f + .18f * Mathf.Clamp01((r - TrackInner) / (TrackOuter - TrackInner))));
        private static Sprite DiscSprite => discSprite ??= Bake("FishingDisc", 64, (r, _) => Band(r, -1f, .48f));

        /// <summary>A round-ended bar, nine-sliced so the needle keeps round caps at any length.</summary>
        private static Sprite CapsuleSprite
        {
            get
            {
                if (capsuleSprite != null) return capsuleSprite;
                const int width = 32, height = 64;
                const float radius = width * .5f;
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "FishingCapsule", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                var pixels = new Color[width * height];
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float px = x + .5f, py = Mathf.Clamp(y + .5f, radius, height - radius);
                    float d = Vector2.Distance(new Vector2(px, y + .5f), new Vector2(radius, py));
                    pixels[y * width + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(radius - d));
                }
                texture.SetPixels(pixels);
                texture.Apply(false, true);
                capsuleSprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect,
                    new Vector4(0f, radius, 0f, radius));
                return capsuleSprite;
            }
        }
        private static Sprite GlowSprite => glowSprite ??= Bake("FishingGlow", 128, (r, _) => Mathf.Pow(Mathf.Clamp01(1f - r / .5f), 2.2f));

        /// <summary>A pale rounded plate, only used when the shared glass material is missing.</summary>
        private static Sprite CardSprite
        {
            get
            {
                if (cardSprite != null) return cardSprite;
                const int size = 64, radius = 22;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "FishingCard", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                var pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x + .5f - size * .5f) - (size * .5f - radius));
                    float dy = Mathf.Max(0f, Mathf.Abs(y + .5f - size * .5f) - (size * .5f - radius));
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(radius - d));
                }
                texture.SetPixels(pixels);
                texture.Apply(false, true);
                cardSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect,
                    new Vector4(radius + 2, radius + 2, radius + 2, radius + 2));
                return cardSprite;
            }
        }

        private static float Band(float r, float inner, float outer)
        {
            const float soft = .006f;
            return Mathf.Clamp01((r - inner) / soft + .5f) * Mathf.Clamp01((outer - r) / soft + .5f);
        }

        private static Sprite Bake(string name, int size, Func<float, float, float> alpha)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + .5f) / size - .5f, v = (y + .5f) / size - .5f;
                pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha(Mathf.Sqrt(u * u + v * v), Mathf.Atan2(v, u))));
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
        }
    }
}
