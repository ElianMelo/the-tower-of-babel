using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TowerOfBabel.Buildings;
using TowerOfBabel.World.Chunks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Bakes what lives in a finished aquarium (its kelp, fish, rocks and coral) into one small image for the far
/// tower: an orthographic front view (looking along tank +Z) and side view (looking along tank +X) side by side,
/// premultiplied, with alpha. FishTankFarWater.shader looks the image up where the view ray crosses the tank's
/// middle, so a far tank shows its own forest and schools for two texture reads.
/// Coverage comes from rendering each view twice, over black and over white: whatever is the same in both is
/// solid, whatever follows the background is see-through. That works for any shader, opaque or blended.
/// </summary>
public static class FishTankImpostor
{
    /// <summary>Texels per metre of tank.</summary>
    public const float Density = 100;
    public const int Gutter = 8;
    public const int MaxWidth = 2048;
    private const float Pad = .08f;

    /// <summary>Where the bake sits in the image, in tank space; stored on the far water material.</summary>
    public readonly struct Layout
    {
        public readonly Bounds Volume; public readonly int FrontWidth, SideWidth, Height;
        public Layout(Bounds volume, float density)
        {
            Volume = volume;
            float scale = Mathf.Min(density, (MaxWidth - Gutter) / (volume.size.x + volume.size.z));
            FrontWidth = Four(volume.size.x * scale); SideWidth = Four(volume.size.z * scale); Height = Four(volume.size.y * scale);
        }
        public int Width => FrontWidth + Gutter + SideWidth;
        /// <summary>Front view: u from 0 to this; side view: from <see cref="SideStart"/> to 1.</summary>
        public float FrontEnd => FrontWidth / (float)Width;
        public float SideStart => (FrontWidth + Gutter) / (float)Width;
        private static int Four(float v) => Mathf.Max(4, Mathf.CeilToInt(v / 4) * 4);
    }

    /// <summary>
    /// Renders <paramref name="prefab"/> finished, keeps only what swims and grows in it (plus <paramref name="decor"/>
    /// drawn with the body material), and writes the image to <paramref name="texturePath"/>. Sets the texture and
    /// its placement on <paramref name="farWater"/>.
    /// </summary>
    public static Texture2D Bake(GameObject prefab, Mesh decor, Material farWater, string texturePath, float waterTop, float sand)
    {
        bool asyncCompile = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;
        var scene = EditorSceneManager.NewPreviewScene();
        var made = new List<UnityEngine.Object>();
        GameObject Place(GameObject go) { UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene); made.Add(go); return go; }
        try
        {
            var tank = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            made.Add(tank);
            tank.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            tank.GetComponent<Building>().ApplyStageImmediately(ChunkAssetData.CompletedStage);
            var fishTank = tank.GetComponent<FishTank>();
            var keep = new HashSet<Renderer> { fishTank.Kelp };
            foreach (var fish in tank.transform.Find("Fish").GetComponentsInChildren<Renderer>()) keep.Add(fish);
            foreach (var r in tank.GetComponentsInChildren<Renderer>(true)) r.enabled = keep.Contains(r);
            // The kelp at rest in its sway.
            var block = new MaterialPropertyBlock(); block.SetFloat("_KelpTime", 3); fishTank.Kelp.SetPropertyBlock(block);
            if (decor != null)
            {
                var rocks = Place(new GameObject("Decor", typeof(MeshFilter), typeof(MeshRenderer)));
                rocks.GetComponent<MeshFilter>().sharedMesh = decor;
                rocks.GetComponent<MeshRenderer>().sharedMaterial = tank.GetComponent<MeshRenderer>().sharedMaterial;
                keep.Add(rocks.GetComponent<MeshRenderer>());
            }

            var volume = keep.Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
            var min = volume.min - Vector3.one * Pad; var max = volume.max + Vector3.one * Pad;
            min.y = sand; max.y = Mathf.Min(max.y, waterTop);
            volume.SetMinMax(min, max);
            var layout = new Layout(volume, Density);

            // Lit the way the deck lights it: a high warm sun from the viewer's side, soft sky fill.
            var sun = Place(new GameObject("Sun", typeof(Light))).GetComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.6f; sun.color = new Color(1f, .97f, .9f); sun.shadows = LightShadows.None;
            // The crown lamp from above and behind: light through the blades, as the kelp glows in the tank.
            var lamp = Place(new GameObject("Lamp", typeof(Light))).GetComponent<Light>();
            lamp.type = LightType.Directional; lamp.intensity = 1.1f; lamp.color = new Color(.85f, 1f, .95f); lamp.shadows = LightShadows.None;
            var camera = Place(new GameObject("Camera", typeof(Camera))).GetComponent<Camera>();
            camera.scene = scene; camera.orthographic = true; camera.clearFlags = CameraClearFlags.SolidColor;
            camera.nearClipPlane = .01f; camera.farClipPlane = 50; camera.allowHDR = false; camera.allowMSAA = true;

            var pixels = new Color[layout.Width * layout.Height];
            void View(Vector3 forward, Vector3 expectedRight, float width, int x0, int w)
            {
                camera.transform.position = volume.center - forward * 20; camera.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
                if (Vector3.Dot(camera.transform.right, expectedRight) < .99f) throw new InvalidOperationException("Unexpected bake camera handedness.");
                sun.transform.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(25, Vector3.up) * forward * .6f + Vector3.down, Vector3.up);
                lamp.transform.rotation = Quaternion.LookRotation(-forward * .5f + Vector3.down, Vector3.up);
                camera.orthographicSize = volume.size.y / 2; camera.aspect = width / volume.size.y;
                var black = Render(camera, w, layout.Height, Color.black);
                var white = Render(camera, w, layout.Height, Color.white);
                for (int y = 0; y < layout.Height; y++)
                    for (int x = 0; x < w; x++)
                    {
                        Color b = black[y * w + x], c = white[y * w + x];
                        float alpha = Mathf.Clamp01(1 - ((c.r - b.r) + (c.g - b.g) + (c.b - b.b)) / 3);
                        // Over black the render already is colour times coverage: keep it premultiplied.
                        pixels[y * layout.Width + x0 + x] = new Color(Mathf.Min(b.r, alpha), Mathf.Min(b.g, alpha), Mathf.Min(b.b, alpha), alpha);
                    }
            }
            // A throwaway render first: textures the scene has not drawn yet (the palette) arrive in full.
            camera.transform.SetPositionAndRotation(volume.center - Vector3.forward * 20, Quaternion.identity);
            camera.orthographicSize = volume.size.y / 2;
            bool forceLoad = Texture.streamingTextureForceLoadAll; Texture.streamingTextureForceLoadAll = true;
            Render(camera, 64, 64, Color.black);
            // Front: looking along +Z, so u runs with +X. Side: looking along +X, so u runs with -Z.
            View(Vector3.forward, Vector3.right, volume.size.x, 0, layout.FrontWidth);
            View(Vector3.right, Vector3.back, volume.size.z, layout.FrontWidth + Gutter, layout.SideWidth);
            Texture.streamingTextureForceLoadAll = forceLoad;

