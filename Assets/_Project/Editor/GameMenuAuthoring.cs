using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using TowerOfBabel;
using TowerOfBabel.Interface;
using TowerOfBabel.Resources;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Builds the game menu of the Frutiger Aero interface: the glass tab bar (1 Upgrades, 2 Inventory, 3 Statistics)
/// over the windows, the grid inventory window the same size as the upgrade window, the Statistics window (a copy
/// of the upgrade window's frame with section tabs on its rail and rows in its well), the General and Sculpting
/// tabs on the upgrade rail, and the interaction popup moved to the top centre of the screen.
/// </summary>
public static class GameMenuAuthoring
{
    public const string Screens = FrutigerAeroBuilder.Root + "/Prefabs/Screens/";
    public const string UpgradePrefab = Screens + "Upgrade.prefab";
    public const string InventoryPrefab = Screens + "Inventory.prefab";
    public const string InteractionPrefab = Screens + "Interaction.prefab";
    public const string StatisticsPrefab = Screens + "Statistics.prefab";
    public const string GameMenuPrefab = Screens + "GameMenu.prefab";
    public const string InterfacePrefab = FrutigerAeroBuilder.Root + "/Prefabs/FrutigerInterface.prefab";
    public const string RowPrefab = "Assets/_Project/Prefabs/Interface/ResourceInventory.prefab";
    public const string CellPrefab = "Assets/_Project/Prefabs/Interface/ResourceInventoryCell.prefab";
    public const string DefinitionsPath = "Assets/_Project/Resources/Definitions/ResourceDefinitions.asset";

    /// <summary>The menu windows fill the screen less this margin (the upgrade window's own inset).</summary>
    public static readonly Vector2 WindowInset = new(-180f, -200f);
    public static readonly Vector2 InventoryCell = new(236f, 176f);
    public const float RailTabHeight = 72f, RailTabStep = 80f, RailTabTop = -66f;
    public static readonly Vector2 MenuTab = new(244f, 58f);
    public const float RowHeight = 74f;
    public static readonly Color Ink = new(.035f, .22f, .34f, 1f);
    public static readonly Color Soft = new(.14f, .37f, .47f, 1f);
    public static readonly Color Azure = new(.06f, .58f, .91f, 1f);

    public static readonly (string name, string label, AeroIconKind icon)[] RailTabs =
    {
        ("GeneralButton", "General", AeroIconKind.Star),
        ("GatherButton", null, AeroIconKind.Leaf),
        ("ProcessorButton", null, AeroIconKind.Cube),
        ("BuilderButton", null, AeroIconKind.Tower),
        ("FishingButton", null, AeroIconKind.Fish),
        ("SculptButton", "Sculpting", AeroIconKind.Chisel),
    };

    [MenuItem("Tower of Babel/Interface/Build game menu")]
    public static object Apply()
    {
        if (Application.dataPath.Replace('\\', '/') != "D:/PersonalProjects/the-tower-of-babel/Assets" || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run this in this project's Editor, in Edit Mode.");
        BuildStatisticsPrefab();
        InstallUpgradeRail();
        BuildInventoryCell();
        InstallInventoryGrid();
        MoveInteractionToTop();
        BuildGameMenuPrefab();
        InstallInInterface();
        AssetDatabase.SaveAssets();
        return new { statistics = StatisticsPrefab, menu = GameMenuPrefab, cell = CellPrefab };
    }

    // ------------------------------------------------------------------ helpers

    private static void Edit(string path, Action<GameObject> edit)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            edit(root);
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static RectTransform Rect(Transform t) => (RectTransform)t;

    private static void Stretch(RectTransform rect, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.pivot = new Vector2(.5f, .5f);
        rect.offsetMin = offsetMin; rect.offsetMax = offsetMax;
    }

    private static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = anchor; rect.pivot = pivot;
        rect.anchoredPosition = position; rect.sizeDelta = size;
    }

    private static void ClearListeners(Button button)
    {
        if (button == null) return;
        for (int i = button.onClick.GetPersistentEventCount() - 1; i >= 0; i--) UnityEventTools.RemovePersistentListener(button.onClick, i);
    }

