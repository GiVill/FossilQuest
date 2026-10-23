using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FossilAR.Editor
{
    // Manual command only. Imported mesh assets and scene root placement are preserved.
    public static class CenterFossilModel
    {
        const string Menu = "Tools/FossilAR/Centra modello e adatta Box Collider";

        [MenuItem(Menu)]
        static void CenterAndFit()
        {
            var root = Selection.activeGameObject;
            if (root == null || EditorUtility.IsPersistent(root) || !root.scene.IsValid() || Application.isPlaying)
            {
                Debug.LogWarning("Seleziona il contenitore del fossile nella Hierarchy, fuori da Play Mode.");
                return;
            }
            if (root.GetComponent<MeshFilter>() != null || root.GetComponent<SkinnedMeshRenderer>() != null)
            {
                Debug.LogWarning("Seleziona il contenitore padre, con il modello come figlio, non il modello stesso.", root);
                return;
            }
            var boxes = root.GetComponents<BoxCollider>();
            if (boxes.Length != 1)
            {
                Debug.LogWarning("Il contenitore deve avere un solo Box Collider da adattare.", root);
                return;
            }
            Bounds bounds = default;
            bool found = false;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh != null)
                    Encapsulate(root.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix,
                        filter.sharedMesh.bounds, ref bounds, ref found);
            }
            foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (renderer.sharedMesh != null)
                    Encapsulate(root.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix,
                        renderer.localBounds, ref bounds, ref found);
            }
            if (!found || bounds.size.sqrMagnitude < 1e-10f)
            {
                Debug.LogWarning("Non trovo geometria valida nei figli del contenitore.", root);
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Centra modello fossile e collider");
            var offset = bounds.center;
            foreach (Transform child in root.transform)
            {
                Undo.RecordObject(child, "Centra modello fossile");
                child.localPosition -= offset;
                PrefabUtility.RecordPrefabInstancePropertyModifications(child);
            }
            var box = boxes[0];
            Undo.RecordObject(box, "Adatta Box Collider fossile");
            box.center = Vector3.zero;
            var size = bounds.size;
            box.size = new Vector3(Mathf.Max(.005f, size.x), Mathf.Max(.005f, size.y), Mathf.Max(.005f, size.z));
            PrefabUtility.RecordPrefabInstancePropertyModifications(box);
            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(root.scene);
            SceneView.RepaintAll();
            Debug.Log("Fossile centrato nel contenitore e Box Collider adattato. Salva la scena e il prefab quando sei soddisfatto. Ctrl+Z annulla.", root);
        }

        static void Encapsulate(Matrix4x4 matrix, Bounds local, ref Bounds result, ref bool found)
        {
            for (int i = 0; i < 8; i++)
            {
                var p = matrix.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (!found) { result = new Bounds(p, Vector3.zero); found = true; }
                else result.Encapsulate(p);
            }
        }
    }
}
