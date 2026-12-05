using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TowerOfBabel;
using TowerOfBabel.Buildings;
using TowerOfBabel.World.Chunks;
using TowerOfBabel.World.Tower;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds the interior viewing bench from Tools/BuildingAero/build_bench.py's Bench.fbx: its ten cumulative stage
/// meshes on the aquaria's palette material, the hull collider, the "Seat" child with its sit collider and three seat
/// anchors, and the Interior_Bench prefab; then writes the benches of every aquarium floor into the Tower scene.
/// It also authors the player's sitting pose (Sit.anim on the FrutigirGirl rig), wires it into the avatar's animator
/// behind a Sitting bool, and adds <see cref="PlayerSeating"/> to the player prefab.
/// </summary>
public static class BenchAuthoring
{
    public const string ModelPath = FishTankAuthoring.ModelFolder + "/Bench.fbx";
    public const string MeshPath = FishTankAuthoring.ModelFolder + "/Bench_Meshes.asset";
    public const string PrefabPath = FishTankAuthoring.PrefabFolder + "/Interior_Bench.prefab";
    public const string AvatarPrefabPath = "Assets/_Project/Prefabs/Player/FrutigirGirl.prefab";
    public const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player/Player.prefab";
    public const string RigFolder = "Assets/_Project/Models/FrutigirGirl/Generated";
    public const string IdleClipPath = RigFolder + "/Idle.anim";
    public const string SitClipPath = RigFolder + "/Sit.anim";
    public const string ControllerPath = RigFolder + "/FrutigirGirl.controller";
    private const string OutlineSettingsPath = "Assets/_Project/Scripts/Buildings/OutlineSettings.asset";
    private const string PreviewFolder = "_Screenshots-and-previews-to-delete/Bench";

    // Shared with build_bench.py.
    public const float SeatTop = .5f, HipDepth = -.08f;
    public static readonly float[] SeatX = { -.76f, 0f, .76f };
    /// <summary>
    /// The player root stands 1.09 m above the feet (the avatar hangs 1.09 m below it). A sitter's feet stay on the
    /// deck, so a seated root is at the same height; the pose puts the hip joints at <see cref="SitHipHeight"/>.
    /// </summary>
    public const float SeatedRootHeight = 1.09f, SitHipHeight = .59f;
    /// <summary>The standing pelvis is 0.03 m behind the player root, so the root sits that far in front of the hips.</summary>
    public const float RootAheadOfHips = .03f;
    public const int ProcessedStonePerStage = 1;

