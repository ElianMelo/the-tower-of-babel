using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using TowerOfBabel;
using TowerOfBabel.Interface;
using TowerOfBabel.Fishing;
using TowerOfBabel.Networking.Fishing;
using TowerOfBabel.Resources.Interaction;
using TowerOfBabel.Upgrades;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Installs fishing: the materials and legacy-animated imports of the rod, bait and five fish modelled by
/// <c>Tools/BuildingAero/build_fishing.py</c>, the <see cref="FishingAssets"/> resource, the
/// <see cref="FishingPresenter"/> on the FrutigirGirl avatar, <see cref="PlayerFishing"/> on the Player prefab,
/// <see cref="NetworkFishingService"/> on the Tower scene's ResourceAuthority, the Fishing upgrade board and its tab
/// in the Upgrade window. Run <b>Tower of Babel/Fishing/Install fishing</b>; every step is idempotent.
/// </summary>
public static class FishingAuthoring
{
    public const string Models = "Assets/_Project/Models/Fishing/";
    public const string MaterialsFolder = Models + "Materials/";
    public const string RodModel = Models + "FishingRod.fbx";
    public const string BaitModel = Models + "FishingBait.fbx";
    public const string AssetsPath = "Assets/_Project/Resources/FishingAssets.asset";
    public const string PlayerPrefab = "Assets/_Project/Prefabs/Player/Player.prefab";
    public const string TowerScene = "Assets/_Project/Scenes/Tower.unity";
    public const string UpgradeTreePath = "Assets/_Project/Resources/UpgradeTreeConfig.asset";
    public const string UpgradePrefab = "Assets/_Project/UI/FrutigerAero/Prefabs/Screens/Upgrade.prefab";
    // The static atlases: a dynamic font rasterises glyphs on first use, a half-second hitch at the first catch.
    public const string FontPath = "Assets/_Project/Fonts/Frutiger SDF.asset";
    public const string BoldFontPath = "Assets/_Project/Fonts/Frutiger Bold SDF.asset";

    public static string FishModel(FishSpecies species) => Models + "Fish_" + species + ".fbx";

    /// <summary>Mirrors build_fishing.py's PALETTE: colour, metallic, roughness, emission strength, transmission.</summary>
    public static readonly (string name, Color color, float metal, float rough, float emission, float glass)[] Materials =
    {
        ("Fish_Pearl", new Color(.92f, .95f, .99f), .05f, .16f, 0, 0),
        ("Fish_Chrome", new Color(.86f, .9f, .95f), 1f, .06f, 0, 0),
        ("Fish_Azure", new Color(.02f, .3f, .74f), .3f, .14f, 0, 0),
        ("Fish_Grip", new Color(.1f, .46f, .9f), 0f, .45f, 0, 0),
        ("Fish_AquaGlass", new Color(.45f, .9f, 1f), 0f, .03f, 0, 1f),
        ("Fish_Glow", new Color(.55f, .95f, 1f), 0f, .2f, 3f, 0),
        ("Fish_Line", new Color(.75f, .97f, 1f), 0f, .3f, .6f, 0),
        ("Fish_Eye", new Color(.01f, .02f, .04f), 0f, .02f, 0, 0),
        ("Fish_Silver", new Color(.74f, .86f, .9f), .85f, .12f, 0, 0),
        ("Fish_Aqua", new Color(.18f, .74f, .84f), .2f, .12f, 0, 0),
        ("Fish_Belly", new Color(.97f, .97f, .94f), .05f, .2f, 0, 0),
        ("Fish_FinGlass", new Color(.6f, .92f, 1f), 0f, .05f, 0, .8f),
        ("Fish_Lilac", new Color(.72f, .6f, .94f), .15f, .18f, 0, 0),
        ("Fish_AuroraGreen", new Color(.2f, .9f, .55f), .2f, .14f, .15f, 0),
        ("Fish_AuroraTeal", new Color(.1f, .78f, .8f), .2f, .14f, .15f, 0),
        ("Fish_AuroraBlue", new Color(.18f, .42f, .96f), .2f, .14f, .15f, 0),
        ("Fish_AuroraViolet", new Color(.66f, .36f, .96f), .2f, .14f, .15f, 0),
        ("Fish_Gold", new Color(1f, .82f, .44f), .7f, .2f, 0, 0),
        ("Fish_Coral", new Color(1f, .44f, .4f), .1f, .2f, 0, 0),
        ("Fish_HaloGlow", new Color(1f, .86f, .45f), 0f, .2f, 6f, 0),
    };

