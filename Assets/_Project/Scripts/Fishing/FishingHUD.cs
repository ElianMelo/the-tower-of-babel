using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TowerOfBabel.Fishing
{
    /// <summary>
    /// The local player's fishing screen: the cast prompt hint, the "waiting for a bite" line, the skill-check wheel
    /// (a ring placed somewhere on screen with a regular arc and a smaller perfect arc at its leading edge, swept by a
    /// needle) and the catch card. Built at runtime from procedural sprites in the Frutiger Aero look, so it needs no
    /// prefab. <see cref="PlayerFishing"/> drives it.
    /// </summary>
    public sealed class FishingHUD : MonoBehaviour
    {
        public enum WheelState { Hidden, Warning, Sweeping, Answered, Closing }

        private const float WheelSize = 240f;
        /// <summary>Seconds the catch card stays up.</summary>
        public const float CardLife = 8f;
        /// <summary>The catch card: a compact glass plate hanging from the top centre of the screen.</summary>
        public static readonly Vector2 CardSize = new(430f, 140f);
        public const float CardTop = -28f;
        public RectTransform Card => card;
        private static readonly Color Ink = new(.035f, .22f, .34f, 1f);
        private static readonly Color Azure = new(.06f, .58f, .91f, 1f);
        private static readonly Color Aqua = new(.55f, .93f, 1f, 1f);
        private static readonly Color Gold = new(1f, .86f, .38f, 1f);
        private static readonly Color Glass = new(.93f, .98f, 1f, .78f);
        private static Sprite ringSprite, bandSprite, discSprite, glowSprite, cardSprite;

        private RectTransform canvasRect, wheel, wheelBody, needle, card, hint;
        private Image track, regular, perfect, glow, flash;
        private TextMeshProUGUI centre, verdict, hintText, cardTitle, cardDetail, cardPoints, cardTotals, cardBadge;
        private CanvasGroup wheelGroup, cardGroup, hintGroup;
        private AudioSource audioSource;
        private TMP_FontAsset font, boldFont;
        private FishingSkillCheck check;
        private float checkStartedAt, stateAt, cardAt, shake, answeredAngle;
        private int lastTick = -1;
        private Color tint = Aqua;
        private Action<float> answer;

        public WheelState State { get; private set; }
        public bool CardVisible => card != null && card.gameObject.activeSelf;
        public FishingSkillCheck Check => check;
        public string VerdictText => verdict != null ? verdict.text : string.Empty;
        public string CardTitleText => cardTitle != null ? cardTitle.text : string.Empty;
        public string CardPointsText => cardPoints != null ? cardPoints.text : string.Empty;

        public static FishingHUD Create(TMP_FontAsset regularFont = null, TMP_FontAsset bold = null)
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
            hud.font = regularFont;
            hud.boldFont = bold != null ? bold : regularFont;
            hud.Build();
            return hud;
        }

        private void Build()
        {
            canvasRect = (RectTransform)transform;
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;

            // Wheel
            wheel = Rect("SkillCheck", canvasRect, new Vector2(WheelSize, WheelSize));
            wheelGroup = wheel.gameObject.AddComponent<CanvasGroup>();
            wheelGroup.blocksRaycasts = wheelGroup.interactable = false;
            wheelBody = Rect("Body", wheel, new Vector2(WheelSize, WheelSize));
            glow = NewImage("Glow", wheelBody, GlowSprite, new Color(Aqua.r, Aqua.g, Aqua.b, .45f), WheelSize * 1.45f);
            NewImage("Disc", wheelBody, DiscSprite, new Color(.02f, .12f, .22f, .55f), WheelSize * .84f);
            track = NewImage("Track", wheelBody, RingSprite, new Color(1f, 1f, 1f, .9f), WheelSize);
            regular = NewImage("Regular", wheelBody, BandSprite, Color.white, WheelSize);
            Radial(regular);
            perfect = NewImage("Perfect", wheelBody, BandSprite, Gold, WheelSize * 1.06f);
            Radial(perfect);
            needle = Rect("Needle", wheelBody, new Vector2(WheelSize, WheelSize));
            Image stem = NewImage("Stem", needle, null, new Color(1f, .35f, .3f, 1f), 0f);
            stem.rectTransform.sizeDelta = new Vector2(6f, WheelSize * .5f);
            stem.rectTransform.anchoredPosition = new Vector2(0f, WheelSize * .25f);
            Image cap = NewImage("Cap", needle, DiscSprite, Color.white, 22f);
            cap.color = new Color(1f, .5f, .45f, 1f);
            centre = Text("Key", wheelBody, 64, true, Color.white);
            centre.rectTransform.sizeDelta = new Vector2(WheelSize * .6f, WheelSize * .4f);
            verdict = Text("Verdict", wheel, 46, true, Color.white);
            verdict.rectTransform.anchoredPosition = new Vector2(0f, -WheelSize * .72f);
            verdict.rectTransform.sizeDelta = new Vector2(520f, 80f);
            flash = NewImage("Flash", wheelBody, GlowSprite, new Color(1f, 1f, 1f, 0f), WheelSize * 1.8f);
            wheel.gameObject.SetActive(false);

            // Waiting hint, under the crosshair
            hint = Rect("Hint", canvasRect, new Vector2(760f, 60f));
            hint.anchoredPosition = new Vector2(0f, -120f);
            hintGroup = hint.gameObject.AddComponent<CanvasGroup>();
            hintGroup.blocksRaycasts = false;
            hintText = Text("Text", hint, 26, false, Color.white);
            hintText.rectTransform.sizeDelta = hint.sizeDelta;
            hint.gameObject.SetActive(false);

            // Catch card, top centre, clear of the avatar and the fish it holds up
            card = Rect("CatchCard", canvasRect, CardSize);
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(.5f, 1f);
            card.anchoredPosition = new Vector2(0f, CardTop);
            cardGroup = card.gameObject.AddComponent<CanvasGroup>();
            cardGroup.blocksRaycasts = false;
            Image back = NewImage("Glass", card, CardSprite, Glass, 0f);
            back.type = Image.Type.Sliced;
            Stretch(back.rectTransform);
            cardBadge = Text("Badge", card, 15, true, Color.white);
            Place(cardBadge, new Vector2(0f, 48f), new Vector2(400f, 22f));
            cardTitle = Text("Title", card, 28, true, Ink);
            Place(cardTitle, new Vector2(0f, 21f), new Vector2(410f, 36f));
            cardDetail = Text("Detail", card, 16, false, Ink);
            Place(cardDetail, new Vector2(0f, -7f), new Vector2(410f, 22f));
            cardPoints = Text("Points", card, 19, true, Azure);
            Place(cardPoints, new Vector2(0f, -32f), new Vector2(410f, 26f));
            cardTotals = Text("Totals", card, 14, false, new Color(Ink.r, Ink.g, Ink.b, .7f));
            Place(cardTotals, new Vector2(0f, -54f), new Vector2(410f, 20f));
            foreach (TMP_Text text in new TMP_Text[] { cardBadge, cardTitle, cardDetail, cardPoints, cardTotals })
            {
                text.enableAutoSizing = true;
                text.fontSizeMax = text.fontSize;
                text.fontSizeMin = text.fontSize * .7f;
            }
            card.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ hint

        public void ShowHint(string text)
        {
            if (hint == null) return;
            if (!hint.gameObject.activeSelf) { hint.gameObject.SetActive(true); hintGroup.alpha = 0f; }
            hintText.text = text;
        }

        public void HideHint()
        {
            if (hint != null) hint.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ skill check

        /// <summary>Shows the wheel; <paramref name="onAnswer"/> gets the needle angle at the press (NaN if it ran out).</summary>
        public void BeginCheck(FishingSkillCheck skillCheck, Color rarityTint, Action<float> onAnswer)
        {
            check = skillCheck;
            answer = onAnswer;
            tint = rarityTint;
            checkStartedAt = Time.unscaledTime;
            lastTick = -1;
            HideHint();
            Vector2 size = canvasRect.rect.size;
            wheel.anchorMin = wheel.anchorMax = Vector2.zero;
            wheel.anchoredPosition = new Vector2(skillCheck.ScreenPosition.x * size.x, skillCheck.ScreenPosition.y * size.y);
            regular.fillAmount = skillCheck.RegularWidth / 360f;
            regular.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -skillCheck.ZoneStart);
            regular.color = Color.Lerp(Color.white, rarityTint, .35f);
            perfect.fillAmount = skillCheck.PerfectWidth / 360f;
            perfect.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -skillCheck.ZoneStart);
            glow.color = new Color(rarityTint.r, rarityTint.g, rarityTint.b, .5f);
            needle.localRotation = Quaternion.identity;
            needle.gameObject.SetActive(false);
            centre.text = "!";
            centre.color = Gold;
            verdict.text = string.Empty;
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

        public float NeedleAngleNow() => FishingRules.NeedleAngle(check, Time.unscaledTime - checkStartedAt - check.WarningDuration);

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
            if (wheel == null) return;
            (string text, Color color) = hit switch
            {
                FishingHit.Perfect => ("PERFECT!", Gold),
                FishingHit.Regular => ("GOOD!", Aqua),
                _ => ("MISSED", new Color(1f, .55f, .5f))
            };
            verdict.text = text;
            verdict.color = color;
            centre.text = hit == FishingHit.Miss ? "X" : hit == FishingHit.Perfect ? "x2" : "x1";
            centre.color = color;
            flash.color = new Color(color.r, color.g, color.b, hit == FishingHit.Miss ? .25f : .8f);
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
            stateAt = Time.unscaledTime;
        }

        // ------------------------------------------------------------------ catch card

        public void ShowCatch(FishCatch[] fish, FishingHit hit, int points, int totalPoints, int totalFish)
        {
            if (card == null) return;
            if (fish == null || fish.Length == 0)
            {
                cardBadge.text = "THE LINE WENT SLACK";
                cardBadge.color = new Color(1f, .55f, .5f);
                cardTitle.text = "It got away...";
                cardDetail.text = "Hit the arc while the needle passes it.";
                cardPoints.text = string.Empty;
                cardTotals.text = totalFish > 0 ? $"Today: {totalFish} fish  |  {totalPoints} pts" : string.Empty;
            }
            else
            {
                FishCatch first = fish[0];
                FishSpeciesInfo info = FishingRules.Info(first.Species);
                Color rarity = FishingRules.RarityColor(first.Rarity);
                cardBadge.text = FishingRules.RarityName(first.Rarity).ToUpperInvariant() + (hit == FishingHit.Perfect ? "  |  PERFECT x2" : string.Empty);
                cardBadge.color = Color.Lerp(rarity, Ink, .15f);
                cardTitle.text = fish.Length > 1 ? $"2 x {info.Name}" : $"{first.SizeLabel} {info.Name}";
                cardDetail.text = Detail(fish);
                cardPoints.text = PointsLine(fish, points);
                cardTotals.text = $"Today: {totalFish} fish  |  {totalPoints} pts";
            }
            card.gameObject.SetActive(true);
            cardAt = Time.unscaledTime;
            cardGroup.alpha = 0f;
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
            return string.Join("   |   ", parts);
        }

        // ------------------------------------------------------------------ frame

        private void Update()
        {
            float now = Time.unscaledTime;
            if (hint != null && hint.gameObject.activeSelf) hintGroup.alpha = Mathf.MoveTowards(hintGroup.alpha, 1f, Time.unscaledDeltaTime * 4f);
            UpdateWheel(now);
            UpdateCard(now);
        }

        private void UpdateWheel(float now)
        {
            if (wheel == null || State == WheelState.Hidden) return;
            float inState = now - stateAt;
            shake = Mathf.MoveTowards(shake, 0f, Time.unscaledDeltaTime * 3f);
            wheelBody.anchoredPosition = UnityEngine.Random.insideUnitCircle * (shake * shake * 10f);
            float flashAlpha = Mathf.MoveTowards(flash.color.a, 0f, Time.unscaledDeltaTime * 2f);
            flash.color = new Color(flash.color.r, flash.color.g, flash.color.b, flashAlpha);
            switch (State)
            {
                case WheelState.Warning:
                {
                    // Pop in with an overshoot while the "!" pulses, then the needle starts.
                    float pop = Overshoot(Mathf.Clamp01(inState / .28f));
                    wheelBody.localScale = Vector3.one * pop;
                    wheelGroup.alpha = Mathf.Clamp01(inState / .12f);
                    centre.rectTransform.localScale = Vector3.one * (1f + .25f * Mathf.Abs(Mathf.Sin(inState * 18f)));
                    if (now - checkStartedAt >= check.WarningDuration)
                    {
                        needle.gameObject.SetActive(true);
                        centre.text = "E";
                        centre.color = Color.white;
                        centre.rectTransform.localScale = Vector3.one;
                        SetState(WheelState.Sweeping);
                    }
                    break;
                }
                case WheelState.Sweeping:
                {
                    float angle = NeedleAngleNow();
                    needle.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Min(angle, 360f));
                    int tick = Mathf.FloorToInt(angle / 45f);
                    if (tick != lastTick && tick < 8) { lastTick = tick; Sound(FishingSound.Tick, .35f, 1f + tick * .04f); }
                    bool inZone = FishingRules.Evaluate(check, angle) != FishingHit.Miss;
                    float pulse = inZone ? 1.04f + .03f * Mathf.Sin(now * 40f) : 1f;
                    wheelBody.localScale = Vector3.one * Mathf.Lerp(wheelBody.localScale.x, pulse, .4f);
                    glow.color = new Color(tint.r, tint.g, tint.b, inZone ? .85f : .45f);
                    if (angle >= 360f) Answer(float.NaN);
                    break;
                }
                case WheelState.Answered:
                {
                    if (!float.IsNaN(answeredAngle)) needle.localRotation = Quaternion.Euler(0f, 0f, -answeredAngle);
                    float punch = 1f + .18f * Mathf.Exp(-inState * 8f) * Mathf.Cos(inState * 30f);
                    wheelBody.localScale = Vector3.one * punch;
                    verdict.rectTransform.localScale = Vector3.one * Overshoot(Mathf.Clamp01(inState / .25f));
                    if (inState > 1.6f) CloseWheel();
                    break;
                }
                case WheelState.Closing:
                {
                    float t = Mathf.Clamp01(inState / .25f);
                    wheelGroup.alpha = 1f - t;
                    wheelBody.localScale = Vector3.one * Mathf.Lerp(1f, .6f, t);
                    if (t >= 1f) { wheel.gameObject.SetActive(false); State = WheelState.Hidden; }
                    break;
                }
            }
        }

        private void UpdateCard(float now)
        {
            if (card == null || !card.gameObject.activeSelf) return;
            float age = now - cardAt;
            const float life = CardLife;
            float appear = Mathf.Clamp01(age / .3f);
            float fade = Mathf.Clamp01((life - age) / .4f);
            cardGroup.alpha = Mathf.Min(appear, fade);
            card.localScale = Vector3.one * Overshoot(appear);
            card.anchoredPosition = new Vector2(0f, CardTop + (1f - appear) * 30f);
            if (age >= life) card.gameObject.SetActive(false);
        }

        public void HideAll()
        {
            HideHint();
            if (wheel != null) wheel.gameObject.SetActive(false);
            State = WheelState.Hidden;
            answer = null;
        }

        private static float Overshoot(float t)
        {
            const float s = 1.9f;
            t -= 1f;
            return 1f + t * t * ((s + 1f) * t + s);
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
            text.raycastTarget = false;
            if (color == Color.white)
            {
                text.outlineWidth = .2f;
                text.outlineColor = new Color32(6, 40, 70, 200);
            }
            return text;
        }

        private static void Place(TMP_Text text, Vector2 position, Vector2 size)
        {
            text.rectTransform.anchoredPosition = position;
            text.rectTransform.sizeDelta = size;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        // ------------------------------------------------------------------ procedural sprites

        /// <summary>Bakes the wheel and card sprites one per step (a few ms each), for prewarming over frames.</summary>
        public static System.Collections.Generic.IEnumerable<Sprite> PrewarmSprites()
        {
            yield return RingSprite;
            yield return BandSprite;
            yield return DiscSprite;
            yield return GlowSprite;
            yield return CardSprite;
        }

        private static Sprite RingSprite => ringSprite ??= Bake("FishingRing", 256, (r, _) => Band(r, .44f, .5f) * .9f + Band(r, .43f, .445f) * .5f);
        private static Sprite BandSprite => bandSprite ??= Bake("FishingBand", 256, (r, _) => Band(r, .405f, .5f));
        private static Sprite DiscSprite => discSprite ??= Bake("FishingDisc", 128, (r, _) => Band(r, -1f, .5f));
        private static Sprite GlowSprite => glowSprite ??= Bake("FishingGlow", 128, (r, _) => Mathf.Pow(Mathf.Clamp01(1f - r / .5f), 2.2f));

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
                    float inside = Mathf.Clamp01(radius - d);
                    float rim = Mathf.Clamp01(1f - Mathf.Abs(d - (radius - 2f)) / 1.5f);
                    float sheen = y > size * .55f ? .15f : 0f;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, inside * (1f - sheen * .5f)) + new Color(0, 0, 0, rim * .2f);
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
