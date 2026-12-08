using TowerOfBabel.Networking.Fishing;
using TowerOfBabel.Players;
using TMPro;
using UnityEngine;

namespace TowerOfBabel.Fishing
{
    /// <summary>
    /// Draws one avatar's fishing: the rod in the right hand, the line, the bobber's flight and bobbing, the shadow
    /// circling before a bite, the hooked fish thrashing, the catch yanked out into both hands to show off (with its
    /// name, size and rarity floating above it) and the fish getting away. Driven only by
    /// <see cref="NetworkFishingService.Broadcast"/>, so every client sees every line; the local player's own cast is
    /// predicted through <see cref="PredictCast"/> so it starts on the key press.
    /// <para>Models and their legacy clips come from <see cref="FishingAssets"/>. Everything is created when first
    /// needed and lives outside the avatar's hierarchy except the rod, so pooled remote avatars stay cheap.</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FishingPresenter : MonoBehaviour
    {
        public enum Stage { Idle, Casting, Waiting, Fighting, Landing, Showing, Escaping, Retracting }

        [SerializeField] private Animator animator;
        [Tooltip("Seconds from the cast key to the line leaving the rod (matches the throw animation's release).")]
        [SerializeField] private float releaseDelay = .42f;
        [Tooltip("Seconds the bobber flies; release + flight should match NetworkFishingService.castFlightTime.")]
        [SerializeField] private float flightTime = .62f;
        [Tooltip("Seconds a catch is held up to show off.")]
        [SerializeField] private float showDuration = ShowDuration;
        [Tooltip("Extra rotation applied to the rod after the grip pose (degrees), to seat it in the fist.")]
        [SerializeField] private Vector3 rodGripEuler = new(0f, 0f, 0f);
        [SerializeField] private float palmDepth = .022f, wristShift = .008f;

        /// <summary>Default seconds a catch is held up (the avatar's carry pose lasts as long).</summary>
        public const float ShowDuration = 10f;

        public Stage Current { get; private set; }
        public Vector3 Bobber { get; private set; }
        public Transform Rod => rod;
        public Transform BaitTransform => bait;
        public int HeldFishCount => heldCount;
        /// <summary>Overrides the player id this avatar answers to (review tools and tests; otherwise found at runtime).</summary>
        public uint? PlayerIdOverride { get; set; }

        private FishingAssets assets;
        private RemotePlayerView remoteView;
        private Transform rod, rodTip, bait, shadow, biteFish;
        private Animation rodAnimation, baitAnimation, shadowAnimation, biteAnimation;
        private LineRenderer line;
        private AudioSource audioSource;
        private readonly Transform[] held = new Transform[2];
        private readonly FishCatch[] heldCatch = new FishCatch[2];
        private readonly float[] heldLength = new float[2];
        private TextMeshPro label;
        private int heldCount;
        private float stageTime, waterY, nextSplash, nextSparkle, nextDrip, tension, nibbleKick;
        private Vector3 castFrom, retractFrom, landFrom, escapeDirection;
        private FishSpecies biteSpecies;
        private bool lastWasPredicted;
        private float predictedAt = -10f;
        /// <summary>Height of the bobber's top above the bait origin (the waterline), where the line ties on.</summary>
        private const float BobberTop = .075f;
        private static readonly Vector3[] linePoints = new Vector3[18];

        private void Awake()
        {
            if (animator == null) animator = GetComponent<Animator>();
            remoteView = GetComponentInParent<RemotePlayerView>(true);
        }

        private void OnEnable() => NetworkFishingService.Broadcast += HandleBroadcast;

        private void OnDisable()
        {
            NetworkFishingService.Broadcast -= HandleBroadcast;
            ClearAll();
        }

        private void OnDestroy()
        {
            ClearAll();
            DestroyOwned(ref bait);
            DestroyOwned(ref shadow);
            if (line != null) Destroy(line.gameObject);
            if (label != null) Destroy(label.gameObject);
        }

        /// <summary>The id of the player this avatar shows: the bound remote player, or the local client.</summary>
        public uint PlayerId
        {
            get
            {
                if (PlayerIdOverride.HasValue) return PlayerIdOverride.Value;
                if (remoteView != null) return remoteView.Instance != null ? remoteView.Instance.PlayerId : uint.MaxValue;
                return NetworkFishingService.LocalPlayerId;
            }
        }

        // ------------------------------------------------------------------ events

        private void HandleBroadcast(FishingBroadcast broadcast)
        {
            if (broadcast.PlayerId != PlayerId || !isActiveAndEnabled) return;
            Apply(broadcast);
        }

        /// <summary>Plays one fishing event on this avatar. Public so review tools and tests can drive it offline.</summary>
        public void Apply(FishingBroadcast broadcast)
        {
            switch (broadcast.Phase)
            {
                case FishingPhase.Cast:
                    // The local player's own cast was already shown on the key press.
                    if (lastWasPredicted && Time.time - predictedAt < 3f && (Bobber - broadcast.Bobber).sqrMagnitude < .25f)
                    {
                        lastWasPredicted = false;
                        return;
                    }
                    BeginCast(broadcast.Bobber);
                    break;
                case FishingPhase.Nibble: Nibble(); break;
                case FishingPhase.Bite: Bite(broadcast.Species); break;
                case FishingPhase.Landed: Land(broadcast.Fish, broadcast.Hit); break;
                case FishingPhase.Escaped: Escape(); break;
                default: Retract(); break;
            }
        }

        /// <summary>Starts the throw at once for the local player; the server's Cast event is then skipped.</summary>
        public void PredictCast(Vector3 bobber)
        {
            BeginCast(bobber);
            lastWasPredicted = true;
            predictedAt = Time.time;
        }

        /// <summary>Takes the line back in without the server (the cast was rejected).</summary>
        public void CancelPredicted()
        {
            lastWasPredicted = false;
            if (Current is Stage.Casting or Stage.Waiting) Retract();
        }

        private void BeginCast(Vector3 bobber)
        {
            if (!EnsureKit()) return;
            PutAwayHeld(quiet: false);
            DestroyBiteFish();
            Bobber = bobber;
            waterY = FishingWater.TryGetElevation(out float elevation) ? elevation : bobber.y;
            Bobber = new Vector3(bobber.x, waterY, bobber.z);
            SetStage(Stage.Casting);
            ShowRod(true);
            FishingClips.Play(rodAnimation, FishingClips.RodCast, .05f, 1f, restart: true);
            bait.gameObject.SetActive(false);
            line.enabled = false;
            tension = 1f;
            Sound(FishingSound.Whoosh, .8f, 1f, delay: releaseDelay * .6f);
        }

        private void Nibble()
        {
            if (Current != Stage.Waiting) return;
            FishingClips.Play(baitAnimation, FishingClips.BaitNibble, .05f, 1f, restart: true);
            FishingFx.Ring(Bobber, .6f);
            Sound(FishingSound.Nibble, .7f, Random.Range(.9f, 1.15f));
            nibbleKick = 1f;
        }

        private void Bite(FishSpecies species)
        {
            if (!EnsureKit()) return;
            if (Current is Stage.Casting) FinishFlight();
            biteSpecies = species;
            SetStage(Stage.Fighting);
            ShowRod(true);
            FishingClips.Play(rodAnimation, FishingClips.RodFight, .08f);
            FishingClips.Play(baitAnimation, FishingClips.BaitBite, .05f, 1f, restart: true);
            if (shadow != null) shadow.gameObject.SetActive(false);
            DestroyBiteFish();
            biteFish = SpawnFish(species, 1f, out biteAnimation);
            if (biteFish != null)
            {
                biteFish.position = Bobber + Vector3.down * .12f;
                FishingClips.Play(biteAnimation, FishingClips.FishFight, 0f, 1.3f);
            }
            FishingFx.Splash(Bobber, 1.6f);
            Sound(FishingSound.Bite, 1f);
            nextSplash = Time.time + .25f;
        }

        private void Land(FishCatch[] fish, FishingHit hit)
        {
            if (fish == null || fish.Length == 0) { Escape(); return; }
            if (!EnsureKit()) return;
            if (Current is Stage.Casting) FinishFlight();
            landFrom = biteFish != null ? biteFish.position : Bobber;
            DestroyBiteFish();
            PutAwayHeld(quiet: true);
            heldCount = Mathf.Min(fish.Length, held.Length);
            for (int i = 0; i < heldCount; i++)
            {
                heldCatch[i] = fish[i];
                heldLength[i] = DisplayLength(fish[i]);
                held[i] = SpawnFish(fish[i].Species, 0f, out Animation flap);
                if (held[i] == null) continue;
                held[i].position = landFrom;
                ScaleFish(held[i], fish[i].Species, heldLength[i] * .4f);
                FishingClips.Play(flap, FishingClips.FishFlap, 0f, Random.Range(.9f, 1.15f));
            }
            SetStage(Stage.Landing);
            FishingClips.Play(rodAnimation, FishingClips.RodReel, .05f, 1.6f);
            FishingFx.Splash(Bobber, 2.4f + (int)fish[0].Rarity * .4f);
            Color color = FishingRules.RarityColor(fish[0].Rarity);
            FishingFx.Sparkle(Bobber + Vector3.up * .3f, color, 10 + (int)fish[0].Rarity * 6, .4f);
            Sound(FishingSound.Catch, 1f);
            if (fish[0].Rarity == FishRarity.Legendary || hit == FishingHit.Perfect)
                Sound(fish[0].Rarity == FishRarity.Legendary ? FishingSound.Legendary : FishingSound.Perfect, .8f, 1f, .35f);
            ShowLabel(fish, hit);
        }

        private void Escape()
        {
            if (Current == Stage.Idle) return;
            if (Current is Stage.Casting) FinishFlight();
            SetStage(Stage.Escaping);
            FishingClips.Play(rodAnimation, FishingClips.RodRelease, .05f);
            Vector3 away = Bobber - transform.position; away.y = 0f;
            escapeDirection = away.sqrMagnitude > .01f ? away.normalized : transform.forward;
            if (biteFish != null) FishingClips.Play(biteAnimation, FishingClips.FishSwim, .05f, 2.4f);
            FishingFx.Splash(Bobber, 1.2f);
            FishingFx.Bubbles(Bobber + Vector3.down * .2f, 10, .25f);
            Sound(FishingSound.Miss, .9f);
            retractFrom = bait != null && bait.gameObject.activeSelf ? bait.position : Bobber;
        }

        private void Retract()
        {
            if (Current == Stage.Idle || Current == Stage.Retracting || Current == Stage.Showing) return;
            if (Current is Stage.Casting && bait != null && !bait.gameObject.activeSelf)
            {
                // Called off before the line left the rod.
                ClearAll();
                return;
            }
            DestroyBiteFish();
            retractFrom = bait != null && bait.gameObject.activeSelf ? bait.position : Bobber;
            SetStage(Stage.Retracting);
            FishingClips.Play(rodAnimation, FishingClips.RodReel, .08f, 1.4f);
            Sound(FishingSound.Reel, .6f);
            if (shadow != null) shadow.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ frame

        private void LateUpdate()
        {
            if (Current == Stage.Idle) return;
            stageTime += Time.deltaTime;
            PoseRod();
            switch (Current)
            {
                case Stage.Casting: UpdateCasting(); break;
                case Stage.Waiting: UpdateWaiting(); break;
                case Stage.Fighting: UpdateFighting(); break;
                case Stage.Landing: UpdateLanding(); break;
                case Stage.Showing: UpdateShowing(); break;
                case Stage.Escaping: UpdateEscaping(); break;
                case Stage.Retracting: UpdateRetracting(); break;
            }
            UpdateLine();
        }

        private void UpdateCasting()
        {
            if (stageTime < releaseDelay) return;
            if (!bait.gameObject.activeSelf)
            {
                castFrom = TipPosition();
                bait.gameObject.SetActive(true);
                bait.position = castFrom;
                line.enabled = true;
                FishingClips.Play(baitAnimation, FishingClips.BaitFly, 0f, 1f, restart: true);
            }
            float t = Mathf.Clamp01((stageTime - releaseDelay) / flightTime);
            float distance = Vector3.Distance(castFrom, Bobber);
            Vector3 p = Vector3.Lerp(castFrom, Bobber, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * Mathf.Lerp(1.2f, 3.2f, distance / FishingRules.MaxCastDistance));
            Vector3 velocity = p - bait.position;
            bait.position = p;
            if (velocity.sqrMagnitude > 1e-6f) bait.rotation = Quaternion.Slerp(bait.rotation, Quaternion.LookRotation(Flat(velocity, transform.forward), Vector3.up), .3f);
            tension = Mathf.Lerp(1f, .2f, t);
            if (t >= 1f) FinishFlight();
        }

        private void FinishFlight()
        {
            if (bait == null) return;
            bait.gameObject.SetActive(true);
            line.enabled = true;
            bait.position = Bobber;
            Vector3 toward = transform.position - Bobber;
            bait.rotation = Quaternion.LookRotation(Flat(toward, -transform.forward), Vector3.up);
            FishingClips.Play(baitAnimation, FishingClips.BaitFloat, .05f, 1f, restart: true);
            FishingClips.Play(rodAnimation, FishingClips.RodWait, .2f);
            FishingFx.Splash(Bobber, .9f);
            Sound(FishingSound.Plunk, .9f);
            SetStage(Stage.Waiting);
            tension = .15f;
            if (shadow == null) shadow = SpawnShadow(out shadowAnimation);
            if (shadow != null)
            {
                shadow.gameObject.SetActive(true);
                FishingClips.Play(shadowAnimation, FishingClips.FishSwim, 0f, .8f);
            }
        }

        private void UpdateWaiting()
        {
            bait.position = Bobber;
            nibbleKick = Mathf.MoveTowards(nibbleKick, 0f, Time.deltaTime * 2.5f);
            tension = Mathf.Lerp(.12f, .5f, nibbleKick);
            if (shadow == null) return;
            // The shadow circles the bobber, pulled in for a moment on every nibble.
            float a = stageTime * .9f;
            float radius = Mathf.Lerp(1.4f, .35f, nibbleKick) + Mathf.Sin(stageTime * .37f) * .25f;
            Vector3 p = Bobber + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius + Vector3.down * .35f;
            Vector3 tangent = new(-Mathf.Sin(a), 0f, Mathf.Cos(a));
            shadow.SetPositionAndRotation(p, Quaternion.LookRotation(nibbleKick > .3f ? (Bobber - p).normalized : tangent, Vector3.up));
        }

        private void UpdateFighting()
        {
            bait.position = Bobber + new Vector3(Mathf.Sin(stageTime * 23f), 0f, Mathf.Cos(stageTime * 19f)) * .07f
                            + Vector3.down * (.05f + .05f * Mathf.Abs(Mathf.Sin(stageTime * 11f)));
            tension = 1f;
            if (biteFish != null)
            {
                float thrash = Mathf.Sin(stageTime * 17f);
                Vector3 toward = transform.position - Bobber;
                Quaternion face = Quaternion.LookRotation(Flat(-toward, transform.forward), Vector3.up);
                biteFish.SetPositionAndRotation(
                    Bobber + Vector3.down * (.1f - .08f * Mathf.Abs(thrash)) + face * Vector3.right * thrash * .12f,
                    face * Quaternion.Euler(-15f + 25f * Mathf.Abs(Mathf.Sin(stageTime * 9f)), thrash * 35f, thrash * 20f));
            }
            if (Time.time >= nextSplash)
            {
                nextSplash = Time.time + Random.Range(.18f, .4f);
                Vector3 at = Bobber + new Vector3(Random.Range(-.25f, .25f), 0f, Random.Range(-.25f, .25f));
                FishingFx.Splash(at, Random.Range(.5f, 1.1f));
                if (Random.value < .4f) Sound(FishingSound.Plunk, .35f, Random.Range(1.1f, 1.5f));
            }
        }

        private void UpdateLanding()
        {
            const float duration = .55f;
            float t = Mathf.Clamp01(stageTime / duration);
            float eased = 1f - (1f - t) * (1f - t);
            for (int i = 0; i < heldCount; i++)
            {
                if (held[i] == null) continue;
                HoldPose(i, out Vector3 target, out Quaternion rotation);
                float delay = i * .08f;
                float ti = Mathf.Clamp01((stageTime - delay) / duration);
                float ei = 1f - (1f - ti) * (1f - ti);
                Vector3 p = Vector3.Lerp(landFrom, target, ei) + Vector3.up * Mathf.Sin(ei * Mathf.PI) * 1.6f;
                held[i].SetPositionAndRotation(p, Quaternion.Slerp(held[i].rotation, rotation * Quaternion.Euler(0f, 0f, (1 - ei) * 540f), .5f));
                ScaleFish(held[i], heldCatch[i].Species, heldLength[i] * Mathf.Lerp(.4f, 1f, ei));
                if (Random.value < .5f) FishingFx.Drip(held[i].position, .05f);
            }
            if (bait != null) bait.position = Vector3.Lerp(Bobber, TipPosition(), eased);
            tension = 1f;
            if (t < 1f) return;
            if (bait != null) bait.gameObject.SetActive(false);
            line.enabled = false;
            ShowRod(false);
            SetStage(Stage.Showing);
            Color color = FishingRules.RarityColor(heldCatch[0].Rarity);
            FishingFx.Sparkle(held[0] != null ? held[0].position : transform.position + Vector3.up, color, 18, .5f);
            nextSparkle = Time.time + .3f;
        }

        private void UpdateShowing()
        {
            for (int i = 0; i < heldCount; i++)
            {
                if (held[i] == null) continue;
                HoldPose(i, out Vector3 p, out Quaternion r);
                // Squash-and-stretch pop on arrival, then a living wriggle in the hands.
                float pop = 1f + Mathf.Exp(-stageTime * 7f) * Mathf.Sin(stageTime * 26f) * .25f;
                float wriggle = Mathf.Sin(Time.time * 13f + i) * (8f + 10f * Mathf.Max(0f, Mathf.Sin(Time.time * 1.7f + i * 2f)));
                held[i].SetPositionAndRotation(p, r * Quaternion.Euler(0f, wriggle, 0f));
                ScaleFish(held[i], heldCatch[i].Species, heldLength[i] * pop);
                if (stageTime < 1.6f && Time.time >= nextDrip) FishingFx.Drip(p, heldLength[i] * .2f);
            }
            if (Time.time >= nextDrip) nextDrip = Time.time + .07f;
            FishRarity rarity = heldCatch[0].Rarity;
            if (rarity >= FishRarity.Rare && Time.time >= nextSparkle && held[0] != null)
            {
                nextSparkle = Time.time + Mathf.Lerp(.6f, .15f, ((int)rarity - 2) / 2f);
                FishingFx.Sparkle(held[0].position, FishingRules.RarityColor(rarity), 2 + (int)rarity, heldLength[0] * .5f);
            }
            if (label != null && held[0] != null)
            {
                float top = 0f;
                for (int i = 0; i < heldCount; i++) top = Mathf.Max(top, heldLength[i] * .35f);
                label.transform.position = held[0].position + Vector3.up * (top * (heldCount > 1 ? 2.4f : 1.2f) + .35f);
                Camera view = Camera.main;
                if (view != null) label.transform.rotation = Quaternion.LookRotation(label.transform.position - view.transform.position, Vector3.up);
                float appear = Mathf.Clamp01(stageTime * 4f);
                float fade = Mathf.Clamp01((showDuration - stageTime) * 2.5f);
                bool subtle = LabelSubtleForCamera;
                label.alpha = appear * fade * (subtle ? FirstPersonLabelAlpha : 1f);
                label.transform.localScale = Vector3.one * (subtle ? FirstPersonLabelScale : 1f) *
                    (Mathf.Lerp(.6f, 1f, Mathf.SmoothStep(0, 1, appear)) + Mathf.Exp(-stageTime * 6f) * .15f);
            }
            if (stageTime >= showDuration)
            {
                PutAwayHeld(quiet: false);
                ClearAll();
            }
        }

        private void UpdateEscaping()
        {
            if (biteFish != null)
            {
                Vector3 p = Bobber + escapeDirection * (stageTime * 3.2f) + Vector3.down * (.15f + stageTime * .9f);
                biteFish.SetPositionAndRotation(p, Quaternion.LookRotation(escapeDirection + Vector3.down * .3f, Vector3.up));
                if (Random.value < .3f) FishingFx.Bubbles(p, 1, .05f);
                if (stageTime > .9f) DestroyBiteFish();
            }
            UpdateReelBack(delay: .35f);
        }

        private void UpdateRetracting() => UpdateReelBack(delay: 0f);

        private void UpdateReelBack(float delay)
        {
            const float duration = .7f;
            float t = Mathf.Clamp01((stageTime - delay) / duration);
            tension = Mathf.Lerp(.1f, .9f, t);
            if (t <= 0f || bait == null) return;
            if (Current == Stage.Escaping && stageTime - Time.deltaTime < delay) FishingClips.Play(rodAnimation, FishingClips.RodReel, .1f, 1.5f);
            float eased = t * t * (3f - 2f * t);
            Vector3 p = Vector3.Lerp(retractFrom, TipPosition(), eased) + Vector3.up * Mathf.Sin(eased * Mathf.PI) * .8f;
            bait.position = p;
            if (t < .25f && Random.value < .3f) FishingFx.Ring(new Vector3(p.x, waterY, p.z), .3f);
            if (t >= 1f && stageTime > delay + duration + .25f) ClearAll();
        }

        // ------------------------------------------------------------------ rod, line, hands

        private void PoseRod()
        {
            if (rod == null || !rod.gameObject.activeSelf) return;
            PoseRod(animator, transform, rod, rodGripEuler, palmDepth, wristShift);
        }

        /// <summary>Puts the rod in the avatar's right fist (after animation); public for the review preview.</summary>
        public static void PoseRod(Animator animator, Transform avatar, Transform rod, Vector3 gripEuler, float palmDepth = .022f, float wristShift = .008f)
        {
            if (PlayerToolHolder.TryGetGrip(animator, false, palmDepth, wristShift, out Vector3 position, out Quaternion rotation))
                rod.SetPositionAndRotation(position, rotation * Quaternion.Euler(gripEuler));
            else
                rod.SetPositionAndRotation(avatar.position + avatar.up * 1.1f + avatar.right * .25f + avatar.forward * .3f,
                    Quaternion.LookRotation(avatar.up, -avatar.forward) * Quaternion.Euler(-35f, 0f, 0f));
        }

        private Vector3 TipPosition() => rodTip != null ? rodTip.position : transform.position + transform.forward * 1.5f + Vector3.up * 2f;

        private void UpdateLine()
        {
            if (line == null || !line.enabled || bait == null || !bait.gameObject.activeSelf) return;
            Vector3 a = TipPosition();
            Vector3 b = bait.position + bait.up * BobberTop * bait.lossyScale.y;
            float span = Vector3.Distance(a, b);
            float sag = (1f - Mathf.Clamp01(tension)) * span * .18f;
            for (int i = 0; i < linePoints.Length; i++)
            {
                float t = i / (linePoints.Length - 1f);
                Vector3 p = Vector3.Lerp(a, b, t);
                p.y -= sag * 4f * t * (1f - t);
                if (Current == Stage.Fighting) p += Vector3.Cross(b - a, Vector3.up).normalized * Mathf.Sin(t * Mathf.PI) * Mathf.Sin(Time.time * 40f) * .015f;
                linePoints[i] = p;
            }
            line.positionCount = linePoints.Length;
            line.SetPositions(linePoints);
        }

        private void HoldPose(int index, out Vector3 position, out Quaternion rotation) =>
            HoldPose(animator, transform, heldLength, heldCount, index, out position, out rotation);

        /// <summary>
        /// Where a held catch sits: between the hands, broadside to the people in front with its nose toward the
        /// avatar's right; a second fish stacks above the first. Public for the review preview.
        /// </summary>
        public static void HoldPose(Animator animator, Transform avatar, float[] lengths, int count, int index, out Vector3 position, out Quaternion rotation)
        {
            float scale = avatar.lossyScale.y;
            Transform left = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftHand) : null;
            Transform right = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
            Vector3 forward = Flat(avatar.forward, Vector3.forward);
            Vector3 hands = left != null && right != null
                ? (left.position + right.position) * .5f
                : avatar.position + Vector3.up * 1.1f * scale;
            rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, forward), Vector3.up);
            float stack = 0f;
            for (int i = 0; i < index && i < count; i++) stack += lengths[i] * .32f + lengths[index] * .32f;
            position = hands + forward * (HoldForward * scale + lengths[index] * .12f) + Vector3.up * (lengths[index] * HoldLift + stack);
        }

        /// <summary>Metres (at avatar scale 1) in front of the hands, and the lift per metre of fish, for a held catch.</summary>
        public const float HoldForward = .14f, HoldLift = .12f;

        private void ShowLabel(FishCatch[] fish, FishingHit hit)
        {
            if (label == null)
            {
                var go = new GameObject("FishingCatchLabel");
                label = go.AddComponent<TextMeshPro>();
                if (assets != null && assets.BoldFont != null) label.font = assets.BoldFont;
                label.alignment = TextAlignmentOptions.Center;
                label.fontSize = 2.2f;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.outlineWidth = .22f;
                label.outlineColor = new Color32(6, 40, 70, 220);
                label.rectTransform.sizeDelta = new Vector2(6f, 2f);
                // Its own material (the outline already instanced one), drawn after the lake so the water can't cover it.
                label.fontMaterial.renderQueue = FishingAssets.OverWaterQueue;
            }
            label.text = LabelText(fish, hit);
            label.color = Color.white;
            label.alpha = 0f;
            label.gameObject.SetActive(true);
        }

        /// <summary>
        /// The floating label over a held catch: a small rarity line, the species name, then how big it is
        /// ("Huge | 1.40 m") with PERFECT when it was. Public for tests.
        /// </summary>
        public static string LabelText(FishCatch[] fish, FishingHit hit)
        {
            if (fish == null || fish.Length == 0) return string.Empty;
            FishCatch first = fish[0];
            FishSpeciesInfo info = FishingRules.Info(first.Species);
            string color = ColorUtility.ToHtmlStringRGB(FishingRules.RarityColor(first.Rarity));
            string count = fish.Length > 1 ? " <size=80%>x2</size>" : string.Empty;
            var sizes = new string[fish.Length];
            for (int i = 0; i < fish.Length; i++) sizes[i] = $"{fish[i].SizeLabel} {FormatLength(fish[i].Length)}";
            return $"<size=50%><color=#{color}>{FishingRules.RarityName(first.Rarity).ToUpperInvariant()}</color></size>\n" +
                   $"<size={LabelNameSize}%><b>{info.Name}</b>{count}</size>\n" +
                   $"<size=55%>{string.Join("  |  ", sizes)}" +
                   (hit == FishingHit.Perfect ? "  |  <color=#CFFF9E>PERFECT</color>" : string.Empty) + "</size>";
        }

        /// <summary>Size (percent of the label font) of the fish name: smaller than before so it doesn't swamp the view.</summary>
        public const int LabelNameSize = 72;

        /// <summary>
        /// Seen from the eyes the full-size label would float huge right in front of them, so while this avatar's own
        /// camera is in first person it shows smaller and fainter (<see cref="FirstPersonLabelScale"/>,
        /// <see cref="FirstPersonLabelAlpha"/>).
        /// </summary>
        public bool LabelSubtleForCamera
        {
            get
            {
                PlayerFollower follower = PlayerFollower.For(transform);
                return follower != null && !follower.IsThirdPerson;
            }
        }

        public const float FirstPersonLabelScale = .5f, FirstPersonLabelAlpha = .65f;

        /// <summary>Render queue of the floating catch label's material. For tests.</summary>
        public int LabelRenderQueue => label != null ? label.fontMaterial.renderQueue : -1;

        public static string FormatLength(float metres) => metres < 1f
            ? (metres * 100f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " cm"
            : metres.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " m";

        /// <summary>
        /// How long the held model is drawn (metres): its rolled length. True size is a two-handed fish (0.5-0.95 m),
        /// so a super tiny one fits in the fingers and a huge one is kept below boat size.
        /// </summary>
        public static float DisplayLength(FishCatch fish) => Mathf.Clamp(fish.Length, .06f, 2f);

        private void PutAwayHeld(bool quiet)
        {
            for (int i = 0; i < held.Length; i++)
            {
                if (held[i] == null) continue;
                if (!quiet)
                {
                    FishingFx.Bubbles(held[i].position, 8, heldLength[i] * .3f);
                    FishingFx.Sparkle(held[i].position, FishingRules.RarityColor(heldCatch[i].Rarity), 6, .2f);
                }
                Destroy(held[i].gameObject);
                held[i] = null;
            }
            if (!quiet && heldCount > 0) Sound(FishingSound.PutAway, .7f);
            heldCount = 0;
            if (label != null) label.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ kit

        private bool EnsureKit()
        {
            if (assets == null) assets = FishingAssets.Load();
            if (assets == null || assets.Rod == null || assets.Bait == null) return false;
            if (rod == null)
            {
                rod = Instantiate(assets.Rod, transform).transform;
                rod.name = "FishingRod";
                rod.localScale = Vector3.one;
                rodTip = FindDeep(rod, "RodTip");
                rodAnimation = rod.GetComponentInChildren<Animation>(true);
                PrepareAnimation(rodAnimation);
                rod.gameObject.SetActive(false);
            }
            if (bait == null)
            {
                bait = Instantiate(assets.Bait).transform;
                bait.name = "FishingBait";
                baitAnimation = bait.GetComponentInChildren<Animation>(true);
                PrepareAnimation(baitAnimation);
                bait.gameObject.SetActive(false);
            }
            if (line == null)
            {
                var go = new GameObject("FishingLine");
                line = go.AddComponent<LineRenderer>();
                line.sharedMaterial = assets.Line;
                line.widthMultiplier = .008f;
                line.numCapVertices = 2;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.textureMode = LineTextureMode.Stretch;
                line.enabled = false;
            }
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 1f;
                audioSource.rolloffMode = AudioRolloffMode.Linear;
                audioSource.minDistance = 3f;
                audioSource.maxDistance = 35f;
            }
            return true;
        }

        private Transform SpawnFish(FishSpecies species, float length, out Animation fishAnimation)
        {
            fishAnimation = null;
            GameObject model = assets != null ? assets.FishModel(species) : null;
            if (model == null) return null;
            Transform fish = Instantiate(model).transform;
            fish.name = "Fish_" + species;
            fishAnimation = fish.GetComponentInChildren<Animation>(true);
            PrepareAnimation(fishAnimation);
            ScaleFish(fish, species, length > 0f ? length : Mathf.Clamp(FishingRules.Info(species).RealLength * 1.2f, .25f, 1.1f));
            return fish;
        }

        private Transform SpawnShadow(out Animation shadowClip)
        {
            Transform fish = SpawnFish(FishSpecies.GlassPerch, .5f, out shadowClip);
            if (fish == null) return null;
            fish.name = "FishingShadow";
            if (assets.Shadow != null)
                foreach (Renderer renderer in fish.GetComponentsInChildren<Renderer>(true))
                {
                    var materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++) materials[i] = assets.Shadow;
                    renderer.sharedMaterials = materials;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            fish.gameObject.SetActive(false);
            return fish;
        }

        private static void PrepareAnimation(Animation animation)
        {
            if (animation == null) return;
            animation.cullingType = AnimationCullingType.BasedOnRenderers;
            animation.playAutomatically = false;
        }

        private static readonly System.Collections.Generic.Dictionary<FishSpecies, float> modelLengths = new();

        /// <summary>Scales a fish model so its nose-to-tail length is <paramref name="length"/> metres.</summary>
        private void ScaleFish(Transform fish, FishSpecies species, float length)
        {
            if (!modelLengths.TryGetValue(species, out float modelLength))
            {
                modelLength = 0f;
                foreach (SkinnedMeshRenderer skinned in fish.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (skinned.sharedMesh != null) modelLength = Mathf.Max(modelLength, skinned.sharedMesh.bounds.size.z * skinned.transform.lossyScale.z / Mathf.Max(1e-4f, fish.lossyScale.z));
                foreach (MeshFilter filter in fish.GetComponentsInChildren<MeshFilter>(true))
                    if (filter.sharedMesh != null) modelLength = Mathf.Max(modelLength, filter.sharedMesh.bounds.size.z);
                if (modelLength < 1e-3f) modelLength = 1f;
                modelLengths[species] = modelLength;
            }
            fish.localScale = Vector3.one * Mathf.Max(1e-3f, length / modelLength);
        }

        private void ShowRod(bool shown)
        {
            if (rod != null && rod.gameObject.activeSelf != shown) rod.gameObject.SetActive(shown);
            if (shown) FishingClips.Play(rodAnimation, FishingClips.RodIdle, 0f);
        }

        private void SetStage(Stage stage)
        {
            Current = stage;
            stageTime = 0f;
        }

        private void Sound(FishingSound sound, float volume, float pitch = 1f, float delay = 0f)
        {
            if (audioSource == null || !Application.isPlaying) return;
            if (delay <= 0f) FishingAudio.Play(audioSource, sound, volume, pitch);
            else StartCoroutine(PlayLater(sound, volume, pitch, delay));
        }

        private System.Collections.IEnumerator PlayLater(FishingSound sound, float volume, float pitch, float delay)
        {
            yield return new WaitForSeconds(delay);
            FishingAudio.Play(audioSource, sound, volume, pitch);
        }

        private void DestroyBiteFish()
        {
            if (biteFish != null) Destroy(biteFish.gameObject);
            biteFish = null;
            biteAnimation = null;
        }

        private void ClearAll()
        {
            DestroyBiteFish();
            PutAwayHeld(quiet: true);
            if (rod != null) rod.gameObject.SetActive(false);
            if (bait != null) bait.gameObject.SetActive(false);
            if (shadow != null) shadow.gameObject.SetActive(false);
            if (line != null) line.enabled = false;
            Current = Stage.Idle;
            stageTime = 0f;
        }

        private static void DestroyOwned(ref Transform owned)
        {
            if (owned != null) Destroy(owned.gameObject);
            owned = null;
        }

        private static Vector3 Flat(Vector3 v, Vector3 fallback)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : fallback;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform child in root)
            {
                Transform found = FindDeep(child, name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