            // Stored linear and premultiplied, so filtering and mips blend colour and coverage together correctly.
            var texture = new Texture2D(layout.Width, layout.Height, TextureFormat.RGBA32, false, true);
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(texturePath, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
            importer.textureType = TextureImporterType.Default; importer.sRGBTexture = false; importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false; importer.mipmapEnabled = true; importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear; importer.anisoLevel = 2; importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = MaxWidth; importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();

            var baked = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            farWater.SetTexture("_Impostor", baked);
            farWater.SetVector("_ImpostorMin", new Vector4(min.x, min.y, min.z, layout.SideStart));
            farWater.SetVector("_ImpostorMax", new Vector4(max.x, max.y, max.z, layout.FrontEnd));
            EditorUtility.SetDirty(farWater);
            return baked;
        }
        finally
        {
            foreach (var o in made) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            EditorSceneManager.ClosePreviewScene(scene);
            ShaderUtil.allowAsyncCompilation = asyncCompile;
        }
    }

    /// <summary>One render at twice the size, box-filtered down: soft edges on thin stipes and fins.</summary>
    private static Color[] Render(Camera camera, int width, int height, Color background)
    {
        camera.backgroundColor = background;
        var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(width * 2, height * 2, RenderTextureFormat.ARGB32, 24)
            { sRGB = false, msaaSamples = 4 });
        var previous = RenderTexture.active;
        try
        {
            camera.targetTexture = rt; camera.Render();
            RenderTexture.active = rt;
            var read = new Texture2D(width * 2, height * 2, TextureFormat.RGBA32, false, true);
            read.ReadPixels(new Rect(0, 0, width * 2, height * 2), 0, 0); read.Apply();
            var big = read.GetPixels(); UnityEngine.Object.DestroyImmediate(read);
            var result = new Color[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = y * 2 * width * 2 + x * 2;
                    result[y * width + x] = (big[i] + big[i + 1] + big[i + width * 2] + big[i + width * 2 + 1]) * .25f;
                }
            return result;
        }
        finally
        {
            camera.targetTexture = null; RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
        }
    }
}
