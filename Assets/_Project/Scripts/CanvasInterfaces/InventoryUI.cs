using System.Collections.Generic;
using TowerOfBabel.Resources;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TowerOfBabel
{
    public class InventoryUI : MonoBehaviour
    {
        [SerializeField] private GameObject visuals;

        [SerializeField] private GameObject resourcePrefab;
        [SerializeField] private Transform targetListResources;
        [SerializeField] private ResourceDefinitionCollection definitionCollection;
        [SerializeField] private PlayerResourceWallet wallet;
        [SerializeField] private InputActionAsset inputActions;
        [SerializeField] private string toggleActionName = "Player/Inventory";
        [Tooltip("Line under the grid that states how much the bag holds.")]
        [SerializeField] private TMPro.TMP_Text footer;

        private readonly Dictionary<ResourceType, ResourceInventoryDisplay> displays = new();
        private InputAction toggleAction;
        private PlayerControlStateMachine controlStateMachine;
        private CursorStateConfig? previousCursorState;
        private bool inputLockApplied;
        private int shownCapacity = -1;

        public bool IsVisible => TowerOfBabel.Interface.AeroPanelMotion.IsVisible(visuals);
        public InputActionAsset InputActions => inputActions;

        private void Awake()
        {
            Hide();
            BuildResourceList();
        }

        private void OnEnable()
        {
            if (wallet != null)
                wallet.ResourceAmountChanged += HandleResourceAmountChanged;

            // The project's input asset carries every remappable key; the settings apply the player's keys to it.
            if (inputActions != null) TowerOfBabel.Settings.GameInput.Use(inputActions);
            toggleAction = inputActions?.FindAction(toggleActionName, false);
            if (toggleAction != null)
            {
                toggleAction.performed += HandleTogglePerformed;
                toggleAction.Enable();
            }
        }

        private void OnDisable()
        {
            RestoreControls();
            if (wallet != null)
                wallet.ResourceAmountChanged -= HandleResourceAmountChanged;

            if (toggleAction != null)
            {
                toggleAction.performed -= HandleTogglePerformed;
                toggleAction.Disable();
            }
        }

        private void Update()
        {
            if (footer == null || !IsVisible) return;
            int capacity = TowerOfBabel.Networking.Resources.NetworkResourceService.Instance?.LocalCapacity ?? 0;
            if (capacity == shownCapacity) return;
            shownCapacity = capacity;
            footer.text = FooterText(capacity);
        }

        /// <summary>The footer under the grid: the bag's capacity, with fish counted in points at a larger allowance.</summary>
        public static string FooterText(int capacity) => capacity <= 0
            ? "Gather, process and fish to fill your bag."
            : $"Holds {capacity} of each material  |  {TowerOfBabel.Networking.Resources.ServerPlayerResourceStore.CapacityFor(capacity, ResourceType.Fish)} fish points";

        public void Show()
        {
            if (visuals == null || IsVisible) return;
            shownCapacity = -1;
            previousCursorState = CursorStateConfig.Current;
            CursorStateConfig.UnlockedVisible.Apply();
            controlStateMachine = FindFirstObjectByType<PlayerControlStateMachine>();
            if (controlStateMachine != null)
            {
                controlStateMachine.SetModalInputLocked(true);
                inputLockApplied = true;
            }
            TowerOfBabel.Interface.AeroPanelMotion.SetVisible(visuals, true);
        }
        public void Hide()
        {
            TowerOfBabel.Interface.AeroPanelMotion.SetVisible(visuals, false);
            RestoreControls();
        }
        private void RestoreControls()
        {
            if (previousCursorState.HasValue) previousCursorState.Value.Apply();
            previousCursorState = null;
            if (inputLockApplied) controlStateMachine?.SetModalInputLocked(false);
            inputLockApplied = false;
        }

        public void Toggle()
        {
            if (IsVisible)
                Hide();
            else
                Show();
        }

        public void BuildResourceList()
        {
            foreach (ResourceInventoryDisplay display in displays.Values)
            {
                if (display != null)
                    Destroy(display.gameObject);
            }

            displays.Clear();
            if (definitionCollection == null || wallet == null || resourcePrefab == null || targetListResources == null)
                return;

            foreach (ResourceDefinition definition in definitionCollection.Definitions)
            {
                if (definition == null || displays.ContainsKey(definition.ResourceType))
                    continue;

                GameObject instance = Instantiate(resourcePrefab, targetListResources);
                ResourceInventoryDisplay display = instance.GetComponent<ResourceInventoryDisplay>();
                if (display == null)
                {
                    Destroy(instance);
                    continue;
                }

                display.Bind(definition, wallet.GetAmount(definition.ResourceType));
                displays.Add(definition.ResourceType, display);
            }
        }

        public bool TryGetDisplay(ResourceType resourceType, out ResourceInventoryDisplay display)
        {
            return displays.TryGetValue(resourceType, out display);
        }

        private void HandleTogglePerformed(InputAction.CallbackContext context)
        {
            InterfaceManager.Instance?.ToggleInventory();
        }

        private void HandleResourceAmountChanged(ResourceType resourceType, int amount)
        {
            if (displays.TryGetValue(resourceType, out ResourceInventoryDisplay display))
                display.SetAmount(amount);
        }
    }
}
