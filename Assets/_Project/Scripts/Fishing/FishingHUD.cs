using System;
using TMPro;
using TowerOfBabel.Interface;
using UnityEngine;
using UnityEngine.UI;

namespace TowerOfBabel.Fishing
{
    /// <summary>
    /// The local player's fishing screen: the "waiting for a bite" hint, the reel (a vertical glass track where the
    /// fish darts up and down while the player holds E to lift the green catch bar over it, with the catch meter
    /// beside it) and the catch card. Built at runtime, but from the shared Frutiger Aero kit: the FrostedGlass and PearlGlass materials with
    /// <see cref="AeroGlassGeometry"/>, the Frutiger faces, the interface's Ink/Azure text colours, the floating
    /// caption material, the small Fishing icon and the panel reveal/float timings, so it matches the interaction
    /// popup, the XP bar and the menus. The cast prompt itself is the shared interaction popup
    /// (<see cref="PlayerFishing.ShowCastPrompt"/>). <see cref="PlayerFishing"/> drives it.
    /// </summary>
    public sealed class FishingHUD : MonoBehaviour
    {
        public enum ReelPhase { Hidden, Warning, Reeling, Answered, Closing }
        public enum HintTone { Normal, Warning }

        /// <summary>The reel panel and its track, in reference-resolution units.</summary>
        public static readonly Vector2 ReelSize = new(132f, 440f);
        public const float TrackHeight = 360f, TrackWidth = 52f, MeterWidth = 14f;
        /// <summary>Seconds the catch card stays up.</summary>
        public const float CardLife = 8f;
        /// <summary>The catch card: a compact glass plate hanging from the top centre of the screen.</summary>
        public static readonly Vector2 CardSize = new(430f, 140f);
        public const float CardTop = -150f;
        /// <summary>Corner radius of the card, as on the 560 x 140 interaction popup.</summary>
        public const float CardRadius = 22f;
        public const float HintHeight = 46f;
        /// <summary>The hint hangs from the top centre like the catch card, out of the way of the player and the line.</summary>
        public const float HintTop = -150f;

        // The interface's own palette (InteractionUI prefab and SettingsMenuUI).
        public static readonly Color Ink = new(.035f, .22f, .34f, 1f);
        public static readonly Color Soft = new(.14f, .37f, .47f, 1f);
        public static readonly Color Azure = new(.06f, .58f, .91f, 1f);
        /// <summary>The XP bar's level-up caption green: the catch bar and the PERFECT verdict.</summary>
        public static readonly Color Meadow = new(.81f, 1f, .62f, 1f);
        public static readonly Color MeadowArc = new(.36f, .86f, .42f, 1f);
        /// <summary>Soft coral for a miss over the world, and its darker ink on glass.</summary>
        public static readonly Color Coral = new(1f, .71f, .66f, 1f);
        public static readonly Color CoralInk = new(.72f, .27f, .22f, 1f);
        private static readonly Color Track = new(.80f, .93f, 1f, .95f);

        private static Sprite glowSprite, cardSprite, capsuleSprite, discSprite;

        private RectTransform canvasRect, reelRect, reelBody, bar, fish, card, hint, orb;
        private Image track, barImage, meterFill, fishImage, glow, flash, cardIcon, hintBack;
        private TextMeshProUGUI centre, verdict, hintText, cardTitle, cardDetail, cardPoints, cardTotals, cardBadge;
        private CanvasGroup reelGroup, cardGroup, hintGroup;
        private AudioSource audioSource;
        private TMP_FontAsset font, boldFont;
        private Material glassMaterial, pearlMaterial, captionMaterial;
        private Sprite fishIcon;
        private FishingReel reel;
        private FishingReelState sim;
        private float reelStartedAt, stateAt, cardAt, hintAt, shake, lastStepAt;
        private bool wasInside;
        private Color tint = Color.white;
        private Func<bool> holding;
        private Action<bool, bool> answer;

        public ReelPhase State { get; private set; }
        public bool CardVisible => card != null && card.gameObject.activeSelf;
        public bool HintVisible => hint != null && hint.gameObject.activeSelf;
        public FishingReel Reel => reel;
        /// <summary>The reel as the client simulates it: bar, meter and whether the fish ever slipped.</summary>
        public FishingReelState Simulation => sim;
        public float FishPositionNow => FishingRules.FishPosition(reel, sim.Elapsed);
        public RectTransform Card => card;
        public RectTransform Hint => hint;
        public RectTransform ReelPanel => reelRect;
        public RectTransform Bar => bar;
        public RectTransform FishMarker => fish;
        public string VerdictText => verdict != null ? verdict.text : string.Empty;
        public string HintText => hintText != null ? hintText.text : string.Empty;
        public Color HintColor => hintText != null ? hintText.color : Color.clear;
        public string CardTitleText => cardTitle != null ? cardTitle.text : string.Empty;
        public string CardPointsText => cardPoints != null ? cardPoints.text : string.Empty;
        public string CardBadgeText => cardBadge != null ? cardBadge.text : string.Empty;
        public Sprite CardIcon => cardIcon != null ? cardIcon.sprite : null;

