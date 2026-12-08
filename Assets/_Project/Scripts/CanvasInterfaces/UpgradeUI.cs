using System.Collections.Generic;
using TMPro;
using TowerOfBabel.Networking.Upgrades;
using TowerOfBabel.Upgrades;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TowerOfBabel.Interface;

namespace TowerOfBabel
{
    public sealed class UpgradeUI : MonoBehaviour
    {
        [SerializeField] private GameObject visuals;
        [SerializeField] private GameObject prefab;
        [SerializeField] private GameObject jobTitle;
        [SerializeField] private Button gatherButton;
        [SerializeField] private Button processorButton;
        [SerializeField] private Button builderButton;
        [SerializeField] private GameObject gatherBoard;
        [SerializeField] private GameObject processorBoard;
        [SerializeField] private GameObject builderBoard;
        [SerializeField] private Button fishingButton;
        [SerializeField] private GameObject fishingBoard;
        [SerializeField] private Button generalButton;
        [SerializeField] private GameObject generalBoard;
        [SerializeField] private Button sculptButton;
        [SerializeField] private GameObject sculptBoard;

        [Header("Input")]
        [SerializeField] private InputActionAsset inputActions;
        [SerializeField] private string toggleActionName = "Player/Upgrade";

        [Header("Progress Presentation")]
        [SerializeField] private Image experienceFill;
        [SerializeField] private TMP_Text boardHint;
        [SerializeField] private UnityEngine.UI.ScrollRect treeScroll;
        [SerializeField] private UpgradeTooltip tooltip;
        private Vector2 lastBoardSize;

        private readonly Dictionary<UpgradeJob, Dictionary<string, UpgradeButton>> boardButtons = new();
        private NetworkUpgradeService upgradeService;
        private InputAction toggleAction;
        private TMP_Text jobTitleText;
        private TMP_Text levelText;
        private TMP_Text experienceText;
        private UpgradeJob selectedJob = UpgradeJob.Gather;
        private PlayerControlStateMachine controlStateMachine;
        private CursorStateConfig? previousCursorState;
        private bool inputLockApplied;
        private bool boardsBuilt;

        public bool IsVisible => AeroPanelMotion.IsVisible(visuals);
        public UpgradeJob SelectedJob => selectedJob;

        private void Awake()
        {
            ResolveReferences();
            RegisterNavigationListeners();
            TryBindService();
            Hide();
        }

        private void OnEnable()
        {
            ResolveReferences();
            BindToggleAction();
            TryBindService();
        }

        private void Update()
        {
            if (upgradeService == null || !boardsBuilt)
                TryBindService();
            if (boardsBuilt && gatherBoard != null && gatherBoard.transform is RectTransform board &&
                board.rect.size != lastBoardSize)
                FitBoards();
        }

        private void OnDisable()
        {
            if (toggleAction != null)
            {
                toggleAction.performed -= HandleTogglePerformed;
                toggleAction.Disable();
                toggleAction = null;
            }

            UnbindService();
            RestoreCursorState();
            ReleaseInputLock();
        }

        private void OnDestroy()
        {
            if (gatherButton != null)
                gatherButton.onClick.RemoveListener(ShowGatherBoard);
            if (processorButton != null)
                processorButton.onClick.RemoveListener(ShowProcessorBoard);
            if (builderButton != null)
                builderButton.onClick.RemoveListener(ShowBuilderBoard);
            if (fishingButton != null)
                fishingButton.onClick.RemoveListener(ShowFishingBoard);
            if (generalButton != null)
                generalButton.onClick.RemoveListener(ShowGeneralBoard);
            if (sculptButton != null)
                sculptButton.onClick.RemoveListener(ShowSculptBoard);
        }

        public void Show()
        {
            ResolveReferences();
            TryBindService();
            if (visuals == null || IsVisible)
                return;

            RefreshSelectedBoard();
            previousCursorState = CursorStateConfig.Current;
            CursorStateConfig.UnlockedVisible.Apply();
            if (controlStateMachine != null)
            {
                controlStateMachine.SetModalInputLocked(true);
                inputLockApplied = true;
            }
            AeroPanelMotion.SetVisible(visuals, true);
        }

        public void Hide()
        {
            tooltip?.Hide();
            AeroPanelMotion.SetVisible(visuals, false);
            RestoreCursorState();
            ReleaseInputLock();
        }

        public void Toggle()
        {
            if (IsVisible)
                Hide();
            else
                Show();
        }

