using UnityEngine;

[DisallowMultipleComponent]
public class InterfaceManager : MonoBehaviour
{
    public static InterfaceManager Instance { get; private set; }

    [SerializeField] private InteractionUI interactionUI;
    [SerializeField] private TowerOfBabel.InventoryUI inventoryUI;
    [SerializeField] private TowerOfBabel.UpgradeUI upgradeUI;
    [SerializeField] private TowerOfBabel.ServerStatusUI serverStatusUI;
    [SerializeField] private TowerOfBabel.AnimationEmoteUI animationEmoteUI;
    [SerializeField] private TowerOfBabel.Interface.AeroDock menuLauncher;
    [SerializeField] private TowerOfBabel.GameMenuUI gameMenu;
    [SerializeField] private TowerOfBabel.StatisticsUI statisticsUI;

    public TowerOfBabel.GameMenuUI GameMenu => gameMenu;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError("Only one InterfaceManager can be active at a time.", this);
            enabled = false;
            return;
        }

        Instance = this;
        if (upgradeUI == null)
            upgradeUI = FindFirstObjectByType<TowerOfBabel.UpgradeUI>(FindObjectsInactive.Include);
        if (gameMenu == null)
            gameMenu = FindFirstObjectByType<TowerOfBabel.GameMenuUI>(FindObjectsInactive.Include);
        if (statisticsUI == null)
            statisticsUI = FindFirstObjectByType<TowerOfBabel.StatisticsUI>(FindObjectsInactive.Include);
        gameMenu?.Bind(this);
        interactionUI?.Hide();
        statisticsUI?.Hide();
        inventoryUI?.Hide();
        upgradeUI?.Hide();
        serverStatusUI?.ShowDisconnected();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public void ShowInteraction(string objectName, string detail, Color detailColor, string prompt,TowerOfBabel.Resources.ResourceType? resourceType=null)
    {
        interactionUI.Show(objectName, detail, detailColor, prompt,resourceType);
    }

    public void ShowInteraction(string objectName,string detail,Color detailColor,string prompt,TowerOfBabel.Resources.Interaction.InteractionResourceData resources)
    {
        interactionUI.Show(objectName,detail,detailColor,prompt,resources);
    }

    /// <summary>A resource-free action (fishing) with its own icon in the popup's action well.</summary>
    public void ShowInteraction(string objectName,string detail,Color detailColor,string prompt,Sprite actionIcon)
    {
        interactionUI.Show(objectName,detail,detailColor,prompt,actionIcon);
    }

    public void SetInteractionProgress(float normalizedProgress)
    {
        interactionUI.SetProgress(normalizedProgress);
    }

    public void HideInteractionProgress()
    {
        interactionUI.HideProgress();
    }

    public void HideInteraction()
    {
        interactionUI.Hide();
    }

    /// <summary>I: the menu on its Inventory page (or closes it when that page is showing).</summary>
    public void ToggleInventory()
    {
        if (gameMenu != null) { gameMenu.Toggle(TowerOfBabel.GameMenuPage.Inventory); return; }
        if (inventoryUI != null && inventoryUI.IsVisible) HideInventory();
        else ShowInventory();
    }

    /// <summary>True while a menu page or the emote wheel is open.</summary>
    public bool IsAnyWindowOpen =>
        (inventoryUI != null && inventoryUI.IsVisible) || (upgradeUI != null && upgradeUI.IsVisible) ||
        (statisticsUI != null && statisticsUI.IsVisible) ||
        (animationEmoteUI != null && animationEmoteUI.IsVisible);

    public void ShowInventory()
    {
        if (gameMenu != null) gameMenu.Open(TowerOfBabel.GameMenuPage.Inventory);
        else ShowMenuWindow(TowerOfBabel.GameMenuPage.Inventory);
    }

    public void HideInventory() => HidePage(TowerOfBabel.GameMenuPage.Inventory);

    /// <summary>Tab: opens the menu on its last page, or closes it.</summary>
    public void ToggleMenu()
    {
        if (gameMenu != null) gameMenu.Toggle();
        else ToggleUpgrade();
    }

    /// <summary>The dock's upgrade button: the menu on its Upgrades page (or closes it when that page is showing).</summary>
    public void ToggleUpgrade()
    {
        if (gameMenu != null) { gameMenu.Toggle(TowerOfBabel.GameMenuPage.Upgrades); return; }
        if (upgradeUI != null && upgradeUI.IsVisible) HideUpgrade();
        else ShowUpgrade();
    }

    public void ShowUpgrade()
    {
        if (gameMenu != null) gameMenu.Open(TowerOfBabel.GameMenuPage.Upgrades);
        else ShowMenuWindow(TowerOfBabel.GameMenuPage.Upgrades);
    }

    public void HideUpgrade() => HidePage(TowerOfBabel.GameMenuPage.Upgrades);

    public void ToggleStatistics()
    {
        if (gameMenu != null) gameMenu.Toggle(TowerOfBabel.GameMenuPage.Statistics);
        else if (statisticsUI != null && statisticsUI.IsVisible) statisticsUI.Hide();
        else ShowMenuWindow(TowerOfBabel.GameMenuPage.Statistics);
    }

    public void ShowStatistics()
    {
        if (gameMenu != null) gameMenu.Open(TowerOfBabel.GameMenuPage.Statistics);
        else ShowMenuWindow(TowerOfBabel.GameMenuPage.Statistics);
    }

    private void HidePage(TowerOfBabel.GameMenuPage page)
    {
        if (gameMenu != null && gameMenu.IsOpen && gameMenu.Page == page) gameMenu.Close();
        else HideWindow(page);
    }

    /// <summary>Shows the window behind a menu page and hides every other window (the menu's tabs call this).</summary>
    public void ShowMenuWindow(TowerOfBabel.GameMenuPage page)
    {
        TowerOfBabel.Settings.SettingsMenuUI.Instance?.Hide();
        TowerOfBabel.Cheats.CheatMenuUI.Instance?.Hide();
        menuLauncher?.Close();
        animationEmoteUI?.Hide();
        // Hide the others first so the cursor and input lock they restore are captured again by the new page.
        for (int i = 0; i < TowerOfBabel.GameMenuUI.PageCount; i++)
            if ((TowerOfBabel.GameMenuPage)i != page) HideWindow((TowerOfBabel.GameMenuPage)i);
        switch (page)
        {
            case TowerOfBabel.GameMenuPage.Upgrades: upgradeUI?.Show(); break;
            case TowerOfBabel.GameMenuPage.Inventory: inventoryUI?.Show(); break;
            default: statisticsUI?.Show(); break;
        }
    }

    public void HideMenuWindows()
    {
        for (int i = 0; i < TowerOfBabel.GameMenuUI.PageCount; i++) HideWindow((TowerOfBabel.GameMenuPage)i);
    }

    public bool IsMenuWindowVisible(TowerOfBabel.GameMenuPage page) => page switch
    {
        TowerOfBabel.GameMenuPage.Upgrades => upgradeUI != null && upgradeUI.IsVisible,
        TowerOfBabel.GameMenuPage.Inventory => inventoryUI != null && inventoryUI.IsVisible,
        _ => statisticsUI != null && statisticsUI.IsVisible
    };

    private void HideWindow(TowerOfBabel.GameMenuPage page)
    {
        switch (page)
        {
            case TowerOfBabel.GameMenuPage.Upgrades: upgradeUI?.Hide(); break;
            case TowerOfBabel.GameMenuPage.Inventory: inventoryUI?.Hide(); break;
            default: statisticsUI?.Hide(); break;
        }
    }

    public void ToggleEmotes()
    {
        TowerOfBabel.Settings.SettingsMenuUI.Instance?.Hide();
        TowerOfBabel.Cheats.CheatMenuUI.Instance?.Hide();
        menuLauncher?.Close();
        if (animationEmoteUI == null) return;
        if (animationEmoteUI.IsVisible) animationEmoteUI.Hide();
        else
        {
            if (gameMenu != null) gameMenu.Close();
            else HideMenuWindows();
            animationEmoteUI.Show();
        }
    }

    public void HideEmotes() => animationEmoteUI?.Hide();

    public void ShowServerDisconnected() => serverStatusUI?.ShowDisconnected();
    public void ShowServerConnecting() => serverStatusUI?.ShowConnecting();
    public void HideServerStatus() => serverStatusUI?.Hide();
}