        /// <summary>
        /// Creates the HUD. With <paramref name="deferBuild"/> only the canvas exists until <see cref="BuildStep"/> has
        /// built the reel, the hint and the card one per call (prewarming over frames); anything shown earlier finishes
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

        /// <summary>Builds the next part (reel, hint, card); true once everything is built.</summary>
        public bool BuildStep()
        {
            switch (built)
            {
                case 0: BuildReel(); break;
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

        private void BuildReel()
        {
            reelRect = Rect("Reel", canvasRect, ReelSize);
            reelGroup = reelRect.gameObject.AddComponent<CanvasGroup>();
            reelGroup.blocksRaycasts = reelGroup.interactable = false;
            reelBody = Rect("Body", reelRect, ReelSize);
            glow = NewImage("Glow", reelBody, GlowSprite, new Color(1f, 1f, 1f, .3f), ReelSize.y * 1.1f);
            glow.rectTransform.sizeDelta = new Vector2(ReelSize.x * 2.2f, ReelSize.y * 1.25f);
            // A tall FrostedGlass plate like every other panel.
            Glass("Plate", reelBody, glassMaterial, 30f, ReelSize);
            // The water track the fish swims in.
            track = NewImage("Track", reelBody, CapsuleSprite, Track, 0f);
            track.type = Image.Type.Sliced;
            track.pixelsPerUnitMultiplier = 32f / TrackWidth;
            track.rectTransform.sizeDelta = new Vector2(TrackWidth, TrackHeight);
            track.rectTransform.anchoredPosition = new Vector2(TrackX, TrackY);
            // The green catch bar the player lifts.
            barImage = NewImage("CatchBar", track.rectTransform, CapsuleSprite, new Color(MeadowArc.r, MeadowArc.g, MeadowArc.b, .9f), 0f);
            barImage.type = Image.Type.Sliced;
            barImage.pixelsPerUnitMultiplier = 32f / (TrackWidth - 8f);
            bar = barImage.rectTransform;
            bar.anchorMin = bar.anchorMax = new Vector2(.5f, 0f);
            bar.pivot = new Vector2(.5f, 0f);
            // The fish: the Fishing icon tinted by its rarity.
            fishImage = NewImage("Fish", track.rectTransform, fishIcon != null ? fishIcon : DiscSprite, Color.white, 40f);
            fishImage.preserveAspect = true;
            fish = fishImage.rectTransform;
            fish.anchorMin = fish.anchorMax = new Vector2(.5f, 0f);
            // The catch meter beside the track.
            Image meterBack = NewImage("Meter", reelBody, CapsuleSprite, new Color(Track.r, Track.g, Track.b, .7f), 0f);
            meterBack.type = Image.Type.Sliced;
            meterBack.pixelsPerUnitMultiplier = 32f / MeterWidth;
            meterBack.rectTransform.sizeDelta = new Vector2(MeterWidth, TrackHeight);
            meterBack.rectTransform.anchoredPosition = new Vector2(TrackX + TrackWidth * .5f + 22f, TrackY);
            meterFill = NewImage("Fill", meterBack.rectTransform, DiscSprite, Azure, 0f);
            meterFill.sprite = null;
            meterFill.type = Image.Type.Filled;
            meterFill.fillMethod = Image.FillMethod.Vertical;
            meterFill.fillOrigin = (int)Image.OriginVertical.Bottom;
            Stretch(meterFill.rectTransform);
            meterFill.rectTransform.offsetMin = new Vector2(3f, 3f);
            meterFill.rectTransform.offsetMax = new Vector2(-3f, -3f);
            // The key sits on a pearl orb under the track, like the action well of the interaction popup.
            orb = Glass("KeyOrb", reelBody, pearlMaterial, 26f, new Vector2(52f, 52f)).rectTransform;
            orb.anchoredPosition = new Vector2(0f, -ReelSize.y * .5f + 34f);
            centre = Text("Key", reelBody, 28, true, Ink);
            centre.rectTransform.sizeDelta = new Vector2(52f, 52f);
            centre.rectTransform.anchoredPosition = orb.anchoredPosition;
            verdict = Text("Verdict", reelRect, 40, true, Color.white);
            if (captionMaterial != null) verdict.fontSharedMaterial = captionMaterial;
            verdict.rectTransform.anchoredPosition = new Vector2(0f, -ReelSize.y * .5f - 40f);
            verdict.rectTransform.sizeDelta = new Vector2(520f, 70f);
            flash = NewImage("Flash", reelBody, GlowSprite, new Color(1f, 1f, 1f, 0f), ReelSize.y * 1.2f);
            reelRect.gameObject.SetActive(false);
        }

        // Track sits left of centre so the meter fits beside it, and above the key orb.
        private const float TrackX = -12f, TrackY = 26f;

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

        // ------------------------------------------------------------------ the reel

        /// <summary>
        /// Shows the reel. While it runs <paramref name="isHolding"/> is read every frame (E or the left mouse button
        /// held lifts the bar); <paramref name="onFinished"/> gets (caught, flawless) once the meter fills or empties.
        /// </summary>
        public void BeginReel(FishingReel fishingReel, Color rarityTint, Func<bool> isHolding, Action<bool, bool> onFinished)
        {
            EnsureBuilt();
            reel = fishingReel;
            sim = FishingReelState.Start;
            holding = isHolding;
            answer = onFinished;
            tint = rarityTint;
            reelStartedAt = Now;
            HideHint();
            Vector2 size = canvasRect.rect.size;
            reelRect.anchorMin = reelRect.anchorMax = Vector2.zero;
            reelRect.anchoredPosition = new Vector2(fishingReel.ScreenPosition.x * size.x, fishingReel.ScreenPosition.y * size.y);
            bar.sizeDelta = new Vector2(TrackWidth - 8f, Mathf.Max(18f, fishingReel.BarSize * TrackHeight));
            fishImage.color = Color.Lerp(Color.white, rarityTint, .55f);
            glow.color = new Color(rarityTint.r, rarityTint.g, rarityTint.b, .3f);
            centre.text = "!";
            centre.color = Azure;
            verdict.text = string.Empty;
            verdict.rectTransform.localScale = Vector3.one;
            flash.color = new Color(1f, 1f, 1f, 0f);
            wasInside = true;
            PlaceMarkers();
            reelRect.gameObject.SetActive(true);
            SetState(ReelPhase.Warning);
            shake = 1f;
            Sound(FishingSound.Bite, .55f, 1.2f);
        }

        /// <summary>Gives up the reel at once (the line snapped): reports an escape.</summary>
        public bool Abandon()
        {
            if (State is not (ReelPhase.Warning or ReelPhase.Reeling)) return false;
            sim.Progress = 0f;
            Finish();
            return true;
        }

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

        private void Finish()
        {
            bool caught = sim.Caught;
            ShowVerdict(FishingRules.Outcome(sim), provisional: true);
            SetState(ReelPhase.Answered);
            Action<bool, bool> callback = answer;
            answer = null;
            holding = null;
            callback?.Invoke(caught, sim.Flawless);
        }

        private void PlaceMarkers()
        {
            bar.anchoredPosition = new Vector2(0f, sim.BarPosition * TrackHeight);
            fish.anchoredPosition = new Vector2(0f, FishingRules.FishPosition(reel, sim.Elapsed) * TrackHeight);
            meterFill.fillAmount = sim.Progress;
            meterFill.color = Color.Lerp(CoralInk, Color.Lerp(Azure, MeadowArc, sim.Progress), Mathf.Clamp01(sim.Progress * 3f));
        }

        /// <summary>Shows the server's verdict (it can differ from the local guess) and closes the reel shortly.</summary>
        public void ShowVerdict(FishingHit hit, bool provisional = false)
        {
            EnsureBuilt();
            (string text, Color caption, Color onGlass) = hit switch
            {
                FishingHit.Perfect => ("PERFECT!", Meadow, new Color(.16f, .55f, .2f)),
                FishingHit.Regular => ("CAUGHT!", Color.white, Azure),
                _ => ("GOT AWAY", Coral, CoralInk)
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

        public void CloseReel()
        {
            if (State == ReelPhase.Hidden || State == ReelPhase.Closing) return;
            SetState(ReelPhase.Closing);
        }

        private void SetState(ReelPhase state)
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
                cardDetail.text = "Hold E to keep the green bar on the fish";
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
            UpdateReel(now);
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

        private void UpdateReel(float now)
        {
            if (reelRect == null || State == ReelPhase.Hidden) return;
            float inState = now - stateAt;
            // A short damped sway, not a random jitter: outlines stay steady.
            shake = Mathf.MoveTowards(shake, 0f, Delta * 3f);
            reelBody.anchoredPosition = new Vector2(Mathf.Sin(now * 38f) * shake * shake * 7f, 0f);
            float flashAlpha = Mathf.MoveTowards(flash.color.a, 0f, Delta * 2f);
            flash.color = new Color(flash.color.r, flash.color.g, flash.color.b, flashAlpha);
            switch (State)
            {
                case ReelPhase.Warning:
                {
                    // Reveal like a panel, the "!" breathing on its orb, then the fish starts moving.
                    float eased = 1f - Mathf.Pow(1f - Mathf.Clamp01(inState / .24f), 3f);
                    reelBody.localScale = Vector3.one * Mathf.Lerp(.9f, 1f, eased);
                    reelGroup.alpha = eased;
                    float pulse = 1f + .12f * Mathf.Abs(Mathf.Sin(inState * 12f));
                    centre.rectTransform.localScale = orb.localScale = Vector3.one * pulse;
                    if (now - reelStartedAt >= reel.WarningDuration)
                    {
                        centre.text = "E";
                        centre.color = Ink;
                        centre.rectTransform.localScale = orb.localScale = Vector3.one;
                        lastStepAt = now;
                        SetState(ReelPhase.Reeling);
                    }
                    break;
                }
                case ReelPhase.Reeling:
                {
                    reelGroup.alpha = 1f;
                    bool held = holding != null && holding();
                    // Fixed sub-steps keep the simulation the same at any frame rate.
                    float elapsed = Mathf.Min(now - lastStepAt, .25f);
                    lastStepAt = now;
                    for (float left = elapsed; left > 1e-5f && !sim.Finished; left -= StepSize)
                        sim = FishingRules.Step(reel, sim, held, Mathf.Min(StepSize, left));
                    PlaceMarkers();
                    bool inside = FishingRules.FishInBar(reel, sim.BarPosition, FishingRules.FishPosition(reel, sim.Elapsed));
                    if (inside != wasInside) Sound(inside ? FishingSound.Tick : FishingSound.Miss, inside ? .3f : .12f, inside ? 1.2f : .8f);
                    wasInside = inside;
                    barImage.color = inside ? new Color(MeadowArc.r, MeadowArc.g, MeadowArc.b, .95f) : new Color(MeadowArc.r, MeadowArc.g, MeadowArc.b, .55f);
                    float swell = inside ? 1.02f : 1f;
                    reelBody.localScale = Vector3.one * Mathf.Lerp(reelBody.localScale.x, swell, .3f);
                    glow.color = new Color(tint.r, tint.g, tint.b, inside ? .55f : .25f);
                    centre.rectTransform.localScale = orb.localScale = Vector3.one * (held ? .92f : 1f);
                    if (sim.Finished) Finish();
                    break;
                }
                case ReelPhase.Answered:
                {
                    // A soft press/release ripple on the orb, like the interface's click feedback.
                    float ripple = 1f + .12f * Mathf.Exp(-inState * 7f) * Mathf.Cos(inState * 22f);
                    orb.localScale = centre.rectTransform.localScale = Vector3.one * ripple;
                    reelBody.localScale = Vector3.one * Mathf.Lerp(reelBody.localScale.x, 1f, .3f);
                    float rise = 1f - Mathf.Pow(1f - Mathf.Clamp01(inState / .24f), 3f);
                    verdict.alpha = rise;
                    verdict.rectTransform.anchoredPosition = new Vector2(0f, -ReelSize.y * .5f - 40f + 12f * rise);
                    if (inState > 1.6f) CloseReel();
                    break;
                }
                case ReelPhase.Closing:
                {
                    float t = Mathf.Clamp01(inState / .14f);
                    reelGroup.alpha = 1f - t;
                    reelBody.localScale = Vector3.one * Mathf.Lerp(1f, .985f, t);
                    if (t >= 1f) { reelRect.gameObject.SetActive(false); State = ReelPhase.Hidden; }
                    break;
                }
            }
        }

        /// <summary>Simulation step of the reel (seconds).</summary>
        public const float StepSize = 1f / 120f;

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
            if (reelRect != null) reelRect.gameObject.SetActive(false);
            State = ReelPhase.Hidden;
            answer = null;
            holding = null;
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

        /// <summary>Bakes the reel sprites one per step (a few ms each), for prewarming over frames.</summary>
        public static System.Collections.Generic.IEnumerable<Sprite> PrewarmSprites()
        {
            yield return GlowSprite;
            yield return DiscSprite;
            yield return CapsuleSprite;
            yield return CardSprite;
        }

        private static Sprite DiscSprite => discSprite ??= Bake("FishingDisc", 64, (r, _) => Band(r, -1f, .48f));

        /// <summary>A round-ended bar, nine-sliced so the track, the catch bar and the meter keep round caps at any length.</summary>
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