    private static void Destroy(Transform parent, params string[] names)
    {
        foreach (string name in names)
        {
            Transform child = parent.Find(name);
            if (child != null) UnityEngine.Object.DestroyImmediate(child.gameObject);
        }
    }

    /// <summary>Restyles a rail tab clone: its name, label, pictogram (shown instead of any artwork) and height.</summary>
    private static void StyleTab(Transform tab, string name, string label, AeroIconKind kind, float height, float iconTop, float fontSize)
    {
        tab.name = name;
        var text = tab.Find("Label")?.GetComponent<TMP_Text>();
        if (text != null)
        {
            if (label != null) text.text = label;
            text.fontSize = fontSize;
        }
        var icon = tab.GetComponentInChildren<AeroIcon>(true);
        if (icon != null)
        {
            if (label != null)
            {
                icon.Kind = kind;
                icon.gameObject.name = kind + "Icon";
                icon.color = Color.white;
                icon.enabled = true;
                icon.gameObject.SetActive(true);
                var artwork = icon.transform.Find("Artwork")?.GetComponent<Image>();
                if (artwork != null) { artwork.sprite = null; artwork.enabled = false; }
            }
            var iconRect = Rect(icon.transform);
            iconRect.anchoredPosition = new Vector2(iconRect.anchoredPosition.x, iconTop);
        }
        var rect = Rect(tab);
        rect.sizeDelta = new Vector2(rect.sizeDelta.x, height);
    }

    // ------------------------------------------------------------------ upgrade rail

