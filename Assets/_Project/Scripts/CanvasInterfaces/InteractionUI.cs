using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System.Linq;
using TowerOfBabel.Resources;
using TowerOfBabel.Resources.Interaction;

public class InteractionUI : MonoBehaviour
{
    // Handle visuals without deactivating the interface component itself.
    [SerializeField] private GameObject visuals;
    [SerializeField] private TMP_Text objectNameText;
    [SerializeField] private TMP_Text detailText;
    [SerializeField] private TMP_Text promptText;
    [SerializeField] private GameObject progressVisuals;
    [SerializeField] private Image progressFill;
    [SerializeField] private TMP_Text progressText;
    [SerializeField] private Image resourceIcon;
    [SerializeField] private GameObject fallbackIcon;
    [SerializeField] private ResourceDefinitionCollection definitions;
    [SerializeField] private GameObject processAction;
    [SerializeField] private GameObject buildAction;
    [SerializeField] private GameObject resourceSummary;
    [SerializeField] private GameObject sourceSlot;
    [SerializeField] private Image sourceIcon;
    [SerializeField] private TMP_Text sourceAmount;
    [SerializeField] private TMP_Text resultAmount;
    [SerializeField] private TMP_Text resultCaption;
    [SerializeField] private GameObject recipeArrow;
    [Tooltip("Loading ring at the screen centre during timed actions. Built at runtime when left empty.")]
    [SerializeField] private TowerOfBabel.Interface.CrosshairProgressRing crosshairRing;

    public InteractionActionKind Action { get; private set; }
    public TowerOfBabel.Interface.CrosshairProgressRing CrosshairRing => crosshairRing;

    public void Show(string objectName, string detail, Color detailColor, string prompt,ResourceType? resourceType=null)
    {
        Show(objectName,detail,detailColor,prompt,resourceType.HasValue ? InteractionResourceData.Gather(resourceType.Value,1) : default);
    }

    /// <summary>
    /// Shows the popup for an action with no resource slot (fishing), drawing <paramref name="actionIcon"/> in the
    /// round action well instead of the default gather pickaxe. The next ordinary <see cref="Show(string,string,Color,string,InteractionResourceData)"/> restores it.
    /// </summary>
    public void Show(string objectName,string detail,Color detailColor,string prompt,Sprite actionIcon)
    {
        Show(objectName,detail,detailColor,prompt,default(InteractionResourceData));
        SetActionArtwork(actionIcon);
    }

    /// <summary>The sprite drawn in the action well when the action has no resource (the pickaxe unless overridden).</summary>
    public Sprite ActionArtwork { get { ResolveArtwork(); return fallbackArtwork!=null ? fallbackArtwork.sprite : null; } }

    private Image fallbackArtwork;
    private Sprite defaultArtwork;
    private TowerOfBabel.Interface.AeroIcon fallbackPictogram;
    private TowerOfBabel.Interface.AeroIconKind defaultPictogram;
    private bool artworkResolved;

    private void ResolveArtwork()
    {
        if(artworkResolved || fallbackIcon==null) return;
        artworkResolved=true;
        fallbackArtwork=fallbackIcon.GetComponentsInChildren<Image>(true).FirstOrDefault();
        defaultArtwork=fallbackArtwork!=null ? fallbackArtwork.sprite : null;
        fallbackPictogram=fallbackIcon.GetComponent<TowerOfBabel.Interface.AeroIcon>();
        if(fallbackPictogram!=null) defaultPictogram=fallbackPictogram.Kind;
    }

    private void SetActionArtwork(Sprite sprite)
    {
        ResolveArtwork();
        bool custom=sprite!=null;
        if(fallbackArtwork!=null) fallbackArtwork.sprite=custom ? sprite : defaultArtwork;
        if(fallbackPictogram!=null) fallbackPictogram.Kind=custom ? TowerOfBabel.Interface.AeroIconKind.Fish : defaultPictogram;
    }

    public void Show(string objectName,string detail,Color detailColor,string prompt,InteractionResourceData resources)
    {
        SetActionArtwork(null);
        objectNameText.text = objectName;
        // The recipe direction is drawn as an icon; the supplied Frutiger face has no arrow glyph.
        detailText.text = (detail ?? string.Empty).Replace("→","to");
        detailText.color = detailColor;
        detailText.fontStyle = FontStyles.Bold;
        promptText.text = prompt;
        Action=resources.Action;
        bool process=Action==InteractionActionKind.Process;
        bool build=Action==InteractionActionKind.Build;
        var definition=FindDefinition(build ? resources.Source : resources.Target);
        if(resourceIcon!=null) { resourceIcon.sprite=definition!=null ? definition.Icon : null; resourceIcon.enabled=resourceIcon.sprite!=null; }
        var input=FindDefinition(resources.Source);
        if(sourceIcon!=null) { sourceIcon.sprite=input!=null ? input.Icon : null; sourceIcon.enabled=process && sourceIcon.sprite!=null; }
        if(sourceSlot!=null) sourceSlot.SetActive(process);
        if(recipeArrow!=null) recipeArrow.SetActive(process);
        if(resourceSummary!=null) resourceSummary.SetActive(Action!=InteractionActionKind.None);
        if(sourceAmount!=null) sourceAmount.text=resources.SourceAmount.ToString();
        if(resultAmount!=null) resultAmount.text=(build ? resources.SourceAmount : resources.TargetAmount).ToString();
        if(resultCaption!=null) resultCaption.text=process ? "Output" : build ? "Consume" : "Gathered";
        if(fallbackIcon!=null) fallbackIcon.SetActive(!process && !build);
        if(processAction!=null) processAction.SetActive(process);
        if(buildAction!=null) buildAction.SetActive(build);
        visuals.SetActive(true);
    }

    private ResourceDefinition FindDefinition(ResourceType? type) => type.HasValue && definitions!=null
        ? definitions.Definitions.FirstOrDefault(d=>d!=null && d.ResourceType==type.Value) : null;

    public void SetProgress(float normalizedProgress)
    {
        float clampedProgress = Mathf.Clamp01(normalizedProgress);
        progressVisuals.SetActive(true);
        progressFill.fillAmount = clampedProgress;
        progressText.text = $"{Mathf.RoundToInt(clampedProgress * 100f)}%";
        // The interaction screen spans the whole canvas, so its centre is where the crosshair aims.
        if (crosshairRing == null)
            crosshairRing = TowerOfBabel.Interface.CrosshairProgressRing.Create(transform);
        crosshairRing.SetProgress(clampedProgress);
    }

    public void HideProgress()
    {
        progressVisuals.SetActive(false);
        progressFill.fillAmount = 0f;
        progressText.text = "0%";
        if (crosshairRing != null)
            crosshairRing.Hide();
    }

    public void Hide()
    {
        Action=InteractionActionKind.None;
        if(sourceIcon!=null) { sourceIcon.sprite=null; sourceIcon.enabled=false; }
        if(resourceSummary!=null) resourceSummary.SetActive(false);
        if(resourceIcon!=null) { resourceIcon.sprite=null; resourceIcon.enabled=false; }
        objectNameText.text = string.Empty;
        detailText.text = string.Empty;
        promptText.text = string.Empty;
        HideProgress();
        visuals.SetActive(false);
    }
}
