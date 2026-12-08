using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TowerOfBabel.Buildings;
using TowerOfBabel.World.Chunks;
using TowerOfBabel.World.Tower;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds the six floor-to-ceiling interior aquaria from Tools/BuildingAero/build_fish_tank.py's FBX files: per shape
/// the near and far stage meshes on one palette-textured material, the glass and water, the animated kelp forest
/// (<see cref="FishTankKelp"/>), the far see-through water layer, the stocked fish, the Interior_FishTank_{Shape}
/// prefab; then writes the first floor's aquarium garden into the Tower scene.
/// Steps 1-5 build the tank (plinth and feed pipe, frame and crown, aquascape, gaskets with the glass, fittings with
/// the water); steps 6-10 add the fish.
/// </summary>
public static class FishTankAuthoring
{
    public const string ModelFolder = "Assets/_Project/Models/Interior";
    public const string FishModelPath = ModelFolder + "/FishTankFish.fbx";
    /// <summary>Fish and bubble meshes, shared by every shape.</summary>
    public const string MeshPath = ModelFolder + "/FishTank_Meshes.asset";

    /// <summary>One mesh store per shape keeps each file small enough for the repository host.</summary>
    public static string ShapeMeshPath(TowerAssetType type) => $"{ModelFolder}/FishTank_{ShapeName(type)}_Meshes.asset";
    public const string PalettePath = ModelFolder + "/FishTank_Palette.png";
    public const string BodyMaterialPath = ModelFolder + "/FishTank_Body.mat";
    public const string GlassMaterialPath = ModelFolder + "/FishTank_Glass.mat";
    public const string WaterMaterialPath = ModelFolder + "/FishTank_Water.mat";
    public const string BubbleMaterialPath = ModelFolder + "/FishTank_Bubble.mat";
    public const string KelpMaterialPath = ModelFolder + "/FishTank_Kelp.mat";
    /// <summary>The far water of one shape: each carries its own baked image of its kelp and fish.</summary>
    public static string FarWaterMaterialPath(TowerAssetType type) => $"{ModelFolder}/FishTank_{ShapeName(type)}_FarWater.mat";
    public static string FarImpostorPath(TowerAssetType type) => $"{ModelFolder}/FishTank_{ShapeName(type)}_FarImpostor.png";
    private const string SharedFarWaterPath = ModelFolder + "/FishTank_FarWater.mat";
    public const string KelpShader = "TowerOfBabel/Interior/Aquarium Kelp";
    public const string FarWaterShader = "TowerOfBabel/Interior/Aquarium Far Water";
    private const string CausticPath = "Assets/_Project/Environment/Lighting/Caustics/CrestCaustics.png";
    public const string PrefabFolder = "Assets/_Project/Prefabs/Buildings";
    private const string GlassTemplatePath = "Assets/_Project/Models/Resources/Materials/Workshop_ClearGlass.mat";
    private const string OutlineSettingsPath = "Assets/_Project/Scripts/Buildings/OutlineSettings.asset";
    private static readonly string[] LegacyPaths =
        { ModelFolder + "/FishTank.fbx", PrefabFolder + "/Interior_FishTank.prefab" };
    public const int GlassPerStage = 1;
    public const int StructureSteps = 5;

    // Shared with build_fish_tank.py.
    public const float Ceiling = 5.74f, WaterTop = 4.82f, GlassBottom = .72f;
    public static readonly float[] GlobeCenters = { 1.52f, 3f, 4.48f };
    public const float GlobeRadius = .78f;

    public static string ShapeName(TowerAssetType type) => type.ToString().Substring("FishTank".Length);
    public static string TankModelPath(TowerAssetType type) => $"{ModelFolder}/FishTank_{ShapeName(type)}.fbx";
    public static string PrefabPath(TowerAssetType type) => $"{PrefabFolder}/Interior_FishTank_{ShapeName(type)}.prefab";

    /// <summary>
    /// Palette swatches (sRGB albedo). The body material is plain, keyword-free URP Lit so the tanks also draw through
    /// the far tower's GPU-culled path, which reads only the base map: chrome is a pale silver and the lamp glow a
    /// bright aqua rather than real metal and emission. Tank_WaterCore paints the far water shell (drawn see-through).
    /// </summary>
    public static readonly (string name, Color color)[] Swatches =
    {
        ("Tank_Pearl", new Color(.93f, .97f, 1f)), ("Tank_Azure", new Color(.04f, .42f, .88f)),
        ("Tank_Chrome", new Color(.78f, .85f, .92f)), ("Tank_Sand", new Color(.95f, .9f, .77f)),
        ("Tank_Pebble", new Color(.95f, .98f, 1f)), ("Tank_AquaPebble", new Color(.42f, .88f, .9f)),
        ("Tank_Plant", new Color(.16f, .66f, .34f)), ("Tank_PlantLight", new Color(.52f, .9f, .36f)),
        ("Tank_Coral", new Color(1f, .5f, .66f)), ("Tank_CoralViolet", new Color(.66f, .48f, .98f)),
        ("Tank_Glow", new Color(.75f, 1f, 1f)), ("Tank_Blueprint", new Color(.6f, .88f, 1f)),
        ("Fish_Orange", new Color(1f, .45f, .08f)), ("Fish_White", new Color(.98f, .98f, 1f)),
        ("Fish_Neon", new Color(.08f, .38f, 1f)), ("Fish_Cyan", new Color(.32f, .97f, 1f)),
        ("Fish_Yellow", new Color(1f, .85f, .14f)), ("Fish_Lime", new Color(.6f, .95f, .25f)),
        ("Fish_Violet", new Color(.6f, .38f, .98f)), ("Fish_Pink", new Color(1f, .6f, .78f)),
        ("Fish_Eye", new Color(.03f, .03f, .05f)),
        ("Tank_PearlScuff", new Color(.78f, .83f, .87f)), ("Tank_Stone", new Color(.66f, .75f, .83f)),
        ("Tank_Kelp", new Color(.1f, .56f, .4f)), ("Tank_KelpLight", new Color(.46f, .86f, .34f)),
        ("Tank_Bladder", new Color(.9f, .82f, .36f)), ("Tank_Limescale", new Color(.96f, .98f, .97f)),
        ("Tank_WaterCore", new Color(.36f, .8f, .94f)),
    };
    private const int SwatchSize = 8;

