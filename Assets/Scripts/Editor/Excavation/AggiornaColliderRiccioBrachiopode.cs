using System.Collections.Generic;
using FossilAR.Excavation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FossilAR.Editor
{
    [InitializeOnLoad]
    internal static class AggiornaColliderRiccioBrachiopode
    {
        private const string Museum = "Assets/Scenes/Museum.unity";
        private const string Models = "Assets/Models/03_Buche/";
        private const string UndoLabel = "Adatta collider dei reperti";

        private static readonly Dictionary<string, string> RockFossilModels = new()
        {
            ["B01_Roccia_01_Perisphinctes_Unity"] = Models + "Buca_01/Rocce/B01_Roccia_01.glb",
            ["B02_Roccia_02_Flexicalymene_Unity"] = Models + "Buca_02/Rocce/B02_Roccia_02.glb",
            ["B03_Roccia_02_Clypeaster_Unity"] = Models + "Buca_03/Rocce/B03_Roccia_02.glb",
            ["B04_Roccia_01_Leptaena_Unity"] = Models + "Buca_04/Rocce/B04_Roccia_01.glb",
            ["B04_Roccia_02_Crenulopteris_Unity"] = Models + "Buca_04/Rocce/B04_Roccia_02.glb",
            ["B05_Roccia_01_Megalodon_Unity"] = Models + "Buca_05/Rocce/B05_Roccia_01.glb",
        };

        private static readonly HashSet<string> BuriedFindModels = new()
        {
            Models + "Buca_01/Reperti/B01_S01_Denario_Romano.glb",
            Models + "Buca_02/Reperti/B02_S01_Tetradramma_Siracusa.glb",
            Models + "Buca_02/Reperti/B02_S02_Vaso_aryballisque.glb",
            Models + "Buca_04/Reperti/B04_S02_Lekythos_MET.glb",
            Models + "Buca_05/Reperti/B05_S02_Kylix.glb",
        };

        static AggiornaColliderRiccioBrachiopode()
        {
            EditorApplication.projectChanged += QueueUpdate;
            EditorSceneManager.sceneOpened += OnSceneOpened;
            QueueUpdate();
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            if (scene.path == Museum)
                QueueUpdate();
        }

        private static void QueueUpdate()
        {
            EditorApplication.delayCall -= UpdateMuseum;
            EditorApplication.delayCall += UpdateMuseum;
        }

        private static void UpdateMuseum()
        {
            var scene = SceneManager.GetSceneByPath(Museum);
            if (EditorApplication.isPlayingOrWillChangePlaymode || !scene.IsValid() || !scene.isLoaded)
                return;

            bool changed = false;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var box in root.GetComponentsInChildren<BoxCollider>(true))
                {
                    if (!box.isTrigger && TryGetModelPath(box, out var modelPath))
                        changed |= TryRefit(box, modelPath);
                }
            }

            if (changed)
                EditorSceneManager.MarkSceneDirty(scene);
        }

        private static bool TryGetModelPath(BoxCollider box, out string path)
        {
            if (RockFossilModels.TryGetValue(box.name, out path))
                return true;

            // Buried finds have their pickup component on a child of the imported prefab.
            if (!box.TryGetComponent<BuriedFossil>(out _))
                return false;

            path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(box.gameObject);
            return BuriedFindModels.Contains(path);
        }

        private static bool TryRefit(BoxCollider box, string modelPath)
        {
            var bounds = new Bounds();
            bool foundMesh = false;
            var toColliderSpace = box.transform.worldToLocalMatrix;

            // A rock's open variant can be inactive in the editor while its fossil still needs a collider.
            foreach (var filter in box.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (!mesh || AssetDatabase.GetAssetPath(mesh) != modelPath ||
                    !filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled)
                    continue;

                var meshBounds = ClodMeshContacts.TransformBounds(mesh.bounds,
                    toColliderSpace * filter.transform.localToWorldMatrix);
                if (foundMesh)
                    bounds.Encapsulate(meshBounds);
                else
                    bounds = meshBounds;
                foundMesh = true;
            }

            if (!foundMesh)
                return false;

            var size = Vector3.Max(bounds.size, Vector3.one * .001f);
            const float toleranceSquared = .00000004f;
            if ((box.size - size).sqrMagnitude <= toleranceSquared &&
                (box.center - bounds.center).sqrMagnitude <= toleranceSquared)
                return false;

            Undo.RecordObject(box, UndoLabel);
            box.center = bounds.center;
            box.size = size;
            PrefabUtility.RecordPrefabInstancePropertyModifications(box);
            return true;
        }
    }
}
