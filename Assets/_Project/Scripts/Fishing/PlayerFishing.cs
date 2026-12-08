using TowerOfBabel.Networking.Fishing;
using TowerOfBabel.Resources.Interaction;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TowerOfBabel.Fishing
{
    /// <summary>
    /// The local player's fishing input. Aim at open water within reach (nothing else targeted) and press E to cast;
    /// wait for the bite (E reels the line back in, moving gives up); when the reel appears hold E or the left mouse
    /// button to lift the green bar and keep the fish inside it until the meter fills. The server decides everything (<see cref="NetworkFishingService"/>);
    /// this plays the avatar's animations, predicts the throw on the key press and runs the <see cref="FishingHUD"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerFishing : MonoBehaviour
    {
        public enum Mode { Free, Fishing, Checking, Landed }

        [SerializeField] private PlayerVisuals visuals;
        [SerializeField] private FishingPresenter presenter;
        [SerializeField] private PlayerInteractionRaycaster raycaster;
        [SerializeField] private PlayerControlStateMachine stateMachine;
        [SerializeField] private Camera aimCamera;
        [Tooltip("Seconds the catch stays in the player's hands before the avatar lowers it.")]
        [SerializeField] private float showDuration = FishingPresenter.ShowDuration;

        private NetworkFishingService subscribed;
        private FishingHUD hud;
        private bool promptShown;
        private float modeAt;
        private Color biteTint = Color.white;
        private Vector3 lastAim;

        public Mode Current { get; private set; }
        public bool AimingAtWater { get; private set; }
        public Vector3 AimPoint => lastAim;
        public FishingHUD CurrentHud => hud;

        private void Awake()
        {
            if (visuals == null) visuals = GetComponentInChildren<PlayerVisuals>(true);
            if (presenter == null) presenter = GetComponentInChildren<FishingPresenter>(true);
            if (raycaster == null) raycaster = GetComponent<PlayerInteractionRaycaster>();
            if (stateMachine == null) stateMachine = GetComponent<PlayerControlStateMachine>();
        }

        private void Start()
        {
            if (Application.isPlaying) StartCoroutine(Prewarm());
        }

        /// <summary>
        /// Builds everything fishing creates on first use (the HUD and its baked sprites, the particle pool, each
        /// synthesised sound) a piece per frame after the player spawns, so the first cast and the first catch seen
        /// (yours or a nearby player's) don't hitch.
        /// </summary>
        public System.Collections.IEnumerator Prewarm()
        {
            FishingAudio.BeginPrewarm();
            yield return null;
            _ = FishingFx.Instance;
            foreach (Sprite sprite in FishingHUD.PrewarmSprites()) yield return null;
            // The HUD's glass panels and text are built a part per frame.
            if (hud == null && Application.isPlaying)
            {
                hud = CreateHud(deferBuild: true);
                while (!hud.BuildStep()) yield return null;
            }
            do yield return null; while (!FishingAudio.PrewarmStep());
            Prewarmed = true;
        }

        /// <summary>True once <see cref="Prewarm"/> has built the HUD, the particle pool and the sounds.</summary>
        public bool Prewarmed { get; private set; }

        private void OnEnable() => NetworkFishingService.Broadcast += HandleBroadcast;

        private void OnDisable()
        {
            NetworkFishingService.Broadcast -= HandleBroadcast;
            Unsubscribe();
            HidePrompt();
            if (hud != null) hud.HideAll();
        }

        private void OnDestroy()
        {
            if (hud != null) Destroy(hud.gameObject);
        }

        private void Update()
        {
            NetworkFishingService service = NetworkFishingService.Instance;
            if (service != subscribed) Subscribe(service);
            if (service == null || stateMachine != null && stateMachine.CurrentState == PlayerControlState.Locked)
            {
                HidePrompt();
                return;
            }
            if (presenter == null) presenter = GetComponentInChildren<FishingPresenter>(true);
            bool blocked = stateMachine != null && (stateMachine.IsModalInputLocked || stateMachine.IsSeated);

            switch (Current)
            {
                case Mode.Free: UpdateFree(service, blocked); break;
                case Mode.Fishing: UpdateFishing(service, blocked); break;
                case Mode.Checking: UpdateChecking(blocked); break;
                case Mode.Landed: UpdateLanded(); break;
            }
        }

        private void UpdateFree(NetworkFishingService service, bool blocked)
        {
            AimingAtWater = !blocked && TryAim(out lastAim);
            if (!AimingAtWater)
            {
                HidePrompt();
                return;
            }
            ShowPrompt();
            if (TowerOfBabel.Settings.GameInput.InteractPressed) Cast(service, lastAim);
        }

        /// <summary>Casts toward <paramref name="point"/> (public for review tools and tests).</summary>
        public bool Cast(NetworkFishingService service, Vector3 point)
        {
            if (service == null || !service.RequestCast(Feet, point)) return false;
            HidePrompt();
            visuals?.PlayFishing(PlayerAnimationTrigger.FishCast);
            presenter?.PredictCast(point);
            Hud?.ShowHint(WaitingHint);
            SetMode(Mode.Fishing);
            return true;
        }

        private void UpdateFishing(NetworkFishingService service, bool blocked)
        {
            if (!service.LocalSessionActive)
            {
                // The server ended it without a result (rejected, or the connection dropped).
                EndSession(cancelAnimation: true);
                return;
            }
            bool stillCasting = visuals == null || PlayerAnimationTriggers.IsFishing(visuals.CurrentAction);
            if (blocked || TowerOfBabel.Settings.GameInput.InteractPressed || !stillCasting && Time.time - modeAt > .3f)
            {
                service.RequestReelIn();
                if (stillCasting) visuals?.PlayFishing(PlayerAnimationTrigger.FishReel);
                presenter?.Apply(new FishingBroadcast(presenter.PlayerId, FishingPhase.None, presenter.Bobber, default, FishingHit.Miss, null));
                EndSession(cancelAnimation: false);
                Invoke(nameof(CancelReelAnimation), .8f);
            }
        }

        private void UpdateChecking(bool blocked)
        {
            if (hud == null) return;
            reelBlocked = blocked;
            // The reel runs its course (warning plus time limit); the server answers within the grace period after.
            if (Time.time - modeAt > FishingRules.WarningDuration + FishingRules.ReelTimeLimit + 6f) EndSession(cancelAnimation: true);
        }

        private bool reelBlocked;

        /// <summary>E or the left mouse button held lifts the reel's catch bar (not while a menu has the input).</summary>
        private bool ReelHeld() => !reelBlocked &&
            (TowerOfBabel.Settings.GameInput.InteractHeld || Mouse.current != null && Mouse.current.leftButton.isPressed);

        private void UpdateLanded()
        {
            if (Time.time - modeAt < showDuration) return;
            if (visuals != null && PlayerAnimationTriggers.IsFishing(visuals.CurrentAction)) visuals.CancelAnimation();
            SetMode(Mode.Free);
        }

        // ------------------------------------------------------------------ service events

        private void HandleReel(FishingReel reel)
        {
            if (Current != Mode.Fishing) return;
            SetMode(Mode.Checking);
            reelBlocked = false;
            visuals?.PlayFishing(PlayerAnimationTrigger.FishFight);
            Hud?.BeginReel(reel, biteTint, ReelHeld, (caught, flawless) => NetworkFishingService.Instance?.SubmitReel(caught, flawless));
        }

        private void HandleResult(FishingResult result)
        {
            if (hud != null)
            {
                hud.ShowVerdict(result.Hit);
                hud.ShowCatch(result.Fish, result.Hit, result.Points, result.TotalPoints, result.TotalFish);
            }
            if (result.Hit != FishingHit.Miss && result.Fish != null && result.Fish.Length > 0)
            {
                visuals?.PlayFishing(PlayerAnimationTrigger.FishLand);
                SetMode(Mode.Landed);
            }
            else
            {
                visuals?.PlayFishing(PlayerAnimationTrigger.FishReel);
                Invoke(nameof(CancelReelAnimation), 1.1f);
                SetMode(Mode.Free);
            }
        }

        private void HandleRejected()
        {
            presenter?.CancelPredicted();
            if (visuals != null && PlayerAnimationTriggers.IsFishing(visuals.CurrentAction)) visuals.CancelAnimation();
            Hud?.HideAll();
            Hud?.ShowHint(RejectedHint, FishingHUD.HintTone.Warning);
            Invoke(nameof(HideHint), 1.6f);
            SetMode(Mode.Free);
        }

        private void HandleBroadcast(FishingBroadcast broadcast)
        {
            if (presenter == null || broadcast.PlayerId != presenter.PlayerId) return;
            if (broadcast.Phase == FishingPhase.Bite) biteTint = FishingRules.RarityColor(FishingRules.Info(broadcast.Species).Rarity);
        }

        private void Subscribe(NetworkFishingService service)
        {
            Unsubscribe();
            subscribed = service;
            if (service == null) return;
            service.LocalReel += HandleReel;
            service.LocalResult += HandleResult;
            service.LocalRejected += HandleRejected;
        }

        private void Unsubscribe()
        {
            if (subscribed == null) return;
            subscribed.LocalReel -= HandleReel;
            subscribed.LocalResult -= HandleResult;
            subscribed.LocalRejected -= HandleRejected;
            subscribed = null;
        }

        // ------------------------------------------------------------------ helpers

        private Vector3 Feet => transform.position;

        private FishingHUD Hud
        {
            get
            {
                if (hud == null && Application.isPlaying) hud = CreateHud(deferBuild: false);
                return hud;
            }
        }

        private static FishingHUD CreateHud(bool deferBuild)
        {
            FishingAssets assets = FishingAssets.Load();
            return FishingHUD.Create(assets != null ? assets.Font : null, assets != null ? assets.BoldFont : null, deferBuild);
        }

        private bool TryAim(out Vector3 point)
        {
            point = default;
            if (raycaster != null && raycaster.CurrentTarget != null) return false;
            Camera view = aimCamera != null ? aimCamera : Camera.main;
            if (view == null) return false;
            Ray ray = view.ViewportPointToRay(new Vector3(.5f, .5f, 0f));
            return FishingWater.TryFindCastPoint(ray, Feet, transform, out point);
        }

        private void ShowPrompt()
        {
            if (promptShown) return;
            promptShown = true;
            FishingAssets assets = FishingAssets.Load();
            InterfaceManager.Instance?.ShowInteraction(PromptName, PromptDetail, PromptDetailColor, PromptAction, assets != null ? assets.Icon : null);
        }

        // The cast prompt reads like every other interaction popup: name, dark detail line, "Press E to ..." in azure.
        public const string PromptName = "Fishing spot", PromptDetail = "Open water within reach", PromptAction = "Press E to cast";
        /// <summary>The shared popup's detail ink (the same as gather, process and build targets).</summary>
        public static readonly Color PromptDetailColor = new(.14f, .37f, .47f, 1f);

        /// <summary>The interaction popup shown while aiming at fishable water (public for the review preview).</summary>
        public static void ShowCastPrompt(InteractionUI ui)
        {
            FishingAssets assets = FishingAssets.Load();
            ui?.Show(PromptName, PromptDetail, PromptDetailColor, PromptAction, assets != null ? assets.Icon : null);
        }

        public const string WaitingHint = "Waiting for a bite...   <color=#0F94E8>Press E to reel in</color>";
        public const string RejectedHint = "The line can't reach good water from here";

        private void HidePrompt()
        {
            if (!promptShown) return;
            promptShown = false;
            // Leave the panel to whatever the interaction raycaster is showing now.
            if (raycaster == null || raycaster.CurrentTarget == null) InterfaceManager.Instance?.HideInteraction();
        }

        private void EndSession(bool cancelAnimation)
        {
            if (cancelAnimation && visuals != null && PlayerAnimationTriggers.IsFishing(visuals.CurrentAction)) visuals.CancelAnimation();
            hud?.HideAll();
            SetMode(Mode.Free);
        }

        private void CancelReelAnimation()
        {
            if (Current == Mode.Free && visuals != null && visuals.CurrentAction == PlayerAnimationTrigger.FishReel) visuals.CancelAnimation();
        }

        private void HideHint() => hud?.HideHint();

        private void SetMode(Mode mode)
        {
            Current = mode;
            modeAt = Time.time;
            if (mode != Mode.Fishing) hud?.HideHint();
        }
    }
}
