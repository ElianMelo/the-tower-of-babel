using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TowerOfBabel.Buildings;
using TowerOfBabel.Fishing;
using TowerOfBabel.Networking.Statistics;
using TowerOfBabel.Networking.Statues;
using TowerOfBabel.Resources;
using TowerOfBabel.Statues;
using TowerOfBabel.Upgrades;
using TowerOfBabel.World.Chunks;
using TowerOfBabel.World.Tower;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Installs the second floor's statue gallery and the progression that goes with this update: the four statue
/// prefabs (a concrete block whose eleven stage meshes are the far LODs of the carving), their placement in the
/// cached tower, the statue and statistics network services, the fish resource with the aquaria's late fish cost,
/// and the General and Sculpting upgrade boards.
/// </summary>
public static class StatueAuthoring
{
    public const string TowerScene = "Assets/_Project/Scenes/Tower.unity";
    public const string ModelFolder = "Assets/_Project/Models/Statues";
    public const string MeshPath = ModelFolder + "/Statue_Meshes.asset";
    public const string PalettePath = ModelFolder + "/Statue_Palette.png";
    public const string MaterialPath = ModelFolder + "/Statue_Stone.mat";
    public const string PrefabFolder = "Assets/_Project/Prefabs/Buildings";
    public const string FishDefinitionPath = "Assets/_Project/Resources/Definitions/Fish.asset";
    public const string DefinitionsPath = "Assets/_Project/Resources/Definitions/ResourceDefinitions.asset";
    public const string UpgradeTreePath = "Assets/_Project/Resources/UpgradeTreeConfig.asset";
    private const string OutlineSettingsPath = "Assets/_Project/Scripts/Buildings/OutlineSettings.asset";

    /// <summary>The aquaria take fish (points) from stage 5: each of the last five steps costs this many.</summary>
    public const byte FishTankFishFromStage = 5;
    public const int FishTankFishPerStage = 100;

    public static string PrefabPath(StatueDesign design) => $"{PrefabFolder}/Interior_Statue_{design}.prefab";

    [MenuItem("Tower of Babel/Interior/Apply second-floor statues and progression")]
    public static object Apply()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (Application.dataPath.Replace('\\', '/') != "D:/PersonalProjects/the-tower-of-babel/Assets" || EditorApplication.isPlayingOrWillChangePlaymode ||
            scene.path != TowerScene)
            throw new InvalidOperationException("Open this project's Tower scene in Edit Mode.");

        var fish = InstallFishResource();
        int tanks = ApplyFishTankLateCost();
        var boards = InstallUpgradeBoards();
        var prefabs = BuildPrefabs();

        var chunks = UnityEngine.Object.FindObjectsByType<ChunkManager>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single(m => m.gameObject.scene == scene);
        var generator = UnityEngine.Object.FindFirstObjectByType<TowerGenerator>();
        generator.interiorStatueObjects = prefabs.ToArray();
        for (int i = 0; i < prefabs.Count; i++) chunks.AssetPrefabs.SetPrefab(TowerAssetTypeExtensions.StatueTypes[i], prefabs[i]);
        EditorUtility.SetDirty(generator); EditorUtility.SetDirty(chunks);
        var existing = chunks.CachedChunks.SelectMany(c => c.Assets).Where(a => !a.AssetType.IsStatue()).ToList();
        var statues = generator.BuildInteriorStatues(existing);
        chunks.ReplaceCachedAssets(type => type.IsStatue(), statues);

