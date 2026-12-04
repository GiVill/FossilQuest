using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FossilAR.Editor
{
    public sealed class FossilConvexColliderWindow : EditorWindow
    {
        [SerializeField] GameObject target;
        [SerializeField] int maximumHulls=16, maximumVertices=64, quality=0;
        [SerializeField] float detailCm=5;
        [SerializeField] bool disableOthers=true, xray=true;
        [SerializeField] string python;
        FossilConvexJob job;
        FossilConvexRequest request;
        FossilConvexResult result;
        string resultHash, message;
        MessageType messageType;
        int stamp;
        Vector3[][] lines;
        Vector2 scroll;
        bool advanced;
        double nextRepaint;

        [MenuItem("Tools/FossilAR/Collider fossile automatico (CoACD)")]
        public static void Open()=>GetWindow<FossilConvexColliderWindow>("Collider automatico");
        void OnEnable()
        {
            minSize=new Vector2(420,440);
            if(string.IsNullOrEmpty(python) || !File.Exists(python))
            {
                python=EditorPrefs.GetString("FossilAR.CoACD.Python",FossilConvexJob.DefaultPython);
                if(!File.Exists(python)) python=FossilConvexJob.DefaultPython;
            }
            EditorApplication.update+=Poll; SceneView.duringSceneGui+=Draw; Undo.undoRedoPerformed+=Invalidate;
            EditorApplication.playModeStateChanged+=PlayModeChanged;
            if(target==null) UseSelection();
        }
        void OnDisable()
        {
            job?.Dispose(); job=null;
            EditorApplication.update-=Poll; SceneView.duringSceneGui-=Draw; Undo.undoRedoPerformed-=Invalidate;
            EditorApplication.playModeStateChanged-=PlayModeChanged;
        }
        void PlayModeChanged(PlayModeStateChange state)
        { if(state==PlayModeStateChange.ExitingEditMode && job!=null) Cancel("Generazione annullata prima di Play Mode."); }
        void Invalidate() { result=null; lines=null; SceneView.RepaintAll(); Repaint(); }
        void UseSelection()
        {
            target=Selection.activeGameObject;
            if(target!=null)
            {
                var grab=target.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>(true);
                var body=target.GetComponentInParent<Rigidbody>(true);
                if(grab!=null) target=grab.gameObject; else if(body!=null) target=body.gameObject;
            }
            Invalidate(); message=null;
        }
        void OnGUI()
        {
            scroll=EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("Collisione automatica CoACD",EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Genera volumi convessi sul PC. Il Quest usa solo le mesh finali. Seleziona un singolo reperto, per esempio Fossil_Head.",MessageType.Info);
            using(new EditorGUI.DisabledScope(job!=null))
            {
                EditorGUI.BeginChangeCheck();
                target=(GameObject)EditorGUILayout.ObjectField("Contenitore",target,typeof(GameObject),true);
                if(GUILayout.Button("Usa selezione della Hierarchy")) UseSelection();
                maximumHulls=EditorGUILayout.IntSlider("Massimo volumi",maximumHulls,1,64);
                detailCm=EditorGUILayout.Slider("Dettaglio richiesto (cm)",detailCm,.1f,20);
                quality=EditorGUILayout.Popup("Qualita generazione",quality,new[]{"Rapida","Standard","Dettagliata"});
                if(EditorGUI.EndChangeCheck()) { Invalidate(); message=null; }
                advanced=EditorGUILayout.Foldout(advanced,"Opzioni",true);
                if(advanced)
                {
                    EditorGUI.BeginChangeCheck(); maximumVertices=EditorGUILayout.IntSlider("Vertici per volume",maximumVertices,8,96);
                    if(EditorGUI.EndChangeCheck()) Invalidate();
                    disableOthers=EditorGUILayout.ToggleLeft("Disattiva gli altri collider solidi",disableOthers);
                    EditorGUILayout.LabelField("Python CoACD (solo Editor)");
                    python=EditorGUILayout.TextField(python);
                    if(GUILayout.Button("Scegli python.exe"))
                    { var selected=EditorUtility.OpenFilePanel("Python con CoACD",Path.GetDirectoryName(python),"exe"); if(!string.IsNullOrEmpty(selected)) {python=selected; EditorPrefs.SetString("FossilAR.CoACD.Python",python);} }
                }
                using(new EditorGUI.DisabledScope(Application.isPlaying || target==null))
                    if(GUILayout.Button("Genera anteprima")) Begin();
            }
            if(job!=null)
            {
                EditorGUILayout.HelpBox(job.Stage+" — "+TimeSpan.FromSeconds(job.Seconds).ToString(@"mm\:ss"),MessageType.Info);
                if(GUILayout.Button("Annulla generazione")) Cancel("Generazione annullata. Collider esistenti invariati.");
            }
            if(result!=null)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Volumi: "+result.parts.Length+" / "+maximumHulls+" — triangoli totali: "+result.totalTriangles);
                if(request.UsesDenseInput)
                    EditorGUILayout.LabelField($"Triangoli del modello: {result.sourceTriangles:N0} → {result.workingTriangles:N0} per CoACD");
                EditorGUILayout.LabelField("Copertura campioni: "+result.coveragePercent.ToString("F1")+" %");
                string excessLabel=request.UsesDenseInput ? "Sporgenza stimata sulla copia" : "Sporgenza stimata";
                EditorGUILayout.LabelField(excessLabel+": "+(result.estimatedExcessMeters*100).ToString("F1")+" cm");
                if(result.coveragePercent<98 || result.estimatedExcessMeters>detailCm*.01f)
                    EditorGUILayout.HelpBox("Controlla i bordi sottili e le cavità nell'anteprima. Per seguire meglio la forma, riduci Dettaglio richiesto. Se raggiungi il limite dei volumi, aumentalo.",MessageType.Warning);
                xray=EditorGUILayout.ToggleLeft("Mostra anteprima attraverso il modello",xray);
                if(GUILayout.Button("Applica collider al fossile")) Apply();
            }
            if(!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message,messageType);
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("Il dettaglio e una soglia dell'algoritmo, non un errore massimo garantito. Le misure sono stime su campioni. Controlla soprattutto corna e cavita; prova le prestazioni nel visore.",MessageType.None);
            EditorGUILayout.LabelField("Applica salva le mesh in Assets/Generated/FossilColliders. Salva poi scena e prefab. Ctrl+Z ripristina i collider precedenti.",EditorStyles.wordWrappedLabel);
            EditorGUILayout.EndScrollView();
        }
        void Begin()
        {
            try
            {
                Invalidate();
                request=FossilConvexGeometry.Read(target,new FossilConvexSettings{maxHulls=maximumHulls,maxVertices=maximumVertices,quality=quality,detailMeters=detailCm*.01f});
                FossilConvexApply.OwnedGroup(target,FossilConvexApply.GroupName,false);
                FossilConvexApply.OwnedGroup(target,"COL_FossilSpheres",true);
                stamp=FossilConvexGeometry.Stamp(target);
                job=new FossilConvexJob(request,python); message=null;
            }
            catch(Exception error) { Fail(error); }
        }
        void Poll()
        {
            if(job==null) return;
            try
            {
                if(job.Seconds>600) { Cancel("Limite di 10 minuti raggiunto. Prova qualita Rapida o un dettaglio meno fine."); return; }
                if(target==null || stamp!=FossilConvexGeometry.Stamp(target)) {Cancel("Il modello e cambiato. Rigenera l'anteprima."); return;}
                if(job.Finished)
                {
                    result=job.Complete(); resultHash=job.InputHash; FossilConvexApply.Validate(result,request);
                    lines=BuildLines(result); job.Dispose(); job=null;
                    message="Anteprima pronta. Nessun collider della scena e stato modificato."; messageType=MessageType.Info;
                    SceneView.RepaintAll(); Repaint();
                }
                else if(EditorApplication.timeSinceStartup>nextRepaint)
                { nextRepaint=EditorApplication.timeSinceStartup+.2; Repaint(); }
            }
            catch(Exception error) { job?.Dispose(); job=null; Invalidate(); Fail(error); }
        }
        void Cancel(string text)
        { job?.Dispose(); job=null; Invalidate(); message=text; messageType=MessageType.Info; Repaint(); }
        void Apply()
        {
            try
            {
                if(target==null || stamp!=FossilConvexGeometry.Stamp(target)) throw new InvalidOperationException("Il modello e cambiato. Genera una nuova anteprima.");
                string path=FossilConvexApply.Apply(target,request,result,resultHash,disableOthers);
                message="Applicati "+result.parts.Length+" collider convessi. Mesh: "+path+". Salva scena e prefab; Ctrl+Z annulla."; messageType=MessageType.Info;
            }
            catch(Exception error) { Fail(error); }
        }
        void Fail(Exception error)
        { message=error.Message; messageType=MessageType.Error; Debug.LogWarning("Collider automatico: "+error.Message,target); Repaint(); }
        static Vector3[][] BuildLines(FossilConvexResult result)
        {
            var lines=new Vector3[result.parts.Length][];
            for(int p=0;p<lines.Length;p++)
            {
                var part=result.parts[p]; var edges=new HashSet<long>(); var list=new List<Vector3>();
                for(int i=0;i<part.indices.Length;i+=3) for(int j=0;j<3;j++)
                {
                    int a=part.indices[i+j],b=part.indices[i+(j+1)%3]; int min=Math.Min(a,b),max=Math.Max(a,b);
                    if(edges.Add(((long)min<<32)|(uint)max)) {list.Add(part.vertices[a]);list.Add(part.vertices[b]);}
                }
                lines[p]=list.ToArray();
            }
            return lines;
        }
        void Draw(SceneView view)
        {
            if(result==null || lines==null || target==null) return;
            if(stamp!=FossilConvexGeometry.Stamp(target)) {Invalidate();return;}
            var previous=Handles.zTest; Handles.zTest=xray?CompareFunction.Always:CompareFunction.LessEqual;
            try
            {
                var matrix=Matrix4x4.TRS(target.transform.position,target.transform.rotation,Vector3.one);
                for(int i=0;i<lines.Length;i++)
                    using(new Handles.DrawingScope(Color.HSVToRGB((i*.618034f)%1,.7f,1),matrix)) Handles.DrawLines(lines[i]);
            }
            finally { Handles.zTest=previous; }
        }
    }
}