    [MenuItem("Tower of Babel/Interior/Apply first-floor benches")]
    public static object Apply()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (Application.dataPath.Replace('\\', '/') != "D:/PersonalProjects/the-tower-of-babel/Assets" || EditorApplication.isPlayingOrWillChangePlaymode ||
            scene.path != "Assets/_Project/Scenes/Tower.unity" || scene.isDirty)
            throw new InvalidOperationException("Open this project's saved Tower scene in Edit Mode.");
        var sit = BuildSitting();
        var prefab = BuildPrefab();
        var chunks = UnityEngine.Object.FindObjectsByType<ChunkManager>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single(m => m.gameObject.scene == scene);
        var generator = UnityEngine.Object.FindFirstObjectByType<TowerGenerator>();
        generator.interiorBenchObject = prefab;
        chunks.AssetPrefabs.SetPrefab(TowerAssetType.Bench, prefab);
        EditorUtility.SetDirty(generator); EditorUtility.SetDirty(chunks);
        var benches = generator.BuildInteriorBenches();
        chunks.ReplaceCachedAssets(type => type == TowerAssetType.Bench, benches);
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        return new
        {
            benches = benches.Count,
            floors = benches.Select(b => chunks.WorldToChunk(b.Position).FloorIndex).Distinct().ToArray(),
            cachedBenches = chunks.CachedChunks.Sum(c => c.Assets.Count(a => a.AssetType == TowerAssetType.Bench)),
            cachedAssets = chunks.CachedAssetCount,
            sit
        };
    }

    // ------------------------------------------------------------------ bench prefab
    private static int StageOf(FishTankAuthoring.Part part, out string name)
    {
        var match = Regex.Match(part.Stage >= 0 ? $"S{part.Stage}_{part.Name}" : part.Name, @"^S(\d+)_(.+)$");
        name = match.Success ? match.Groups[2].Value : part.Name;
        return match.Success ? int.Parse(match.Groups[1].Value) : -1;
    }

    public static GameObject BuildPrefab()
    {
        FishTankAuthoring.ConfigureImporter(ModelPath);
        var parts = FishTankAuthoring.ReadParts(ModelPath);
        var staged = parts.Select(p => (stage: StageOf(p, out _), part: p)).Where(x => x.stage >= 0).ToList();
        if (staged.Max(x => x.stage) != ChunkAssetData.CompletedStage)
            throw new InvalidOperationException("Bench.fbx must have parts for steps 0-10; run build_bench.py.");
        var hull = parts.Single(p => StageOf(p, out string n) < 0 && n == "Collider");
        var meshes = new FishTankAuthoring.MeshStore(MeshPath);
        var stages = new Mesh[Building.StageCount];
        for (int stage = 0; stage < stages.Length; stage++)
        {
            int s = stage;
            var included = staged.Where(x => s == 0 ? x.stage == 0 : x.stage >= 1 && x.stage <= s).Select(x => x.part);
            stages[stage] = meshes.Save($"Bench_Stage{stage:00}", FishTankAuthoring.Combine(included));
        }

        var root = new GameObject("Interior_Bench", typeof(MeshFilter), typeof(MeshRenderer));
        try
        {
            var filter = root.GetComponent<MeshFilter>(); filter.sharedMesh = stages[0];
            var renderer = root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = FishTankAuthoring.BodyMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.On; renderer.lightProbeUsage = LightProbeUsage.Off;
            var hullBounds = new Bounds(hull.Vertices[0], Vector3.zero);
            foreach (var v in hull.Vertices) hullBounds.Encapsulate(v);
            var box = root.AddComponent<BoxCollider>();
            box.center = hullBounds.center; box.size = hullBounds.size;
            root.AddComponent<TowerAsset>().SetAssetType(TowerAssetType.Bench);

            var outline = root.AddComponent<TowerOfBabel.Outline>();
            var outlineData = new SerializedObject(outline);
            outlineData.FindProperty("settings").objectReferenceValue = AssetDatabase.LoadMainAssetAtPath(OutlineSettingsPath);
            outlineData.ApplyModifiedPropertiesWithoutUndo();

            // The seat child: the sit prompt's collider just wraps the hull, so once the bench is complete the
            // crosshair finds it first. Each anchor is where a sitter's player root goes, facing the bench's front.
            var seat = new GameObject("Seat");
            seat.transform.SetParent(root.transform, false);
            var seatBox = seat.AddComponent<BoxCollider>();
            seatBox.center = hullBounds.center; seatBox.size = hullBounds.size + Vector3.one * .04f;
            seatBox.enabled = false;
            var anchors = SeatX.Select((x, i) =>
            {
                var anchor = new GameObject($"Seat{i}").transform;
                anchor.SetParent(seat.transform, false);
                anchor.localPosition = new Vector3(x, SeatedRootHeight, HipDepth + RootAheadOfHips);
                return anchor;
            }).ToArray();
            seat.AddComponent<Bench>().Configure(seatBox, anchors, outline);

            var building = new SerializedObject(root.AddComponent<Building>());
            building.FindProperty("resourceType").intValue = (int)TowerOfBabel.Resources.ResourceType.ProcessedStone;
            building.FindProperty("resourceCostPerStage").intValue = ProcessedStonePerStage;
            building.FindProperty("interactionDuration").floatValue = 2f;
            building.FindProperty("shakeStrength").floatValue = .01f;
            building.FindProperty("meshFilter").objectReferenceValue = filter;
            building.FindProperty("outline").objectReferenceValue = outline;
            var stageMeshes = building.FindProperty("stageMeshes");
            stageMeshes.arraySize = stages.Length;
            for (int i = 0; i < stages.Length; i++) stageMeshes.GetArrayElementAtIndex(i).objectReferenceValue = stages[i];
            building.ApplyModifiedPropertiesWithoutUndo();
            meshes.Prune();
            AssetDatabase.SaveAssets();
            return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    // ------------------------------------------------------------------ sitting
    /// <summary>Bones the sitting pose holds still; every other bone (the chest, neck, head and fingers) keeps the idle's breathing.</summary>
    public static readonly string[] PosedBones =
    {
        "Bip001", "Bip001 Pelvis", "Bip001 Spine",
        "Bip001 L Thigh", "Bip001 L Calf", "Bip001 L Foot", "Bip001 L Toe0",
        "Bip001 R Thigh", "Bip001 R Calf", "Bip001 R Foot", "Bip001 R Toe0",
        "Bip001 L UpperArm", "Bip001 L Forearm", "Bip001 L Hand",
        "Bip001 R UpperArm", "Bip001 R Forearm", "Bip001 R Hand",
    };

    [MenuItem("Tower of Babel/Interior/Build sitting pose")]
    public static object BuildSitting()
    {
        var clip = BuildSitClip(out var pose);
        WireController(clip);
        bool added = AddSeatingToPlayer();
        return new { clip = SitClipPath, pose, playerSeatingAdded = added };
    }

    private static Transform Bone(GameObject avatar, string name) =>
        avatar.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name)
        ?? throw new InvalidOperationException($"The avatar has no {name} bone.");

    /// <summary>
    /// Poses the avatar from the idle's first frame: thighs swing forward level, shins hang straight down so the
    /// feet stay flat on the deck, the body drops until the hip joints are at <see cref="SitHipHeight"/>, and the
    /// arms reach forward so the hands rest on the thighs.
    /// </summary>
    public static void PoseSitting(GameObject avatar)
    {
        Transform Find(string n) => Bone(avatar, n);
        Vector3 right = avatar.transform.right, up = avatar.transform.up, forward = avatar.transform.forward;
        // Points a bone along a world direction by turning it until its child lies on that line.
        void Aim(string bone, string child, Vector3 direction)
        {
            Transform b = Find(bone);
            b.rotation = Quaternion.FromToRotation(Find(child).position - b.position, direction) * b.rotation;
        }
        void Turn(string bone, Vector3 axis, float degrees) { var t = Find(bone); t.rotation = Quaternion.AngleAxis(degrees, axis) * t.rotation; }
        // The idle stands hip-shot; seated, both hips rest level. The spine keeps its world turn so the torso stays upright.
        Transform pelvis = Find("Bip001 Pelvis"), spine = Find("Bip001 Spine");
        Quaternion torso = spine.rotation;
        Vector3 across = Find("Bip001 R Thigh").position - Find("Bip001 L Thigh").position;
        pelvis.rotation = Quaternion.FromToRotation(across, Vector3.ProjectOnPlane(across, up)) * pelvis.rotation;
        spine.rotation = torso;
        foreach (var (side, sign) in new[] { ("L", -1f), ("R", 1f) })
        {
            Transform foot = Find($"Bip001 {side} Foot");
            Quaternion flat = foot.rotation;
            // Thighs level and a little apart; shins straight down with the feet a touch forward.
            Aim($"Bip001 {side} Thigh", $"Bip001 {side} Calf", forward + right * sign * .1f - up * .03f);
            Aim($"Bip001 {side} Calf", $"Bip001 {side} Foot", -up + forward * .12f);
            foot.rotation = flat;
            Turn($"Bip001 {side} UpperArm", right, -38f);
            Turn($"Bip001 {side} UpperArm", forward, -sign * 10f);
            Turn($"Bip001 {side} Forearm", right, -22f);
        }
        float hips = (Find("Bip001 L Thigh").position.y + Find("Bip001 R Thigh").position.y) / 2 - avatar.transform.position.y;
        Find("Bip001").position -= up * (hips - SitHipHeight);
    }

    public static AnimationClip BuildSitClip(out object pose)
    {
        var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(IdleClipPath) ?? throw new InvalidOperationException($"{IdleClipPath} is missing.");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath);
        // A preview scene keeps the open scene untouched.
        var stage = EditorSceneManager.NewPreviewScene();
        var avatar = (GameObject)PrefabUtility.InstantiatePrefab(prefab, stage);
        try
        {
            avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            idle.SampleAnimation(avatar, 0);
            PoseSitting(avatar);

            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(SitClipPath);
            if (clip == null) { clip = new AnimationClip { name = "Sit" }; AssetDatabase.CreateAsset(clip, SitClipPath); }
            clip.ClearCurves();
            clip.frameRate = idle.frameRate;
            float length = idle.length;
            var posedPaths = new HashSet<string>(PosedBones.Select(b => AnimationUtility.CalculateTransformPath(Bone(avatar, b), avatar.transform)));
            foreach (var binding in AnimationUtility.GetCurveBindings(idle))
                if (!posedPaths.Contains(binding.path))
                    AnimationUtility.SetEditorCurve(clip, binding, AnimationUtility.GetEditorCurve(idle, binding));
            foreach (var bone in PosedBones)
            {
                var t = Bone(avatar, bone);
                string path = AnimationUtility.CalculateTransformPath(t, avatar.transform);
                void Constant(string property, float value) =>
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), property),
                        AnimationCurve.Constant(0, length, value));
                Quaternion q = t.localRotation;
                Constant("m_LocalRotation.x", q.x); Constant("m_LocalRotation.y", q.y);
                Constant("m_LocalRotation.z", q.z); Constant("m_LocalRotation.w", q.w);
                if (bone == "Bip001")
                {
                    Vector3 p = t.localPosition;
                    Constant("m_LocalPosition.x", p.x); Constant("m_LocalPosition.y", p.y); Constant("m_LocalPosition.z", p.z);
                }
            }
            var settings = AnimationUtility.GetAnimationClipSettings(idle);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            AssetDatabase.SaveAssets();

            clip.SampleAnimation(avatar, 0);
            Vector3 P(string n) => Bone(avatar, n).position;
            pose = new
            {
                hip = (P("Bip001 L Thigh").y + P("Bip001 R Thigh").y) / 2,
                knee = P("Bip001 L Calf"), foot = P("Bip001 L Foot"), hand = P("Bip001 L Hand"), head = P("Bip001 Head")
            };
            return clip;
        }
        finally { UnityEngine.Object.DestroyImmediate(avatar); EditorSceneManager.ClosePreviewScene(stage); }
    }

    /// <summary>Adds the Sitting bool and a Sit state entered from any state and left to Idle when Sitting clears.</summary>
    public static void WireController(AnimationClip clip)
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) ?? throw new InvalidOperationException($"{ControllerPath} is missing.");
        if (controller.parameters.All(p => p.name != "Sitting"))
            controller.AddParameter("Sitting", AnimatorControllerParameterType.Bool);
        var machine = controller.layers[0].stateMachine;
        var idle = machine.states.Select(s => s.state).First(s => s.name == "Idle");
        var sit = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == "Sit")
                  ?? machine.AddState("Sit", new Vector3(500, 300, 0));
        sit.motion = clip;
        sit.writeDefaultValues = true;
        foreach (var t in machine.anyStateTransitions.Where(t => t.destinationState == sit).ToArray()) machine.RemoveAnyStateTransition(t);
        foreach (var t in sit.transitions.ToArray()) sit.RemoveTransition(t);
        var enter = machine.AddAnyStateTransition(sit);
        enter.AddCondition(AnimatorConditionMode.If, 0, "Sitting");
        enter.hasExitTime = false; enter.duration = .3f; enter.hasFixedDuration = true; enter.canTransitionToSelf = false;
        var leave = sit.AddTransition(idle);
        leave.AddCondition(AnimatorConditionMode.IfNot, 0, "Sitting");
        leave.hasExitTime = false; leave.duration = .25f; leave.hasFixedDuration = true;
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
    }

    private static bool AddSeatingToPlayer()
    {
        var contents = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            if (contents.GetComponent<PlayerSeating>() != null) return false;
            contents.AddComponent<PlayerSeating>();
            PrefabUtility.SaveAsPrefabAsset(contents, PlayerPrefabPath);
            return true;
        }
        finally { PrefabUtility.UnloadPrefabContents(contents); }
    }

    // ------------------------------------------------------------------ preview
    /// <summary>
    /// Renders the finished bench with the avatar sitting on its middle seat and standing beside it, plus every build
    /// step in a row, into _Screenshots-and-previews-to-delete/Bench. Edit Mode only.
    /// </summary>
    [MenuItem("Tower of Babel/Interior/Capture bench preview")]
    public static string CapturePreview()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Capture in Edit Mode.");
        Directory.CreateDirectory(PreviewFolder);
        var temp = EditorSceneManager.NewPreviewScene();
        var made = new List<GameObject>();
        GameObject Spawn(GameObject source)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(source, temp);
            made.Add(go); return go;
        }
        try
        {
            var benchPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var avatarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath);
            var sit = AssetDatabase.LoadAssetAtPath<AnimationClip>(SitClipPath);
            var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(IdleClipPath);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(floor, temp); made.Add(floor);
            floor.transform.localScale = Vector3.one * 6;
            floor.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(.82f, .9f, .96f) };

            var light = new GameObject("Sun", typeof(Light)); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(light, temp); made.Add(light);
            var l = light.GetComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.4f; l.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(48, -35, 0);

            var bench = Spawn(benchPrefab);
            bench.GetComponent<Building>().ApplyStageImmediately(ChunkAssetData.CompletedStage);
            var seat = bench.GetComponentInChildren<Bench>().GetSeat(1);
            var sitter = Spawn(avatarPrefab);
            sitter.transform.SetPositionAndRotation(seat.position - Vector3.up * SeatedRootHeight, seat.rotation);
            sit.SampleAnimation(sitter, 0);
            var stander = Spawn(avatarPrefab);
            stander.transform.SetPositionAndRotation(new Vector3(2.1f, 0, .6f), Quaternion.Euler(0, -120, 0));
            idle.SampleAnimation(stander, 0);

            for (byte stage = 0; stage <= ChunkAssetData.CompletedStage; stage++)
            {
                var step = Spawn(benchPrefab);
                step.transform.position = new Vector3(-14f + stage * 2.8f, 0, -6f);
                step.GetComponent<Building>().ApplyStageImmediately(stage);
            }

            var camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(camera.gameObject, temp); made.Add(camera.gameObject);
            camera.scene = temp; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.62f, .82f, .95f);
            camera.fieldOfView = 40; camera.nearClipPlane = .05f;
            var shots = new List<string>();
            void Shoot(string name, Vector3 position, Vector3 target)
            {
                camera.transform.position = position; camera.transform.LookAt(target);
                var rt = new RenderTexture(1400, 900, 24); camera.targetTexture = rt; camera.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                string path = $"{PreviewFolder}/{name}.png";
                File.WriteAllBytes(path, tex.EncodeToPNG());
                RenderTexture.active = null; camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(tex);
                shots.Add(Path.GetFullPath(path));
            }
            Shoot("unity_sitting_front", new Vector3(1.6f, 1.3f, 3.6f), new Vector3(0, .8f, 0));
            Shoot("unity_sitting_side", new Vector3(3.6f, 1f, .2f), new Vector3(0, .7f, 0));
            Shoot("unity_build_steps", new Vector3(0, 6f, 6f), new Vector3(0, 0, -6f));
            return string.Join("\n", shots);
        }
        finally
        {
            foreach (var go in made) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            EditorSceneManager.ClosePreviewScene(temp);
        }
    }
}
