using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FossilAR.Excavation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Object=UnityEngine.Object;

namespace FossilAR.Editor
{
    public static class TriceratopsAssemblySetup
    {
        internal const string ModelFolder="Assets/Models/TriceratopsPuzzle/Final/";
        internal const string ControllerPath="Assets/Animations/Triceratops/Triceratops_AssemblyReward.controller";
        internal const string GuidePath="Assets/Materials/Triceratops/AssemblyGuide.mat";
        internal static readonly FossilPartId[] Ids=(FossilPartId[])Enum.GetValues(typeof(FossilPartId));
        internal const string GameplayName="AssemblyGameplay";

        [MenuItem("Tools/FossilAR/Prepara puzzle Triceratops")]
        internal static void Run()
        {
            if(Application.isPlaying){Debug.LogWarning("Esci da Play Mode prima di preparare il puzzle.");return;}
            int undo=-1;
            var originals=new Dictionary<string,string>();
            try
            {
                var station=FindStation();
                var prefabs=LoadFossils();
                var guide=EnsureGuide();var controller=EnsureController();
                // IDs are prefab data, so all future excavation instances inherit them.
                foreach(var id in Ids)
                {
                    string path=AssetDatabase.GetAssetPath(prefabs[(int)id]);originals[path]=File.ReadAllText(path);
                    var contents=PrefabUtility.LoadPrefabContents(path);
                    try
                    {
                        var mesh=contents.GetComponentsInChildren<MeshFilter>(true).Single();
                        var piece=contents.GetComponent<FossilAssemblyPiece>();
                        if(piece==null)piece=contents.AddComponent<FossilAssemblyPiece>();
                        Set(piece,"partId",(int)id);Set(piece,"assemblyPivot",mesh.transform);
                        PrefabUtility.SaveAsPrefabAsset(contents,path);
                    }
                    finally{PrefabUtility.UnloadPrefabContents(contents);}
                }
                prefabs=LoadFossils();
                Undo.IncrementCurrentGroup();undo=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Prepara puzzle Triceratops");
                var existing=station.Find(GameplayName);
                if(existing==null) Build(station,prefabs,guide,controller,true);
                else if(existing.GetComponent<TriceratopsAssemblyStation>()==null)
                    throw new InvalidOperationException("AssemblyGameplay contiene un oggetto diverso: rinominalo prima di preparare il puzzle.");
                else ValidateInstalled(existing.GetComponent<TriceratopsAssemblyStation>());
                ConfigureDigSite(station.gameObject.scene,prefabs);
                int hidden=DisablePreparationCopies(station.gameObject.scene,prefabs);
                EditorSceneManager.MarkSceneDirty(station.gameObject.scene);Undo.CollapseUndoOperations(undo);
                originals.Clear();
                Debug.Log("TRICERATOPS_ASSEMBLY_READY: 8 fossili, 8 incastri e premio RiseUp → Roar. "+
                    "Copie di preparazione disattivate: "+hidden+". Salva la scena con Ctrl+S; Ctrl+Z annulla la configurazione della scena.",station);
            }
            catch(Exception error)
            {
                if(undo>=0){Undo.FlushUndoRecordObjects();Undo.RevertAllDownToGroup(undo);}
                foreach(var item in originals){File.WriteAllText(item.Key,item.Value);AssetDatabase.ImportAsset(item.Key,ImportAssetOptions.ForceUpdate);}
                Debug.LogException(error);
            }
        }

