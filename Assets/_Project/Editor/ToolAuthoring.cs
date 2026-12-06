using System;
using System.Linq;
using TowerOfBabel;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The builders' hand tools: the pearl claw hammer (every build step) and the pearl pickaxe (mining rock), modelled in
/// Blender by <c>Tools/BuildingAero/build_tools.py</c>. This creates their materials, imports the models with those
/// materials and puts both tools on the FrutigirGirl avatar under a <see cref="PlayerToolHolder"/>, which shows the
/// right one in the hand while an action plays. Run <b>Tower of Babel/Player/Tools/Install hammer and pickaxe</b>;
/// <see cref="FrutigirGirlBuilder"/> re-attaches them whenever it rebuilds the avatar.
/// </summary>
public static class ToolAuthoring
{
    public const string Models = "Assets/_Project/Models/Tools/";
    public const string HammerModel = Models + "Hammer.fbx";
    public const string PickaxeModel = Models + "Pickaxe.fbx";

    /// <summary>Material, base colour, metallic, smoothness, emission, transparent.</summary>
    public static readonly (string name, Color color, float metal, float smooth, Color emission, bool glass)[] Materials =
    {
        ("Tool_Pearl", new Color(.9f, .95f, .99f), .05f, .88f, Color.black, false),
        ("Tool_Chrome", new Color(.84f, .89f, .95f), 1f, .94f, Color.black, false),
        ("Tool_Azure", new Color(.03f, .32f, .76f), .3f, .86f, Color.black, false),
        ("Tool_Grip", new Color(.12f, .48f, .9f), 0f, .55f, Color.black, false),
        ("Tool_AquaGlass", new Color(.45f, .88f, 1f, .5f), .1f, .97f, new Color(.04f, .14f, .18f), true),
        ("Tool_Glow", new Color(.55f, .95f, 1f), 0f, .8f, new Color(.5f, .9f, 1f), false),
    };

    public static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>(Models + "Materials/" + name + ".mat");

    [MenuItem("Tower of Babel/Player/Tools/Install hammer and pickaxe")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.dataPath.Replace('\\', '/') != "D:/PersonalProjects/the-tower-of-babel/Assets")
            throw new InvalidOperationException("Use this project's Editor in Edit Mode.");
        CreateMaterials();
        ImportModel(HammerModel);
        ImportModel(PickaxeModel);
        var root = PrefabUtility.LoadPrefabContents(FrutigirGirlBuilder.PrefabPath);
        try
        {
            AttachTools(root);
            PrefabUtility.SaveAsPrefabAsset(root, FrutigirGirlBuilder.PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();
    }

    public static void CreateMaterials()
    {
        System.IO.Directory.CreateDirectory(Models + "Materials");
        AssetDatabase.Refresh();
        foreach (var (name, color, metal, smooth, emission, glass) in Materials)
        {
            string path = Models + "Materials/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Metallic", metal);
            mat.SetFloat("_Smoothness", smooth);
            mat.enableInstancing = true;
            if (emission.maxColorComponent > 0)
            {
                mat.EnableKeyword("_EMISSION"); mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                mat.SetColor("_EmissionColor", emission);
            }
            if (glass)
            {
                mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", 0); mat.SetFloat("_ZWrite", 0);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = (int)RenderQueue.Transparent;
                mat.SetOverrideTag("RenderType", "Transparent");
            }
            EditorUtility.SetDirty(mat);
        }
        AssetDatabase.SaveAssets();
    }

    public static void ImportModel(string path)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(path)
                       ?? throw new InvalidOperationException("Missing " + path + ". Run Tools/BuildingAero/build_tools.py in Blender first.");
        importer.globalScale = 1; importer.useFileScale = true; importer.bakeAxisConversion = true;
        importer.importAnimation = false; importer.importCameras = importer.importLights = importer.addCollider = false;
        importer.isReadable = false; importer.importNormals = ModelImporterNormals.Import;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        foreach (var material in Materials)
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), material.name), Mat(material.name));
        importer.SaveAndReimport();
    }

    /// <summary>
    /// Replaces the avatar's tools with fresh instances of the models (hidden until held) and wires its
    /// <see cref="PlayerToolHolder"/>. Tools sit directly under the avatar root and are posed in the hand every frame.
    /// </summary>
    public static PlayerToolHolder AttachTools(GameObject avatarRoot)
    {
        foreach (string name in new[] { "Hammer", "Pickaxe" })
            foreach (var old in avatarRoot.transform.Cast<Transform>().Where(t => t.name == name).ToArray())
                UnityEngine.Object.DestroyImmediate(old.gameObject);
        Transform Tool(string path, string name)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path)
                        ?? throw new InvalidOperationException("Missing " + path + ". Run Tools/BuildingAero/build_tools.py in Blender first.");
            var tool = (GameObject)PrefabUtility.InstantiatePrefab(model, avatarRoot.transform);
            tool.name = name;
            tool.transform.localPosition = Vector3.zero; tool.transform.localRotation = Quaternion.identity; tool.transform.localScale = Vector3.one;
            foreach (var renderer in tool.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
            }
            tool.SetActive(false);
            return tool.transform;
        }
        var hammer = Tool(HammerModel, "Hammer");
        var pickaxe = Tool(PickaxeModel, "Pickaxe");
        var holder = avatarRoot.GetComponent<PlayerToolHolder>() ?? avatarRoot.AddComponent<PlayerToolHolder>();
        holder.Configure(avatarRoot.GetComponent<PlayerVisuals>(), avatarRoot.GetComponent<Animator>(), hammer, pickaxe);
        EditorUtility.SetDirty(holder);
        return holder;
    }
}
