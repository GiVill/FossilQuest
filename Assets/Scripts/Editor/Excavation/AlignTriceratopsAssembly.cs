using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FossilAR.Editor
{
    // Explicit menu only. The eight exported anchors determine one common
    // transform; individual pieces, sockets and mesh assets are never edited.
    public static class AlignTriceratopsAssembly
    {
        static readonly string[] Parts = { "Head", "Torso", "Pelvis", "Tail", "Foreleg_L", "Foreleg_R", "Hindleg_L", "Hindleg_R" };
        [Serializable] class Report
        {
            public Vector3 localPosition, localEulerAngles, localScale;
            public float maximumAnchorErrorMeters;
            public int matchedAnchors;
        }

        [MenuItem("Tools/FossilAR/Allinea puzzle Triceratops alla base")]
        static void Run()
        {
            if (Application.isPlaying) { Debug.LogWarning("Esci da Play Mode prima dell'allineamento."); return; }
            try
            {
                var station = Selection.activeTransform;
                while (station != null && station.name != "TriceratopsStation") station = station.parent;
                if (station == null)
                {
                    var candidates=SceneManager.GetActiveScene().GetRootGameObjects()
                        .SelectMany(root=>root.GetComponentsInChildren<Transform>(true))
                        .Where(t=>t.name=="TriceratopsStation").ToArray();
                    if (candidates.Length==1) station=candidates[0];
                    else throw new InvalidOperationException("Apri la scena Museum. Se contiene piu stazioni, seleziona TriceratopsStation nella Hierarchy.");
                }
                var children = station.Cast<Transform>().ToArray();
                var puzzle = children.Single(t => t.GetComponentsInChildren<Transform>(true).Any(n=>n.name=="Piece_Head"));
                var nodes = station.GetComponentsInChildren<Transform>(true);
                var pieces = Parts.Select(id=>puzzle.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Piece_"+id)).ToArray();
                var sockets = Parts.Select(id=>nodes.Single(t=>t.name=="Socket_"+id)).ToArray();
                var a = pieces.Select(t=>t.position).ToArray();
                var b = sockets.Select(t=>t.position).ToArray();
                if (a.Any(v=>!Finite(v)) || b.Any(v=>!Finite(v))) throw new InvalidOperationException("Coordinate non valide.");
                var parentScale = station.lossyScale;
                if (parentScale.x<=0 || Mathf.Abs(parentScale.x-parentScale.y)>.0001f || Mathf.Abs(parentScale.x-parentScale.z)>.0001f)
                    throw new InvalidOperationException("TriceratopsStation deve avere scala positiva uniforme.");
                int start=0, end=1;
                for (int i=0;i<a.Length;i++) for (int j=i+1;j<a.Length;j++)
                    if ((a[j]-a[i]).sqrMagnitude>(a[end]-a[start]).sqrMagnitude) { start=i; end=j; }
                var axisA=a[end]-a[start]; var axisB=b[end]-b[start];
                if (axisA.magnitude<.001f || axisB.magnitude<.001f) throw new InvalidOperationException("Ancore coincidenti.");
                int up=Enumerable.Range(0,a.Length).OrderByDescending(i=>Vector3.Cross(axisA,a[i]-a[start]).sqrMagnitude).First();
                var upA=a[up]-a[start]; var upB=b[up]-b[start];
                if (Vector3.Cross(axisA,upA).magnitude<.0001f || Vector3.Cross(axisB,upB).magnitude<.0001f)
                    throw new InvalidOperationException("Ancore insufficienti per determinare la rotazione.");
                var rotation=Quaternion.LookRotation(axisB,upB)*Quaternion.Inverse(Quaternion.LookRotation(axisA,upA));
                var scale=axisB.magnitude/axisA.magnitude;
                float maximumError=0;
                for (int i=0;i<a.Length;i++)
                    maximumError=Mathf.Max(maximumError,Vector3.Distance(b[start]+rotation*(a[i]-a[start])*scale,b[i]));
                // Reject mismatched revisions or mirroring instead of deforming
                // separate bones to disguise an incompatible model.
                if (maximumError>.001f)
                    throw new InvalidOperationException("Gli otto pezzi non coincidono con le ancore: errore "+maximumError.ToString("F4")+" m. Nessuna modifica applicata.");
                var position=b[start]+rotation*(puzzle.position-a[start])*scale;
                var orientation=rotation*puzzle.rotation;
                Undo.RecordObject(puzzle,"Allinea puzzle Triceratops alla base");
                puzzle.localScale*=scale;
                puzzle.SetPositionAndRotation(position,orientation);
                PrefabUtility.RecordPrefabInstancePropertyModifications(puzzle);
                EditorSceneManager.MarkSceneDirty(station.gameObject.scene);
                SceneView.RepaintAll();
                var report=new Report { localPosition=puzzle.localPosition,localEulerAngles=puzzle.localEulerAngles,
                    localScale=puzzle.localScale,maximumAnchorErrorMeters=maximumError,matchedAnchors=a.Length };
                Directory.CreateDirectory("Temp/ExcavationCompile");
                File.WriteAllText("Temp/ExcavationCompile/triceratops_alignment.json",JsonUtility.ToJson(report,true));
                Debug.Log("TRICERATOPS_ALIGNED: 8 ancore, errore massimo "+(maximumError*1000).ToString("F3")+
                    " mm. Modificato solo il contenitore del puzzle. Salva la scena; Ctrl+Z annulla.",puzzle);
            }
            catch (Exception error) { Debug.LogError("Allineamento Triceratops: "+error.Message); }
        }

        static bool Finite(Vector3 p) => !float.IsNaN(p.x) && !float.IsInfinity(p.x) &&
            !float.IsNaN(p.y) && !float.IsInfinity(p.y) && !float.IsNaN(p.z) && !float.IsInfinity(p.z);
    }
}