    /// <summary>Six tabs on the upgrade rail: General first, Sculpting last, each a little shorter so all fit.</summary>
    public static void InstallUpgradeRail() => Edit(UpgradePrefab, root =>
    {
        Transform rail = root.transform.Find("Visuals/SkillRail") ?? throw new InvalidOperationException("Upgrade prefab has no SkillRail.");
        Transform template = rail.Find("FishingButton") ?? throw new InvalidOperationException("Run the fishing install first.");
        var tabs = new List<Transform>();
        foreach (var (name, label, icon) in RailTabs)
        {
            Transform tab = rail.Find(name);
            if (tab == null)
            {
                tab = UnityEngine.Object.Instantiate(template.gameObject, rail).transform;
                ClearListeners(tab.GetComponent<Button>());
            }
            StyleTab(tab, name, label, icon, RailTabHeight, -16f, 28f);
            tabs.Add(tab);
            if (name == "FishingButton")
            {
                // It was cloned from Builder and still showed the tower artwork.
                var art = tab.GetComponentInChildren<AeroIcon>(true)?.transform.Find("Artwork")?.GetComponent<Image>();
                var fishIcon = AssetDatabase.LoadAssetAtPath<TowerOfBabel.Fishing.FishingAssets>(FishingAuthoring.AssetsPath)?.Icon;
                if (art != null && fishIcon != null) { art.sprite = fishIcon; art.preserveAspect = true; art.enabled = true; }
            }
        }
        for (int i = 0; i < tabs.Count; i++)
        {
            tabs[i].SetSiblingIndex(rail.Find("Choose").GetSiblingIndex() + 1 + i);
            var rect = Rect(tabs[i]);
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, RailTabTop - RailTabStep * i);
        }
        var choose = Rect(rail.Find("Choose"));
        choose.anchoredPosition = new Vector2(choose.anchoredPosition.x, -22f);
        var instructions = rail.Find("Instructions");
        if (instructions != null)
        {
            var rect = Rect(instructions);
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, RailTabTop - RailTabStep * (tabs.Count - 1) - RailTabHeight - 10f);
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, 66f);
            var text = instructions.GetComponent<TMP_Text>();
            text.text = "Drag the tree to explore.\nHover a skill for details.";
        }

        Transform viewport = root.transform.Find("Visuals/BoardWell/Viewport");
        Transform fishingBoard = viewport.Find("FishingBoard");
        GameObject Board(string name)
        {
            Transform board = viewport.Find(name);
            if (board == null)
            {
                board = UnityEngine.Object.Instantiate(fishingBoard.gameObject, viewport).transform;
                board.name = name;
                for (int i = board.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(board.GetChild(i).gameObject);
            }
            board.gameObject.SetActive(false);
            return board.gameObject;
        }

        var so = new SerializedObject(root.GetComponent<UpgradeUI>());
        so.FindProperty("generalButton").objectReferenceValue = rail.Find("GeneralButton").GetComponent<Button>();
        so.FindProperty("generalBoard").objectReferenceValue = Board("GeneralBoard");
        so.FindProperty("sculptButton").objectReferenceValue = rail.Find("SculptButton").GetComponent<Button>();
        so.FindProperty("sculptBoard").objectReferenceValue = Board("SculptBoard");
        so.ApplyModifiedPropertiesWithoutUndo();
    });

    // ------------------------------------------------------------------ inventory grid

    /// <summary>A square-ish inventory cell: icon well on top, name and amount centred under it.</summary>
    public static void BuildInventoryCell()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(CellPrefab) == null && !AssetDatabase.CopyAsset(RowPrefab, CellPrefab))
            throw new InvalidOperationException("Could not copy " + RowPrefab);
        Edit(CellPrefab, root =>
        {
            root.name = "ResourceInventoryCell";
            var rect = Rect(root.transform);
            rect.sizeDelta = InventoryCell;
            var layout = root.GetComponent<LayoutElement>();
            if (layout != null)
            {
                layout.minWidth = layout.preferredWidth = InventoryCell.x;
                layout.minHeight = layout.preferredHeight = InventoryCell.y;
            }
            Place(Rect(root.transform.Find("IconWell")), new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0f, -14f), new Vector2(76f, 76f));
            void Line(string name, float top, float height, float size, TextAlignmentOptions alignment)
            {
                var line = root.transform.Find(name);
                var r = Rect(line);
                r.anchorMin = new Vector2(0f, 1f); r.anchorMax = new Vector2(1f, 1f); r.pivot = new Vector2(.5f, 1f);
                r.anchoredPosition = new Vector2(0f, top); r.sizeDelta = new Vector2(-16f, height);
                var text = line.GetComponent<TMP_Text>();
                text.alignment = alignment; text.fontSize = size;
                text.overflowMode = TextOverflowModes.Ellipsis;
            }
            Line("ResourceName", -98f, 28f, 20f, TextAlignmentOptions.Center);
            Line("Amount", -128f, 34f, 26f, TextAlignmentOptions.Center);
            Place(Rect(root.transform.Find("AmountChange")), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-10f, -10f), new Vector2(90f, 24f));
            root.transform.Find("AmountChange").GetComponent<TMP_Text>().alignment = TextAlignmentOptions.Right;
            var glass = root.GetComponent<AeroGlassGeometry>();
            if (glass != null) glass.CornerRadius = 22f;
        });
    }

    public static void InstallInventoryGrid() => Edit(InventoryPrefab, root =>
    {
        Transform visuals = root.transform.Find("Visuals");
        var window = Rect(visuals);
        window.anchorMin = Vector2.zero; window.anchorMax = Vector2.one; window.pivot = new Vector2(.5f, .5f);
        window.anchoredPosition = Vector2.zero; window.sizeDelta = WindowInset;
        var title = visuals.Find("Titlebar/Title")?.GetComponent<TMP_Text>();
        if (title != null) title.text = "Inventory";
        Stretch(Rect(visuals.Find("ResourceScroll")), new Vector2(24f, 52f), new Vector2(-24f, -100f));
        Transform list = visuals.Find("ResourceScroll/Viewport/Resources");
        var vertical = list.GetComponent<VerticalLayoutGroup>();
        if (vertical != null) UnityEngine.Object.DestroyImmediate(vertical);
        var grid = list.GetComponent<GridLayoutGroup>() ?? list.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = InventoryCell;
        grid.spacing = new Vector2(18f, 18f);
        grid.padding = new RectOffset(20, 20, 20, 20);
        grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
        grid.startAxis = GridLayoutGroup.Axis.Horizontal;
        grid.childAlignment = TextAnchor.UpperCenter;
        grid.constraint = GridLayoutGroup.Constraint.Flexible;
        var fitter = list.GetComponent<ContentSizeFitter>() ?? list.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var scroll = visuals.Find("ResourceScroll").GetComponent<ScrollRect>();
        scroll.horizontal = false; scroll.vertical = true;
        var footer = visuals.Find("Footer").GetComponent<TMP_Text>();
        footer.alignment = TextAlignmentOptions.Center;
        Stretch(Rect(footer.transform), new Vector2(24f, 14f), new Vector2(-24f, 0f));
        Rect(footer.transform).anchorMax = new Vector2(1f, 0f);
        Rect(footer.transform).sizeDelta = new Vector2(-48f, 28f);
        Rect(footer.transform).anchoredPosition = new Vector2(0f, 28f);

        var so = new SerializedObject(root.GetComponent<InventoryUI>());
        so.FindProperty("resourcePrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(CellPrefab);
        so.FindProperty("footer").objectReferenceValue = footer;
        so.ApplyModifiedPropertiesWithoutUndo();
    });

    // ------------------------------------------------------------------ interaction popup

    /// <summary>The interaction popup sits at the top centre, smaller and still, out of the player's line of sight.</summary>
    public static void MoveInteractionToTop() => Edit(InteractionPrefab, root =>
    {
        Transform visuals = root.transform.Find("Visuals");
        Place(Rect(visuals), new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0f, -18f), Rect(visuals).sizeDelta);
        visuals.localScale = Vector3.one * .82f;
        var drift = visuals.GetComponent<AeroFloat>();
        if (drift != null) drift.enabled = false;
    });

    // ------------------------------------------------------------------ statistics window

    public static void BuildStatisticsPrefab()
    {
        GameObject upgrade = PrefabUtility.LoadPrefabContents(UpgradePrefab);
        var root = new GameObject("Statistics", typeof(RectTransform));
        try
        {
            Stretch(Rect(root.transform), Vector2.zero, Vector2.zero);
            Transform source = upgrade.transform.Find("Visuals");
            Transform visuals = UnityEngine.Object.Instantiate(source.gameObject, root.transform).transform;
            visuals.name = "Visuals";
            Transform rail = visuals.Find("SkillRail");
            // A pearl panel with no content, for the rows.
            GameObject panel = UnityEngine.Object.Instantiate(rail.gameObject);
            for (int i = panel.transform.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(panel.transform.GetChild(i).gameObject);

            Destroy(visuals, "Experience", "ProgressTrack", "BoardHint", "Legend", "UpgradeTooltip");
            Destroy(rail, "CapstoneHint", "GeneralButton", "SculptButton");
            Transform sectionTitle = visuals.Find("TitleJob"); sectionTitle.name = "SectionTitle";
            Transform sectionSubtitle = visuals.Find("Level"); sectionSubtitle.name = "SectionSubtitle";
            Rect(sectionSubtitle).sizeDelta = new Vector2(1000f, Rect(sectionSubtitle).sizeDelta.y);
            Rect(sectionTitle).sizeDelta = new Vector2(1000f, Rect(sectionTitle).sizeDelta.y);

            Transform titlebar = visuals.Find("Titlebar");
            titlebar.Find("Title").GetComponent<TMP_Text>().text = "Statistics";
            titlebar.Find("Subtitle").GetComponent<TMP_Text>().text = "Your journey through the tower, in numbers.";
            // The glass well with a chart pictogram replaces the upgrade arrow artwork.
            titlebar.Find("UpgradesIcon")?.gameObject.SetActive(false);
            titlebar.Find("TitleIcon").gameObject.SetActive(true);
            foreach (var icon in titlebar.Find("TitleIcon").GetComponentsInChildren<AeroIcon>(true))
            {
                icon.Kind = AeroIconKind.Chart; icon.enabled = true; icon.gameObject.SetActive(true);
            }

            var statistics = root.AddComponent<StatisticsUI>();
            var close = titlebar.Find("CloseButton").GetComponent<Button>();
            ClearListeners(close);
            UnityEventTools.AddVoidPersistentListener(close.onClick, new UnityAction(statistics.Hide));

            (string from, string to, string label, AeroIconKind icon)[] sections =
            {
                ("GatherButton", "OverviewButton", "Overview", AeroIconKind.Chart),
                ("ProcessorButton", "ResourcesButton", "Resources", AeroIconKind.Cube),
                ("BuilderButton", "ConstructionButton", "Construction", AeroIconKind.Tower),
                ("FishingButton", "FishButton", "Fish catalogue", AeroIconKind.Fish),
            };
            var tabs = new Button[sections.Length];
            for (int i = 0; i < sections.Length; i++)
            {
                Transform tab = rail.Find(sections[i].from);
                ClearListeners(tab.GetComponent<Button>());
                StyleTab(tab, sections[i].to, sections[i].label, sections[i].icon, 92f, -26f, 28f);
                Rect(tab).anchoredPosition = new Vector2(Rect(tab).anchoredPosition.x, -90f - 108f * i);
                tabs[i] = tab.GetComponent<Button>();
            }
            rail.Find("Choose").GetComponent<TMP_Text>().text = "SECTIONS";
            Rect(rail.Find("Choose")).anchoredPosition = new Vector2(Rect(rail.Find("Choose")).anchoredPosition.x, -30f);
            var instructions = rail.Find("Instructions");
            Rect(instructions).anchoredPosition = new Vector2(Rect(instructions).anchoredPosition.x, -90f - 108f * 3 - 92f - 14f);
            Rect(instructions).sizeDelta = new Vector2(Rect(instructions).sizeDelta.x, 110f);
            instructions.GetComponent<TMP_Text>().text = "Totals for this session.\nThe catalogue keeps each\nspecies' record catches.";

            Transform well = visuals.Find("BoardWell");
            var pan = well.GetComponent<UpgradeTreePan>();
            if (pan != null) UnityEngine.Object.DestroyImmediate(pan);
            Transform viewport = well.Find("Viewport");
            for (int i = viewport.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(viewport.GetChild(i).gameObject);
            var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(viewport, false);
            var contentRect = Rect(content.transform);
            contentRect.anchorMin = new Vector2(0f, 1f); contentRect.anchorMax = new Vector2(1f, 1f); contentRect.pivot = new Vector2(.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero; contentRect.sizeDelta = Vector2.zero;
            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 16, 16); layout.spacing = 8f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = well.GetComponent<ScrollRect>();
            scroll.content = contentRect; scroll.viewport = Rect(viewport);
            scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic; scroll.scrollSensitivity = 40f; scroll.inertia = true;

            GameObject row = BuildRow(panel, titlebar.Find("TitleIcon").gameObject, sectionTitle.GetComponent<TMP_Text>(), sectionSubtitle.GetComponent<TMP_Text>());
            row.transform.SetParent(content.transform, false);
            row.SetActive(false);

            var so = new SerializedObject(statistics);
            so.FindProperty("visuals").objectReferenceValue = visuals.gameObject;
            so.FindProperty("overviewTab").objectReferenceValue = tabs[0];
            so.FindProperty("resourcesTab").objectReferenceValue = tabs[1];
            so.FindProperty("constructionTab").objectReferenceValue = tabs[2];
            so.FindProperty("fishTab").objectReferenceValue = tabs[3];
            so.FindProperty("content").objectReferenceValue = contentRect;
            so.FindProperty("rowTemplate").objectReferenceValue = row;
            so.FindProperty("sectionTitle").objectReferenceValue = sectionTitle.GetComponent<TMP_Text>();
            so.FindProperty("sectionSubtitle").objectReferenceValue = sectionSubtitle.GetComponent<TMP_Text>();
            so.FindProperty("scroll").objectReferenceValue = scroll;
            so.FindProperty("definitions").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ResourceDefinitionCollection>(DefinitionsPath);
            so.ApplyModifiedPropertiesWithoutUndo();
            UnityEngine.Object.DestroyImmediate(panel);
            visuals.gameObject.SetActive(false);
            PrefabUtility.SaveAsPrefabAsset(root, StatisticsPrefab);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            PrefabUtility.UnloadPrefabContents(upgrade);
        }
    }

    /// <summary>A statistics row: pearl glass, an icon well, the label and detail on the left and the value on the right.</summary>
    private static GameObject BuildRow(GameObject panel, GameObject iconWell, TMP_Text titleStyle, TMP_Text detailStyle)
    {
        GameObject row = UnityEngine.Object.Instantiate(panel);
        row.name = "RowTemplate";
        var rect = Rect(row.transform);
        rect.anchorMin = new Vector2(0f, 1f); rect.anchorMax = new Vector2(1f, 1f); rect.pivot = new Vector2(.5f, 1f);
        rect.sizeDelta = new Vector2(0f, RowHeight);
        var element = row.GetComponent<LayoutElement>() ?? row.AddComponent<LayoutElement>();
        element.minHeight = element.preferredHeight = RowHeight;
        var glass = row.GetComponent<AeroGlassGeometry>();
        if (glass != null) glass.CornerRadius = 20f;

        GameObject well = UnityEngine.Object.Instantiate(iconWell, row.transform);
        well.name = "IconWell";
        well.SetActive(true);
        Place(Rect(well.transform), new Vector2(0f, .5f), new Vector2(0f, .5f), new Vector2(16f, 0f), new Vector2(54f, 54f));
        for (int i = well.transform.childCount - 1; i >= 0; i--)
            if (well.transform.GetChild(i).GetComponent<AeroIcon>() == null) UnityEngine.Object.DestroyImmediate(well.transform.GetChild(i).gameObject);
        var glyph = well.GetComponentInChildren<AeroIcon>(true);
        glyph.name = "Glyph"; glyph.Kind = AeroIconKind.Sparkle; glyph.enabled = true; glyph.gameObject.SetActive(true);
        glyph.color = Azure;
        var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image));
        icon.transform.SetParent(well.transform, false);
        Stretch(Rect(icon.transform), new Vector2(8f, 8f), new Vector2(-8f, -8f));
        icon.GetComponent<Image>().preserveAspect = true;
        icon.GetComponent<Image>().raycastTarget = false;

        TMP_Text Text(TMP_Text style, string name, float size, Color color, TextAlignmentOptions alignment)
        {
            var text = UnityEngine.Object.Instantiate(style.gameObject, row.transform).GetComponent<TMP_Text>();
            text.name = name; text.fontSize = size; text.color = color; text.alignment = alignment;
            text.overflowMode = TextOverflowModes.Ellipsis; text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false; text.text = name;
            return text;
        }
        var label = Text(titleStyle, "Label", 24f, Ink, TextAlignmentOptions.Left);
        var labelRect = label.rectTransform;
        labelRect.anchorMin = new Vector2(0f, 1f); labelRect.anchorMax = new Vector2(1f, 1f); labelRect.pivot = new Vector2(0f, 1f);
        labelRect.offsetMin = new Vector2(88f, -42f); labelRect.offsetMax = new Vector2(-300f, -8f);
        var detail = Text(detailStyle, "Detail", 16f, Soft, TextAlignmentOptions.Left);
        var detailRect = detail.rectTransform;
        detailRect.anchorMin = new Vector2(0f, 0f); detailRect.anchorMax = new Vector2(1f, 0f); detailRect.pivot = new Vector2(0f, 0f);
        detailRect.offsetMin = new Vector2(88f, 8f); detailRect.offsetMax = new Vector2(-300f, 34f);
        var value = Text(titleStyle, "Value", 30f, Azure, TextAlignmentOptions.Right);
        Place(value.rectTransform, new Vector2(1f, .5f), new Vector2(1f, .5f), new Vector2(-28f, 0f), new Vector2(280f, 46f));
        return row;
    }

    // ------------------------------------------------------------------ the tab bar

    public static void BuildGameMenuPrefab()
    {
        GameObject upgrade = PrefabUtility.LoadPrefabContents(UpgradePrefab);
        var root = new GameObject("GameMenu", typeof(RectTransform));
        try
        {
            Stretch(Rect(root.transform), Vector2.zero, Vector2.zero);
            var menu = root.AddComponent<GameMenuUI>();
            Transform sourceVisuals = upgrade.transform.Find("Visuals");
            var visuals = new GameObject("Visuals", typeof(RectTransform), typeof(CanvasGroup));
            visuals.transform.SetParent(root.transform, false);
            float width = MenuTab.x * GameMenuUI.PageCount + 8f * (GameMenuUI.PageCount - 1) + 28f;
            Place(Rect(visuals.transform), new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0f, -16f), new Vector2(width, MenuTab.y + 20f));
            var motion = visuals.AddComponent<AeroPanelMotion>();
            var sourceMotion = sourceVisuals.GetComponent<AeroPanelMotion>();
            if (sourceMotion != null) EditorUtility.CopySerialized(sourceMotion, motion);

            Transform rail = sourceVisuals.Find("SkillRail");
            GameObject glass = UnityEngine.Object.Instantiate(rail.gameObject, visuals.transform);
            glass.name = "Glass";
            for (int i = glass.transform.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(glass.transform.GetChild(i).gameObject);
            Stretch(Rect(glass.transform), Vector2.zero, Vector2.zero);
            if (glass.GetComponent<AeroGlassGeometry>() is { } geometry) geometry.CornerRadius = 28f;

            Transform template = rail.Find("GatherButton");
            var tabs = new Button[GameMenuUI.PageCount];
            for (int i = 0; i < GameMenuUI.PageCount; i++)
            {
                var page = (GameMenuPage)i;
                Transform tab = UnityEngine.Object.Instantiate(template.gameObject, visuals.transform).transform;
                ClearListeners(tab.GetComponent<Button>());
                StyleTab(tab, page + "Tab", $"{i + 1}   {GameMenuUI.PageTitle(page)}", GameMenuUI.PageIcon(page), MenuTab.y, -9f, 24f);
                Place(Rect(tab), new Vector2(0f, .5f), new Vector2(0f, .5f), new Vector2(14f + i * (MenuTab.x + 8f), 0f), MenuTab);
                if (tab.GetComponent<CanvasGroup>() == null) tab.gameObject.AddComponent<CanvasGroup>();
                tabs[i] = tab.GetComponent<Button>();
            }
            var so = new SerializedObject(menu);
            so.FindProperty("visuals").objectReferenceValue = visuals;
            so.FindProperty("upgradesTab").objectReferenceValue = tabs[0];
            so.FindProperty("inventoryTab").objectReferenceValue = tabs[1];
            so.FindProperty("statisticsTab").objectReferenceValue = tabs[2];
            so.ApplyModifiedPropertiesWithoutUndo();
            visuals.SetActive(false);
            PrefabUtility.SaveAsPrefabAsset(root, GameMenuPrefab);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            PrefabUtility.UnloadPrefabContents(upgrade);
        }
    }

    // ------------------------------------------------------------------ the interface

    /// <summary>Puts the Statistics window after Upgrade and the tab bar over the windows, and wires the manager.</summary>
    public static void InstallInInterface() => Edit(InterfacePrefab, root =>
    {
        Destroy(root.transform, "Statistics", "GameMenu");
        int after = root.transform.Find("Upgrade").GetSiblingIndex();
        var statistics = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(StatisticsPrefab), root.transform);
        statistics.transform.SetSiblingIndex(after + 1);
        var menu = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(GameMenuPrefab), root.transform);
        menu.transform.SetSiblingIndex(after + 2);
        var manager = root.GetComponent<InterfaceManager>() ?? root.GetComponentInChildren<InterfaceManager>(true);
        var so = new SerializedObject(manager);
        so.FindProperty("gameMenu").objectReferenceValue = menu.GetComponent<GameMenuUI>();
        so.FindProperty("statisticsUI").objectReferenceValue = statistics.GetComponent<StatisticsUI>();
        so.ApplyModifiedPropertiesWithoutUndo();
    });
}
