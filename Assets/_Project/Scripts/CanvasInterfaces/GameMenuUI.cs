using System;
using TMPro;
using TowerOfBabel.Interface;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TowerOfBabel
{
    public enum GameMenuPage { Upgrades = 0, Inventory = 1, Statistics = 2 }

    /// <summary>
    /// The game menu: Tab opens it on the last page, a row of glass tabs across the top switches between the
    /// Upgrades, Inventory and Statistics windows, and 1/2/3 pick a page while it is open (the keys keep their
    /// usual meaning, such as Scan on 1, while it is closed: the menu's modal lock blocks them then).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameMenuUI : MonoBehaviour
    {
        public const int PageCount = 3;

        [SerializeField] private GameObject visuals;
        [SerializeField] private Button upgradesTab;
        [SerializeField] private Button inventoryTab;
        [SerializeField] private Button statisticsTab;

        private InterfaceManager manager;
        private bool switching;

        public bool IsOpen { get; private set; }
        public GameMenuPage Page { get; private set; } = GameMenuPage.Upgrades;
        public GameObject Visuals => visuals;

        public static string PageTitle(GameMenuPage page) => page switch
        {
            GameMenuPage.Upgrades => "Upgrades",
            GameMenuPage.Inventory => "Inventory",
            _ => "Statistics"
        };

        public static AeroIconKind PageIcon(GameMenuPage page) => page switch
        {
            GameMenuPage.Upgrades => AeroIconKind.Tower,
            GameMenuPage.Inventory => AeroIconKind.Bag,
            _ => AeroIconKind.Chart
        };

        /// <summary>The page a number key opens (1, 2, 3 on the top row or the keypad), or null.</summary>
        public static GameMenuPage? PageForKey(Key key) => key switch
        {
            Key.Digit1 or Key.Numpad1 => GameMenuPage.Upgrades,
            Key.Digit2 or Key.Numpad2 => GameMenuPage.Inventory,
            Key.Digit3 or Key.Numpad3 => GameMenuPage.Statistics,
            _ => null
        };

        public Button TabFor(GameMenuPage page) => page switch
        {
            GameMenuPage.Upgrades => upgradesTab,
            GameMenuPage.Inventory => inventoryTab,
            _ => statisticsTab
        };

        private void Awake()
        {
            if (upgradesTab != null) upgradesTab.onClick.AddListener(() => Open(GameMenuPage.Upgrades));
            if (inventoryTab != null) inventoryTab.onClick.AddListener(() => Open(GameMenuPage.Inventory));
            if (statisticsTab != null) statisticsTab.onClick.AddListener(() => Open(GameMenuPage.Statistics));
            if (visuals != null) visuals.SetActive(false);
        }

        public void Bind(InterfaceManager interfaceManager) => manager = interfaceManager;

        private InterfaceManager Manager => manager != null ? manager : InterfaceManager.Instance;

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open(Page);
        }

        /// <summary>Opens <paramref name="page"/>, or closes the menu when it is already showing that page.</summary>
        public void Toggle(GameMenuPage page)
        {
            if (IsOpen && Page == page) Close();
            else Open(page);
        }

        public void Open(GameMenuPage page)
        {
            Page = page;
            switching = true;
            try { Manager?.ShowMenuWindow(page); }
            finally { switching = false; }
            IsOpen = true;
            AeroPanelMotion.SetVisible(visuals, true);
            RefreshTabs();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            switching = true;
            try { Manager?.HideMenuWindows(); }
            finally { switching = false; }
            AeroPanelMotion.SetVisible(visuals, false);
        }

        private static readonly Key[] PageKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Numpad1, Key.Numpad2, Key.Numpad3 };
        private GameMenuPage? heldPage;

        private void Update()
        {
            // Edge-detected over every keyboard: a press is seen even when it landed between input updates.
            GameMenuPage? pressed = PressedPage();
            bool fresh = pressed.HasValue && pressed != heldPage;
            heldPage = pressed;
            if (!IsOpen) return;
            if (fresh)
            {
                if (pressed.Value != Page) Open(pressed.Value);
                return;
            }
            // A window closed itself (its close button, Escape): the tabs go with it.
            if (!switching && Manager != null && !Manager.IsMenuWindowVisible(Page)) Close();
        }

        private static GameMenuPage? PressedPage()
        {
            foreach (InputDevice device in InputSystem.devices)
            {
                if (device is not Keyboard keyboard || !keyboard.added) continue;
                foreach (Key key in PageKeys)
                    if (keyboard[key].isPressed) return PageForKey(key);
            }
            return null;
        }

        private void RefreshTabs() => RefreshTabs(Page);

        /// <summary>Lights the tab of <paramref name="selectedPage"/> and dims the others.</summary>
        public void RefreshTabs(GameMenuPage selectedPage)
        {
            for (int i = 0; i < PageCount; i++)
            {
                Button tab = TabFor((GameMenuPage)i);
                if (tab == null) continue;
                bool selected = (GameMenuPage)i == selectedPage;
                var outline = tab.GetComponent<UnityEngine.UI.Outline>();
                if (outline != null) outline.enabled = selected;
                tab.transform.localScale = Vector3.one * (selected ? 1.04f : 1f);
                var group = tab.GetComponent<CanvasGroup>();
                if (group != null) group.alpha = selected ? 1f : .82f;
            }
        }
    }
}