        public void ShowGatherBoard() => SelectBoard(UpgradeJob.Gather);
        public void ShowProcessorBoard() => SelectBoard(UpgradeJob.Process);
        public void ShowBuilderBoard() => SelectBoard(UpgradeJob.Build);
        public void ShowFishingBoard() => SelectBoard(UpgradeJob.Fish);
        public void ShowGeneralBoard() => SelectBoard(UpgradeJob.General);
        public void ShowSculptBoard() => SelectBoard(UpgradeJob.Sculpt);

        /// <summary>The board object for <paramref name="job"/>, or null when this window has none.</summary>
        public GameObject BoardFor(UpgradeJob job) => job switch
        {
            UpgradeJob.Gather => gatherBoard,
            UpgradeJob.Process => processorBoard,
            UpgradeJob.Build => builderBoard,
            UpgradeJob.Fish => fishingBoard,
            UpgradeJob.General => generalBoard,
            UpgradeJob.Sculpt => sculptBoard,
            _ => null
        };

        public Button TabFor(UpgradeJob job) => job switch
        {
            UpgradeJob.Gather => gatherButton,
            UpgradeJob.Process => processorButton,
            UpgradeJob.Build => builderButton,
            UpgradeJob.Fish => fishingButton,
            UpgradeJob.General => generalButton,
            UpgradeJob.Sculpt => sculptButton,
            _ => null
        };

        private GameObject[] Boards => new[] { generalBoard, gatherBoard, processorBoard, builderBoard, fishingBoard, sculptBoard };

        private void SelectBoard(UpgradeJob job)
        {
            tooltip?.Hide();
            bool changed=selectedJob!=job;
            selectedJob = job;
            foreach (UpgradeJob each in PlayerUpgradeProgress.AllJobs)
            {
                GameObject board = BoardFor(each);
                if (board != null)
                    board.SetActive(job == each);
            }
            GameObject selectedBoard = BoardFor(job);
            if(treeScroll!=null && selectedBoard!=null)
            {
                treeScroll.StopMovement();
                treeScroll.content=(RectTransform)selectedBoard.transform;
                if(changed) treeScroll.content.anchoredPosition=Vector2.zero;
            }
            RefreshSelectedBoard();
        }

        private void BuildBoards()
        {
            if (upgradeService == null || upgradeService.Config == null || prefab == null)
                return;

            ClearBoards();
            foreach (UpgradeJob job in PlayerUpgradeProgress.AllJobs)
                BuildBoard(job, BoardFor(job));
            boardsBuilt = true;
            FitBoards();
            SelectBoard(selectedJob);
        }

        private void BuildBoard(UpgradeJob job, GameObject board)
        {
            Dictionary<string, UpgradeButton> views = new();
            boardButtons[job] = views;
            if (board == null)
                return;

            IReadOnlyList<UpgradeData> upgrades = upgradeService.Config.GetUpgrades(job);
            for (int i = 0; i < upgrades.Count; i++)
            {
                UpgradeData data = upgrades[i];
                if (data == null || string.IsNullOrWhiteSpace(data.Id) || views.ContainsKey(data.Id))
                    continue;

                GameObject instance = Instantiate(prefab, board.transform);
                instance.name = data.IsLevelFiftyUpgrade
                    ? "Upgrade_50"
                    : $"Upgrade_{data.Row}_{data.Column}";
                UpgradeButton view = instance.GetComponent<UpgradeButton>();
                if (view == null)
                {
                    Debug.LogError("The upgrade prefab requires an UpgradeButton component.", instance);
                    Destroy(instance);
                    continue;
                }

                RectTransform rect = instance.transform as RectTransform;
                if (rect != null)
                {
                    rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                    rect.sizeDelta = UpgradeBoardLayout.NodeSize;
                    rect.anchoredPosition = UpgradeBoardLayout.TreePosition(data);
                }

                string upgradeId = data.Id;
                view.Configure(data, () => RequestPurchase(job, upgradeId),
                    UpgradeButtonState.CannotBuy);
                view.BindTooltip(tooltip);
                views.Add(data.Id, view);
            }
        }

        private void ClearBoards()
        {
            foreach (GameObject board in Boards)
            {
                if (board == null)
                    continue;
                for (int i = board.transform.childCount - 1; i >= 0; i--)
                    Destroy(board.transform.GetChild(i).gameObject);
            }
            boardButtons.Clear();
        }