    /// <summary>Clip name, wrap mode for every take prefix: Rod_X and Bait_X become X; a fish keeps only its own Fish_Species_X.</summary>
    public static readonly Dictionary<string, WrapMode> ClipWraps = new()
    {
        { "Idle", WrapMode.Loop }, { "Cast", WrapMode.ClampForever }, { "Wait", WrapMode.Loop }, { "Fight", WrapMode.Loop },
        { "Reel", WrapMode.Loop }, { "Release", WrapMode.ClampForever }, { "Fly", WrapMode.Loop }, { "Float", WrapMode.Loop },
        { "Nibble", WrapMode.ClampForever }, { "Bite", WrapMode.Loop }, { "Swim", WrapMode.Loop }, { "Flap", WrapMode.Loop },
    };

    [MenuItem("Tower of Babel/Fishing/Install fishing")]
    public static void Install()
    {
        EnsureEditMode();
        CreateMaterials();
        ImportModel(RodModel, "FishingRod|Rod_");
        ImportModel(BaitModel, "FishingBait|Bait_");
        foreach (FishSpecies species in Enum.GetValues(typeof(FishSpecies)))
            ImportModel(FishModel(species), $"Fish_{species}|Fish_{species}_");
        CreateAssets();
        AttachPresenterToAvatar();
        AttachPlayerFishing();
        InstallUpgradeBoard();
        InstallUpgradeTab();
        InstallService();
        AssetDatabase.SaveAssets();
        Debug.Log("Fishing installed: models, materials, FishingAssets, avatar presenter, PlayerFishing, upgrade board and tab, NetworkFishingService.");
    }

