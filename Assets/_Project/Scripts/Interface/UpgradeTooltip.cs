using System.Globalization;
using TMPro;
using TowerOfBabel.Upgrades;
using UnityEngine;

namespace TowerOfBabel.Interface
{
    public sealed class UpgradeTooltip : MonoBehaviour
    {
        [SerializeField] private CanvasGroup group;
        [SerializeField] private TMP_Text title;
        [SerializeField] private TMP_Text description;
        [SerializeField] private TMP_Text status;
        private RectTransform rect;
        private UpgradeButton owner;
        public bool IsVisible => owner != null;
        public string Description => description!=null ? description.text : string.Empty;
        private void Awake() { rect=(RectTransform)transform; owner=null; if(group!=null) group.alpha=0; }
        private void OnDisable() { owner=null; if(group!=null) group.alpha=0; }
        private void Update()
        {
            if(group!=null) group.alpha = Mathf.MoveTowards(group.alpha, owner!=null ? 1 : 0, Time.unscaledDeltaTime / .12f);
        }
        public void Show(UpgradeButton source,Vector2 screenPosition)
        {
            if(source==null || source.Data==null) return;
            owner=source;
            if(rect==null) rect=(RectTransform)transform;
            title.text=source.Data.DisplayName.Split('\n')[0];
            description.text=Describe(source.Data);
            status.text=source.State==UpgradeButtonState.Purchased ? "OWNED  •  Permanent bonus" :
                source.State==UpgradeButtonState.CanBuy ? "AVAILABLE  •  Click to unlock" : "REVEALED  •  Earn an upgrade point";
            if(!Application.isPlaying) group.alpha=1;
            group.blocksRaycasts=false; group.interactable=false;
            transform.SetAsLastSibling();
            Move(screenPosition);
        }
        public void Move(Vector2 screenPosition)
        {
            if(!IsVisible) return;
            var parent=(RectTransform)rect.parent;
            var canvas=GetComponentInParent<Canvas>();
            var camera=canvas!=null && canvas.renderMode!=RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,screenPosition,camera,out var local);
            Vector2 size=rect.rect.size;
            rect.anchoredPosition=new Vector2(Mathf.Clamp(local.x+20,parent.rect.xMin+12,parent.rect.xMax-size.x-12),
                Mathf.Clamp(local.y-18,parent.rect.yMin+size.y+12,parent.rect.yMax-12));
        }
        public void Hide(UpgradeButton source=null)
        {
            if(source!=null && source!=owner) return;
            owner=null; if(group!=null && !Application.isPlaying) group.alpha=0;
        }
        public static string EffectName(UpgradeEffectType type) => type switch
        {
            UpgradeEffectType.FishRarity => "Rarity Luck",
            UpgradeEffectType.FishBiteSpeed => "Bite Speed",
            UpgradeEffectType.FishPerfectZone => "Perfect Arc",
            UpgradeEffectType.FishSize => "Fish Size",
            UpgradeEffectType.FishVelocity => "Fish Velocity",
            UpgradeEffectType.FishBarSize => "Bar Size",
            UpgradeEffectType.MoveSpeed => "Speed",
            UpgradeEffectType.InventoryCapacity => "Bag Capacity",
            UpgradeEffectType.ChiselChunkSize => "Chunk Size",
            UpgradeEffectType.ChiselSpeed => "Chisel Speed",
            _ => type.ToString()
        };

        /// <summary>The value as shown on a skill: "+5% luck", "-0.2s", "+3 slots"...</summary>
        public static string FormatAmount(UpgradeEffectType type, float value)
        {
            float shown = type switch
            {
                UpgradeEffectType.Efficiency or UpgradeEffectType.FishBiteSpeed or UpgradeEffectType.ChiselSpeed => -value,
                UpgradeEffectType.FishRarity or UpgradeEffectType.FishSize or UpgradeEffectType.FishVelocity or
                    UpgradeEffectType.FishBarSize or UpgradeEffectType.MoveSpeed => value * 100f,
                _ => value
            };
            string amount = shown.ToString("+0.###;-0.###;0", CultureInfo.InvariantCulture);
            return amount + type switch
            {
                UpgradeEffectType.Efficiency or UpgradeEffectType.FishBiteSpeed or UpgradeEffectType.ChiselSpeed => "s",
                UpgradeEffectType.FishRarity => "% luck",
                UpgradeEffectType.FishPerfectZone => "°",
                UpgradeEffectType.FishSize => "% range",
                UpgradeEffectType.FishVelocity => "% calm",
                UpgradeEffectType.FishBarSize => "% bar",
                UpgradeEffectType.MoveSpeed => "% speed",
                UpgradeEffectType.InventoryCapacity => " bag",
                UpgradeEffectType.ChiselChunkSize => " chunk",
                _ => ""
            };
        }
        private static string Pct(float value) => Mathf.Abs(value * 100f).ToString("0.#", CultureInfo.InvariantCulture);
        public static string Describe(UpgradeData data)
        {
            string value=Mathf.Abs(data.Value).ToString("0.###",CultureInfo.InvariantCulture);
            string effect=data.EffectType switch
            {
                UpgradeEffectType.Efficiency => $"Reduces action time by {value} seconds.",
                UpgradeEffectType.Cost => data.Value<0 ? $"Reduces resource cost by {value}." : $"Increases resource cost by {value}.",
                UpgradeEffectType.FishRarity => $"Rarer fish bite more often: +{Mathf.Abs(data.Value*100).ToString("0.#",CultureInfo.InvariantCulture)}% luck per rarity tier.",
                UpgradeEffectType.FishBiteSpeed => $"Fish bite {value} seconds sooner.",
                UpgradeEffectType.FishPerfectZone => $"Widens the skill check's perfect arc by {value} degrees.",
                UpgradeEffectType.FishSize => $"Fish roll further from true size: +{Pct(data.Value)}% of the way to super tiny and huge (worth up to 5 size points).",
                UpgradeEffectType.FishVelocity => $"Fish on the reel dart less: {Pct(data.Value)}% calmer.",
                UpgradeEffectType.FishBarSize => $"The reel's green catch bar grows by {Pct(data.Value)}% of the track.",
                UpgradeEffectType.MoveSpeed => $"Walk and run {Pct(data.Value)}% faster.",
                UpgradeEffectType.InventoryCapacity => $"Your bag holds {value} more of every resource ({value}x4 more fish).",
                UpgradeEffectType.ChiselChunkSize => $"Each chisel strike breaks away a chunk {value} voxels wider.",
                UpgradeEffectType.ChiselSpeed => $"Each chisel strike takes {value} seconds less.",
                _ => $"Increases production by {value} per action."
            };
            string unlock=data.IsLevelFiftyUpgrade ? "Capstone: requires the preceding skill." :
                data.Row==3 && data.Column==3 ? "Starting skill for this profession." : "Revealed by purchasing an adjacent skill.";
            return $"{EffectName(data.EffectType)}\n{effect}\n\nCost: 1 upgrade point\n{unlock}";
        }
    }
}