        private void FitBoards()
        {
            foreach (GameObject board in Boards)
            {
                if (board == null || board.transform is not RectTransform boardRect) continue;
                Vector2 size = UpgradeBoardLayout.NodeSize;
                foreach (UpgradeButton view in board.GetComponentsInChildren<UpgradeButton>(true))
                {
                    if (view.Data == null) continue;
                    RectTransform rect = (RectTransform)view.transform;
                    rect.sizeDelta = size;
                    rect.anchoredPosition = UpgradeBoardLayout.TreePosition(view.Data);
                }
            }
            if (gatherBoard != null) lastBoardSize = ((RectTransform)gatherBoard.transform).rect.size;
        }

        private void RequestPurchase(UpgradeJob job, string upgradeId)
        {
            tooltip?.Hide();
            upgradeService?.RequestPurchase(job, upgradeId);
        }

        private void RefreshSelectedBoard()
        {
            if (upgradeService == null || upgradeService.Config == null || !boardsBuilt)
                return;

            UpgradeJobSnapshot snapshot = upgradeService.GetLocalSnapshot(selectedJob);
            tooltip?.Hide();
            HashSet<string> purchased = new(snapshot.PurchasedUpgradeIds ?? System.Array.Empty<string>());
            if (boardButtons.TryGetValue(selectedJob, out Dictionary<string, UpgradeButton> views))
            {
                foreach (KeyValuePair<string, UpgradeButton> pair in views)
                {
                    UpgradeButton view = pair.Value;
                    UpgradeData data = view != null ? view.Data : null;
                    if (data == null)
                        continue;

                    bool isPurchased = purchased.Contains(data.Id);
                    bool isRevealed = isPurchased || IsRevealed(data, purchased);
                    view.gameObject.SetActive(isRevealed);
                    view.SetupUpgradeData(data);
                    if (isPurchased)
                        view.SetState(UpgradeButtonState.Purchased);
                    else
                        view.SetState(isRevealed && snapshot.AvailablePoints > 0
                            ? UpgradeButtonState.CanBuy
                            : UpgradeButtonState.CannotBuy);
                }
            }

            if (jobTitleText != null)
                jobTitleText.text = GetJobTitle(selectedJob);
            foreach(var board in Boards)
                board?.GetComponent<AeroTreeConnections>()?.Refresh();
            foreach (UpgradeJob each in PlayerUpgradeProgress.AllJobs)
                SetTab(TabFor(each), selectedJob == each);
            if (boardHint != null)
                boardHint.text = snapshot.AvailablePoints > 0
                    ? "Drag to explore. Hover a skill for details. Click blue skills to unlock."
                    : "Drag to explore. Earn experience to unlock your next skill.";
            if (experienceFill != null)
            {
                int required = UpgradeJobProgress.GetExperienceRequired(snapshot.Level);
                experienceFill.fillAmount = required > 0 ? Mathf.Clamp01((float)snapshot.Experience / required) : 1f;
            }
            if (levelText != null)
                levelText.text = $"Lv {snapshot.Level} | Pts {snapshot.AvailablePoints}";
            if (experienceText != null)
            {
                int required = UpgradeJobProgress.GetExperienceRequired(snapshot.Level);
                experienceText.text = required > 0
                    ? $"XP {snapshot.Experience}/{required}"
                    : "XP MAX";
            }
        }

        private static void SetTab(Button tab, bool selected)
        {
            if (tab == null) return;
            var image = tab.GetComponent<UnityEngine.UI.Image>();
            // The blue glass material supplies the color; multiplying it by green made selected tabs dark teal.
            if (image != null) image.color = Color.white;
            var outline=tab.GetComponent<UnityEngine.UI.Outline>();
            if(outline!=null) outline.enabled=selected;
        }

        private bool IsRevealed(UpgradeData data, HashSet<string> purchased)
        {
            UpgradeTreeConfig config = upgradeService.Config;
            if (data.IsLevelFiftyUpgrade)
            {
                UpgradeData prerequisite = config.GetGridUpgrade(selectedJob,
                    UpgradeTreeConfig.LevelFiftyPrerequisiteRow,
                    UpgradeTreeConfig.LevelFiftyPrerequisiteColumn);
                return prerequisite != null && purchased.Contains(prerequisite.Id);
            }

            if (data.Row == UpgradeTreeConfig.CenterCoordinate &&
                data.Column == UpgradeTreeConfig.CenterCoordinate)
                return true;

            return IsPurchasedAt(config, data.Row - 1, data.Column, purchased) ||
                   IsPurchasedAt(config, data.Row + 1, data.Column, purchased) ||
                   IsPurchasedAt(config, data.Row, data.Column - 1, purchased) ||
                   IsPurchasedAt(config, data.Row, data.Column + 1, purchased);
        }

