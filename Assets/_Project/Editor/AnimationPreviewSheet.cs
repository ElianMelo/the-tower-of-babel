using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// Review tool: renders animation clips on the FrutigirGirl avatar into a contact sheet (one row per clip, one
/// column per sampled moment) under <c>_Screenshots-and-previews-to-delete/</c>. Clips are sampled in Edit Mode.
/// </summary>
public static class AnimationPreviewSheet
{
    public const string OutputRoot = "_Screenshots-and-previews-to-delete/animations";
    private const int Cell = 220;
    /// <summary>Renders <paramref name="clipPaths"/> (FBX or .anim) at <paramref name="columns"/> evenly spaced moments.</summary>
    public static string Render(string name, IList<string> clipPaths, int columns = 5, float yaw = 35f, Avatar avatarOverride = null,
        TowerOfBabel.HeldTool tool = TowerOfBabel.HeldTool.None, bool leftHand = false,
        System.Action<GameObject, int> poseExtras = null)
    {
        var clips = clipPaths.Select(p => Load(p) ?? throw new System.ArgumentException("No clip at " + p)).ToList();
        var sheet = new Texture2D(Cell * columns, Cell * clips.Count, TextureFormat.RGB24, false);
        var preview = new PreviewRenderUtility();
        GameObject character = null;
        bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;
        PlayableGraph graph = default;
        try
        {
            character = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(FrutigirGirlBuilder.PrefabPath));
            character.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var animator = character.GetComponent<Animator>();
            if (avatarOverride != null) animator.avatar = avatarOverride;
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.Rebind();
            foreach (var skin in character.GetComponentsInChildren<SkinnedMeshRenderer>(true)) skin.forceMatrixRecalculationPerRender = true;
            graph = PlayableGraph.Create("AnimationPreviewSheet");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "Preview", animator);
            preview.AddSingleGO(character);
            var camera = preview.camera;
            camera.fieldOfView = 30; camera.nearClipPlane = .01f; camera.farClipPlane = 40;
            camera.backgroundColor = new(.64f, .86f, .96f, 1); camera.clearFlags = CameraClearFlags.SolidColor;
            preview.lights[0].intensity = 1.25f; preview.lights[0].transform.rotation = Quaternion.Euler(35, 25, 0);
            preview.lights[1].intensity = .8f; preview.lights[1].transform.rotation = Quaternion.Euler(330, 220, 0);
            preview.ambientColor = new(.45f, .5f, .55f);
            Vector3 focus = new(0, 1.0f, 0);
            camera.transform.position = focus + Quaternion.Euler(8, yaw, 0) * new Vector3(0, 0, 4.6f);
            camera.transform.LookAt(focus);

            for (int row = 0; row < clips.Count; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    var clip = clips[row];
                    if (clip != null)
                    {
                        float time = clip.length * (columns == 1 ? .5f : column / (float)(columns - 1)) * .98f;
                        var playable = AnimationClipPlayable.Create(graph, clip);
                        playable.SetApplyFootIK(true);
                        playable.SetTime(time); playable.SetTime(time);
                        output.SetSourcePlayable(playable);
                        animator.enabled = true;
                        graph.Evaluate();
                        animator.enabled = false;
                        character.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                        // Pose the held tool in the sampled hand, as PlayerToolHolder does after animation in play.
                        var holder = character.GetComponent<TowerOfBabel.PlayerToolHolder>();
                        if (holder != null) holder.Hold(tool, leftHand);
                        // Props posed from the hands after animation (fishing rod, held catch), per clip row.
                        poseExtras?.Invoke(character, row);
                        // Let the hair settle on the sampled pose, as it would while the pose is held in play.
                        var hair = character.GetComponent<TowerOfBabel.HairPhysics>();
                        if (hair != null) hair.Settle();
                        playable.Destroy();
                    }
                    preview.BeginStaticPreview(new Rect(0, 0, Cell, Cell));
                    preview.Render(true);
                    var image = preview.EndStaticPreview();
                    var readable = new Texture2D(image.width, image.height, TextureFormat.RGB24, false);
                    readable.SetPixels(image.GetPixels()); readable.Apply();
                    sheet.SetPixels(column * Cell, (clips.Count - 1 - row) * Cell, Cell, Cell,
                        Resize(readable, Cell).GetPixels());
                    Object.DestroyImmediate(image); Object.DestroyImmediate(readable);
                }
            }
        }
        finally
        {
            if (graph.IsValid()) graph.Destroy();
            ShaderUtil.allowAsyncCompilation = asyncCompilation;
            preview.Cleanup();
            if (character != null) Object.DestroyImmediate(character);
        }

        string path = $"{OutputRoot}/{name}.png";
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, sheet.EncodeToPNG());
        Object.DestroyImmediate(sheet);
        return Path.GetFullPath(path);
    }

    private static AnimationClip Load(string path) =>
        AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));

    private static Texture2D Resize(Texture2D source, int size)
    {
        if (source.width == size && source.height == size) return source;
        var target = RenderTexture.GetTemporary(size, size);
        Graphics.Blit(source, target);
        var previous = RenderTexture.active; RenderTexture.active = target;
        var result = new Texture2D(size, size, TextureFormat.RGB24, false);
        result.ReadPixels(new Rect(0, 0, size, size), 0, 0); result.Apply();
        RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target);
        return result;
    }
}
