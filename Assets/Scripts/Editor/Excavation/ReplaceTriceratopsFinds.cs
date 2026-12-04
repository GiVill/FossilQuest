using System;
using System.Collections.Generic;
using System.Linq;
using FossilAR.Excavation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FossilAR.Editor
{
    internal static class ReplaceTriceratopsFinds
    {
        private const string Menu = "Tools/FossilAR/Sostituisci i pezzi nelle buche";
        private const string PrefabFolder = "Assets/Prefabs/Fossils";
        private const float GridSize = .0005f;

        private static readonly (string Model, string Prefab, string Pit)[] Finds =
        {
            ("B01_Coda_Triceratopo", "Fossil_Tail", "Buca_01"),
            ("B02_Zampa_anteriore_sinistra_Triceratopo", "Fossil_Foreleg_L", "Buca_02"),
            ("B02_Zampa_anteriore_destra_Triceratopo", "Fossil_Foreleg_R", "Buca_02"),
            ("B03_Zampa_posteriore_sinistra_Triceratopo", "Fossil_Hindleg_L", "Buca_03"),
            ("B03_Zampa_posteriore_destra_Triceratopo", "Fossil_Hindleg_R", "Buca_03"),
            ("B04_Bacino_Triceratopo", "Fossil_Pelvis", "Buca_04"),
            ("B04_Torace_Triceratopo", "Fossil_Torso", "Buca_04"),
            ("B05_Cranio_Triceratopo", "Fossil_Head", "Buca_05")
        };

        private static readonly Vector3[] Axes =
        {
            Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back
        };

        [MenuItem(Menu, true)]
        private static bool CanRun() => !EditorApplication.isPlayingOrWillChangePlaymode &&
            PrefabStageUtility.GetCurrentPrefabStage() == null;

        [MenuItem(Menu)]
        private static void Replace()
        {
            var scene = SceneManager.GetActiveScene();
            try
            {
                var nodes = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true)).ToArray();
                var activeNodes = nodes.Where(node => node.gameObject.activeInHierarchy).ToArray();
                var site = activeNodes.Select(node => node.GetComponent<StratifiedDigSite>()).SingleOrDefault(s => s && s.enabled);
                if (!site)
                    throw new InvalidOperationException("Apri Museum con lo scavo stratificato attivo.");

                var existing = nodes.Select(node => node.GetComponent<FossilAssemblyPiece>())
                    .Where(piece => piece).ToLookup(piece => piece.PartId);
                var plans = new List<(Transform Model, Transform Pit, GameObject Prefab, GameObject Existing, Vector3 Position, Quaternion Rotation)>();
                var pits = site.GetComponentsInChildren<Transform>();
                foreach (var find in Finds)
                {
                    var pit = FindNamed(pits, find.Pit);
                    var units = pit.lossyScale;
                    if (units.x <= 0 || Mathf.Abs(units.x - units.y) > .0001f || Mathf.Abs(units.x - units.z) > .0001f)
                        throw new InvalidOperationException($"La buca {find.Pit} richiede una scala positiva uniforme.");

                    string path = $"{PrefabFolder}/{find.Prefab}.prefab";
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (!prefab || !prefab.TryGetComponent<FossilAssemblyPiece>(out var piece))
                        throw new InvalidOperationException($"Prefab {find.Prefab} assente o non configurato.");
                    var instances = existing[piece.PartId];
                    if (instances.Count() > 1)
                        throw new InvalidOperationException($"Ci sono più istanze di {find.Prefab} nella scena.");
                    var instance = instances.SingleOrDefault();
                    var model = FindNamed(activeNodes, find.Model, allowMissing: instance && instance.transform.IsChildOf(pit));
                    if (!model)
                        continue;
                    if (pit == model || pit.IsChildOf(model) || (instance && instance.transform == model))
                        throw new InvalidOperationException($"Il modello {find.Model} deve essere separato dalla buca e dal prefab raccoglibile.");

                    var reference = FossilConvexGeometry.Read(model.gameObject, null).vertices;
                    var shape = instance ? FossilConvexGeometry.Read(instance.gameObject, null).vertices : ReadPrefabShape(path);
                    var referenceBounds = BoundsOf(reference);
                    var shapeBounds = BoundsOf(shape);
                    var correction = MatchOrientation(reference, referenceBounds, shape, shapeBounds, find.Model);
                    var rotation = model.rotation * correction;
                    var center = model.position + model.rotation * referenceBounds.center;
                    var shapeScale = instance ? 1f : units.x;
                    plans.Add((model, pit, prefab, instance ? instance.gameObject : null,
                        center - rotation * (shapeBounds.center * shapeScale), rotation));
                }

                if (plans.Count == 0)
                {
                    Debug.Log("Gli otto prefab sono già presenti nelle rispettive buche.");
                    return;
                }

                Undo.IncrementCurrentGroup();
                int group = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("Sostituisci i pezzi del Triceratopo nelle buche");
                try
                {
                    foreach (var (model, pit, prefab, existingObject, position, rotation) in plans)
                    {
                        var instance = existingObject;
                        if (!instance)
                        {
                            instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, pit);
                            if (!instance)
                                throw new InvalidOperationException($"Creazione di {prefab.name} non riuscita.");
                            Undo.RegisterCreatedObjectUndo(instance, "Inserisci reperto raccoglibile");
                        }
                        else if (instance.transform.parent != pit)
                        {
                            Undo.SetTransformParent(instance.transform, pit, "Sposta reperto nella buca");
                        }

                        Undo.RecordObject(instance.transform, "Posiziona reperto");
                        instance.transform.SetPositionAndRotation(position, rotation);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
                        Undo.RecordObject(model.gameObject, "Nascondi il modello di riferimento");
                        model.gameObject.SetActive(false);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(model.gameObject);
                    }
                }
                catch
                {
                    Undo.RevertAllDownToGroup(group);
                    throw;
                }

                Undo.CollapseUndoOperations(group);
                EditorSceneManager.MarkSceneDirty(scene);
                Debug.Log($"{plans.Count} prefab posizionati nelle buche. Controlla il risultato e salva Museum. Ctrl+Z annulla l'operazione.");
            }
            catch (Exception error)
            {
                Debug.LogError("Sostituzione dei pezzi nelle buche: " + error.Message);
            }
        }

        private static Transform FindNamed(IEnumerable<Transform> nodes, string name, bool allowMissing = false)
        {
            var matches = nodes.Where(node => node.name == name).Take(2).ToArray();
            if (allowMissing && matches.Length == 0)
                return null;
            if (matches.Length != 1)
                throw new InvalidOperationException($"Atteso un solo oggetto attivo chiamato {name}. Trovati {matches.Length}.");
            return matches[0];
        }

        private static Vector3[] ReadPrefabShape(string path)
        {
            var contents = PrefabUtility.LoadPrefabContents(path);
            try
            {
                return FossilConvexGeometry.Read(contents, null).vertices;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static Bounds BoundsOf(Vector3[] vertices)
        {
            var bounds = new Bounds(vertices[0], Vector3.zero);
            foreach (var vertex in vertices)
                bounds.Encapsulate(vertex);
            return bounds;
        }

        private static Quaternion MatchOrientation(Vector3[] reference, Bounds referenceBounds, Vector3[] shape, Bounds shapeBounds, string name)
        {
            // FBX and glTF can express the same mesh with different local axes.
            // Compare normalized vertices so a scene reference scaled by hand cannot resize the prefab.
            float referenceSize = referenceBounds.size.magnitude;
            float shapeSize = shapeBounds.size.magnitude;
            if (referenceSize < .001f || shapeSize < .001f)
                throw new InvalidOperationException($"Geometria vuota per {name}.");

            var referenceGrid = new HashSet<Vector3Int>();
            foreach (var vertex in reference)
                referenceGrid.Add(GridPoint((vertex - referenceBounds.center) / referenceSize));

            int sampleInterval = Mathf.Max(1, shape.Length / 256);
            var samples = shape.Where((_, index) => index % sampleInterval == 0)
                .Select(vertex => (vertex - shapeBounds.center) / shapeSize).ToArray();
            var matches = new List<Quaternion>();
            foreach (var forward in Axes)
            foreach (var up in Axes)
            {
                if (Vector3.Dot(forward, up) != 0) continue;
                var rotation = Quaternion.LookRotation(forward, up);
                int matching = samples.Count(vertex => referenceGrid.Contains(GridPoint(rotation * vertex)));
                if (matching >= samples.Length * .85f)
                    matches.Add(rotation);
            }

            if (matches.Count != 1)
                throw new InvalidOperationException($"Orientamento del prefab non verificato per {name}. Controlla che sia il modello originale.");
            return matches[0];
        }

        private static Vector3Int GridPoint(Vector3 point) => Vector3Int.RoundToInt(point / GridSize);
    }
}