        private bool IsPurchasedAt(UpgradeTreeConfig config, int row, int column,
            HashSet<string> purchased)
        {
            if (row < 0 || row >= UpgradeTreeConfig.GridSize ||
                column < 0 || column >= UpgradeTreeConfig.GridSize)
                return false;

            UpgradeData adjacent = config.GetGridUpgrade(selectedJob, row, column);
            return adjacent != null && purchased.Contains(adjacent.Id);
        }

        private void TryBindService()
        {
            NetworkUpgradeService candidate = NetworkUpgradeService.Instance;
            if (candidate == null)
                candidate = FindFirstObjectByType<NetworkUpgradeService>(FindObjectsInactive.Include);
            if (candidate == null)
                return;

            if (upgradeService != candidate)
            {
                UnbindService();
                upgradeService = candidate;
                upgradeService.LocalProgressChanged += HandleProgressChanged;
                boardsBuilt = false;
            }

            if (!boardsBuilt && upgradeService.Config != null)
                BuildBoards();
        }

        private void UnbindService()
        {
            if (upgradeService != null)
                upgradeService.LocalProgressChanged -= HandleProgressChanged;
            upgradeService = null;
        }

        private void HandleProgressChanged(UpgradeJob job, UpgradeJobSnapshot snapshot)
        {
            if (job == selectedJob)
                RefreshSelectedBoard();
        }

        private void ResolveReferences()
        {
            jobTitleText = jobTitle != null ? jobTitle.GetComponent<TMP_Text>() : null;
            Transform visualTransform = visuals != null ? visuals.transform : transform;
            levelText = visualTransform.Find("Level")?.GetComponent<TMP_Text>();
            experienceText = visualTransform.Find("Experience")?.GetComponent<TMP_Text>();
            if (inputActions == null)
            {
                InventoryUI inventory = FindFirstObjectByType<InventoryUI>(FindObjectsInactive.Include);
                inputActions = inventory != null ? inventory.InputActions : null;
            }
            if (controlStateMachine == null)
                controlStateMachine = FindFirstObjectByType<PlayerControlStateMachine>(FindObjectsInactive.Include);
        }

        private void RegisterNavigationListeners()
        {
            if (gatherButton != null)
                gatherButton.onClick.AddListener(ShowGatherBoard);
            if (processorButton != null)
                processorButton.onClick.AddListener(ShowProcessorBoard);
            if (builderButton != null)
                builderButton.onClick.AddListener(ShowBuilderBoard);
            if (fishingButton != null)
                fishingButton.onClick.AddListener(ShowFishingBoard);
            if (generalButton != null)
                generalButton.onClick.AddListener(ShowGeneralBoard);
            if (sculptButton != null)
                sculptButton.onClick.AddListener(ShowSculptBoard);
        }

        private void BindToggleAction()
        {
            if (toggleAction != null)
                return;

            toggleAction = inputActions?.FindAction(toggleActionName, false);
            if (toggleAction == null)
            {
                Debug.LogWarning($"Input action '{toggleActionName}' was not found for the upgrade menu.", this);
                return;
            }

            toggleAction.performed += HandleTogglePerformed;
            toggleAction.Enable();
        }

        private void HandleTogglePerformed(InputAction.CallbackContext context)
        {
            // Tab opens the game menu on its last page; the Upgrades page is one of its tabs.
            InterfaceManager.Instance?.ToggleMenu();
        }

        private void RestoreCursorState()
        {
            if (!previousCursorState.HasValue)
                return;
            previousCursorState.Value.Apply();
            previousCursorState = null;
        }

        private void ReleaseInputLock()
        {
            if (!inputLockApplied)
                return;
            controlStateMachine?.SetModalInputLocked(false);
            inputLockApplied = false;
        }

        public static string GetJobTitle(UpgradeJob job)
        {
            return job switch
            {
                UpgradeJob.Gather => "Gather",
                UpgradeJob.Process => "Processor",
                UpgradeJob.Build => "Builder",
                UpgradeJob.Fish => "Fishing",
                UpgradeJob.General => "General",
                UpgradeJob.Sculpt => "Sculpting",
                _ => job.ToString()
            };
        }
    }
}