        InstallServices(scene);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        return new
        {
            fish = fish != null,
            tanks,
            boards,
            prefabs = prefabs.Select(p => p.name).ToArray(),
            statues = statues.Count,
            floors = statues.Select(s => chunks.WorldToChunk(s.Position).FloorIndex).Distinct().ToArray(),
            cachedStatues = chunks.CachedChunks.Sum(c => c.Assets.Count(a => a.AssetType.IsStatue())),
        };
    }

    // ------------------------------------------------------------------ statues

    public static Material StoneMaterial()
    {
        Directory.CreateDirectory(ModelFolder);
        if (!File.Exists(PalettePath))
        {
            // Two texels: rough concrete (u = 0) and the polished pearl marble of the finished statue (u = 1).
            var texture = new Texture2D(2, 1, TextureFormat.RGBA32, false);
            texture.SetPixels(new[] { StatueMesher.Concrete, StatueMesher.Marble });
            texture.Apply();
            File.WriteAllBytes(PalettePath, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(PalettePath);
        }
        if (AssetImporter.GetAtPath(PalettePath) is TextureImporter importer &&
            (importer.filterMode != FilterMode.Point || importer.wrapMode != TextureWrapMode.Clamp || importer.mipmapEnabled))
        {
            importer.filterMode = FilterMode.Point; importer.wrapMode = TextureWrapMode.Clamp; importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Statue_Stone" };
            AssetDatabase.CreateAsset(material, MaterialPath);
        }
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(PalettePath));
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Smoothness", .55f); material.SetFloat("_Metallic", 0f);
        material.shaderKeywords = Array.Empty<string>();
        EditorUtility.SetDirty(material);
        return material;
    }

    public static List<GameObject> BuildPrefabs()
    {
        var material = StoneMaterial();
        var meshes = new FishTankAuthoring.MeshStore(MeshPath);
        var result = new List<GameObject>();
        Directory.CreateDirectory(PrefabFolder);
        foreach (TowerAssetType type in TowerAssetTypeExtensions.StatueTypes)
        {
            StatueDesign design = type.StatueDesign();
            var stages = new Mesh[Building.StageCount];
            for (byte stage = 0; stage < stages.Length; stage++)
                stages[stage] = meshes.Save($"Statue_{design}_Stage{stage:00}", StatueMesher.BuildStage(design, stage));

            var root = new GameObject($"Interior_Statue_{design}", typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                var filter = root.GetComponent<MeshFilter>(); filter.sharedMesh = stages[0];
                var renderer = root.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.On; renderer.lightProbeUsage = LightProbeUsage.Off;
                var box = root.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, StatueGrid.BlockSize.y * .5f, 0f);
                box.size = StatueGrid.BlockSize;
                root.AddComponent<TowerAsset>().SetAssetType(type);

                var outline = root.AddComponent<TowerOfBabel.Outline>();
                var outlineData = new SerializedObject(outline);
                outlineData.FindProperty("settings").objectReferenceValue = AssetDatabase.LoadMainAssetAtPath(OutlineSettingsPath);
                outlineData.ApplyModifiedPropertiesWithoutUndo();

                var buildingComponent = root.AddComponent<Building>();
                var building = new SerializedObject(buildingComponent);
                // Statues are carved, not built: the chisel takes no material.
                building.FindProperty("resourceType").intValue = (int)ResourceType.Stone;
                building.FindProperty("resourceCostPerStage").intValue = 1;
                building.FindProperty("interactionDuration").floatValue = Statue.BaseChiselDuration;
                building.FindProperty("shakeStrength").floatValue = .006f;
                building.FindProperty("meshFilter").objectReferenceValue = filter;
                building.FindProperty("outline").objectReferenceValue = outline;
                var stageMeshes = building.FindProperty("stageMeshes");
                stageMeshes.arraySize = stages.Length;
                for (int i = 0; i < stages.Length; i++) stageMeshes.GetArrayElementAtIndex(i).objectReferenceValue = stages[i];
                building.ApplyModifiedPropertiesWithoutUndo();
                root.AddComponent<Statue>().Configure(design, buildingComponent, filter);
                result.Add(PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(design)));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        meshes.Prune();
        AssetDatabase.SaveAssets();
        return result;
    }

    public static void InstallServices(UnityEngine.SceneManagement.Scene scene)
    {
        GameObject authority = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
            .Select(t => t.gameObject).FirstOrDefault(g => g.name == "ResourceAuthority")
            ?? throw new InvalidOperationException("Tower.unity has no ResourceAuthority object.");
        if (authority.GetComponent<NetworkStatueService>() == null) authority.AddComponent<NetworkStatueService>();
        if (authority.GetComponent<NetworkStatisticsService>() == null) authority.AddComponent<NetworkStatisticsService>();
    }

    // ------------------------------------------------------------------ fish resource and the aquaria

    public static ResourceDefinition InstallFishResource()
    {
        var definition = AssetDatabase.LoadAssetAtPath<ResourceDefinition>(FishDefinitionPath);
        if (definition == null)
        {
            definition = ScriptableObject.CreateInstance<ResourceDefinition>();
            AssetDatabase.CreateAsset(definition, FishDefinitionPath);
        }
        var fishing = AssetDatabase.LoadAssetAtPath<FishingAssets>(FishingAuthoring.AssetsPath);
        var so = new SerializedObject(definition);
        so.FindProperty("resourceId").stringValue = "fish";
        so.FindProperty("resourceType").intValue = (int)ResourceType.Fish;
        so.FindProperty("displayName").stringValue = "Fish";
        so.FindProperty("icon").objectReferenceValue = fishing != null ? fishing.Icon : null;
        so.FindProperty("amountGathered").intValue = 1;
        so.ApplyModifiedPropertiesWithoutUndo();

        var collection = AssetDatabase.LoadAssetAtPath<ResourceDefinitionCollection>(DefinitionsPath);
        var list = new SerializedObject(collection);
        var items = list.FindProperty("definitions");
        bool present = false;
        for (int i = 0; i < items.arraySize; i++) present |= items.GetArrayElementAtIndex(i).objectReferenceValue == definition;
        if (!present)
        {
            items.arraySize++;
            items.GetArrayElementAtIndex(items.arraySize - 1).objectReferenceValue = definition;
            list.ApplyModifiedPropertiesWithoutUndo();
        }
        EditorUtility.SetDirty(definition); EditorUtility.SetDirty(collection);
        return definition;
    }

    /// <summary>Sets the aquaria's last five stages (stocking the tank) to cost fish points.</summary>
    public static int ApplyFishTankLateCost()
    {
        int patched = 0;
        foreach (TowerAssetType type in TowerAssetTypeExtensions.FishTankTypes)
        {
            string path = FishTankAuthoring.PrefabPath(type);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) continue;
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var building = root.GetComponent<Building>();
                if (building == null) continue;
                ConfigureFishTankLateCost(building);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                patched++;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        return patched;
    }

    public static void ConfigureFishTankLateCost(Building building)
    {
        var so = new SerializedObject(building);
        so.FindProperty("lateCostFromStage").intValue = FishTankFishFromStage;
        so.FindProperty("lateResourceType").intValue = (int)ResourceType.Fish;
        so.FindProperty("lateCostPerStage").intValue = FishTankFishPerStage;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ------------------------------------------------------------------ upgrade boards

    public static string[] InstallUpgradeBoards()
    {
        var config = AssetDatabase.LoadAssetAtPath<UpgradeTreeConfig>(UpgradeTreePath)
                     ?? throw new InvalidOperationException("Missing " + UpgradeTreePath);
        var boards = config.Boards.Where(b => b != null && b.Job != UpgradeJob.General && b.Job != UpgradeJob.Sculpt && b.Job != UpgradeJob.Fish).ToList();
        boards.Add(FishingAuthoring.BuildFishBoard());
        boards.Add(BuildGeneralBoard());
        boards.Add(BuildSculptBoard());
        config.ReplaceBoards(boards);
        EditorUtility.SetDirty(config);
        AssetDatabase.SaveAssets();
        return boards.Select(b => b.Job.ToString()).ToArray();
    }

    /// <summary>The General board: move speed and bag capacity alternate, stronger further out, plus a big bag capstone.</summary>
    public static UpgradeBoardData BuildGeneralBoard() => BuildBoard(UpgradeJob.General, "general",
        (row, column) => (row + column) % 2 == 0 ? UpgradeEffectType.MoveSpeed : UpgradeEffectType.InventoryCapacity,
        GeneralValue, UpgradeEffectType.InventoryCapacity, 25f);

    /// <summary>The Sculpting board: chisel chunk size and chisel speed alternate; the capstone widens the chisel a lot.</summary>
    public static UpgradeBoardData BuildSculptBoard() => BuildBoard(UpgradeJob.Sculpt, "sculpt",
        (row, column) => (row + column) % 2 == 0 ? UpgradeEffectType.ChiselChunkSize : UpgradeEffectType.ChiselSpeed,
        SculptValue, UpgradeEffectType.ChiselChunkSize, .5f);

    public static float GeneralValue(UpgradeEffectType effect, int ring) => effect == UpgradeEffectType.MoveSpeed
        ? .006f + .003f * ring
        : 2f + ring;

    public static float SculptValue(UpgradeEffectType effect, int ring) => effect == UpgradeEffectType.ChiselChunkSize
        ? .06f + .03f * ring
        : .015f + .008f * ring;

    private static UpgradeBoardData BuildBoard(UpgradeJob job, string prefix, Func<int, int, UpgradeEffectType> effectAt,
        Func<UpgradeEffectType, int, float> valueOf, UpgradeEffectType capstone, float capstoneValue)
    {
        var upgrades = new List<UpgradeData>();
        for (int row = 0; row < UpgradeTreeConfig.GridSize; row++)
        for (int column = 0; column < UpgradeTreeConfig.GridSize; column++)
        {
            int ring = Mathf.Max(Mathf.Abs(row - UpgradeTreeConfig.CenterCoordinate), Mathf.Abs(column - UpgradeTreeConfig.CenterCoordinate));
            UpgradeEffectType effect = effectAt(row, column);
            float value = valueOf(effect, ring);
            upgrades.Add(new UpgradeData($"{prefix}_{row}_{column}", Label(effect, value), row, column, effect, value));
        }
        upgrades.Add(new UpgradeData($"{prefix}_50", "Level 50\n\n" + Label(capstone, capstoneValue).Replace('\n', ' '),
            UpgradeTreeConfig.LevelFiftyPrerequisiteRow, UpgradeTreeConfig.LevelFiftyPrerequisiteColumn, capstone, capstoneValue, true));
        return new UpgradeBoardData(job, upgrades);
    }

    public static string Label(UpgradeEffectType effect, float value) =>
        TowerOfBabel.Interface.UpgradeTooltip.EffectName(effect) + "\n" + TowerOfBabel.Interface.UpgradeTooltip.FormatAmount(effect, value);
}
