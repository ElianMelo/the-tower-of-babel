using System;
using System.Collections.Generic;
using System.Linq;
using TowerOfBabel;
using TowerOfBabel.Fishing;
using TowerOfBabel.Resources;
using TowerOfBabel.Statistics;
using TowerOfBabel.Statues;
using TowerOfBabel.World.Tower;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Review renders for the game menu (tab bar over the Upgrades, Inventory and Statistics pages, with sample data),
/// the interaction popup at the top centre, and the statue carving stages, all in disposable Edit Mode preview
/// scenes. Output goes to <c>_Screenshots-and-previews-to-delete/game-menu/</c> and <c>.../statues/</c>.
/// </summary>
public static class GameMenuPreview
{
    private const string MenuOutput = "_Screenshots-and-previews-to-delete/game-menu";
    private const string StatueOutput = "_Screenshots-and-previews-to-delete/statues";

    [MenuItem("Tower of Babel/Interface/Render game menu preview")]
    public static List<string> Capture()
    {
        EnsureEditMode();
        System.IO.Directory.CreateDirectory(MenuOutput);
        const int width = 1920, height = 1080;
        var shots = new List<string>();
        var oldActive = RenderTexture.active;
        bool asynchronous = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;
        var rendered = new RenderTexture(width, height, 24);
        var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
        Scene scene = EditorSceneManager.NewPreviewScene();
        GameObject Create(string name, params Type[] types)
        {
            var go = new GameObject(name, types);
            SceneManager.MoveGameObjectToScene(go, scene);
            return go;
        }
        try
        {
            var camera = Create("Menu review camera", typeof(Camera)).GetComponent<Camera>();
            camera.scene = scene;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.55f, .79f, .93f);
            camera.targetTexture = rendered;
            camera.nearClipPlane = .03f;

            Canvas Layer(string name, float distance)
            {
                var go = Create(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                var canvas = go.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = distance;
                var scaler = go.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920f, 1080f); scaler.matchWidthOrHeight = .5f;
                return canvas;
            }
            var back = Layer("Backdrop", 5f);
            var landscape = new GameObject("Landscape", typeof(RectTransform), typeof(RawImage));
            landscape.transform.SetParent(back.transform, false);
            var landscapeRect = (RectTransform)landscape.transform;
            landscapeRect.anchorMin = Vector2.zero; landscapeRect.anchorMax = Vector2.one; landscapeRect.offsetMin = landscapeRect.offsetMax = Vector2.zero;
            landscape.GetComponent<RawImage>().texture = AssetDatabase.LoadAssetAtPath<Texture>(FrutigerAeroBuilder.Root + "/Art/AeroLandscape.png");

            var ui = Layer("Interface", .2f);
            GameObject Screen(string path) => (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), ui.transform);
            var interaction = Screen(GameMenuAuthoring.InteractionPrefab);
            var inventory = Screen(GameMenuAuthoring.InventoryPrefab);
            var upgrade = Screen(GameMenuAuthoring.UpgradePrefab);
            var statistics = Screen(GameMenuAuthoring.StatisticsPrefab);
            var menu = Screen(GameMenuAuthoring.GameMenuPrefab).GetComponent<GameMenuUI>();
            var windows = new[] { upgrade.transform.Find("Visuals").gameObject, inventory.transform.Find("Visuals").gameObject, statistics.transform.Find("Visuals").gameObject };
            interaction.transform.Find("Visuals").gameObject.SetActive(false);