    private static void EnsureEditMode()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.dataPath.Replace('\\', '/') != "D:/PersonalProjects/the-tower-of-babel/Assets")
            throw new InvalidOperationException("Use this project's Editor in Edit Mode.");
    }

    // ------------------------------------------------------------------ materials and models

    public static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + name + ".mat");

    public static void CreateMaterials()
    {
        System.IO.Directory.CreateDirectory(MaterialsFolder);
        AssetDatabase.Refresh();
        foreach (var (name, color, metal, rough, emission, glass) in Materials)
        {
            Material mat = LoadOrCreate(name, "Universal Render Pipeline/Lit");
            Color baseColor = color;
            if (glass > 0f) baseColor.a = Mathf.Lerp(.75f, .4f, glass);
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Metallic", metal);
            mat.SetFloat("_Smoothness", 1f - rough);
            mat.enableInstancing = true;
            if (emission > 0f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                mat.SetColor("_EmissionColor", color * Mathf.Lerp(.35f, 2.2f, Mathf.Clamp01(emission / 6f)));
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
            }
            SetTransparent(mat, glass > 0f);
            EditorUtility.SetDirty(mat);
        }

        Material line = LoadOrCreate("Fishing_Line", "Universal Render Pipeline/Unlit");
        line.SetColor("_BaseColor", new Color(.82f, .98f, 1f, .9f));
        SetTransparent(line, true);
        EditorUtility.SetDirty(line);

        Material shadow = LoadOrCreate("Fishing_Shadow", "Universal Render Pipeline/Unlit");
        shadow.SetColor("_BaseColor", new Color(.01f, .08f, .13f, .42f));
        SetTransparent(shadow, true);
        EditorUtility.SetDirty(shadow);

        Material fx = LoadOrCreate("Fishing_Fx", "Universal Render Pipeline/Particles/Unlit");
        fx.SetColor("_BaseColor", Color.white);
        fx.SetFloat("_Surface", 1);
        fx.SetFloat("_Blend", 0);
        fx.SetFloat("_ZWrite", 0);
        fx.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        fx.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        fx.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        fx.renderQueue = (int)RenderQueue.Transparent;
        fx.SetOverrideTag("RenderType", "Transparent");
        EditorUtility.SetDirty(fx);
        AssetDatabase.SaveAssets();
    }

    private static Material LoadOrCreate(string name, string shader)
    {
        string path = MaterialsFolder + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find(shader)) { name = name };
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (mat.shader == null || mat.shader.name != shader) mat.shader = Shader.Find(shader);
        return mat;
    }

    private static void SetTransparent(Material mat, bool transparent)
    {
        mat.SetFloat("_Surface", transparent ? 1 : 0);
        mat.SetFloat("_Blend", 0);
        mat.SetFloat("_ZWrite", transparent ? 0 : 1);
        mat.SetFloat("_SrcBlend", transparent ? (float)BlendMode.SrcAlpha : (float)BlendMode.One);
        mat.SetFloat("_DstBlend", transparent ? (float)BlendMode.OneMinusSrcAlpha : (float)BlendMode.Zero);
        if (transparent) mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); else mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = transparent ? (int)RenderQueue.Transparent : -1;
        mat.SetOverrideTag("RenderType", transparent ? "Transparent" : "Opaque");
    }

    /// <summary>The clips of a model: every take starting with <paramref name="takePrefix"/>, named by what follows it.</summary>
    public static List<(string take, string clip, WrapMode wrap)> ClipsFor(IEnumerable<string> takes, string takePrefix)
    {
        var clips = new List<(string, string, WrapMode)>();
        foreach (string take in takes)
        {
            if (!take.StartsWith(takePrefix, StringComparison.Ordinal)) continue;
            string clip = take.Substring(takePrefix.Length);
            clips.Add((take, clip, ClipWraps.TryGetValue(clip, out WrapMode wrap) ? wrap : WrapMode.Loop));
        }
        return clips;
    }

    public static void ImportModel(string path, string takePrefix)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(path)
                       ?? throw new InvalidOperationException("Missing " + path + ". Run Tools/BuildingAero/build_fishing.py in Blender first.");
        importer.globalScale = 1; importer.useFileScale = true; importer.bakeAxisConversion = true;
        importer.importCameras = importer.importLights = importer.addCollider = false;
        importer.isReadable = false; importer.importNormals = ModelImporterNormals.Import;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        foreach (var material in Materials)
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), material.name), Mat(material.name));
        importer.importAnimation = true;
        importer.animationType = ModelImporterAnimationType.Legacy;
        importer.resampleCurves = true;
        importer.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;
        var takes = importer.importedTakeInfos;
        var clips = new List<ModelImporterClipAnimation>();
        foreach (var (take, clip, wrap) in ClipsFor(takes.Select(t => t.name), takePrefix))
        {
            TakeInfo info = takes.First(t => t.name == take);
            float rate = info.sampleRate > 0 ? info.sampleRate : 30f;
            clips.Add(new ModelImporterClipAnimation
            {
                takeName = take, name = clip,
                firstFrame = Mathf.Round(info.startTime * rate), lastFrame = Mathf.Round(info.stopTime * rate),
                wrapMode = wrap, loopTime = wrap == WrapMode.Loop, loop = wrap == WrapMode.Loop,
            });
        }
        if (clips.Count == 0) throw new InvalidOperationException($"{path} has no takes starting with '{takePrefix}'.");
        importer.clipAnimations = clips.ToArray();
        importer.SaveAndReimport();
    }

    // ------------------------------------------------------------------ resources and prefabs

    public static FishingAssets CreateAssets()
    {
        var assets = AssetDatabase.LoadAssetAtPath<FishingAssets>(AssetsPath);
        if (assets == null)
        {
            assets = ScriptableObject.CreateInstance<FishingAssets>();
            AssetDatabase.CreateAsset(assets, AssetsPath);
        }
        assets.Rod = AssetDatabase.LoadAssetAtPath<GameObject>(RodModel);
        assets.Bait = AssetDatabase.LoadAssetAtPath<GameObject>(BaitModel);
        var species = (FishSpecies[])Enum.GetValues(typeof(FishSpecies));
        assets.Fish = species.Select(s => AssetDatabase.LoadAssetAtPath<GameObject>(FishModel(s))).ToArray();
        assets.Line = Mat("Fishing_Line");
        assets.Shadow = Mat("Fishing_Shadow");
        assets.Fx = Mat("Fishing_Fx");
        assets.Font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        assets.BoldFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BoldFontPath);
        EditorUtility.SetDirty(assets);
        AssetDatabase.SaveAssets();
        return assets;
    }

    public static void AttachPresenterToAvatar()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(FrutigirGirlBuilder.PrefabPath);
        try
        {
            AttachPresenter(root);
            PrefabUtility.SaveAsPrefabAsset(root, FrutigirGirlBuilder.PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    /// <summary>Adds the <see cref="FishingPresenter"/> to an avatar root (also called by <see cref="FrutigirGirlBuilder"/>).</summary>
    public static FishingPresenter AttachPresenter(GameObject avatarRoot)
    {
        var presenter = avatarRoot.GetComponent<FishingPresenter>() ?? avatarRoot.AddComponent<FishingPresenter>();
        var so = new SerializedObject(presenter);
        so.FindProperty("animator").objectReferenceValue = avatarRoot.GetComponent<Animator>();
        so.FindProperty("showDuration").floatValue = FishingPresenter.ShowDuration;
        so.ApplyModifiedPropertiesWithoutUndo();
        return presenter;
    }

    public static void AttachPlayerFishing()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefab);
        try
        {
            GameObject host = root.GetComponentInChildren<PlayerInteractionRaycaster>(true)?.gameObject ?? root;
            var fishing = host.GetComponent<PlayerFishing>() ?? host.AddComponent<PlayerFishing>();
            var so = new SerializedObject(fishing);
            so.FindProperty("showDuration").floatValue = FishingPresenter.ShowDuration;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefab);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    public static void InstallService()
    {
        var scene = EditorSceneManager.GetActiveScene();
        bool opened = false;
        if (scene.path != TowerScene)
        {
            scene = EditorSceneManager.OpenScene(TowerScene, OpenSceneMode.Additive);
            opened = true;
        }
        GameObject authority = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
            .Select(t => t.gameObject).FirstOrDefault(g => g.name == "ResourceAuthority")
            ?? throw new InvalidOperationException("Tower.unity has no ResourceAuthority object.");
        if (authority.GetComponent<NetworkFishingService>() == null)
        {
            authority.AddComponent<NetworkFishingService>();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        if (opened) EditorSceneManager.CloseScene(scene, true);
    }

    // ------------------------------------------------------------------ upgrade board and tab

    /// <summary>
    /// The Fishing board: a 7x7 grid alternating Rarity Luck, Bite Speed and Perfect Arc, each stronger further from
    /// the centre, plus a level-50 capstone of extra luck.
    /// </summary>
    public static UpgradeBoardData BuildFishBoard()
    {
        var upgrades = new List<UpgradeData>();
        for (int row = 0; row < UpgradeTreeConfig.GridSize; row++)
        for (int column = 0; column < UpgradeTreeConfig.GridSize; column++)
        {
            int ring = Mathf.Max(Mathf.Abs(row - UpgradeTreeConfig.CenterCoordinate), Mathf.Abs(column - UpgradeTreeConfig.CenterCoordinate));
            UpgradeEffectType effect = ((row + column) % 3) switch
            {
                0 => UpgradeEffectType.FishRarity, 1 => UpgradeEffectType.FishBiteSpeed, _ => UpgradeEffectType.FishPerfectZone
            };
            float value = effect switch
            {
                UpgradeEffectType.FishRarity => .05f + .025f * ring,
                UpgradeEffectType.FishBiteSpeed => .25f + .1f * ring,
                _ => 1.5f + .5f * ring
            };
            upgrades.Add(new UpgradeData($"fish_{row}_{column}", FishLabel(effect, value), row, column, effect, value));
        }
        upgrades.Add(new UpgradeData("fish_50", "Level 50\n\n" + FishLabel(UpgradeEffectType.FishRarity, .3f).Replace('\n', ' '),
            UpgradeTreeConfig.LevelFiftyPrerequisiteRow, UpgradeTreeConfig.LevelFiftyPrerequisiteColumn, UpgradeEffectType.FishRarity, .3f, true));
        return new UpgradeBoardData(UpgradeJob.Fish, upgrades);
    }

    public static string FishLabel(UpgradeEffectType effect, float value) => effect switch
    {
        UpgradeEffectType.FishRarity => "Rarity Luck\n+" + (value * 100f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%",
        UpgradeEffectType.FishBiteSpeed => "Bite Speed\n-" + value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "s",
        _ => "Perfect Arc\n+" + value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "°"
    };

    public static void InstallUpgradeBoard()
    {
        var config = AssetDatabase.LoadAssetAtPath<UpgradeTreeConfig>(UpgradeTreePath)
                     ?? throw new InvalidOperationException("Missing " + UpgradeTreePath);
        var boards = config.Boards.Where(b => b != null && b.Job != UpgradeJob.Fish).ToList();
        boards.Add(BuildFishBoard());
        config.ReplaceBoards(boards);
        EditorUtility.SetDirty(config);
        AssetDatabase.SaveAssets();
    }

    /// <summary>Adds the Fishing tab under Builder (the four tabs restacked to fit) and its board, and wires UpgradeUI.</summary>
    public static void InstallUpgradeTab()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(UpgradePrefab);
        try
        {
            Transform rail = root.transform.Find("Visuals/SkillRail") ?? throw new InvalidOperationException("Upgrade prefab has no SkillRail.");
            Transform builder = rail.Find("BuilderButton");
            Transform fishing = rail.Find("FishingButton");
            if (fishing == null)
            {
                fishing = UnityEngine.Object.Instantiate(builder.gameObject, rail).transform;
                fishing.name = "FishingButton";
                fishing.SetSiblingIndex(builder.GetSiblingIndex() + 1);
            }
            var label = fishing.Find("Label")?.GetComponent<TMP_Text>();
            if (label != null) label.text = "Fishing";
            var icon = fishing.GetComponentInChildren<AeroIcon>(true);
            if (icon != null) { icon.Kind = AeroIconKind.Fish; icon.gameObject.name = "FishIcon"; }

            // The tabs keep their 92-unit height and 108 spacing; Fishing goes under Builder and the instructions
            // move down to just above the capstone hint (the rail is 724 tall at the 1080 reference height).
            string[] tabs = { "GatherButton", "ProcessorButton", "BuilderButton", "FishingButton" };
            for (int i = 0; i < tabs.Length; i++)
            {
                var tab = (RectTransform)rail.Find(tabs[i]);
                tab.anchoredPosition = new Vector2(tab.anchoredPosition.x, -90f - 108f * i);
                tab.sizeDelta = new Vector2(tab.sizeDelta.x, 92f);
                var tabIcon = tab.GetComponentInChildren<AeroIcon>(true);
                if (tabIcon != null)
                {
                    var iconRect = (RectTransform)tabIcon.transform;
                    iconRect.anchoredPosition = new Vector2(iconRect.anchoredPosition.x, -26f);
                }
            }
            var instructions = (RectTransform)rail.Find("Instructions");
            if (instructions != null) instructions.anchoredPosition = new Vector2(instructions.anchoredPosition.x, -90f - 108f * 3 - 92f - 14f);

            Transform viewport = root.transform.Find("Visuals/BoardWell/Viewport");
            Transform builderBoard = viewport.Find("BuilderBoard");
            Transform fishingBoard = viewport.Find("FishingBoard");
            if (fishingBoard == null)
            {
                fishingBoard = UnityEngine.Object.Instantiate(builderBoard.gameObject, viewport).transform;
                fishingBoard.name = "FishingBoard";
                for (int i = fishingBoard.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(fishingBoard.GetChild(i).gameObject);
            }
            fishingBoard.gameObject.SetActive(false);

            var ui = root.GetComponent<UpgradeUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("fishingButton").objectReferenceValue = fishing.GetComponent<Button>();
            so.FindProperty("fishingBoard").objectReferenceValue = fishingBoard.gameObject;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, UpgradePrefab);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // ------------------------------------------------------------------ review

    private const string Clips = "Assets/Kevin Iglesias/Human Animations/Animations/Female/";

    /// <summary>
    /// Renders the fishing poses with the rod in the fist (throw, wait, fight, reel) and a catch held up (carry idle)
    /// to <c>_Screenshots-and-previews-to-delete/animations/fishing_poses.png</c>, to check the grip offsets.
    /// </summary>
    [MenuItem("Tower of Babel/Fishing/Render pose preview")]
    public static string RenderPosePreview() => RenderPosePreview(Vector3.zero, 35f, FishSpecies.AuroraKoi, 1f);

    public static string RenderPosePreview(Vector3 gripEuler, float yaw, FishSpecies species, float sizeFactor)
    {
        EnsureEditMode();
        string[] clips =
        {
            Clips + "Work/Fishing/HumanF@FishingThrow01.fbx", Clips + "Work/Fishing/HumanF@Fishing01 - Loop.fbx",
            Clips + "Work/Fishing/HumanF@FishingFighting01.fbx", Clips + "Work/Fishing/HumanF@FishingPullOut02 - Loop.fbx",
            Clips + "Work/Carry/HumanF@Carry01_Idle01.fbx",
        };
        var assets = AssetDatabase.LoadAssetAtPath<FishingAssets>(AssetsPath) ?? CreateAssets();
        GameObject rod = null, fish = null;
        try
        {
            return AnimationPreviewSheet.Render("fishing_poses", clips, 5, yaw, poseExtras: (character, row) =>
            {
                var animator = character.GetComponent<Animator>();
                if (rod == null)
                {
                    rod = UnityEngine.Object.Instantiate(assets.Rod, character.transform);
                    fish = UnityEngine.Object.Instantiate(assets.FishModel(species), character.transform);
                }
                bool holding = row == clips.Length - 1;
                rod.SetActive(!holding);
                fish.SetActive(holding);
                if (!holding) FishingPresenter.PoseRod(animator, character.transform, rod.transform, gripEuler);
                else
                {
                    float length = FishingPresenter.DisplayLength(new FishCatch(species, sizeFactor));
                    FishingPresenter.HoldPose(animator, character.transform, new[] { length }, 1, 0, out Vector3 p, out Quaternion r);
                    fish.transform.SetPositionAndRotation(p, r);
                    float model = fish.GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh.bounds.size.z;
                    fish.transform.localScale = Vector3.one * (length / model / character.transform.lossyScale.x);
                }
            });
        }
        finally
        {
            if (rod != null) UnityEngine.Object.DestroyImmediate(rod);
            if (fish != null) UnityEngine.Object.DestroyImmediate(fish);
        }
    }
}
