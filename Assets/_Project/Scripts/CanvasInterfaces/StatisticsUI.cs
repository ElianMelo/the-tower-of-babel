using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using TowerOfBabel.Fishing;
using TowerOfBabel.Interface;
using TowerOfBabel.Resources;
using TowerOfBabel.Statistics;
using TowerOfBabel.World.Tower;
using UnityEngine;
using UnityEngine.UI;

namespace TowerOfBabel
{
    public enum StatisticsSection { Overview = 0, Resources = 1, Construction = 2, FishCatalogue = 3 }

    /// <summary>One line of the statistics page: a label, its value and an optional second line.</summary>
    public readonly struct StatisticsRow
    {
        public readonly string Label, Value, Detail;
        public readonly Sprite Icon;
        public readonly AeroIconKind IconKind;
        public readonly Color Accent;

        public StatisticsRow(string label, string value, string detail = null, Sprite icon = null,
            AeroIconKind iconKind = AeroIconKind.Sparkle, Color? accent = null)
        {
            Label = label; Value = value; Detail = detail; Icon = icon; IconKind = iconKind;
            Accent = accent ?? StatisticsUI.Ink;
        }
    }

    /// <summary>
    /// The menu's Statistics page (key 3): totals for the session on a left rail of sections - overview,
    /// resources gathered, construction per asset kind and the fish catalogue with each species' smallest,
    /// biggest and rarest catch. The rows are rebuilt from <see cref="PlayerStatistics.Local"/>.
    /// </summary>
    public sealed class StatisticsUI : MonoBehaviour
    {
        public const int SectionCount = 4;
        public static readonly Color Ink = new(.035f, .22f, .34f, 1f);
        public static readonly Color Soft = new(.14f, .37f, .47f, 1f);

        [SerializeField] private GameObject visuals;
        [SerializeField] private Button overviewTab;
        [SerializeField] private Button resourcesTab;
        [SerializeField] private Button constructionTab;
        [SerializeField] private Button fishTab;
        [SerializeField] private RectTransform content;
        [SerializeField] private GameObject rowTemplate;
        [SerializeField] private TMP_Text sectionTitle;
        [SerializeField] private TMP_Text sectionSubtitle;
        [SerializeField] private ScrollRect scroll;
        [SerializeField] private ResourceDefinitionCollection definitions;

        private readonly List<GameObject> rows = new();
        private PlayerControlStateMachine controlStateMachine;
        private CursorStateConfig? previousCursorState;
        private bool inputLockApplied;
        private bool dirty = true;
        private float nextRefresh;

        public StatisticsSection Section { get; private set; } = StatisticsSection.Overview;
        public bool IsVisible => AeroPanelMotion.IsVisible(visuals);
        public int RowCount => rows.Count;
        public IReadOnlyList<GameObject> Rows => rows;

        private void Awake()
        {
            if (overviewTab != null) overviewTab.onClick.AddListener(() => SelectSection(StatisticsSection.Overview));
            if (resourcesTab != null) resourcesTab.onClick.AddListener(() => SelectSection(StatisticsSection.Resources));
            if (constructionTab != null) constructionTab.onClick.AddListener(() => SelectSection(StatisticsSection.Construction));
            if (fishTab != null) fishTab.onClick.AddListener(() => SelectSection(StatisticsSection.FishCatalogue));
            if (rowTemplate != null) rowTemplate.SetActive(false);
        }

        private void OnEnable() => PlayerStatistics.Local.Changed += MarkDirty;
        private void OnDisable()
        {
            PlayerStatistics.Local.Changed -= MarkDirty;
            RestoreControls();
        }

        private void MarkDirty() => dirty = true;

        private void Update()
        {
            // Walking changes the distance every frame: refresh a few times a second at most.
            if (!dirty || !IsVisible || Time.unscaledTime < nextRefresh) return;
            Refresh();
        }

        public void Show()
        {
            if (visuals == null || IsVisible) return;
            previousCursorState = CursorStateConfig.Current;
            CursorStateConfig.UnlockedVisible.Apply();
            controlStateMachine = FindFirstObjectByType<PlayerControlStateMachine>();
            if (controlStateMachine != null)
            {
                controlStateMachine.SetModalInputLocked(true);
                inputLockApplied = true;
            }
            AeroPanelMotion.SetVisible(visuals, true);
            Refresh();
        }

        public void Hide()
        {
            AeroPanelMotion.SetVisible(visuals, false);
            RestoreControls();
        }

        private void RestoreControls()
        {
            if (previousCursorState.HasValue) previousCursorState.Value.Apply();
            previousCursorState = null;
            if (inputLockApplied) controlStateMachine?.SetModalInputLocked(false);
            inputLockApplied = false;
        }

