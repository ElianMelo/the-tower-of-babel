using System;
using System.Collections.Generic;
using System.IO;
using TowerOfBabel.Buildings;
using TowerOfBabel.World.Chunks;
using TowerOfBabel.World.Tower;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Review renders of the aquaria in an isolated preview scene, into _Screenshots-and-previews-to-delete/FishTank:
/// a finished tank up close, its kelp in close-up and over a few seconds of sway, and finished tanks drawn the way
/// the far tower draws them (frame and sand plus the see-through water layer) beside one drawn up close.
/// Edit Mode only; nothing is saved to the open scene.
/// </summary>
public static class FishTankPreview
{
    private const string Folder = "_Screenshots-and-previews-to-delete/FishTank";

    [MenuItem("Tower of Babel/Interior/Capture aquarium kelp and far water preview")]
    public static string Capture()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Capture in Edit Mode.");
        Directory.CreateDirectory(Folder);
        // Shaders compile before the first render, or the first shots miss whatever is still compiling.
        bool asyncCompile = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;
        var scene = EditorSceneManager.NewPreviewScene();
        var made = new List<UnityEngine.Object>();
        T Add<T>(T o) where T : UnityEngine.Object { made.Add(o); return o; }
        GameObject Place(GameObject go) { UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene); made.Add(go); return go; }
        try
        {
            var floor = Place(GameObject.CreatePrimitive(PrimitiveType.Plane));
            floor.transform.localScale = Vector3.one * 12;
            floor.GetComponent<Renderer>().sharedMaterial = Add(new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(.86f, .88f, .95f) });
            var sun = Place(new GameObject("Sun", typeof(Light))).GetComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.5f; sun.shadows = LightShadows.Soft; sun.color = new Color(1f, .97f, .9f);
            sun.transform.rotation = Quaternion.Euler(52, -30, 0);

            GameObject Near(TowerAssetType type, Vector3 at, float yaw = 0)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(FishTankAuthoring.PrefabPath(type)), scene);
                made.Add(go);
                go.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
                go.GetComponent<Building>().ApplyStageImmediately(ChunkAssetData.CompletedStage);
                return go;
            }
            // What the far tower draws: the far stage mesh on the body material, then the see-through water layer.
            void Far(TowerAssetType type, Vector3 at, float yaw = 0)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FishTankAuthoring.PrefabPath(type));
                var rotation = Quaternion.Euler(0, yaw, 0);
                var body = Place(new GameObject($"Far {type}", typeof(MeshFilter), typeof(MeshRenderer)));
                body.transform.SetPositionAndRotation(at, rotation);
                body.GetComponent<MeshFilter>().sharedMesh = prefab.GetComponent<Building>().GetStageMesh(ChunkAssetData.CompletedStage);
                body.GetComponent<MeshRenderer>().sharedMaterial = prefab.GetComponent<MeshRenderer>().sharedMaterial;
                var layer = prefab.GetComponent<FarRenderLayer>();
                var water = Place(new GameObject($"Far water {type}", typeof(MeshFilter), typeof(MeshRenderer)));
                water.transform.SetPositionAndRotation(at, rotation);
                water.GetComponent<MeshFilter>().sharedMesh = layer.Mesh;
                var r = water.GetComponent<MeshRenderer>(); r.sharedMaterial = layer.Material; r.shadowCastingMode = ShadowCastingMode.Off;
            }

            var camera = Place(new GameObject("Camera", typeof(Camera))).GetComponent<Camera>();
            camera.scene = scene; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.66f, .8f, .95f);
            camera.fieldOfView = 45; camera.nearClipPlane = .05f; camera.farClipPlane = 400;
            var shots = new List<string>();
            void Shoot(string name, Vector3 position, Vector3 target, int width = 1400, int height = 900)
            {
                camera.transform.position = position; camera.transform.LookAt(target);
                var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                camera.targetTexture = rt; camera.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0); tex.Apply();
                string path = $"{Folder}/{name}.png";
                File.WriteAllBytes(path, tex.EncodeToPNG());
                RenderTexture.active = null; camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(tex);
                shots.Add(Path.GetFullPath(path));
            }

            var column = Near(TowerAssetType.FishTankColumn, Vector3.zero);
            var kelp = column.GetComponent<FishTank>().Kelp;
            var block = new MaterialPropertyBlock();
            void At(float time) { block.SetFloat("_KelpTime", time); kelp.SetPropertyBlock(block); }
            At(3);
            Shoot("near_column", new Vector3(.4f, 2.6f, 5.2f), new Vector3(0, 2.7f, 0));
            Shoot("near_kelp_closeup", new Vector3(.5f, 2.3f, 2.3f), new Vector3(.1f, 2.2f, 0));
            for (int f = 0; f < 4; f++) { At(f * 1.2f); Shoot($"near_kelp_motion_{f}", new Vector3(.5f, 2.3f, 2.3f), new Vector3(.1f, 2.2f, 0), 700, 450); }
            // The glass and water hide nothing of the kelp in a close study.
            column.GetComponent<FishTank>().Glass.enabled = false; column.GetComponent<FishTank>().Water.enabled = false;
            At(3);
            Shoot("near_kelp_without_glass", new Vector3(.3f, 2.4f, 2.0f), new Vector3(0, 2.4f, 0));
            // The whole forest on its own, from the front view: every stalk should carry blades to its crown.
            foreach (var r in column.GetComponentsInChildren<Renderer>()) r.enabled = r == kelp;
            Shoot("near_column_kelp_only", new Vector3(.4f, 2.6f, 5.2f), new Vector3(0, 2.7f, 0));
            UnityEngine.Object.DestroyImmediate(column); made.Remove(column);

            // A long arc wall, the shape that fills most of the deck.
            var arc = Near(TowerAssetType.FishTankArcInner, Vector3.zero);
            Shoot("near_arc", new Vector3(1.5f, 2.4f, 7.5f), new Vector3(0, 2.4f, 0));
            UnityEngine.Object.DestroyImmediate(arc); made.Remove(arc);

            // Far: a row of tanks at distance, one drawn up close for comparison, all over a backdrop of tanks.
            Near(TowerAssetType.FishTankColumn, new Vector3(-4.5f, 0, 0));
            Far(TowerAssetType.FishTankColumn, new Vector3(0, 0, 0));
            Far(TowerAssetType.FishTankStadium, new Vector3(5.5f, 0, 0));
            Far(TowerAssetType.FishTankHex, new Vector3(2.5f, 0, -7f));
            Far(TowerAssetType.FishTankBubbleStack, new Vector3(-2.5f, 0, -7f));
            Far(TowerAssetType.FishTankColumn, new Vector3(-7, 0, -9f));
            Shoot("far_water_closer", new Vector3(1.5f, 2.2f, 8), new Vector3(1, 2.6f, -2));
            Shoot("far_water_row", new Vector3(0, 2.5f, 22), new Vector3(0, 2.6f, -2));
            return string.Join("\n", shots);
        }
        finally
        {
            foreach (var o in made) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            EditorSceneManager.ClosePreviewScene(scene);
            ShaderUtil.allowAsyncCompilation = asyncCompile;
        }
    }
}
