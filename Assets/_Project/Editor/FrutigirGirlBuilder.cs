using System;
using System.Collections.Generic;
using System.Linq;
using TowerOfBabel;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>Uses the supplied matching body skin and binds the complete model's accessories to it.</summary>
public static class FrutigirGirlBuilder
{
    public const string Source="Assets/_Project/Models/FrutigirGirl";
    public const string Generated=Source+"/Generated";
    public const string PrefabPath="Assets/_Project/Prefabs/Player/FrutigirGirl.prefab";
    public const string ControllerPath=Generated+"/FrutigirGirl.controller";

    [MenuItem("Tower of Babel/Player/Install FrutigirGirl")]
    public static void Build()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode || Application.dataPath.Replace('\\','/')!="D:/PersonalProjects/the-tower-of-babel/Assets")
            throw new InvalidOperationException("Use this project's Editor in Edit Mode.");
        System.IO.Directory.CreateDirectory(Generated+"/Meshes");
        System.IO.Directory.CreateDirectory(Generated+"/Materials"); AssetDatabase.Refresh();
        const string legacyPath="Assets/_Project/Prefabs/Player/PlayerVisuals.prefab";
        if(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath)==null)
        {
            string error=AssetDatabase.MoveAsset(legacyPath,PrefabPath);
            if(!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
        }
        var root=PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            foreach(Transform child in root.transform.Cast<Transform>().ToArray()) UnityEngine.Object.DestroyImmediate(child.gameObject);
            root.name="FrutigirGirl"; root.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity); root.transform.localScale=Vector3.one;
            var rig=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Source+"/Frutigirl@Idle.fbx"));
            rig.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity); rig.transform.localScale=Vector3.one;
            foreach(Transform child in rig.transform.Cast<Transform>().ToArray()) child.SetParent(root.transform,false);
            UnityEngine.Object.DestroyImmediate(rig);
            var skin=root.GetComponentInChildren<SkinnedMeshRenderer>();
            var sourceModel=AssetDatabase.LoadAssetAtPath<GameObject>(Source+"/FrutigirlModel.fbx");
            var originalBody=sourceModel.transform.Find("Female Basemesh").GetComponent<MeshFilter>().sharedMesh;
            if(originalBody.vertexCount!=skin.sharedMesh.vertexCount ||
                originalBody.vertices.Where((p,i)=>(p-skin.sharedMesh.vertices[i]).sqrMagnitude>1e-10f).Any())
                throw new InvalidOperationException("Body topology changed; accessory binding must be reviewed.");
            RestoreBindPose(skin);
            var body=CharacterMaterial("Corpo",AssetDatabase.LoadAssetAtPath<Texture2D>(Source+"/Teste.png"),Color.white);
            var fabric=CharacterMaterial("Accessories",AssetDatabase.LoadAssetAtPath<Texture2D>(Source+"/Teste2.png"),Color.white);
            // The supplied hair has no material of its own (it falls back to URP's grey default Lit), so it gets its colour here.
            var hair=CharacterMaterial("Hair",null,HairColor,HairSmoothness);
            skin.sharedMaterial=body; skin.updateWhenOffscreen=true;
            Vector3[] bodyVertices=skin.sharedMesh.vertices.Select(skin.transform.TransformPoint).ToArray();
            BoneWeight[] weights=skin.sharedMesh.boneWeights;
            int headBone=Array.FindIndex(skin.bones,b=>b.name==FrutigirGirlHair.HeadBone);
            Vector3[] headSkin=bodyVertices.Where((_,i)=>weights[i].boneIndex0==headBone&&weights[i].weight0>=.5f).ToArray();
            // Bake every accessory into avatar space first: hair strands are skinned together, each linked to what it hangs from.
            var accessories=new List<(MeshRenderer renderer,Mesh mesh)>();
            foreach(var renderer in sourceModel.GetComponentsInChildren<MeshRenderer>())
            {
                if(renderer.name=="Female Basemesh") continue;
                var mesh=UnityEngine.Object.Instantiate(renderer.GetComponent<MeshFilter>().sharedMesh); mesh.name="FrutigirGirl_"+renderer.name;
                Matrix4x4 matrix=renderer.transform.localToWorldMatrix;
                Vector3[] vertices=mesh.vertices;
                Vector3[] normals=mesh.normals;
                for(int i=0;i<vertices.Length;i++) vertices[i]=matrix.MultiplyPoint3x4(vertices[i]);
                for(int i=0;i<normals.Length;i++) normals[i]=matrix.MultiplyVector(normals[i]).normalized;
                mesh.vertices=vertices; mesh.normals=normals;
                var tangents=mesh.tangents;
                for(int i=0;i<tangents.Length;i++)
                { Vector3 tangent=matrix.MultiplyVector(new(tangents[i].x,tangents[i].y,tangents[i].z)).normalized; tangents[i]=new(tangent.x,tangent.y,tangent.z,tangents[i].w); }
                mesh.tangents=tangents;
                accessories.Add((renderer,mesh));
            }
            Vector3[] ringVertices=accessories.First(a=>a.renderer.name=="Boia").mesh.vertices; // Read before the meshes are saved.
            var hairMeshes=accessories.Where(a=>FrutigirGirlHair.IsHair(a.renderer.name))
                .Select(a=>new FrutigirGirlHair.HairMesh{name=a.renderer.name,mesh=a.mesh,vertices=a.mesh.vertices}).ToList();
            var strands=FrutigirGirlHair.SkinAll(hairMeshes,skin.bones,headSkin).Select(h=>new HairPhysics.Strand{joints=h.chain}).ToArray();
            foreach(var (renderer,built) in accessories)
            {
                var mesh=built;
                Vector3[] vertices=mesh.vertices;
                Transform[] bones=skin.bones;
                BoneWeight[] accessoryWeights;
                var hairMesh=hairMeshes.FirstOrDefault(h=>h.name==renderer.name);
                if(hairMesh!=null) { bones=hairMesh.bones; accessoryWeights=hairMesh.weights; }
                else
                {
                    int rigidBone=renderer.name=="Fone" ? headBone :
                        renderer.name=="Boia" ? Array.FindIndex(skin.bones,b=>b.name=="Bip001 Spine1") : -1;
                    accessoryWeights=new BoneWeight[vertices.Length];
                    for(int i=0;i<vertices.Length;i++)
                    {
                        if(rigidBone>=0) { accessoryWeights[i]=new BoneWeight{boneIndex0=rigidBone,weight0=1}; continue; }
                        int nearest=0; float distance=float.MaxValue;
                        for(int j=0;j<bodyVertices.Length;j++)
                        { float candidate=(vertices[i]-bodyVertices[j]).sqrMagnitude; if(candidate<distance){distance=candidate;nearest=j;} }
                        accessoryWeights[i]=weights[nearest];
                    }
                }
                // Bind poses first: weights naming a bone past the old bind pose count would be dropped.
                mesh.bindposes=bones.Select(b=>b.worldToLocalMatrix).ToArray();
                mesh.boneWeights=accessoryWeights; mesh.RecalculateBounds();
                string meshPath=Generated+"/Meshes/"+mesh.name+".asset";
                var existing=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if(existing==null) AssetDatabase.CreateAsset(mesh,meshPath);
                else { SaveInto(mesh,existing); mesh=existing; }
                var accessory=new GameObject(renderer.name,typeof(SkinnedMeshRenderer)); accessory.transform.SetParent(root.transform,false);
                var skinned=accessory.GetComponent<SkinnedMeshRenderer>(); skinned.sharedMesh=mesh; skinned.bones=bones; skinned.rootBone=skin.rootBone;
                skinned.sharedMaterial=hairMesh!=null?hair:fabric;
                skinned.localBounds=new Bounds(new(0,.85f,0),new(2.5f,3f,2.5f)); skinned.updateWhenOffscreen=true;
            }
            AddScalp(root,skin,bodyVertices,hair);
            var hairPhysics=root.GetComponent<HairPhysics>(); if(hairPhysics==null) hairPhysics=root.AddComponent<HairPhysics>();
            var hairColliders=FrutigirGirlHair.FitColliders(skin.bones,bodyVertices,weights)
                .Concat(FrutigirGirlHair.FitRing(ringVertices,skin.bones.First(b=>b.name=="Bip001 Spine1"))).ToArray();
            hairPhysics.Configure(strands,hairColliders); hairPhysics.ApplyDefaultTuning();
            // The humanoid avatar, the animator controller and PlayerVisuals' calibration come from PlayerAnimatorBuilder below.
            var animator=root.GetComponent<Animator>(); if(animator==null) animator=root.AddComponent<Animator>();
            animator.applyRootMotion=false; animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            animator.avatar=FrutigirGirlHumanoid.BuildAvatar(root);
            var visuals=root.GetComponent<PlayerVisuals>(); if(visuals==null) visuals=root.AddComponent<PlayerVisuals>();
            Set(visuals,"animator",animator);
            if(AssetDatabase.LoadAssetAtPath<GameObject>(ToolAuthoring.HammerModel)!=null) ToolAuthoring.AttachTools(root);
            if(AssetDatabase.LoadAssetAtPath<GameObject>(FishingAuthoring.RodModel)!=null) FishingAuthoring.AttachPresenter(root);
            root.transform.localPosition=new(0,-1.09f,0); root.transform.localRotation=Quaternion.identity; root.transform.localScale=Vector3.one*1.2f;
            PrefabUtility.SaveAsPrefabAsset(root,PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        PlayerAnimatorBuilder.BuildAll();
        foreach(string path in new[]{"Assets/_Project/Prefabs/Player/Player.prefab","Assets/_Project/Prefabs/Player/RemotePlayer.prefab"})
        {
            var player=PrefabUtility.LoadPrefabContents(path);
            try { ConfigureVisualInstance(player); PrefabUtility.SaveAsPrefabAsset(player,path); }
            finally { PrefabUtility.UnloadPrefabContents(player); }
        }
        foreach(var player in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            if(player.GetComponentInChildren<PlayerVisuals>(true)!=null) ConfigureVisualInstance(player);
        AssetDatabase.SaveAssets();
        var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene); UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
    }

    private static void ConfigureVisualInstance(GameObject player)
    {
        foreach(var visual in player.GetComponentsInChildren<PlayerVisuals>(true))
        {
            visual.name="FrutigirGirl"; visual.transform.localScale=Vector3.one*1.2f; visual.transform.localPosition=new(0,-1.09f,0);
            PrefabUtility.RecordPrefabInstancePropertyModifications(visual.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(visual.gameObject);
        }
    }
    /// <summary>Near-black navy: the hair reads dark against the pale Aero sky, with a cool sheen.</summary>
    public static readonly Color HairColor=new(.055f,.065f,.11f);
    public const float HairSmoothness=.55f;

    private static void AddScalp(GameObject root,SkinnedMeshRenderer skin,Vector3[] bodyVertices,Material hair)
    {
        Vector3[] normals=skin.sharedMesh.normals.Select(n=>skin.transform.TransformDirection(n).normalized).ToArray();
        int head=Array.FindIndex(skin.bones,b=>b.name==FrutigirGirlHair.HeadBone);
        var mesh=FrutigirGirlHair.BuildScalp(skin.sharedMesh,bodyVertices,normals,head);
        if(mesh==null) throw new InvalidOperationException("The body has no head skin behind the hairline for the scalp.");
        mesh.bindposes=skin.bones.Select(b=>b.worldToLocalMatrix).ToArray(); mesh.RecalculateBounds();
        string meshPath=Generated+"/Meshes/"+mesh.name+".asset";
        var existing=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if(existing==null) AssetDatabase.CreateAsset(mesh,meshPath);
        else { SaveInto(mesh,existing); mesh=existing; }
        var scalp=new GameObject(FrutigirGirlHair.ScalpName,typeof(SkinnedMeshRenderer)); scalp.transform.SetParent(root.transform,false);
        var skinned=scalp.GetComponent<SkinnedMeshRenderer>(); skinned.sharedMesh=mesh; skinned.bones=skin.bones; skinned.rootBone=skin.rootBone;
        skinned.sharedMaterial=hair; skinned.localBounds=new Bounds(new(0,.85f,0),new(2.5f,3f,2.5f)); skinned.updateWhenOffscreen=true;
    }

    /// <summary>
    /// Overwrites an existing mesh asset in place (keeping its GUID). CopySerialized keeps the destination's old skin
    /// weights, so the bind poses and weights are set again afterwards.
    /// </summary>
    public static void SaveInto(Mesh built,Mesh existing)
    {
        Matrix4x4[] bindposes=built.bindposes; BoneWeight[] boneWeights=built.boneWeights;
        EditorUtility.CopySerialized(built,existing);
        existing.bindposes=bindposes; existing.boneWeights=boneWeights;
        UnityEngine.Object.DestroyImmediate(built); EditorUtility.SetDirty(existing);
    }

    public static void RestoreBindPose(SkinnedMeshRenderer renderer)
    {
        var matrices=new Dictionary<Transform,Matrix4x4>();
        for(int i=0;i<renderer.bones.Length;i++) matrices[renderer.bones[i]]=renderer.transform.localToWorldMatrix*renderer.sharedMesh.bindposes[i].inverse;
        foreach(var bone in renderer.bones.OrderBy(b=>AnimationUtility.CalculateTransformPath(b,renderer.transform.root).Count(c=>c=='/')))
        { var matrix=matrices[bone]; bone.SetPositionAndRotation(matrix.GetColumn(3),matrix.rotation); bone.localScale=Vector3.one; }
    }
    private static Material CharacterMaterial(string name,Texture2D texture,Color tint,float smoothness=.32f)
    {
        string path=Generated+"/Materials/"+name+".mat";
        var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(material==null) { material=new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material,path); }
        material.SetTexture("_BaseMap",texture); material.SetColor("_BaseColor",tint); material.SetFloat("_Smoothness",smoothness);
        material.SetFloat("_Cull",2); EditorUtility.SetDirty(material); return material;
    }
    private static void Set(UnityEngine.Object target,string field,UnityEngine.Object value)
    { var data=new SerializedObject(target); data.FindProperty(field).objectReferenceValue=value; data.ApplyModifiedPropertiesWithoutUndo(); }
}