        public void SelectSection(StatisticsSection section)
        {
            bool changed = Section != section;
            Section = section;
            Refresh();
            if (changed && scroll != null) scroll.verticalNormalizedPosition = 1f;
        }

        public Button TabFor(StatisticsSection section) => section switch
        {
            StatisticsSection.Overview => overviewTab,
            StatisticsSection.Resources => resourcesTab,
            StatisticsSection.Construction => constructionTab,
            _ => fishTab
        };

        public void Refresh()
        {
            dirty = false;
            nextRefresh = Time.unscaledTime + .25f;
            List<StatisticsRow> data = BuildRows(PlayerStatistics.Local, Section, definitions);
            if (sectionTitle != null) sectionTitle.text = SectionTitle(Section);
            if (sectionSubtitle != null) sectionSubtitle.text = SectionSubtitle(Section, PlayerStatistics.Local);
            for (int i = 0; i < SectionCount; i++)
            {
                Button tab = TabFor((StatisticsSection)i);
                if (tab == null) continue;
                var outline = tab.GetComponent<UnityEngine.UI.Outline>();
                if (outline != null) outline.enabled = (StatisticsSection)i == Section;
            }
            if (content == null || rowTemplate == null) return;
            while (rows.Count < data.Count)
            {
                GameObject row = Instantiate(rowTemplate, content);
                row.name = "Row" + rows.Count;
                rows.Add(row);
            }
            for (int i = 0; i < rows.Count; i++)
            {
                bool used = i < data.Count;
                rows[i].SetActive(used);
                if (used) Fill(rows[i].transform, data[i]);
            }
        }

        private static void Fill(Transform row, StatisticsRow data)
        {
            SetText(row, "Label", data.Label, data.Accent);
            SetText(row, "Value", data.Value, null);
            SetText(row, "Detail", data.Detail ?? string.Empty, null);
            Transform well = row.Find("IconWell");
            if (well == null) return;
            var sprite = well.Find("Icon")?.GetComponent<Image>();
            var glyph = well.Find("Glyph")?.GetComponent<AeroIcon>();
            if (sprite != null)
            {
                sprite.sprite = data.Icon;
                sprite.enabled = data.Icon != null;
            }
            if (glyph != null)
            {
                glyph.enabled = data.Icon == null;
                glyph.Kind = data.IconKind;
            }
        }

        private static void SetText(Transform row, string name, string text, Color? color)
        {
            var label = row.Find(name)?.GetComponent<TMP_Text>();
            if (label == null) return;
            label.text = text;
            if (color.HasValue) label.color = color.Value;
        }

        // ------------------------------------------------------------------ content

        public static string SectionTitle(StatisticsSection section) => section switch
        {
            StatisticsSection.Overview => "Overview",
            StatisticsSection.Resources => "Resources gathered",
            StatisticsSection.Construction => "Construction",
            _ => "Fish catalogue"
        };

        public static string SectionSubtitle(StatisticsSection section, PlayerStatistics stats) => section switch
        {
            StatisticsSection.Overview => "Everything you have done in this session.",
            StatisticsSection.Resources => $"{Count(stats.TotalGathered)} materials gathered in all.",
            StatisticsSection.Construction => $"{Count(stats.StagesBuilt)} stages built, {Count(stats.TotalCompleted)} assets completed.",
            _ => $"{Discovered(stats)} of {FishingRules.SpeciesCount} species discovered, {Count(stats.FishCaught)} fish caught."
        };

        public static int Discovered(PlayerStatistics stats)
        {
            int found = 0;
            for (int i = 0; i < FishingRules.SpeciesCount; i++)
                if (stats.GetFish((FishSpecies)i) is { Count: > 0 }) found++;
            return found;
        }

