using System;
using System.Linq;
using TowerOfBabel.Fishing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Renders every fishing HUD element (interaction prompt, waiting hint, skill-check wheel states, catch and escape
/// cards) next to the shared Aero interaction popup and XP bar, in a disposable Edit Mode scene, so the fishing look
/// can be compared with the rest of the interface. Output goes to
/// <c>_Screenshots-and-previews-to-delete/fishing-hud/&lt;label&gt;/</c>.
/// </summary>
public static class FishingHUDPreview
{
    private const string OutputRoot = "_Screenshots-and-previews-to-delete/fishing-hud";

    [MenuItem("Tower of Babel/Fishing/Render HUD preview")]
    private static void RenderFromMenu() => Debug.Log(Capture("latest"));

    public static string Capture(string label, int width = 1920, int height = 1080)
    {
        if (Application.dataPath.Replace('\\', '/') != "D:/PersonalProjects/the-tower-of-babel/Assets" || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Use this project in Edit Mode.");
        string output = OutputRoot + "/" + label;
        System.IO.Directory.CreateDirectory(output);
        var oldActive = RenderTexture.active;
        bool asynchronous = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;
        var rendered = new RenderTexture(width, height, 24);
        var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
        Scene scene = EditorSceneManager.NewPreviewScene();
        FishingHUD hud = null;
        GameObject Create(string name, params Type[] types)
        {
            var go = new GameObject(name, types);
            SceneManager.MoveGameObjectToScene(go, scene);
            return go;
        }
        try
        {
            var camera = Create("Fishing HUD review camera", typeof(Camera)).GetComponent<Camera>();
            camera.scene = scene;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.55f, .79f, .93f);
            camera.targetTexture = rendered;
            camera.nearClipPlane = .03f;

            // A landscape backdrop so the glass reads as it does over the world.
            var back = Create("Backdrop", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var backCanvas = back.GetComponent<Canvas>();
            backCanvas.renderMode = RenderMode.ScreenSpaceCamera; backCanvas.worldCamera = camera; backCanvas.planeDistance = 5f;
            Scaler(back);
            var landscape = new GameObject("Landscape", typeof(RectTransform), typeof(RawImage));
            landscape.transform.SetParent(back.transform, false);
            var landscapeRect = (RectTransform)landscape.transform;
            landscapeRect.anchorMin = Vector2.zero; landscapeRect.anchorMax = Vector2.one; landscapeRect.offsetMin = landscapeRect.offsetMax = Vector2.zero;
            landscape.GetComponent<RawImage>().texture = AssetDatabase.LoadAssetAtPath<Texture>(FrutigerAeroBuilder.Root + "/Art/AeroLandscape.png");

            // The shared interaction popup and XP bar, for reference.
            var root = Create("Shared HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = .2f;
            Scaler(root);
            var interactionObject = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(FrutigerAeroBuilder.Root + "/Prefabs/Screens/Interaction.prefab"), root.transform);
            var interaction = interactionObject.GetComponent<InteractionUI>();

            FishingAssets assets = FishingAssets.Load();
            hud = FishingHUD.Create(assets != null ? assets.Font : null, assets != null ? assets.BoldFont : null);
            SceneManager.MoveGameObjectToScene(hud.gameObject, scene);
            var hudCanvas = hud.GetComponent<Canvas>();
            hudCanvas.renderMode = RenderMode.ScreenSpaceCamera; hudCanvas.worldCamera = camera; hudCanvas.planeDistance = .1f;
            Canvas.ForceUpdateCanvases();

            var check = new FishingSkillCheck
            {
                NeedleStart = 300f, ZoneStart = 150f, RegularWidth = 52f, PerfectWidth = 12f, SweepDuration = 1.2f, WarningDuration = .45f,
                ScreenPosition = new Vector2(.62f, .58f)
            };
            Color rare = FishingRules.RarityColor(FishRarity.Rare);
            var catches = new[] { new FishCatch(FishSpecies.PearlPuffer, 1f) };
            var perfectPair = new[] { new FishCatch(FishSpecies.HaloMoonfish, 3.2f), new FishCatch(FishSpecies.HaloMoonfish, .3f) };
            var shots = new System.Collections.Generic.List<string>();

            void Render(string name)
            {
                Canvas.ForceUpdateCanvases();
                camera.Render(); camera.Render();
                RenderTexture.active = rendered;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                string path = output + "/" + name + ".png";
                System.IO.File.WriteAllBytes(path, pixels.EncodeToPNG());
                shots.Add(path);
            }

            void Reset()
            {
                hud.HideAll();
                hud.HideCard();
                interaction.Hide();
            }

            // 1. Interaction prompt aimed at water.
            Reset();
            PlayerFishing.ShowCastPrompt(interaction);
            Render("01-cast-prompt");

            // 2. Waiting for a bite.
            Reset();
            hud.ShowHint(PlayerFishing.WaitingHint);
            hud.SampleEditor(1f);
            Render("02-waiting-hint");

            // 3. Rejected cast.
            Reset();
            hud.ShowHint(PlayerFishing.RejectedHint, FishingHUD.HintTone.Warning);
            hud.SampleEditor(1f);
            Render("03-rejected-hint");

            // 4-6. The wheel: warning, sweeping (needle in the arc), answered.
            Reset();
            hud.BeginCheck(check, rare, null);
            hud.SampleEditor(.3f);
            Render("04-wheel-warning");
            Reset();
            hud.BeginCheck(check, rare, null);
            hud.SampleEditor(check.WarningDuration + check.SweepDuration * (Gap(check) + 30f) / 360f);
            Render("05-wheel-sweeping");
            Reset();
            hud.BeginCheck(check, rare, null);
            hud.SampleEditor(check.WarningDuration + check.SweepDuration * (Gap(check) + 6f) / 360f);
            hud.Press();
            hud.ShowVerdict(FishingHit.Perfect);
            hud.SampleEditor(.5f);
            Render("06-wheel-perfect");
            Reset();
            hud.BeginCheck(check, rare, null);
            hud.SampleEditor(check.WarningDuration + .1f);
            hud.Press();
            hud.ShowVerdict(FishingHit.Miss);
            hud.SampleEditor(.5f);
            Render("07-wheel-missed");

            // 8-10. Catch cards.
            Reset();
            hud.ShowCatch(catches, FishingHit.Regular, 4, 9, 3);
            hud.SampleEditor(1f);
            Render("08-card-catch");
            Reset();
            hud.ShowCatch(perfectPair, FishingHit.Perfect, 17, 40, 6);
            hud.SampleEditor(1f);
            Render("09-card-perfect-pair");
            Reset();
            hud.ShowCatch(null, FishingHit.Miss, 0, 40, 6);
            hud.SampleEditor(1f);
            Render("10-card-escaped");

            // 11. Everything together with the shared prompt for scale.
            Reset();
            interaction.Show("Stone", "Ready to gather", new Color(.14f, .37f, .47f), "Press E to gather",
                TowerOfBabel.Resources.Interaction.InteractionResourceData.Gather(TowerOfBabel.Resources.ResourceType.Stone, 1));
            hud.ShowCatch(catches, FishingHit.Regular, 4, 9, 3);
            hud.BeginCheck(check, rare, null);
            hud.SampleEditor(check.WarningDuration + check.SweepDuration * (Gap(check) + 30f) / 360f);
            Render("11-overview-with-shared-prompt");
            return string.Join("\n", shots);
        }
        finally
        {
            RenderTexture.active = oldActive;
            ShaderUtil.allowAsyncCompilation = asynchronous;
            if (hud != null) UnityEngine.Object.DestroyImmediate(hud.gameObject);
            EditorSceneManager.ClosePreviewScene(scene);
            UnityEngine.Object.DestroyImmediate(rendered);
            UnityEngine.Object.DestroyImmediate(pixels);
        }
    }

    /// <summary>Degrees of needle travel from its start to the arc.</summary>
    private static float Gap(FishingSkillCheck check) => Mathf.Repeat(check.ZoneStart - check.NeedleStart, 360f);

    private static void Scaler(GameObject go)
    {
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
    }
}
