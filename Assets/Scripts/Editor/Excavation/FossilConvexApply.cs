using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.Editor
{
    public static class FossilConvexApply
    {
        public const string GroupName="COL_FossilConvex";
        public const string AssetFolder="Assets/Generated/FossilColliders";

        public static void Validate(FossilConvexResult result,FossilConvexRequest request)
        {
            if(result?.parts==null || result.parts.Length==0 || result.parts.Length>request.settings.maxHulls)
                throw new InvalidOperationException("Numero di volumi generati non valido.");
            foreach(var part in result.parts)
            {
                if(part.vertices==null || part.indices==null || part.vertices.Length<4 || part.vertices.Length>request.settings.maxVertices ||
                    part.indices.Length<12 || part.indices.Length%3!=0 || part.indices.Length/3>255 ||
                    part.vertices.Any(v=>!FossilConvexGeometry.Finite(v)) || part.indices.Any(i=>i<0 || i>=part.vertices.Length))
                    throw new InvalidOperationException("Mesh convessa generata non valida.");
            }
        }
        public static Mesh[] PreviewMeshes(FossilConvexResult result,float divisor=1)
        {
            var meshes=new Mesh[result.parts.Length];
            try
            {
                for(int i=0;i<meshes.Length;i++)
                {
                    var part=result.parts[i];
                    var mesh=new Mesh{name="Hull_"+i.ToString("D3")}; meshes[i]=mesh;
                    mesh.vertices=part.vertices.Select(v=>v/divisor).ToArray(); mesh.triangles=part.indices;
                    mesh.RecalculateBounds();
                }
                return meshes;
            }
            catch { foreach(var mesh in meshes) if(mesh!=null) UnityEngine.Object.DestroyImmediate(mesh); throw; }
        }

        public static string Apply(GameObject root,FossilConvexRequest request,FossilConvexResult result,string inputHash,bool disableOthers)
        {
            FossilConvexGeometry.ValidateTarget(root); Validate(result,request);
            var old=OwnedGroup(root,GroupName,false); var legacy=OwnedGroup(root,"COL_FossilSpheres",true);
            bool Old(Collider c)=>(old!=null && c.transform.IsChildOf(old)) || (legacy!=null && c.transform.IsChildOf(legacy));
            var others=root.GetComponentsInChildren<Collider>(true).Where(c=>!Old(c)).ToArray();
            var grab=root.GetComponent<XRGrabInteractable>();
            bool discovery=grab!=null && grab.colliders.Count==0;
            var registered=grab==null ? new List<Collider>() : grab.colliders.Where(c=>c!=null && !Old(c)).ToList();
            var material=others.FirstOrDefault(c=>c.enabled && !c.isTrigger)?.sharedMaterial;
            string safe=new string(root.name.Select(c=>char.IsLetterOrDigit(c)||c=='_'||c=='-'?c:'_').Take(40).ToArray());
            if(string.IsNullOrEmpty(safe)) safe="Fossil";
            EnsureFolder(AssetFolder);
            string path=AssetFolder+"/"+safe+"_"+inputHash.Substring(0,16)+".asset";
            bool created=false;
            Mesh[] assets;
            if(AssetDatabase.LoadMainAssetAtPath(path)!=null)
            {
                assets=AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().OrderBy(m=>m.name,StringComparer.Ordinal).ToArray();
                bool matches=assets.Length==result.parts.Length;
                if(matches) for(int i=0;i<assets.Length;i++)
                {
                    var vertices=assets[i].vertices; var indices=assets[i].triangles; var part=result.parts[i];
                    if(vertices.Length!=part.vertices.Length || !indices.SequenceEqual(part.indices) ||
                        vertices.Where((v,j)=>(v-part.vertices[j]/request.rootScale).sqrMagnitude>1e-12f).Any()) {matches=false; break;}
                }
                if(!matches) { path=AssetDatabase.GenerateUniqueAssetPath(path); assets=null; }
            }
            else assets=null;
            Undo.IncrementCurrentGroup(); int undo=Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Genera collisione convessa fossile");
            try
            {
                if(assets==null)
                {
                    assets=PreviewMeshes(result,request.rootScale); created=true;
                    AssetDatabase.CreateAsset(assets[0],path);
                    for(int i=1;i<assets.Length;i++) AssetDatabase.AddObjectToAsset(assets[i],assets[0]);
                    AssetDatabase.SaveAssetIfDirty(assets[0]);
                }
                if(grab!=null) Undo.RegisterCompleteObjectUndo(grab,"Aggiorna collider del Grab");
                if(old!=null) Undo.DestroyObjectImmediate(old.gameObject);
                if(legacy!=null) Undo.DestroyObjectImmediate(legacy.gameObject);
                if(disableOthers) foreach(var collider in others)
                    if(collider.enabled && !collider.isTrigger)
                    { Undo.RecordObject(collider,"Disattiva collider precedente"); collider.enabled=false; PrefabUtility.RecordPrefabInstancePropertyModifications(collider); }
                var group=new GameObject(GroupName); SceneManager.MoveGameObjectToScene(group,root.scene);
                Undo.RegisterCreatedObjectUndo(group,"Crea gruppo collisione convessa");
                group.layer=root.layer; group.transform.SetParent(root.transform,false);
                var colliders=new List<Collider>();
                foreach(var mesh in assets)
                {
                    var collider=Undo.AddComponent<MeshCollider>(group);
                    collider.convex=true; collider.sharedMesh=mesh; collider.isTrigger=false; collider.sharedMaterial=material;
                    collider.contactOffset=.003f;
                    Physics.BakeMesh(mesh.GetEntityId(),true,collider.cookingOptions);
                    colliders.Add(collider);
                }
                if(grab!=null)
                {
                    if(discovery) registered=others.Where(c=>c.enabled && !c.isTrigger).ToList();
                    else if(disableOthers) registered.RemoveAll(c=>!c.isTrigger && !c.enabled);
                    registered.AddRange(colliders);
                    var serialized=new SerializedObject(grab); var property=serialized.FindProperty("m_Colliders");
                    property.arraySize=registered.Count;
                    for(int i=0;i<registered.Count;i++) property.GetArrayElementAtIndex(i).objectReferenceValue=registered[i];
                    serialized.ApplyModifiedPropertiesWithoutUndo(); PrefabUtility.RecordPrefabInstancePropertyModifications(grab);
                }
                EditorSceneManager.MarkSceneDirty(root.scene); Undo.CollapseUndoOperations(undo); SceneView.RepaintAll();
                Debug.Log("FOSSIL_CONVEX_CREATED: "+assets.Length+" Mesh Collider convessi. Mesh salvate in "+path+". Ctrl+Z annulla la modifica della scena.",root);
                return path;
            }
            catch
            {
                Undo.RevertAllDownToGroup(undo);
                if(created)
                {
                    AssetDatabase.DeleteAsset(path);
                    if(assets!=null) foreach(var mesh in assets)
                        if(mesh!=null && !EditorUtility.IsPersistent(mesh)) UnityEngine.Object.DestroyImmediate(mesh);
                }
                throw;
            }
        }
        public static Transform OwnedGroup(GameObject root,string name,bool spheres)
        {
            var candidates=root.transform.Cast<Transform>().Where(t=>t.name==name).ToArray();
            if(candidates.Length>1) throw new InvalidOperationException("Gruppi collider duplicati: "+name);
            if(candidates.Length==0) return null;
            var group=candidates[0];
            if(group.childCount!=0 || group.GetComponents<Component>().Any(c=>!(c is Transform) && !(spheres ? c is SphereCollider : c is MeshCollider)))
                throw new InvalidOperationException(name+" contiene componenti estranei. Rinominalo per conservarlo.");
            return group;
        }
        static void EnsureFolder(string path)
        {
            var parts=path.Split('/'); string current=parts[0];
            for(int i=1;i<parts.Length;i++) { string next=current+"/"+parts[i]; if(!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current,parts[i]); current=next; }
        }
    }
}
