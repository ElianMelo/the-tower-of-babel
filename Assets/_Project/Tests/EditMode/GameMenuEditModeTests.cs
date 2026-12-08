using System.Linq;
using NUnit.Framework;
using TMPro;
using TowerOfBabel.Buildings;
using TowerOfBabel.Fishing;
using TowerOfBabel.Interface;
using TowerOfBabel.Networking.Resources;
using TowerOfBabel.Networking.Upgrades;
using TowerOfBabel.Statistics;
using TowerOfBabel.Upgrades;
using TowerOfBabel.World.Tower;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TowerOfBabel.Resources.Tests
{
    /// <summary>The game menu (tabs, inventory grid, statistics), the General and Sculpting boards, and fish as a material.</summary>
    public sealed class GameMenuEditModeTests
    {
        private const string Screens = "Assets/_Project/UI/FrutigerAero/Prefabs/Screens/";
        private const string InterfacePrefab = "Assets/_Project/UI/FrutigerAero/Prefabs/FrutigerInterface.prefab";
        private const string ConfigPath = "Assets/_Project/Resources/UpgradeTreeConfig.asset";

        private static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);

        // ------------------------------------------------------------------ menu

        [Test]
        public void NumberKeys_PickThePages()
        {
            Assert.That(GameMenuUI.PageForKey(Key.Digit1), Is.EqualTo(GameMenuPage.Upgrades));
            Assert.That(GameMenuUI.PageForKey(Key.Digit2), Is.EqualTo(GameMenuPage.Inventory));
            Assert.That(GameMenuUI.PageForKey(Key.Digit3), Is.EqualTo(GameMenuPage.Statistics));
            Assert.That(GameMenuUI.PageForKey(Key.Numpad3), Is.EqualTo(GameMenuPage.Statistics));
            Assert.That(GameMenuUI.PageForKey(Key.Digit4), Is.Null);
            Assert.That(Enumerable.Range(0, GameMenuUI.PageCount).Select(i => GameMenuUI.PageTitle((GameMenuPage)i)),
                Is.EqualTo(new[] { "Upgrades", "Inventory", "Statistics" }));
        }

        [Test]
        public void Interface_HasTheTabBarOverTheWindowsAndTheStatisticsWindow()
        {
            var root = Load(InterfacePrefab);
            var manager = root.GetComponent<InterfaceManager>();
            var so = new SerializedObject(manager);
            var menu = so.FindProperty("gameMenu").objectReferenceValue as GameMenuUI;
            var statistics = so.FindProperty("statisticsUI").objectReferenceValue as StatisticsUI;
            Assert.That(menu, Is.Not.Null);
            Assert.That(statistics, Is.Not.Null);
            var children = Enumerable.Range(0, root.transform.childCount).Select(i => root.transform.GetChild(i).name).ToList();
            Assert.That(children.IndexOf("GameMenu"), Is.GreaterThan(children.IndexOf("Upgrade")), "The tabs draw over the windows.");
            Assert.That(children.IndexOf("GameMenu"), Is.GreaterThan(children.IndexOf("Inventory")));
            Assert.That(children.IndexOf("GameMenu"), Is.GreaterThan(children.IndexOf("Statistics")));

            var tabs = new SerializedObject(menu);
            for (int i = 0; i < GameMenuUI.PageCount; i++)
            {
                var page = (GameMenuPage)i;
                var tab = tabs.FindProperty(page switch { GameMenuPage.Upgrades => "upgradesTab", GameMenuPage.Inventory => "inventoryTab", _ => "statisticsTab" }).objectReferenceValue as Button;
                Assert.That(tab, Is.Not.Null, page.ToString());
                Assert.That(tab.GetComponentInChildren<TMP_Text>(true).text, Does.StartWith((i + 1).ToString()).And.Contain(GameMenuUI.PageTitle(page)));
                Assert.That(tab.GetComponentInChildren<AeroIcon>(true).Kind, Is.EqualTo(GameMenuUI.PageIcon(page)));
                Assert.That(tab.onClick.GetPersistentEventCount(), Is.Zero, "The menu wires its tabs at runtime.");
            }
            var bar = (RectTransform)menu.Visuals.transform;
            Assert.That(bar.anchorMin, Is.EqualTo(new Vector2(.5f, 1f)), "Top centre.");
            Assert.That(bar.sizeDelta.y, Is.LessThanOrEqualTo(100f), "Fits above the windows' 100-unit top margin.");
        }

        [Test]
        public void Windows_AllHaveTheUpgradeWindowsSize()
        {
            RectTransform Window(string name) => (RectTransform)Load(Screens + name + ".prefab").transform.Find("Visuals");
            RectTransform upgrade = Window("Upgrade");
            foreach (string name in new[] { "Inventory", "Statistics" })
            {
                RectTransform window = Window(name);
                Assert.That(window.anchorMin, Is.EqualTo(upgrade.anchorMin), name);
                Assert.That(window.anchorMax, Is.EqualTo(upgrade.anchorMax), name);
                Assert.That(window.sizeDelta, Is.EqualTo(upgrade.sizeDelta), name);
                Assert.That(window.anchoredPosition, Is.EqualTo(upgrade.anchoredPosition), name);
            }
        }

        [Test]
        public void Inventory_IsAGridOfCells()
        {
            var inventory = Load(Screens + "Inventory.prefab");
            Transform list = inventory.transform.Find("Visuals/ResourceScroll/Viewport/Resources");
            Assert.That(list.GetComponent<VerticalLayoutGroup>(), Is.Null);
            var grid = list.GetComponent<GridLayoutGroup>();
            Assert.That(grid, Is.Not.Null);
            Assert.That(grid.cellSize.x, Is.GreaterThan(150f));
            var so = new SerializedObject(inventory.GetComponent<InventoryUI>());
            var cell = so.FindProperty("resourcePrefab").objectReferenceValue as GameObject;
            Assert.That(cell, Is.Not.Null);
            Assert.That(cell.GetComponent<ResourceInventoryDisplay>(), Is.Not.Null);
            Assert.That(((RectTransform)cell.transform.Find("IconWell")).anchorMin, Is.EqualTo(new Vector2(.5f, 1f)), "Icon on top, centred.");
            Assert.That(so.FindProperty("footer").objectReferenceValue, Is.Not.Null);
            Assert.That(InventoryUI.FooterText(50), Does.Contain("50").And.Contain("200 fish"));
        }

        [Test]
        public void UpgradeRail_HasGeneralFirstAndSculptingLast()
        {
            var upgrade = Load(Screens + "Upgrade.prefab");
            Transform rail = upgrade.transform.Find("Visuals/SkillRail");
            var tabs = Enumerable.Range(0, rail.childCount).Select(i => rail.GetChild(i)).Where(t => t.GetComponent<Button>() != null).ToList();
            Assert.That(tabs.Select(t => t.name), Is.EqualTo(new[] { "GeneralButton", "GatherButton", "ProcessorButton", "BuilderButton", "FishingButton", "SculptButton" }));
            float railHeight = 1080f - 200f - 156f;
            Assert.That(tabs.All(t => -((RectTransform)t).anchoredPosition.y + ((RectTransform)t).sizeDelta.y < railHeight - 140f), Is.True, "All six fit above the capstone hint.");
            var so = new SerializedObject(upgrade.GetComponent<UpgradeUI>());
            Assert.That((so.FindProperty("generalButton").objectReferenceValue as Button).GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo("General"));
            Assert.That((so.FindProperty("sculptButton").objectReferenceValue as Button).GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo("Sculpting"));
            Assert.That(so.FindProperty("generalBoard").objectReferenceValue, Is.Not.Null);
            Assert.That(so.FindProperty("sculptBoard").objectReferenceValue, Is.Not.Null);
            Assert.That(UpgradeUI.GetJobTitle(UpgradeJob.General), Is.EqualTo("General"));
            Assert.That(UpgradeUI.GetJobTitle(UpgradeJob.Sculpt), Is.EqualTo("Sculpting"));
        }

        [Test]
        public void InteractionPopup_SitsAtTheTopCentreAndStaysStill()
        {
            var visuals = (RectTransform)Load(Screens + "Interaction.prefab").transform.Find("Visuals");
            Assert.That(visuals.anchorMin, Is.EqualTo(new Vector2(.5f, 1f)));
            Assert.That(visuals.anchorMax, Is.EqualTo(new Vector2(.5f, 1f)));
            Assert.That(visuals.pivot.y, Is.EqualTo(1f));
            Assert.That(visuals.anchoredPosition.y, Is.InRange(-40f, 0f));
            Assert.That(visuals.localScale.x, Is.LessThan(1f), "Smaller, so it draws less attention.");
            var drift = visuals.GetComponent<AeroFloat>();
            Assert.That(drift == null || !drift.enabled, Is.True);
            Assert.That(FishingHUD.HintTop, Is.LessThan(-140f), "The fishing hint sits under the popup.");
            Assert.That(FishingHUD.CardTop, Is.LessThan(-140f));
        }

        // ------------------------------------------------------------------ statistics

        [Test]
        public void Statistics_TrackTravelGatheringBuildingAndTheFishRecords()
        {
            var stats = new PlayerStatistics();
            int changes = 0;
            stats.Changed += () => changes++;
            Assert.That(stats.AddTravel(Vector3.zero, new Vector3(3f, 4f, 0f)), Is.True);
            Assert.That(stats.AddTravel(Vector3.zero, new Vector3(300f, 0f, 0f)), Is.False, "Teleports don't count.");
            Assert.That(stats.MetresTravelled, Is.EqualTo(5d).Within(1e-4));
            stats.AddGathered(ResourceType.Stone, 3); stats.AddGathered(ResourceType.Fish, 7);
            Assert.That(stats.TotalGathered, Is.EqualTo(10));
            stats.AddBuilt(TowerAssetType.Pillar, 1, false); stats.AddBuilt(TowerAssetType.Pillar, 1, true);
            stats.AddChisel(TowerAssetType.Statue1, 12, true);
            Assert.That(stats.StagesBuilt, Is.EqualTo(2));
            Assert.That(stats.GetCompleted(TowerAssetType.Pillar), Is.EqualTo(1));
            Assert.That(stats.GetCompleted(TowerAssetType.Statue1), Is.EqualTo(1));
            Assert.That(stats.TotalCompleted, Is.EqualTo(2));
            Assert.That(stats.ChunksChiselled, Is.EqualTo(12));
            stats.AddFish(new FishCatch(FishSpecies.GlassPerch, 1f));
            stats.AddFish(new FishCatch(FishSpecies.GlassPerch, .3f));
            stats.AddFish(new FishCatch(FishSpecies.GlassPerch, 2.5f));
            FishRecord perch = stats.GetFish(FishSpecies.GlassPerch);
            Assert.That(perch.Count, Is.EqualTo(3));
            Assert.That(perch.Smallest.SizeFactor, Is.EqualTo(.3f));
            Assert.That(perch.Biggest.SizeFactor, Is.EqualTo(2.5f));
            Assert.That(perch.Rarest.Value, Is.EqualTo(Mathf.Max(new FishCatch(FishSpecies.GlassPerch, .3f).Value, new FishCatch(FishSpecies.GlassPerch, 2.5f).Value)));
            Assert.That(stats.GetFish(FishSpecies.HaloMoonfish), Is.Null);
            Assert.That(changes, Is.GreaterThanOrEqualTo(8));
            Assert.That(PlayerStatistics.FormatDistance(1820), Is.EqualTo("1.82 km"));
            Assert.That(PlayerStatistics.FormatDistance(340.7), Is.EqualTo("340 m"));
        }

        [Test]
        public void StatisticsRows_CoverEverySectionAndHideUndiscoveredFish()
        {
            var stats = new PlayerStatistics();
            stats.AddFish(new FishCatch(FishSpecies.AuroraKoi, 1f));
            stats.AddChisel(TowerAssetType.Statue0, 5, true);
            stats.AddBuilt(TowerAssetType.FishTankHex, 10, true);
            var overview = StatisticsUI.BuildRows(stats, StatisticsSection.Overview);
            Assert.That(overview.Select(r => r.Label), Is.SupersetOf(new[] { "Distance travelled", "Resources gathered", "Stages built", "Assets completed", "Fish caught" }));
            var resources = StatisticsUI.BuildRows(stats, StatisticsSection.Resources);
            Assert.That(resources.Count, Is.EqualTo(System.Enum.GetValues(typeof(ResourceType)).Length));
            Assert.That(resources.Select(r => r.Label), Does.Contain("Fish"));
            var construction = StatisticsUI.BuildRows(stats, StatisticsSection.Construction);
            Assert.That(construction.Single(r => r.Label == "Statues").Value, Is.EqualTo("1"));
            Assert.That(construction.Single(r => r.Label == "Fish tanks").Value, Is.EqualTo("1"));
            Assert.That(construction.Select(r => r.Label), Does.Contain("Vines").And.Contain("Benches").And.Contain("Pillars"));
            var fish = StatisticsUI.BuildRows(stats, StatisticsSection.FishCatalogue);
            Assert.That(fish, Has.Count.EqualTo(FishingRules.SpeciesCount));
            Assert.That(fish.Count(r => r.Label == "???"), Is.EqualTo(FishingRules.SpeciesCount - 1));
            var koi = fish[(int)FishSpecies.AuroraKoi];
            Assert.That(koi.Label, Does.Contain("Aurora Koi"));
            Assert.That(koi.Value, Is.EqualTo("x1"));
            Assert.That(koi.Detail, Does.Contain("Smallest").And.Contain("Biggest").And.Contain("Rarest"));
            Assert.That(StatisticsUI.Discovered(stats), Is.EqualTo(1));
            Assert.That(StatisticsUI.SectionSubtitle(StatisticsSection.FishCatalogue, stats), Does.Contain("1 of 5"));
        }

        [Test]
        public void StatisticsWindow_HasFourSectionTabsAndARowTemplate()
        {
            var statistics = Load(Screens + "Statistics.prefab");
            var so = new SerializedObject(statistics.GetComponent<StatisticsUI>());
            string[] labels = { "Overview", "Resources", "Construction", "Fish catalogue" };
            string[] fields = { "overviewTab", "resourcesTab", "constructionTab", "fishTab" };
            for (int i = 0; i < fields.Length; i++)
                Assert.That((so.FindProperty(fields[i]).objectReferenceValue as Button).GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo(labels[i]));
            var row = so.FindProperty("rowTemplate").objectReferenceValue as GameObject;
            Assert.That(row, Is.Not.Null);
            Assert.That(row.activeSelf, Is.False);
            foreach (string part in new[] { "Label", "Value", "Detail", "IconWell/Icon", "IconWell/Glyph" })
                Assert.That(row.transform.Find(part), Is.Not.Null, part);
            Assert.That(so.FindProperty("content").objectReferenceValue, Is.Not.Null);
            Assert.That(so.FindProperty("definitions").objectReferenceValue, Is.Not.Null);
            Assert.That(statistics.transform.Find("Visuals/Titlebar/Title").GetComponent<TMP_Text>().text, Is.EqualTo("Statistics"));
            Assert.That(statistics.GetComponentsInChildren<UpgradeTreePan>(true), Is.Empty);
        }

        [Test]
        public void Tabs_HighlightTheSelectedSectionAndPage()
        {
            // TowerOfBabel.Outline (the building highlight) shadows the uGUI Outline inside the TowerOfBabel namespace.
            var statistics = Object.Instantiate(Load(Screens + "Statistics.prefab"));
            try
            {
                var ui = statistics.GetComponent<StatisticsUI>();
                for (int selected = 0; selected < StatisticsUI.SectionCount; selected++)
                {
                    ui.SelectSection((StatisticsSection)selected);
                    for (int i = 0; i < StatisticsUI.SectionCount; i++)
                        Assert.That(ui.TabFor((StatisticsSection)i).GetComponent<UnityEngine.UI.Outline>().enabled, Is.EqualTo(i == selected), $"{(StatisticsSection)selected}: tab {i}");
                }
            }
            finally { Object.DestroyImmediate(statistics); }

            var menuObject = Object.Instantiate(Load(InterfacePrefab).GetComponentInChildren<GameMenuUI>(true).gameObject);
            try
            {
                var menu = menuObject.GetComponent<GameMenuUI>();
                menu.RefreshTabs(GameMenuPage.Statistics);
                for (int i = 0; i < GameMenuUI.PageCount; i++)
                    Assert.That(menu.TabFor((GameMenuPage)i).GetComponent<UnityEngine.UI.Outline>().enabled, Is.EqualTo(i == (int)GameMenuPage.Statistics));
            }
            finally { Object.DestroyImmediate(menuObject); }
        }

        // ------------------------------------------------------------------ General, Sculpting and fish

        [Test]
        public void Boards_GeneralAndSculptingHaveTheirAttributes()
        {
            var config = AssetDatabase.LoadAssetAtPath<UpgradeTreeConfig>(ConfigPath);
            Assert.That(PlayerUpgradeProgress.AllJobs, Is.EqualTo(new[] { UpgradeJob.General, UpgradeJob.Gather, UpgradeJob.Process, UpgradeJob.Build, UpgradeJob.Fish, UpgradeJob.Sculpt }));
            var general = config.GetUpgrades(UpgradeJob.General);
            var sculpt = config.GetUpgrades(UpgradeJob.Sculpt);
            Assert.That(general, Has.Count.EqualTo(50));
            Assert.That(sculpt, Has.Count.EqualTo(50));
            Assert.That(general.Select(u => u.EffectType).Distinct(), Is.EquivalentTo(new[] { UpgradeEffectType.MoveSpeed, UpgradeEffectType.InventoryCapacity }));
            Assert.That(sculpt.Select(u => u.EffectType).Distinct(), Is.EquivalentTo(new[] { UpgradeEffectType.ChiselChunkSize, UpgradeEffectType.ChiselSpeed }));
            Assert.That(general.Concat(sculpt).Select(u => u.Id), Is.Unique);
            Assert.That(general.Concat(sculpt).All(u => u.Value > 0f), Is.True);
            Assert.That(config.GetLevelFiftyUpgrade(UpgradeJob.General), Is.Not.Null);
            Assert.That(config.GetLevelFiftyUpgrade(UpgradeJob.Sculpt), Is.Not.Null);
            Assert.That(general.Where(u => u.DisplayName.Contains(",")), Is.Empty, "No decimal commas.");
            Assert.That(NetworkUpgradeService.GeneralExperience(0), Is.Zero);
            Assert.That(NetworkUpgradeService.GeneralExperience(7), Is.EqualTo(7), "General gets the XP of every action.");
            Assert.That(NetworkUpgradeService.GeneralExperience(7, 2f), Is.EqualTo(14));
        }

        [Test]
        public void Fish_IsAMaterialWithAnIconAndABiggerAllowance()
        {
            Assert.That((int)ResourceType.Fish, Is.EqualTo(14));
            Assert.That(ResourceTypeNames.Display(ResourceType.Fish), Is.EqualTo("Fish"));
            var collection = AssetDatabase.LoadAssetAtPath<ResourceDefinitionCollection>("Assets/_Project/Resources/Definitions/ResourceDefinitions.asset");
            var fish = collection.Definitions.Single(d => d.ResourceType == ResourceType.Fish);
            Assert.That(fish.Icon, Is.Not.Null);
            Assert.That(ServerPlayerResourceStore.CapacityFor(50, ResourceType.Fish), Is.EqualTo(200));
            Assert.That(ServerPlayerResourceStore.CapacityFor(50, ResourceType.Stone), Is.EqualTo(50));
            var store = new ServerPlayerResourceStore(50);
            store.SetCapacityBonus(1, 10);
            Assert.That(store.GetCapacity(1), Is.EqualTo(60), "The General board's bag capacity adds to the base.");
            Assert.That(store.GetCapacity(1, ResourceType.Fish), Is.EqualTo(240));
            Assert.That(store.TryAdd(1, ResourceType.Fish, 230, out int fishAmount), Is.True);
            Assert.That(fishAmount, Is.EqualTo(230));
            Assert.That(store.TryAdd(1, ResourceType.Stone, 61, out int stone), Is.True);
            Assert.That(stone, Is.EqualTo(60), "Stone stops at the raised capacity.");
        }

        [Test]
        public void FishTanks_TakeFishForTheirLastFiveStages()
        {
            foreach (var type in TowerAssetTypeExtensions.FishTankTypes)
            {
                string shape = type.ToString().Substring("FishTank".Length);
                var building = Load($"Assets/_Project/Prefabs/Buildings/Interior_FishTank_{shape}.prefab").GetComponent<Building>();
                Assert.That(building.LateCostFromStage, Is.EqualTo(5), type.ToString());
                Assert.That(building.LateResourceType, Is.EqualTo(ResourceType.Fish));
                Assert.That(building.LateCostPerStage, Is.GreaterThanOrEqualTo(50), "A big amount of fish per stage.");
                Assert.That(building.ResourceTypeForStage(4), Is.EqualTo(ResourceType.Glass), "Steps 1-5 build the tank from glass.");
                Assert.That(building.ResourceTypeForStage(5), Is.EqualTo(ResourceType.Fish));
                Assert.That(building.ResourceTypeForStage(9), Is.EqualTo(ResourceType.Fish));
                Assert.That(building.CostPerStageFor(7), Is.EqualTo(building.LateCostPerStage));
                Assert.That(building.LateCostPerStage, Is.LessThanOrEqualTo(ServerPlayerResourceStore.CapacityFor(50, ResourceType.Fish)), "A stage's fish fit in the starting bag.");
            }
            var go = new GameObject("Late cost", typeof(Building));
            try
            {
                var plain = go.GetComponent<Building>();
                Assert.That(plain.ResourceTypeForStage(9), Is.EqualTo(plain.ResourceType), "Without a late cost every stage uses the base material.");
                plain.ConfigureLateCost(3, ResourceType.Fish, 20);
                Assert.That(plain.ResourceTypeForStage(2), Is.EqualTo(plain.ResourceType));
                Assert.That(plain.ResourceTypeForStage(3), Is.EqualTo(ResourceType.Fish));
                Assert.That(plain.CostPerStageFor(3), Is.EqualTo(20));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void TabKey_IsTheMenuKey()
        {
            string source = System.IO.File.ReadAllText("Assets/_Project/Scripts/Settings/GameInput.cs");
            Assert.That(source, Does.Contain("new(\"Upgrade\", \"Menu (upgrades, inventory, statistics)\", \"Menus\", \"Upgrade\", null, \"<Keyboard>/tab\")"));
        }
    }
}