        public static string Count(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

        public static string Length(float metres) => metres < 1f
            ? (metres * 100f).ToString("0.#", CultureInfo.InvariantCulture) + " cm"
            : metres.ToString("0.00", CultureInfo.InvariantCulture) + " m";

        /// <summary>The group a tower asset is counted under on the construction section.</summary>
        public static string AssetCategory(TowerAssetType type)
        {
            if (type.IsVine()) return "Vines";
            if (type.IsFishTank()) return "Fish tanks";
            if (type.IsStatue()) return "Statues";
            return type switch
            {
                TowerAssetType.Floor => "Floors",
                TowerAssetType.GlassWaterFloor => "Glass water floors",
                TowerAssetType.Stair => "Stairs",
                TowerAssetType.Pillar => "Pillars",
                TowerAssetType.Arch => "Arches",
                TowerAssetType.LavaLamp => "Lava lamps",
                TowerAssetType.Bench => "Benches",
                _ => type.ToString()
            };
        }

        private static AeroIconKind CategoryIcon(string category) => category switch
        {
            "Vines" => AeroIconKind.Leaf,
            "Fish tanks" => AeroIconKind.Fish,
            "Statues" => AeroIconKind.Chisel,
            "Floors" or "Glass water floors" => AeroIconKind.Cube,
            _ => AeroIconKind.Tower
        };

        public static List<StatisticsRow> BuildRows(PlayerStatistics stats, StatisticsSection section,
            ResourceDefinitionCollection definitions = null)
        {
            var list = new List<StatisticsRow>();
            switch (section)
            {
                case StatisticsSection.Overview:
                    list.Add(new StatisticsRow("Distance travelled", PlayerStatistics.FormatDistance(stats.MetresTravelled), "Walking, running and flying.", iconKind: AeroIconKind.Arrow));
                    list.Add(new StatisticsRow("Resources gathered", Count(stats.TotalGathered), "Every material picked up, fish included.", iconKind: AeroIconKind.Pickaxe));
                    list.Add(new StatisticsRow("Stages built", Count(stats.StagesBuilt), "Each step of construction you finished.", iconKind: AeroIconKind.Tower));
                    list.Add(new StatisticsRow("Assets completed", Count(stats.TotalCompleted), "Pieces of the tower taken to their last stage.", iconKind: AeroIconKind.Sparkle));
                    list.Add(new StatisticsRow("Statue chunks chiselled", Count(stats.ChunksChiselled), "Concrete carved away from the statues.", iconKind: AeroIconKind.Chisel));
                    list.Add(new StatisticsRow("Fish caught", Count(stats.FishCaught), $"{Discovered(stats)} of {FishingRules.SpeciesCount} species in the catalogue.", iconKind: AeroIconKind.Fish));
                    break;
                case StatisticsSection.Resources:
                    foreach (ResourceType type in Enum.GetValues(typeof(ResourceType)))
                    {
                        Sprite icon = null;
                        if (definitions != null)
                            foreach (ResourceDefinition definition in definitions.Definitions)
                                if (definition != null && definition.ResourceType == type) { icon = definition.Icon; break; }
                        string detail = type == ResourceType.Fish ? "Fish points: size plus rarity for every catch." : null;
                        list.Add(new StatisticsRow(ResourceTypeNames.Display(type), Count(stats.GetGathered(type)), detail, icon, AeroIconKind.Cube));
                    }
                    break;
                case StatisticsSection.Construction:
                {
                    list.Add(new StatisticsRow("Stages built", Count(stats.StagesBuilt), null, iconKind: AeroIconKind.Tower));
                    list.Add(new StatisticsRow("Assets completed", Count(stats.TotalCompleted), null, iconKind: AeroIconKind.Sparkle));
                    var totals = new Dictionary<string, int>();
                    var order = new List<string>();
                    foreach (TowerAssetType type in Enum.GetValues(typeof(TowerAssetType)))
                    {
                        string category = AssetCategory(type);
                        if (!totals.ContainsKey(category)) { totals[category] = 0; order.Add(category); }
                        totals[category] += stats.GetCompleted(type);
                    }
                    foreach (string category in order)
                        list.Add(new StatisticsRow(category, Count(totals[category]), "completed", iconKind: CategoryIcon(category)));
                    break;
                }
                default:
                    for (int i = 0; i < FishingRules.SpeciesCount; i++)
                    {
                        var species = (FishSpecies)i;
                        FishSpeciesInfo info = FishingRules.Info(species);
                        FishRecord record = stats.GetFish(species);
                        Color accent = Color.Lerp(Ink, FishingRules.RarityColor(info.Rarity), .55f);
                        if (record == null || record.Count == 0)
                        {
                            list.Add(new StatisticsRow("???", "0", $"{FishingRules.RarityName(info.Rarity)} - not caught yet.", iconKind: AeroIconKind.Fish, accent: Soft));
                            continue;
                        }
                        string detail =
                            $"Smallest {Length(record.Smallest.Length)} ({record.Smallest.SizeLabel})   |   " +
                            $"Biggest {Length(record.Biggest.Length)} ({record.Biggest.SizeLabel})   |   " +
                            $"Rarest {record.Rarest.SizeLabel}, {record.Rarest.Value} pts";
                        list.Add(new StatisticsRow($"{info.Name}  -  {FishingRules.RarityName(info.Rarity)}", "x" + Count(record.Count), detail,
                            iconKind: AeroIconKind.Fish, accent: accent));
                    }
                    break;
            }
            return list;
        }
    }
}