    /// <summary>Which species school each fish step releases: (species, count). Steps 6-10 in order.</summary>
    public static readonly (int species, int count)[] Schools = { (0, 5), (1, 7), (2, 3), (3, 5), (4, 1) };

    /// <summary>
    /// How many pods of every school a shape holds. The long arc walls are split into bays along their length,
    /// one pod per bay, so a 20 m wall of water is as lively as a column.
    /// </summary>
    public static int FishPods(TowerAssetType type) => type switch
    {
        TowerAssetType.FishTankArcInner => 2,
        TowerAssetType.FishTankArcOuter => 3,
        _ => 1,
    };

    /// <summary>Fish a finished tank of this shape holds.</summary>
    public static int FishCount(TowerAssetType type) => FishPods(type) * Schools.Sum(s => s.count);

    [MenuItem("Tower of Babel/Interior/Apply first-floor aquaria")]
    public static object Apply()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (Application.dataPath.Replace('\\', '/') != "D:/PersonalProjects/the-tower-of-babel/Assets" || EditorApplication.isPlayingOrWillChangePlaymode ||
            scene.path != "Assets/_Project/Scenes/Tower.unity" || scene.isDirty)
            throw new InvalidOperationException("Open this project's saved Tower scene in Edit Mode.");
        var prefabs = BuildPrefabs();
        var chunks = UnityEngine.Object.FindObjectsByType<ChunkManager>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single(m => m.gameObject.scene == scene);
        var generator = UnityEngine.Object.FindFirstObjectByType<TowerGenerator>();
        generator.interiorFishTankObjects = TowerAssetTypeExtensions.FishTankTypes.Select(t => prefabs[t]).ToArray();
        foreach (var type in TowerAssetTypeExtensions.FishTankTypes) chunks.AssetPrefabs.SetPrefab(type, prefabs[type]);
        EditorUtility.SetDirty(generator); EditorUtility.SetDirty(chunks);
        var tanks = generator.BuildInteriorFishTanks();
        chunks.ReplaceCachedAssets(type => type.IsFishTank(), tanks);
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        foreach (var legacy in LegacyPaths)
            if (AssetDatabase.LoadMainAssetAtPath(legacy) != null) AssetDatabase.DeleteAsset(legacy);
        return new
        {
            tanks = tanks.Count,
            byShape = tanks.GroupBy(t => t.AssetType).ToDictionary(g => g.Key.ToString(), g => g.Count()),
            floors = tanks.Select(t => chunks.WorldToChunk(t.Position).FloorIndex).Distinct().ToArray(),
            cachedTanks = chunks.CachedChunks.Sum(c => c.Assets.Count(a => a.AssetType.IsFishTank())),
            cachedAssets = chunks.CachedAssetCount
        };
    }

    /// <summary>Everything the six shapes share, built once.</summary>
    private sealed class Shared
    {
        public Material Body, Glass, Water, Bubble, Kelp;
        public Mesh BubbleMesh;
        public List<(Mesh body, Mesh tail, Vector3 hinge)> Species = new();
        public MeshStore Meshes;
    }

    public static Dictionary<TowerAssetType, GameObject> BuildPrefabs()
    {
        // The single-tank store from the first version is replaced wholesale.
        if (AssetDatabase.LoadAllAssetsAtPath(MeshPath).OfType<Mesh>().Any(m => m.name == "FishTank_Stage00")) AssetDatabase.DeleteAsset(MeshPath);
        ConfigureImporter(FishModelPath);
        // The first far water was one material for every shape; each shape now bakes its own.
        if (AssetDatabase.LoadAssetAtPath<Material>(SharedFarWaterPath) != null) AssetDatabase.DeleteAsset(SharedFarWaterPath);
        foreach (var type in TowerAssetTypeExtensions.FishTankTypes) ConfigureImporter(TankModelPath(type));
        BuildPalette();
        var shared = new Shared
        {
            Body = BodyMaterial(),
            Glass = TransparentMaterial(GlassMaterialPath, new Color(.88f, .96f, 1f, .12f), .97f, 3005, Color.black),
            Water = TransparentMaterial(WaterMaterialPath, new Color(.3f, .82f, .96f, .3f), .94f, 2995, new Color(.015f, .07f, .09f)),
            Bubble = TransparentMaterial(BubbleMaterialPath, new Color(.95f, 1f, 1f, .38f), .98f, 3000, new Color(.04f, .06f, .07f)),
            Kelp = KelpMaterial(),
            Meshes = new MeshStore(MeshPath)
        };
        var fishParts = ReadParts(FishModelPath);
        shared.BubbleMesh = shared.Meshes.Save("Bubble", Combine(fishParts.Where(p => p.Name == "Bubble")));
        for (int k = 0; ; k++)
        {
            var bodyPart = fishParts.FirstOrDefault(p => p.Name == $"Fish{k}_Body");
            var tailPart = fishParts.FirstOrDefault(p => p.Name == $"Fish{k}_Tail");
            if (bodyPart == null || tailPart == null) break;
            var (bodyMesh, tailMesh, hinge) = OrientFish(bodyPart, tailPart);
            shared.Species.Add((shared.Meshes.Save($"Fish{k}_Body", bodyMesh), shared.Meshes.Save($"Fish{k}_Tail", tailMesh), hinge));
        }
        if (shared.Species.Count < Schools.Max(s => s.species) + 1) throw new InvalidOperationException("FishTankFish.fbx is missing a species.");
        var result = new Dictionary<TowerAssetType, GameObject>();
        foreach (var type in TowerAssetTypeExtensions.FishTankTypes) result[type] = BuildPrefab(type, shared);
        shared.Meshes.Prune();
        AssetDatabase.SaveAssets();
        return result;
    }

    private static GameObject BuildPrefab(TowerAssetType type, Shared shared)
    {
        string shape = ShapeName(type);
        var parts = ReadParts(TankModelPath(type), out Vector3 airstone);
        var meshes = new MeshStore(ShapeMeshPath(type));
        var near = new Mesh[Building.StageCount];
        var far = new Mesh[Building.StageCount];
        var water = parts.Single(p => p.Name == "Water");
        var core = parts.Single(p => p.Name == "WaterCore");
        for (int stage = 0; stage < near.Length; stage++)
        {
            int step = Mathf.Min(stage, StructureSteps);
            // Steps 6-10 only add fish, so they share the finished tank meshes.
            if (stage > StructureSteps) { near[stage] = near[StructureSteps]; far[stage] = far[StructureSteps]; continue; }
            var included = parts.Where(p => p.Stage >= 0 && (stage == 0 ? p.Stage == 0 : p.Stage >= 1 && p.Stage <= step)).ToList();
            near[stage] = meshes.Save($"{shape}_Near{stage:00}", Combine(included));
            // Far away the finished tank keeps its frame and sand bed; the far water layer stands in for the glass,
            // the water and everything growing and swimming in it.
            far[stage] = stage < StructureSteps ? near[stage]
                : meshes.Save($"{shape}_Far{stage:00}", Combine(included.Select(p => p.Name == "Aquascape" ? OnlySwatch(p, "Tank_Sand") : p)));
        }
        var glassMesh = meshes.Save($"{shape}_Glass", Combine(parts.Where(p => p.Name == "Glass")));
        var waterMesh = meshes.Save($"{shape}_Water", Combine(new[] { water }));
        float waterTop = type == TowerAssetType.FishTankBubbleStack ? water.Vertices.Max(v => v.y) : WaterTop;
        var plants = FishTankKelp.ReadAnchors(parts.SingleOrDefault(p => p.Name == "KelpAnchors"));
        var farWaterMesh = meshes.SaveRaw($"{shape}_FarWater", FarWaterMesh(core, waterTop));
        var farWater = FarWaterMaterial(type);
        // The rocks, coral and ornaments of the aquascape: baked into the far image with the kelp and fish.
        var aquascape = parts.SingleOrDefault(p => p.Name == "Aquascape");
        var decor = aquascape != null ? Combine(new[] { ExceptSwatch(aquascape, "Tank_Sand") }) : null;
        var kelpMesh = meshes.SaveKelp($"{shape}_Kelp", FishTankKelp.Grow(plants, new FishTankKelp.Walls(water), waterTop, (int)type));

        var root = new GameObject($"Interior_FishTank_{shape}", typeof(MeshFilter), typeof(MeshRenderer));
        try
        {
            var filter = root.GetComponent<MeshFilter>(); filter.sharedMesh = near[0];
            var renderer = root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = shared.Body; renderer.shadowCastingMode = ShadowCastingMode.On; renderer.lightProbeUsage = LightProbeUsage.Off;
            var bounds = near[StructureSteps].bounds;
            var hull = parts.SingleOrDefault(p => p.Name == "Collider");
            if (hull != null)
            {
                // Curved arc walls: a convex box would block the walkway inside the curve, so collide with the hull itself.
                var meshCollider = root.AddComponent<MeshCollider>();
                meshCollider.sharedMesh = meshes.Save($"{shape}_Collider", Combine(new[] { hull }));
            }
            else if (type is TowerAssetType.FishTankColumn or TowerAssetType.FishTankBubbleStack or TowerAssetType.FishTankHex)
            {
                var capsule = root.AddComponent<CapsuleCollider>();
                capsule.direction = 1; capsule.center = new Vector3(0, Ceiling / 2, 0); capsule.height = Ceiling;
                capsule.radius = Mathf.Min(bounds.extents.x, bounds.extents.z) + .02f;
            }
            else
            {
                var box = root.AddComponent<BoxCollider>();
                box.center = new Vector3(bounds.center.x, Ceiling / 2, bounds.center.z); box.size = new Vector3(bounds.size.x + .04f, Ceiling, bounds.size.z + .04f);
            }
            root.AddComponent<TowerAsset>().SetAssetType(type);

            Renderer Child(string name, Mesh mesh, Material material, Transform parent)
            {
                var go = new GameObject(name); go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
                r.shadowCastingMode = ShadowCastingMode.Off; r.lightProbeUsage = LightProbeUsage.BlendProbes;
                return r;
            }
            var waterRenderer = Child("Water", waterMesh, shared.Water, root.transform);
            var glass = Child("Glass", glassMesh, shared.Glass, root.transform);
            var kelp = Child("Kelp", kelpMesh, shared.Kelp, root.transform);
            kelp.shadowCastingMode = ShadowCastingMode.On;
            root.AddComponent<FarRenderLayer>().Configure(farWaterMesh, farWater, FishTank.WaterStage);
            float top = type == TowerAssetType.FishTankBubbleStack ? GlobeCenters[2] + GlobeRadius - .1f : WaterTop;
            var bubbles = BuildBubbles(root.transform, shared.BubbleMesh, shared.Bubble, airstone, top);

            var school = new GameObject("Fish").transform; school.SetParent(root.transform, false);
            var stock = StockFish(type, water, school, shared, (name, mesh, parent) => Child(name, mesh, shared.Body, parent).transform);
            var tank = root.AddComponent<FishTank>();
            tank.Configure(filter, near, glass, waterRenderer, kelp, bubbles, stock);

            var outline = root.AddComponent<TowerOfBabel.Outline>();
            var outlineData = new SerializedObject(outline);
            outlineData.FindProperty("settings").objectReferenceValue = AssetDatabase.LoadMainAssetAtPath(OutlineSettingsPath);
            outlineData.ApplyModifiedPropertiesWithoutUndo();
            var building = new SerializedObject(root.AddComponent<Building>());
            building.FindProperty("resourceType").intValue = (int)TowerOfBabel.Resources.ResourceType.Glass;
            building.FindProperty("resourceCostPerStage").intValue = GlassPerStage;
            building.FindProperty("interactionDuration").floatValue = 2.5f;
            building.FindProperty("shakeStrength").floatValue = .01f;
            building.FindProperty("meshFilter").objectReferenceValue = filter;
            building.FindProperty("outline").objectReferenceValue = outline;
            var stageMeshes = building.FindProperty("stageMeshes");
            stageMeshes.arraySize = far.Length;
            for (int i = 0; i < far.Length; i++) stageMeshes.GetArrayElementAtIndex(i).objectReferenceValue = far[i];
            building.ApplyModifiedPropertiesWithoutUndo();
            // Steps 6-10 stock the tank: they cost fish points instead of glass.
            StatueAuthoring.ConfigureFishTankLateCost((Building)building.targetObject);
            tank.ApplyStage(0);
            meshes.Prune();
            Directory.CreateDirectory(PrefabFolder);
            var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(type));
            FishTankImpostor.Bake(saved, decor, farWater, FarImpostorPath(type), waterTop, GlassBottom);
            return saved;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            if (decor != null) UnityEngine.Object.DestroyImmediate(decor);
        }
    }

    /// <summary>
    /// The swim volume of a shape, read from its water: round tanks swim circles, long tanks swim ellipses (curved
    /// to follow an arc tank), and the bubble stack gives each globe its own schools.
    /// </summary>
    private static FishTank.Fish[] StockFish(TowerAssetType type, Part water, Transform school, Shared shared,
        Func<string, Mesh, Transform, Transform> spawn)
    {
        var b = new Bounds(water.Vertices[0], Vector3.zero);
        foreach (var v in water.Vertices) b.Encapsulate(v);
        // Curvature of an arc tank: how far the water's ends sit from its middle, over the half length squared.
        float bend = 0, halfDepth = b.extents.z;
        if (type is TowerAssetType.FishTankArcInner or TowerAssetType.FishTankArcOuter)
        {
            // The centre line of the water, between its front and back glass, away from the rounded (and tilted) ends.
            float CentreZ(float x, out float depth)
            {
                var slice = water.Vertices.Where(v => Mathf.Abs(v.x - x) < .3f).ToArray();
                depth = slice.Max(v => v.z) - slice.Min(v => v.z);
                return (slice.Max(v => v.z) + slice.Min(v => v.z)) / 2;
            }
            float reach = b.extents.x - 1.2f;
            float midZ = CentreZ(b.center.x, out float midDepth);
            float endZ = (CentreZ(b.center.x - reach, out _) + CentreZ(b.center.x + reach, out _)) / 2;
            halfDepth = midDepth / 2;
            bend = (endZ - midZ) / (reach * reach);
            b.center = new Vector3(b.center.x, b.center.y, midZ);
        }
        var stock = new List<FishTank.Fish>();
        var random = new System.Random(6061 + (int)type * 97);
        float R(float lo, float hi) => Mathf.Lerp(lo, hi, (float)random.NextDouble());
        float Jitter(float range) => ((float)random.NextDouble() * 2 - 1) * range;
        int pods = FishPods(type);
        float podLength = 2 * (b.extents.x - .2f) / pods;
        for (int s = 0; s < Schools.Length; s++)
        for (int pod = 0; pod < pods; pod++)
        {
            var (k, count) = Schools[s];
            byte step = (byte)(FishTank.FirstFishStage + s);
            float podX = b.center.x + (pod - (pods - 1) / 2f) * podLength;
            float direction = random.NextDouble() < .5 ? -1 : 1;
            float basePhase = (float)random.NextDouble() * Mathf.PI * 2;
            float speed = k switch { 1 => .42f, 4 => .16f, 2 => .22f, _ => .3f };
            // Each school keeps to a band of the water column; the bubble stack gives each globe its own schools.
            Vector3 center; Vector3 radii; float yJitter;
            switch (type)
            {
                case TowerAssetType.FishTankBubbleStack:
                {
                    float y = GlobeCenters[k == 4 ? 1 : s % 3];
                    float r = R(.26f, .38f);
                    center = new Vector3(0, y, 0); radii = new Vector3(r, .06f, r); yJitter = .1f;
                    break;
                }
                case TowerAssetType.FishTankColumn:
                case TowerAssetType.FishTankHex:
                {
                    float r = R(.38f, .62f) * Mathf.Min(b.extents.x, b.extents.z);
                    center = new Vector3(b.center.x, R(1.5f, WaterTop - .6f), b.center.z); radii = new Vector3(r, .12f, r); yJitter = .3f;
                    break;
                }
                default:
                    center = new Vector3(podX, R(1.5f, WaterTop - .6f), b.center.z);
                    radii = new Vector3(R(.5f, .78f) * podLength / 2, .12f, R(.3f, .5f) * halfDepth); yJitter = .3f;
                    break;
            }
            for (int i = 0; i < count; i++)
            {
                var fish = spawn($"Fish{k}_{pod * count + i}", shared.Species[k].body, school);
                var tail = spawn("Tail", shared.Species[k].tail, fish);
                tail.localPosition = shared.Species[k].hinge;
                stock.Add(new FishTank.Fish
                {
                    body = fish, tail = tail, stage = step, bend = bend,
                    center = center + new Vector3(Jitter(.08f), Jitter(yJitter), Jitter(.04f)),
                    radii = radii * (1 + Jitter(.08f)),
                    speed = direction * speed * (1 + Jitter(.12f)),
                    // A school swims close together, each fish a little behind the one before.
                    phase = basePhase + i * .22f + Jitter(.06f),
                    tailRate = k == 1 ? 3f : k == 4 ? 1.1f : 2f + Jitter(.3f)
                });
            }
        }
        return stock.ToArray();
    }

    private static ParticleSystem BuildBubbles(Transform parent, Mesh bubble, Material material, Vector3 airstone, float waterTop)
    {
        var go = new GameObject("Bubbles"); go.transform.SetParent(parent, false);
        go.transform.localPosition = airstone;
        go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        const float rise = .38f;
        // Lifetime stops each bubble at the water surface.
        float life = Mathf.Max(1f, (waterTop - airstone.y) / rise);
        main.duration = 4; main.loop = true; main.playOnAwake = true; main.maxParticles = Mathf.CeilToInt(life * 7);
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * .92f, life);
        main.startSpeed = new ParticleSystem.MinMaxCurve(rise * .9f, rise * 1.05f);
        main.startSize = new ParticleSystem.MinMaxCurve(.018f, .048f);
        main.simulationSpace = ParticleSystemSimulationSpace.Local; main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.gravityModifier = 0;
        var emission = ps.emission; emission.rateOverTime = new ParticleSystem.MinMaxCurve(5f);
        emission.SetBursts(new[] { new ParticleSystem.Burst(1.2f, 3, 3, 1, 2.6f) });
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 3; shape.radius = .025f;
        var noise = ps.noise; noise.enabled = true; noise.strength = .05f; noise.frequency = .6f; noise.scrollSpeed = .3f;
        var size = ps.sizeOverLifetime; size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .6f), new Keyframe(.9f, 1.15f), new Keyframe(1, 0)));
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = bubble; r.sharedMaterial = material;
        r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.alignment = ParticleSystemRenderSpace.View;
        return ps;
    }

    // ------------------------------------------------------------------ FBX parts
    public sealed class Part
    {
        public string Name; public int Stage = -1;
        public Vector3[] Vertices; public Vector3[] Normals; public int[] Triangles; public string[] TriangleMaterials;
    }

    internal static void ConfigureImporter(string path)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(path) ?? throw new InvalidOperationException($"Run build_fish_tank.py first: {path} is missing.");
        bool changed = !importer.bakeAxisConversion || importer.globalScale != 1 || !importer.useFileScale ||
                       importer.importNormals != ModelImporterNormals.Import || importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard ||
                       importer.importAnimation || importer.importBlendShapes || importer.meshCompression != ModelImporterMeshCompression.Off;
        if (!changed) return;
        importer.bakeAxisConversion = true; importer.globalScale = 1; importer.useFileScale = true;
        importer.importNormals = ModelImporterNormals.Import; importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        importer.importAnimation = false; importer.importBlendShapes = false; importer.meshCompression = ModelImporterMeshCompression.Off;
        importer.SaveAndReimport();
    }

    public static List<Part> ReadParts(string path) => ReadParts(path, out _);

    /// <summary>Every mesh in the model, in the model's space, with the material name of each triangle.</summary>
    public static List<Part> ReadParts(string path, out Vector3 airstone)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? throw new InvalidOperationException($"{path} is missing.");
        var parts = new List<Part>();
        foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = filter.sharedMesh; var renderer = filter.GetComponent<MeshRenderer>();
            if (mesh == null) continue;
            Matrix4x4 m = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var part = new Part { Name = filter.name };
            if (filter.name.Length > 2 && filter.name[0] == 'S' && filter.name[2] == '_' && char.IsDigit(filter.name[1]))
            { part.Stage = filter.name[1] - '0'; part.Name = filter.name.Substring(3); }
            part.Vertices = mesh.vertices.Select(v => m.MultiplyPoint3x4(v)).ToArray();
            var normalMatrix = m.inverse.transpose;
            part.Normals = mesh.normals.Select(n => normalMatrix.MultiplyVector(n).normalized).ToArray();
            var triangles = new List<int>(); var materials = new List<string>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                string material = renderer != null && s < renderer.sharedMaterials.Length && renderer.sharedMaterials[s] != null
                    ? renderer.sharedMaterials[s].name : "Tank_Pearl";
                var t = mesh.GetTriangles(s);
                triangles.AddRange(t);
                for (int i = 0; i < t.Length / 3; i++) materials.Add(material);
            }
            part.Triangles = triangles.ToArray(); part.TriangleMaterials = materials.ToArray();
            parts.Add(part);
        }
        // The airstone feeds the bubbles; it is the only azure piece of the aquascape.
        airstone = Vector3.up;
        var scape = parts.FirstOrDefault(p => p.Name == "Aquascape");
        if (scape != null)
        {
            var azure = new List<Vector3>();
            for (int t = 0; t < scape.TriangleMaterials.Length; t++)
                if (SwatchName(scape.TriangleMaterials[t]) == "Tank_Azure") azure.Add(scape.Vertices[scape.Triangles[t * 3]]);
            if (azure.Count > 0)
            {
                Vector3 sum = Vector3.zero; float top = float.MinValue;
                foreach (var v in azure) { sum += v; top = Mathf.Max(top, v.y); }
                airstone = new Vector3(sum.x / azure.Count, top, sum.z / azure.Count);
            }
        }
        return parts;
    }

    private static string SwatchName(string materialName)
    {
        string name = materialName.Replace(" (Instance)", "");
        int dot = name.IndexOf('.');
        return dot > 0 ? name.Substring(0, dot) : name;
    }

    public static int SwatchIndex(string materialName)
    {
        int index = Array.FindIndex(Swatches, s => s.name == SwatchName(materialName));
        return index >= 0 ? index : 0;
    }

    public static Vector2 SwatchUv(int index) => new((index + .5f) / Swatches.Length, .5f);

    /// <summary>The triangles of a part painted with one swatch (the aquascape's sand bed for the far mesh).</summary>
    public static Part OnlySwatch(Part part, string swatch) => FilterSwatch(part, swatch, true);

    /// <summary>The part without one palette swatch.</summary>
    public static Part ExceptSwatch(Part part, string swatch) => FilterSwatch(part, swatch, false);

    private static Part FilterSwatch(Part part, string swatch, bool keep)
    {
        var triangles = new List<int>(); var materials = new List<string>();
        for (int t = 0; t < part.TriangleMaterials.Length; t++)
        {
            if ((SwatchName(part.TriangleMaterials[t]) == swatch) != keep) continue;
            triangles.AddRange(new[] { part.Triangles[t * 3], part.Triangles[t * 3 + 1], part.Triangles[t * 3 + 2] });
            materials.Add(part.TriangleMaterials[t]);
        }
        return new Part { Name = part.Name, Stage = part.Stage, Vertices = part.Vertices, Normals = part.Normals,
            Triangles = triangles.ToArray(), TriangleMaterials = materials.ToArray() };
    }

    /// <summary>
    /// The far water shell: the WaterCore part. UV0.y carries the water line's height (FishTankFarWater.shader draws
    /// the meniscus and the air gap above it) and UV0.x how far a view ray may run through the water before it
    /// leaves the tank: the shell's narrower horizontal size, so the faked kelp never stands outside the glass.
    /// The kelp, fish and rocks themselves are a baked image on the shape's far water material (FishTankImpostor).
    /// </summary>
    public static Mesh FarWaterMesh(Part core, float waterTop)
    {
        var mesh = Combine(new[] { core });
        var size = mesh.bounds.size;
        float reach = Mathf.Min(size.x, size.z);
        mesh.SetUVs(0, Enumerable.Repeat(new Vector2(reach, waterTop), mesh.vertexCount).ToList());
        return mesh;
    }

    /// <summary>One mesh, one submesh: every triangle keeps flat-per-material UVs on its palette swatch.</summary>
    public static Mesh Combine(IEnumerable<Part> parts, Matrix4x4? transform = null)
    {
        var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var uvs = new List<Vector2>(); var triangles = new List<int>();
        Matrix4x4 m = transform ?? Matrix4x4.identity;
        foreach (var part in parts)
        {
            // Each triangle's vertices are re-emitted per material so a shared vertex can't straddle two swatches.
            var remap = new Dictionary<(int, int), int>();
            for (int t = 0; t < part.TriangleMaterials.Length; t++)
            {
                int swatch = SwatchIndex(part.TriangleMaterials[t]);
                for (int c = 0; c < 3; c++)
                {
                    int source = part.Triangles[t * 3 + c];
                    if (!remap.TryGetValue((source, swatch), out int index))
                    {
                        index = vertices.Count; remap.Add((source, swatch), index);
                        vertices.Add(m.MultiplyPoint3x4(part.Vertices[source]));
                        normals.Add(m.MultiplyVector(part.Normals.Length > source ? part.Normals[source] : Vector3.up).normalized);
                        uvs.Add(SwatchUv(swatch));
                    }
                    triangles.Add(index);
                }
            }
        }
        var mesh = new Mesh { indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        return mesh;
    }

    /// <summary>
    /// Turns a fish so its head faces +Z (the swim heading) with its centre at the origin, and pivots its tail where it
    /// meets the body. Returns the tail mesh relative to that hinge.
    /// </summary>
    public static (Mesh body, Mesh tail, Vector3 hinge) OrientFish(Part body, Part tail)
    {
        Vector3 Centroid(Part p) { var s = Vector3.zero; foreach (var v in p.Vertices) s += v; return s / Mathf.Max(1, p.Vertices.Length); }
        Vector3 bodyCenter = Centroid(body), tailCenter = Centroid(tail);
        Vector3 back = tailCenter - bodyCenter; back.y = 0;
        var turn = Quaternion.FromToRotation(-back.normalized, Vector3.forward);
        var toFish = Matrix4x4.TRS(Vector3.zero, turn, Vector3.one) * Matrix4x4.Translate(-bodyCenter);
        var bodyMesh = Combine(new[] { body }, toFish);
        float hingeZ = tail.Vertices.Max(v => toFish.MultiplyPoint3x4(v).z);
        var hinge = new Vector3(0, toFish.MultiplyPoint3x4(tailCenter).y, hingeZ);
        var tailMesh = Combine(new[] { tail }, Matrix4x4.Translate(-hinge) * toFish);
        return (bodyMesh, tailMesh, hinge);
    }

    // ------------------------------------------------------------------ palette and materials
    private static void BuildPalette()
    {
        int width = Swatches.Length * SwatchSize;
        var albedo = new Texture2D(width, SwatchSize, TextureFormat.RGBA32, false);
        for (int i = 0; i < Swatches.Length; i++)
            for (int x = 0; x < SwatchSize; x++)
                for (int y = 0; y < SwatchSize; y++)
                    albedo.SetPixel(i * SwatchSize + x, y, Swatches[i].color);
        SaveTexture(albedo, PalettePath, true);
    }

    private static void SaveTexture(Texture2D texture, string path, bool srgb)
    {
        File.WriteAllBytes(path, texture.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.sRGBTexture = srgb; importer.mipmapEnabled = false; importer.filterMode = FilterMode.Point;
        importer.wrapMode = TextureWrapMode.Clamp; importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.alphaIsTransparency = false; importer.npotScale = TextureImporterNPOTScale.None; importer.SaveAndReimport();
    }

    internal static Material BodyMaterial()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(BodyMaterialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "FishTank_Body" };
            AssetDatabase.CreateAsset(material, BodyMaterialPath);
        }
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(PalettePath));
        material.SetColor("_BaseColor", Color.white);
        // Glossy enamel everywhere; no maps or keywords, so the far Lit shader can stand in for it.
        material.SetTexture("_MetallicGlossMap", null); material.SetTexture("_EmissionMap", null);
        material.SetFloat("_Smoothness", .86f); material.SetFloat("_Metallic", .08f);
        material.SetColor("_EmissionColor", Color.black);
        material.shaderKeywords = Array.Empty<string>();
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        material.enableInstancing = true;
        EditorUtility.SetDirty(material);
        return material;
    }

    internal static Material KelpMaterial()
    {
        var material = ShaderMaterial(KelpMaterialPath, KelpShader);
        material.SetTexture("_CausticTex", AssetDatabase.LoadAssetAtPath<Texture2D>(CausticPath));
        // Fresh, saturated Frutiger Aero greens: the water's aqua tint sits over them.
        material.SetColor("_BladeDeep", new Color(.07f, .36f, .12f));
        material.SetColor("_BladeLight", new Color(.52f, .85f, .25f));
        material.SetColor("_BladeEdge", new Color(.78f, .93f, .38f));
        material.SetColor("_MidribColor", new Color(.84f, .92f, .5f));
        material.SetColor("_TipColor", new Color(.66f, .5f, .18f));
        material.SetColor("_StipeColor", new Color(.2f, .34f, .1f));
        material.SetColor("_FloatColor", new Color(.86f, .64f, .2f));
        // The crowns sway less than the blades' clearance from the glass (FishTankKelp.WallMargin).
        material.SetFloat("_SwayAmount", .1f);
        material.enableInstancing = true;
        EditorUtility.SetDirty(material);
        return material;
    }

    internal static Material FarWaterMaterial(TowerAssetType type)
    {
        var material = ShaderMaterial(FarWaterMaterialPath(type), FarWaterShader);
        material.renderQueue = (int)RenderQueue.Transparent;
        material.enableInstancing = true;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Material ShaderMaterial(string path, string shaderName)
    {
        var shader = Shader.Find(shaderName) ?? throw new InvalidOperationException($"Shader {shaderName} is missing.");
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(material, path);
        }
        if (material.shader != shader) material.shader = shader;
        return material;
    }

    private static Material TransparentMaterial(string path, Color color, float smoothness, int queue, Color emission)
    {
        if (AssetDatabase.LoadAssetAtPath<Material>(path) == null && !AssetDatabase.CopyAsset(GlassTemplatePath, path))
            throw new InvalidOperationException($"Could not copy the clear glass material to {path}.");
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        material.SetColor("_BaseColor", color); material.SetFloat("_Smoothness", smoothness); material.SetFloat("_Metallic", 0);
        material.SetColor("_EmissionColor", emission);
        if (emission.maxColorComponent > 0) material.EnableKeyword("_EMISSION"); else material.DisableKeyword("_EMISSION");
        material.SetFloat("_Cull", (float)CullMode.Back);
        material.renderQueue = queue;
        material.enableInstancing = true;
        EditorUtility.SetDirty(material);
        return material;
    }

    /// <summary>Keeps every generated mesh as a sub-asset of one file, updating meshes in place so references hold.</summary>
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    internal struct PackedVertex
    {
        public Vector3 Position;
        public ushort NormalX, NormalY, NormalZ, NormalW;
        public ushort U, V;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    internal struct KelpVertex
    {
        public Vector3 Position;
        public ushort NormalX, NormalY, NormalZ, NormalW;
        public ushort TangentX, TangentY, TangentZ, TangentW;
        public Color32 Color;
        public ushort U, V;
        public ushort Phase, Flex, Seed, Height;
    }

    internal sealed class MeshStore
    {
        private readonly string path; private Mesh container; private readonly Dictionary<string, Mesh> existing;
        private readonly HashSet<string> saved = new();
        public MeshStore(string path)
        {
            this.path = path;
            container = AssetDatabase.LoadMainAssetAtPath(path) as Mesh;
            existing = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().GroupBy(m => m.name).ToDictionary(g => g.Key, g => g.First());
        }

        public Mesh Save(string name, Mesh built)
        {
            var mesh = Slot(name);
            mesh.Clear(); mesh.indexFormat = built.indexFormat;
            // Compact layout: half-float normals and palette UVs and no tangents (the material has no normal map).
            // This halves the stored size against the default float layout with tangents.
            var positions = built.vertices; var normals = built.normals; var uvs = built.uv;
            var data = new PackedVertex[positions.Length];
            for (int i = 0; i < data.Length; i++)
            {
                var n = normals[i];
                data[i] = new PackedVertex
                {
                    Position = positions[i],
                    NormalX = Mathf.FloatToHalf(n.x), NormalY = Mathf.FloatToHalf(n.y), NormalZ = Mathf.FloatToHalf(n.z),
                    U = Mathf.FloatToHalf(uvs[i].x), V = Mathf.FloatToHalf(uvs[i].y),
                };
            }
            mesh.SetVertexBufferParams(data.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float16, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 2));
            mesh.SetVertexBufferData(data, 0, 0, data.Length);
            mesh.SetTriangles(built.triangles, 0); mesh.RecalculateBounds();
            UnityEngine.Object.DestroyImmediate(built); EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /// <summary>
        /// The kelp's layout: what FishTankKelp.shader reads, compact (half-float normal, axis and UVs, byte colour).
        /// </summary>
        public Mesh SaveKelp(string name, Mesh built)
        {
            var mesh = Slot(name);
            mesh.Clear(); mesh.indexFormat = built.indexFormat;
            var positions = built.vertices; var normals = built.normals; var tangents = built.tangents; var colors = built.colors32;
            var uv0 = new List<Vector2>(); built.GetUVs(0, uv0);
            var uv1 = new List<Vector4>(); built.GetUVs(1, uv1);
            var data = new KelpVertex[positions.Length];
            static ushort H(float f) => Mathf.FloatToHalf(f);
            for (int i = 0; i < data.Length; i++)
            {
                Vector3 n = normals[i]; Vector4 t = tangents[i];
                data[i] = new KelpVertex
                {
                    Position = positions[i],
                    NormalX = H(n.x), NormalY = H(n.y), NormalZ = H(n.z),
                    TangentX = H(t.x), TangentY = H(t.y), TangentZ = H(t.z), TangentW = H(t.w),
                    Color = colors[i],
                    U = H(uv0[i].x), V = H(uv0[i].y),
                    Phase = H(uv1[i].x), Flex = H(uv1[i].y), Seed = H(uv1[i].z), Height = H(uv1[i].w),
                };
            }
            mesh.SetVertexBufferParams(data.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float16, 4),
                new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.Float16, 4),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 2),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float16, 4));
            mesh.SetVertexBufferData(data, 0, 0, data.Length);
            mesh.SetTriangles(built.triangles, 0); mesh.RecalculateBounds();
            // The shader sways the plants and waves the blades past the rest pose.
            var bounds = mesh.bounds; bounds.Expand(.4f); mesh.bounds = bounds;
            UnityEngine.Object.DestroyImmediate(built); EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /// <summary>Stores a small mesh as built (all its channels), for the far water shell.</summary>
        public Mesh SaveRaw(string name, Mesh built)
        {
            var mesh = Slot(name);
            mesh.Clear(); mesh.indexFormat = built.indexFormat;
            mesh.SetVertices(built.vertices); mesh.SetNormals(built.normals);
            var uv = new List<Vector2>();
            for (int channel = 0; channel < 2; channel++) { built.GetUVs(channel, uv); if (uv.Count > 0) mesh.SetUVs(channel, uv); }
            mesh.SetTriangles(built.triangles, 0); mesh.RecalculateBounds();
            UnityEngine.Object.DestroyImmediate(built); EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private Mesh Slot(string name)
        {
            saved.Add(name);
            if (!existing.TryGetValue(name, out var mesh))
            {
                mesh = new Mesh { name = name };
                if (container == null) { AssetDatabase.CreateAsset(mesh, path); container = mesh; }
                else AssetDatabase.AddObjectToAsset(mesh, container);
                existing.Add(name, mesh);
            }
            return mesh;
        }

        /// <summary>Removes meshes this run no longer makes (the main asset stays).</summary>
        public void Prune()
        {
            foreach (var (name, mesh) in existing.ToArray())
                if (!saved.Contains(name) && mesh != container) { AssetDatabase.RemoveObjectFromAsset(mesh); UnityEngine.Object.DestroyImmediate(mesh, true); }
        }
    }
}