        static Transform FindStation()
        {
            var selected=Selection.activeTransform;
            while(selected!=null && selected.name!="TriceratopsStation")selected=selected.parent;
            if(selected!=null && !EditorUtility.IsPersistent(selected))return selected;
            var scene=SceneManager.GetActiveScene();
            var stations=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<Transform>(true)).Where(t=>t.name=="TriceratopsStation").ToArray();
            if(stations.Length!=1)throw new InvalidOperationException("Apri Museum e seleziona TriceratopsStation nella Hierarchy.");
            return stations[0];
        }
        internal static GameObject[] LoadFossils()
        {
            var result=new GameObject[8];
            foreach(var id in Ids)
            {
                string path="Assets/Prefabs/Fossils/Fossil_"+id+".prefab";
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if(prefab==null || prefab.GetComponent<Rigidbody>()==null || prefab.GetComponent<XRGrabInteractable>()==null ||
                   prefab.GetComponentsInChildren<Rigidbody>(true).Length!=1 || prefab.GetComponentsInChildren<XRGrabInteractable>(true).Length!=1)
                    throw new InvalidOperationException("Prefab fossile incompleto: "+path);
                if(!prefab.activeSelf)throw new InvalidOperationException("Il prefab del fossile deve essere attivo: "+path);
                var meshes=prefab.GetComponentsInChildren<MeshFilter>(true);
                if(meshes.Length!=1 || meshes[0].sharedMesh==null)throw new InvalidOperationException("Serve la mesh del singolo pezzo: "+path);
                if(!prefab.GetComponentsInChildren<Collider>(true).Any(c=>c.enabled && !c.isTrigger && c.gameObject.activeSelf))
                    throw new InvalidOperationException("Manca un collider solido attivo: "+path);
                if(prefab.GetComponentsInChildren<MeshCollider>(true).Any(c=>c.enabled && (!c.convex || c.sharedMesh==null)))
                    throw new InvalidOperationException("Collider mesh non convesso o senza mesh: "+path);
                result[(int)id]=prefab;
            }
            return result;
        }
        internal static AnimationClip FindClip(string name)
        {
            var clips=AssetDatabase.LoadAllAssetsAtPath(ModelFolder+"Triceratops_Animated.fbx").OfType<AnimationClip>()
                .Where(c=>!c.name.StartsWith("__preview",StringComparison.Ordinal)).ToArray();
            var matches=clips.Where(c=>c.length>0 && (c.name==name || c.name.EndsWith("|"+name,StringComparison.Ordinal) ||
                c.name.EndsWith("_"+name,StringComparison.Ordinal))).ToArray();
            if(matches.Length==0)
                throw new InvalidOperationException("Clip "+name+" non trovata. Clip importate: "+string.Join(", ",clips.Select(c=>c.name)));
            if(matches.Length==1)
                return matches[0];

            // Blender NLA exports can produce multiple takes per clip name (empty wrapper nodes vs
            // the actual armature rig). Pick the take that actually animates bones/transforms.
            AnimationClip best=null;
            int bestMoving=-1, bestTotal=-1;
            bool bestIsRig=false;
            foreach(var clip in matches)
            {
                var bindings=AnimationUtility.GetCurveBindings(clip);
                int moving=0;
                for(int i=0;i<bindings.Length;i++)
                {
                    var curve=AnimationUtility.GetEditorCurve(clip,bindings[i]);
                    if(curve==null || curve.length<2)continue;
                    float min=float.PositiveInfinity, max=float.NegativeInfinity;
                    var keys=curve.keys;
                    for(int k=0;k<keys.Length;k++)
                    {
                        float v=keys[k].value;
                        if(v<min)min=v;
                        if(v>max)max=v;
                    }
                    if(max-min>1e-4f)moving++;
                }
                bool isRig=clip.name.StartsWith("Triceratops_FinalRig|",StringComparison.Ordinal);
                if(moving>bestMoving ||
                   (moving==bestMoving && isRig && !bestIsRig) ||
                   (moving==bestMoving && isRig==bestIsRig && bindings.Length>bestTotal))
                {
                    best=clip;bestMoving=moving;bestTotal=bindings.Length;bestIsRig=isRig;
                }
            }
            if(best==null || bestMoving<=0)
                throw new InvalidOperationException("Nessuna clip "+name+" contiene curve animate. Clip importate: "+string.Join(", ",matches.Select(c=>c.name)));
            return best;
        }
        static AnimatorController EnsureController()
        {
            var rise=FindClip("RiseUp");var roar=FindClip("Roar");
            var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if(controller!=null)
            {
                var states=controller.layers[0].stateMachine.states;
                if(!states.Any(s=>s.state.name=="RiseUp" && s.state.motion==rise) || !states.Any(s=>s.state.name=="Roar" && s.state.motion==roar))
                    throw new InvalidOperationException("Il controller del premio esistente è diverso da quello previsto: "+ControllerPath);
                return controller;
            }
            EnsureFolders(ControllerPath);
            controller=AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            var machine=controller.layers[0].stateMachine;
            var first=machine.AddState("RiseUp");first.motion=rise;first.writeDefaultValues=false;
            var second=machine.AddState("Roar");second.motion=roar;second.writeDefaultValues=false;
            machine.defaultState=first;
            var transition=first.AddTransition(second);transition.hasExitTime=true;transition.exitTime=1;
            transition.hasFixedDuration=true;transition.duration=.12f;transition.offset=0;
            AssetDatabase.SaveAssetIfDirty(controller);return controller;
        }
        static Material EnsureGuide()
        {
            var material=AssetDatabase.LoadAssetAtPath<Material>(GuidePath);if(material!=null)return material;
            var shader=Shader.Find("Universal Render Pipeline/Unlit");
            if(shader==null)throw new InvalidOperationException("Shader URP Unlit non disponibile per la guida.");
            material=new Material(shader){name="AssemblyGuide",renderQueue=(int)RenderQueue.Transparent};
            material.SetColor("_BaseColor",new Color(.15f,.85f,1,.22f));material.SetFloat("_Surface",1);material.SetFloat("_Blend",0);
            material.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);material.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite",0);material.SetOverrideTag("RenderType","Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");material.SetShaderPassEnabled("ShadowCaster",false);
            EnsureFolders(GuidePath);AssetDatabase.CreateAsset(material,GuidePath);AssetDatabase.SaveAssetIfDirty(material);return material;
        }
        internal static TriceratopsAssemblyStation Build(Transform station,GameObject[] prefabs,Material guide,RuntimeAnimatorController controller,bool undo)
        {
            var anchors=Ids.Select(id=>station.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Socket_"+id)).ToArray();
            var puzzleCandidates=station.Cast<Transform>().Where(t=>t.GetComponentsInChildren<MeshFilter>(true).Count(m=>m.name.StartsWith("Piece_",StringComparison.Ordinal))==8).ToArray();
            if(puzzleCandidates.Length!=1)throw new InvalidOperationException("Serve il modello Triceratops_Puzzle con gli otto Piece_* sotto TriceratopsStation.");
            var puzzle=puzzleCandidates[0];
            var models=Ids.Select(id=>puzzle.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Piece_"+id)).ToArray();
            Fit(puzzle,models,anchors,station,undo);
            for(int i=0;i<8;i++)
            {
                var mesh=models[i].GetComponent<MeshFilter>();var source=prefabs[i].GetComponentsInChildren<MeshFilter>(true).Single();
                if(mesh==null || mesh.sharedMesh!=source.sharedMesh || Vector3.Distance(mesh.transform.lossyScale,source.transform.lossyScale)>.001f)
                    throw new InvalidOperationException("Mesh o scala del prefab diversa dal puzzle: "+Ids[i]);
            }
            if(!puzzle.gameObject.activeSelf){if(undo)Undo.RecordObject(puzzle.gameObject,"Attiva riferimenti puzzle");puzzle.gameObject.SetActive(true);}
            var root=NewObject(GameplayName,station,undo);
            var assembly=Add<TriceratopsAssemblyStation>(root,undo);var slots=new TriceratopsAssemblySocket[8];
            for(int i=0;i<8;i++)
            {
                var node=NewObject("Slot_"+Ids[i],root.transform,undo);slots[i]=Add<TriceratopsAssemblySocket>(node,undo);
                Set(slots[i],"partId",i);Set(slots[i],"anchor",anchors[i]);Set(slots[i],"assembledModel",models[i]);Set(slots[i],"guideMaterial",guide);
                var source=prefabs[i].GetComponentsInChildren<MeshRenderer>(true).Single();
                foreach(var renderer in models[i].GetComponentsInChildren<MeshRenderer>(true))
                {
                    if(undo)Undo.RecordObject(renderer,"Prepara visualizzazione pezzo montato");
                    renderer.sharedMaterials=source.sharedMaterials;renderer.enabled=false;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
            }
            var animatedAsset=AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder+"Triceratops_Animated.fbx");
            if(animatedAsset==null)throw new InvalidOperationException("Modello animato del premio mancante.");
            var animated=(GameObject)PrefabUtility.InstantiatePrefab(animatedAsset,station.gameObject.scene);
            if(undo)Undo.RegisterCreatedObjectUndo(animated,"Aggiungi premio animato");
            animated.name="Triceratops_RewardModel";animated.transform.SetParent(root.transform,false);
            // Animated FBX has an identity wrapper above FinalRoot (-90 X),
            // whereas Puzzle FBX imports FinalRoot itself as its root (-90 X).
            // Transfer the common module frame, not the puzzle root's converted TRS.
            var puzzleAsset=AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder+"Triceratops_Puzzle.fbx");
            var importRoot=puzzleAsset.transform;
            float frameScale=puzzle.lossyScale.x/importRoot.lossyScale.x;
            var frameRotation=puzzle.rotation*Quaternion.Inverse(importRoot.rotation);
            var framePosition=puzzle.position-frameRotation*(importRoot.position*frameScale);
            animated.transform.SetPositionAndRotation(framePosition+frameRotation*(animatedAsset.transform.position*frameScale),
                frameRotation*animatedAsset.transform.rotation);
            animated.transform.localScale=animatedAsset.transform.localScale*(frameScale/root.transform.lossyScale.x);
            // Unity's missing native component can be a managed wrapper that
            // compares equal to null. ?? only checks CLR null and skips Add.
            var animator=animated.GetComponent<Animator>();
            if(animator==null)animator=Add<Animator>(animated,undo);
            if(animator==null)throw new InvalidOperationException("Impossibile aggiungere Animator al modello del premio.");
            if(undo)Undo.RecordObject(animator,"Configura animazione premio");
            animator.runtimeAnimatorController=controller;animator.applyRootMotion=false;animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
            var skeletonMaterial=prefabs[0].GetComponentsInChildren<MeshRenderer>(true).Single().sharedMaterial;
            foreach(var skin in animated.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if(undo)Undo.RecordObject(skin,"Assegna materiale scheletro animato");
                if(skin.sharedMaterials.Length==1 && skeletonMaterial!=null)skin.sharedMaterial=skeletonMaterial;
                PrefabUtility.RecordPrefabInstancePropertyModifications(skin);
            }
            animated.SetActive(false);
            var sequence=Add<TriceratopsRewardSequence>(root,undo);
            var audio=Add<AudioSource>(root,undo);audio.playOnAwake=false;audio.spatialBlend=1;audio.dopplerLevel=0;audio.minDistance=1;audio.maxDistance=12;
            Set(sequence,"animatedModel",animated);Set(sequence,"animator",animator);Set(sequence,"audioSource",audio);
            Set(assembly,"reward",sequence);SetArray(assembly,"sockets",slots);
            ValidateInstalled(assembly);return assembly;
        }
        static void Fit(Transform puzzle,Transform[] models,Transform[] anchors,Transform station,bool undo)
        {
            var s=station.lossyScale;
            if(s.x<=0 || Mathf.Abs(s.x-s.y)>.0001f || Mathf.Abs(s.x-s.z)>.0001f)throw new InvalidOperationException("La stazione deve avere scala positiva uniforme.");
            var a=models.Select(t=>t.position).ToArray();var b=anchors.Select(t=>t.position).ToArray();int start=0,end=1;
            for(int i=0;i<8;i++)for(int j=i+1;j<8;j++)if((a[j]-a[i]).sqrMagnitude>(a[end]-a[start]).sqrMagnitude){start=i;end=j;}
            var axisA=a[end]-a[start];var axisB=b[end]-b[start];
            int up=Enumerable.Range(0,8).OrderByDescending(i=>Vector3.Cross(axisA,a[i]-a[start]).sqrMagnitude).First();
            if(axisA.magnitude<.001f || axisB.magnitude<.001f || Vector3.Cross(axisA,a[up]-a[start]).magnitude<.0001f)
                throw new InvalidOperationException("Ancore insufficienti per allineare il puzzle.");
            var rotation=Quaternion.LookRotation(axisB,b[up]-b[start])*Quaternion.Inverse(Quaternion.LookRotation(axisA,a[up]-a[start]));
            float scale=axisB.magnitude/axisA.magnitude;
            if(Enumerable.Range(0,8).Any(i=>Vector3.Distance(b[start]+rotation*(a[i]-a[start])*scale,b[i])>.001f))
                throw new InvalidOperationException("Puzzle e otto ancore non corrispondono alla stessa versione.");
            var position=b[start]+rotation*(puzzle.position-a[start])*scale;
            if(undo)Undo.RecordObject(puzzle,"Allinea puzzle alle otto ancore");
            puzzle.localScale*=scale;puzzle.SetPositionAndRotation(position,rotation*puzzle.rotation);
            PrefabUtility.RecordPrefabInstancePropertyModifications(puzzle);
        }
        internal static void ValidateInstalled(TriceratopsAssemblyStation station)
        {
            if(station.Sockets.Length!=8 || station.Sockets.Any(s=>s==null || s.Anchor==null || s.AssembledModel==null) ||
               station.Sockets.Select(s=>s.PartId).Distinct().Count()!=8 || station.Reward==null || station.Reward.Animator==null ||
               station.Reward.Animator.runtimeAnimatorController==null)
                throw new InvalidOperationException("Configurazione della stazione incompleta.");
            if(station.Sockets.Any(s=>Vector3.Distance(s.Anchor.position,s.AssembledModel.position)>.001f))
                throw new InvalidOperationException("I pezzi del puzzle non coincidono con le ancore della base. Riallinea il contenitore del puzzle.");
        }
        static void ConfigureDigSite(Scene scene,GameObject[] prefabs)
        {
            var sites=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<DigSite>(true)).ToArray();
            if(sites.Length!=1)throw new InvalidOperationException("La scena deve contenere un solo Dig Site da collegare agli otto fossili.");
            Undo.RegisterCompleteObjectUndo(sites[0],"Collega gli otto fossili allo scavo");SetArray(sites[0],"fossilPrefabs",prefabs);
            PrefabUtility.RecordPrefabInstancePropertyModifications(sites[0]);
        }
        static int DisablePreparationCopies(Scene scene,GameObject[] prefabs)
        {
            int count=0;
            foreach(var grab in scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<XRGrabInteractable>(true)))
            {
                var source=PrefabUtility.GetCorrespondingObjectFromSource(grab.gameObject);
                if(!grab.gameObject.activeSelf || source==null || !prefabs.Contains(source))continue;
                Undo.RecordObject(grab.gameObject,"Disattiva copia di preparazione fossile");grab.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(grab.gameObject);count++;
            }
            return count;
        }
        internal static GameObject NewObject(string name,Transform parent,bool undo)
        {
            var obj=new GameObject(name);SceneManager.MoveGameObjectToScene(obj,parent.gameObject.scene);
            if(undo)Undo.RegisterCreatedObjectUndo(obj,"Crea "+name);obj.transform.SetParent(parent,false);return obj;
        }
        static T Add<T>(GameObject obj,bool undo)where T:Component=>undo?Undo.AddComponent<T>(obj):obj.AddComponent<T>();
        internal static void Set(Object obj,string name,Object value)
        {var serialized=new SerializedObject(obj);serialized.FindProperty(name).objectReferenceValue=value;serialized.ApplyModifiedPropertiesWithoutUndo();}
        internal static void Set(Object obj,string name,int value)
        {var serialized=new SerializedObject(obj);serialized.FindProperty(name).intValue=value;serialized.ApplyModifiedPropertiesWithoutUndo();}
        internal static void SetArray(Object obj,string name,Object[] values)
        {
            var serialized=new SerializedObject(obj);var property=serialized.FindProperty(name);property.arraySize=values.Length;
            for(int i=0;i<values.Length;i++)property.GetArrayElementAtIndex(i).objectReferenceValue=values[i];serialized.ApplyModifiedPropertiesWithoutUndo();
        }
        static void EnsureFolders(string file)
        {
            string folder=Path.GetDirectoryName(file).Replace('\\','/');var parts=folder.Split('/');string current=parts[0];
            for(int i=1;i<parts.Length;i++){string next=current+"/"+parts[i];if(!AssetDatabase.IsValidFolder(next))AssetDatabase.CreateFolder(current,parts[i]);current=next;}
        }
    }
}