            // Sample inventory: every material with a made-up amount.
            var definitions = AssetDatabase.LoadAssetAtPath<ResourceDefinitionCollection>(GameMenuAuthoring.DefinitionsPath);
            var cellPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GameMenuAuthoring.CellPrefab);
            Transform list = inventory.transform.Find("Visuals/ResourceScroll/Viewport/Resources");
            int sample = 7;
            foreach (var definition in definitions.Definitions.Where(d => d != null))
            {
                var cell = (GameObject)PrefabUtility.InstantiatePrefab(cellPrefab, list);
                cell.GetComponent<ResourceInventoryDisplay>().Bind(definition, sample);
                sample = (sample * 7 + 5) % 50;
            }
            inventory.transform.Find("Visuals/Footer").GetComponent<TMPro.TMP_Text>().text = InventoryUI.FooterText(50);

            // Sample statistics.
            var stats = PlayerStatistics.Local;
            stats.Reset();
            stats.AddTravel(Vector3.zero, new Vector3(20f, 0f, 0f));
            for (int i = 0; i < 90; i++) stats.AddTravel(new Vector3(20f + i * 20f, 0f, 0f), new Vector3(40f + i * 20f, 0f, 0f));
            stats.AddGathered(ResourceType.Stone, 412); stats.AddGathered(ResourceType.Sand, 133); stats.AddGathered(ResourceType.Glass, 57);
            stats.AddGathered(ResourceType.Fish, 64);
            stats.AddBuilt(TowerAssetType.Pillar, 30, true); stats.AddBuilt(TowerAssetType.Arch, 20, true); stats.AddBuilt(TowerAssetType.FishTankHex, 10, true);
            stats.AddChisel(TowerAssetType.Statue0, 37, false);
            var random = new System.Random(3);
            foreach (var species in new[] { FishSpecies.BubbleMinnow, FishSpecies.GlassPerch, FishSpecies.PearlPuffer, FishSpecies.AuroraKoi })
                for (int i = 0; i < 4 + (int)species; i++) stats.AddFish(new FishCatch(species, FishingRules.RollSize(random)));
            var statisticsUI = statistics.GetComponent<StatisticsUI>();

            void Render(string name)
            {
                Canvas.ForceUpdateCanvases();
                foreach (var layout in ui.GetComponentsInChildren<RectTransform>(true)) LayoutRebuilder.ForceRebuildLayoutImmediate(layout);
                Canvas.ForceUpdateCanvases();
                camera.Render(); camera.Render();
                RenderTexture.active = rendered;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                string path = MenuOutput + "/" + name + ".png";
                System.IO.File.WriteAllBytes(path, pixels.EncodeToPNG());
                shots.Add(path);
            }
            void Show(GameMenuPage page)
            {
                for (int i = 0; i < windows.Length; i++) windows[i].SetActive(i == (int)page);
                menu.Open(page);
            }

            Show(GameMenuPage.Upgrades);
            Render("01-upgrades");
            Show(GameMenuPage.Inventory);
            Render("02-inventory");
            Show(GameMenuPage.Statistics);
            for (int i = 0; i < StatisticsUI.SectionCount; i++)
            {
                statisticsUI.SelectSection((StatisticsSection)i);
                Render($"0{3 + i}-statistics-{(StatisticsSection)i}");
            }
            menu.Close();
            foreach (var window in windows) window.SetActive(false);
            interaction.transform.Find("Visuals").gameObject.SetActive(true);
            interaction.GetComponent<InteractionUI>().Show("Muse", "Carved 40%", new Color(.14f, .37f, .47f), "Press 'E' to chisel");
            Render("07-interaction-top-centre");
            stats.Reset();
            return shots;
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            RenderTexture.active = oldActive;
            ShaderUtil.allowAsyncCompilation = asynchronous;
            UnityEngine.Object.DestroyImmediate(rendered);
            UnityEngine.Object.DestroyImmediate(pixels);
        }
    }

    /// <summary>Each statue at four carving stages (0 the block, 10 finished), lit like the tower.</summary>
    [MenuItem("Tower of Babel/Interior/Render statue stages")]
    public static string CaptureStatues()
    {
        EnsureEditMode();
        System.IO.Directory.CreateDirectory(StatueOutput);
        const int width = 1600, height = 1000;
        var oldActive = RenderTexture.active;
        bool asynchronous = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;
        var rendered = new RenderTexture(width, height, 24);
        var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
        Scene scene = EditorSceneManager.NewPreviewScene();
        var made = new List<UnityEngine.Object>();
        try
        {
            var cameraObject = new GameObject("Statue camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            var camera = cameraObject.GetComponent<Camera>();
            camera.scene = scene; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.62f, .82f, .95f);
            camera.targetTexture = rendered; camera.fieldOfView = 30f;
            camera.transform.position = new Vector3(5.5f, 7f, -19f); camera.transform.LookAt(new Vector3(5.5f, 3.4f, 0f));
            var lightObject = new GameObject("Sun", typeof(Light));
            SceneManager.MoveGameObjectToScene(lightObject, scene);
            var light = lightObject.GetComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.3f; light.transform.rotation = Quaternion.Euler(40f, -35f, 0f);
            byte[] stages = { 0, 3, 6, 10 };
            foreach (StatueDesign design in Enum.GetValues(typeof(StatueDesign)))
            for (int s = 0; s < stages.Length; s++)
            {
                // The prefab itself, so this also checks its stage meshes (the far LODs).
                var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(StatueAuthoring.PrefabPath(design)), scene);
                made.Add(go);
                go.transform.position = new Vector3(s * 3.6f, 0f, (int)design * 4.5f);
                go.GetComponent<TowerOfBabel.Buildings.Building>().ApplyStageImmediately(stages[s]);
            }
            camera.transform.position = new Vector3(5.4f, 14f, -16f); camera.transform.LookAt(new Vector3(5.4f, 1.2f, 7f));
            camera.Render(); camera.Render();
            RenderTexture.active = rendered;
            pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            pixels.Apply();
            string path = StatueOutput + "/statue-stages.png";
            System.IO.File.WriteAllBytes(path, pixels.EncodeToPNG());
            return path;
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            foreach (var o in made) UnityEngine.Object.DestroyImmediate(o);
            RenderTexture.active = oldActive;
            ShaderUtil.allowAsyncCompilation = asynchronous;
            UnityEngine.Object.DestroyImmediate(rendered);
            UnityEngine.Object.DestroyImmediate(pixels);
        }
    }

    private static void EnsureEditMode()
    {
        if (Application.dataPath.Replace('\\', '/') != "D:/PersonalProjects/the-tower-of-babel/Assets" || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Use this project in Edit Mode.");
    }
}
