using System;
using System.IO;
using System.Linq;
using FossilAR.Locomotion;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using Object = UnityEngine.Object;

namespace FossilAR.Editor
{
    public static class ComfortSetup
    {
        const string Folder = "Assets/Prefabs/Locomotion";
        public const string PointPath = Folder + "/TeleportPoint.prefab";
        const string MaterialFolder = "Assets/Materials/Locomotion";

        [MenuItem("Tools/FossilAR/Configura locomozione comfort")]
        public static void Run()
        {
            if (Application.isPlaying) { Debug.LogError("Esci da Play Mode."); return; }
            Configure(SceneManager.GetActiveScene());
            Debug.Log("COMFORT_READY: teletrasporto e snap 45°, salto e world pulling disattivati. " +
                "Prefab: " + PointPath + ". Nessuna destinazione piazzata. Salva Museum; Ctrl+Z annulla le modifiche di scena.");
        }

        [MenuItem("Tools/FossilAR/Ripristina movimento libero")]
        public static void RestoreFreeMovement()
        {
            if (Application.isPlaying) { Debug.LogError("Esci da Play Mode."); return; }
            Restore(SceneManager.GetActiveScene());
            Debug.Log("FREE_MOVEMENT_RESTORED: stick sinistro per camminare, destro per snap. " +
                "Rilevamento Grabbable corretto sulle due mani. Salva la scena; Ctrl+Z annulla.");
        }

        public static void RestoreMuseumBatch()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Museum.unity");
            Restore(scene);
            var origin = SceneOrigin(scene);
            int detected = CheckGrabDetection(origin);
            EditorSceneManager.SaveScene(scene);
            Directory.CreateDirectory("Logs/Comfort");
            File.WriteAllText("Logs/Comfort/free_movement_restore.txt",
                "FREE_MOVEMENT_RESTORED\nPhysics detection checks=" + detected + "\n");
            Debug.Log("FREE_MOVEMENT_RESTORED: " + detected + " controlli fisici di rilevamento. Museum salvata.");
        }

        static XROrigin SceneOrigin(Scene scene)
        {
            var origins = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<XROrigin>(true)).ToArray();
            if (origins.Length != 1) throw new InvalidOperationException("Apri Museum con un solo XR Origin.");
            return origins[0];
        }

        static void Restore(Scene scene)
        {
            var origin = SceneOrigin(scene);
            var move = origin.GetComponentInChildren<ContinuousMoveProvider>(true);
            var left = origin.GetComponentsInChildren<ControllerInputActionManager>(true).Single(c => c.name == "Left Controller");
            if (!move) throw new InvalidOperationException("Provider del movimento continuo mancante.");
            int objects = LayerMask.NameToLayer("Grabbable");
            if (objects < 0) throw new InvalidOperationException("Layer Grabbable mancante.");
            Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Ripristina movimento libero");
            Undo.RecordObject(move, "Movimento con stick");
            move.enabled = true; move.moveSpeed = 2.5f; move.enableStrafe = true; move.enableFly = false; Dirty(move);
            Undo.RecordObject(left, "Stick sinistro movimento");
            left.smoothMotionEnabled = true; left.smoothTurnEnabled = false; Dirty(left);
            IncludeGrabbableInHands(origin, objects);
            CheckInteractionMasks(origin, objects);
            EditorSceneManager.MarkSceneDirty(scene); Undo.CollapseUndoOperations(undo);
        }

        static void IncludeGrabbableInHands(XROrigin origin, int objects)
        {
            int bit = 1 << objects;
            foreach (var caster in origin.GetComponentsInChildren<SphereInteractionCaster>(true))
            {
                Undo.RecordObject(caster, "Rilevamento oggetti vicini");
                caster.physicsLayerMask = caster.physicsLayerMask.value | bit; Dirty(caster);
            }
            foreach (var caster in origin.GetComponentsInChildren<CurveInteractionCaster>(true))
            {
                Undo.RecordObject(caster, "Rilevamento oggetti a distanza");
                caster.raycastMask = caster.raycastMask.value | bit; Dirty(caster);
            }
        }

        static void CheckInteractionMasks(XROrigin origin, int objects)
        {
            int bit = 1 << objects;
            var near = origin.GetComponentsInChildren<SphereInteractionCaster>(true);
            var far = origin.GetComponentsInChildren<CurveInteractionCaster>(true);
            if (near.Length < 2 || far.Length < 2 || near.Any(c => (c.physicsLayerMask.value & bit) == 0) ||
                far.Any(c => (c.raycastMask.value & bit) == 0))
                throw new InvalidOperationException("Le mani non rilevano il layer Grabbable.");
        }

        static int CheckGrabDetection(XROrigin origin)
        {
            int checks = 0;
            var near = origin.GetComponentsInChildren<SphereInteractionCaster>(true);
            var far = origin.GetComponentsInChildren<CurveInteractionCaster>(true);
            var paths = AssetDatabase.FindAssets("t:Prefab", new[]{"Assets/Prefabs/Fossils", "Assets/Prefabs/Tools"})
                .Select(AssetDatabase.GUIDToAssetPath);
            foreach (var path in paths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!prefab.GetComponent<XRGrabInteractable>()) continue;
                var item = Object.Instantiate(prefab); item.transform.position = new Vector3(1000,1000,1000);
                try
                {
                    Physics.SyncTransforms();
                    var collider = item.GetComponentsInChildren<Collider>().First(c => c.enabled && !c.isTrigger);
                    var surface = collider.bounds.center; var normal = Vector3.right;
                    float rayLength = collider.bounds.extents.x * 2 + .4f;
                    float rayOffset = collider.bounds.extents.x + .2f;
                    if (collider is MeshCollider meshCollider)
                    {
                        var mesh = meshCollider.sharedMesh; var vertices = mesh.vertices; var triangles = mesh.triangles;
                        var a = collider.transform.TransformPoint(vertices[triangles[0]]);
                        var b = collider.transform.TransformPoint(vertices[triangles[1]]);
                        var c = collider.transform.TransformPoint(vertices[triangles[2]]);
                        surface = (a+b+c)/3; normal = Vector3.Cross(b-a,c-a).normalized;
                        rayLength = .4f; rayOffset = .2f;
                    }
                    foreach (var caster in near)
                    {
                        bool hit = Physics.OverlapSphere(collider.bounds.center, collider.bounds.extents.magnitude + .02f,
                            caster.physicsLayerMask, QueryTriggerInteraction.Ignore).Any(h => h.transform.IsChildOf(item.transform));
                        if (!hit) throw new InvalidOperationException("Rilevamento vicino fallito: " + path);
                        checks++;
                    }
                    foreach (var caster in far)
                    {
                        bool hit = Physics.Raycast(surface + normal * rayOffset, -normal, out var result, rayLength,
                            caster.raycastMask, QueryTriggerInteraction.Ignore) && result.collider.transform.IsChildOf(item.transform);
                        if (!hit) hit = Physics.Raycast(surface - normal * rayOffset, normal, out result, rayLength,
                            caster.raycastMask, QueryTriggerInteraction.Ignore) && result.collider.transform.IsChildOf(item.transform);
                        if (!hit) throw new InvalidOperationException("Rilevamento a distanza fallito: " + path);
                        checks++;
                    }
                }
                finally { Object.DestroyImmediate(item); }
            }
            return checks;
        }

        // Explicit batch entry, never scheduled at import/domain reload.
        public static void ApplyMuseumBatch()
        {
            try
            {
                var scene = EditorSceneManager.OpenScene("Assets/Scenes/Museum.unity");
                Configure(scene);
                CheckConfiguration(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
                File.WriteAllText("Temp/comfort_setup_result.txt", "COMFORT_READY\n" + PointPath + "\n");
                Debug.Log("COMFORT_READY: Museum salvata, otto fossili aggiornati, zero destinazioni aggiunte.");
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                File.WriteAllText("Temp/comfort_setup_result.txt", "FAILED\n" + error);
                throw;
            }
        }

        static void Configure(Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            var origins = roots.SelectMany(r => r.GetComponentsInChildren<XROrigin>(true)).ToArray();
            if (origins.Length != 1) throw new InvalidOperationException("Apri Museum con un solo XR Origin.");
            var origin = origins[0];
            var ground = roots.SelectMany(r => r.GetComponentsInChildren<Collider>(true))
                .Where(c => c.enabled && !c.isTrigger &&
                    (c.name == "FloorCollider" || c.name == "Cave_Earth" ||
                     c.name == "Museum_ContinuousFloor" || c.name == "Courtyard_Continuous_Sand")).ToArray();
            if (ground.Length == 0) throw new InvalidOperationException("Mancano i collider del pavimento (Museo/Cortile).");
            var teleport = origin.GetComponentInChildren<TeleportationProvider>(true);
            var snap = origin.GetComponentInChildren<SnapTurnProvider>(true);
            var gravity = origin.GetComponentInChildren<GravityProvider>(true);
            var body = origin.GetComponent<CharacterController>();
            if (!teleport || !snap || !gravity || !body || !origin.Camera)
                throw new InvalidOperationException("Rig XRI incompleto: non ricrearlo automaticamente.");

            int walkable = EnsureLayer("Walkable"), target = EnsureLayer("TeleportTarget"), objects = EnsureLayer("Grabbable");
            EnsureFolder(Folder); EnsureFolder(MaterialFolder);
            var fade = MaterialAsset(MaterialFolder + "/ComfortFade.mat", "FossilAR/ComfortFade", Color.black);
            var marker = MaterialAsset(MaterialFolder + "/TeleportMarker.mat", "Universal Render Pipeline/Unlit", new Color(.68f,.49f,.20f,1));
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(PointPath)) CreatePoint(walkable, target, marker);

            Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Configura locomozione comfort");
            foreach (var collider in ground)
            {
                Undo.RecordObject(collider.gameObject, "Pavimento camminabile");
                collider.gameObject.layer = walkable; Dirty(collider.gameObject);
            }
            foreach (var provider in origin.GetComponentsInChildren<LocomotionProvider>(true))
            {
                Undo.RecordObject(provider, "Provider comfort");
                provider.enabled = provider == teleport || provider == snap || provider == gravity;
                Dirty(provider);
            }
            foreach (var controller in origin.GetComponentsInChildren<ControllerInputActionManager>(true))
            {
                Undo.RecordObject(controller, "Comandi teletrasporto");
                controller.smoothMotionEnabled = false;
                controller.smoothTurnEnabled = false;
                Set(controller, "m_NearFarEnableTeleportDuringNearInteraction", true);
                Dirty(controller);
            }
            IncludeGrabbableInHands(origin, objects);
            foreach (var ray in origin.GetComponentsInChildren<XRRayInteractor>(true).Where(r => r.name == "Teleport Interactor"))
            {
                Undo.RecordObject(ray, "Raggio teletrasporto");
                ray.interactionLayers = 1 << 31;
                // Walls still occlude the ray; a carried fossil must not hide the destination.
                ray.raycastMask = Physics.DefaultRaycastLayers & ~(1 << objects);
                ray.raycastTriggerInteraction = QueryTriggerInteraction.Ignore;
                Dirty(ray);
            }
            Undo.RecordObject(snap, "Rotazione a scatti");
            snap.turnAmount = 45; snap.debounceTime = .5f; snap.enableTurnAround = false; Dirty(snap);
            Undo.RecordObject(teleport, "Tempo dissolvenza"); teleport.delayTime = .15f; Dirty(teleport);
            Undo.RecordObject(gravity, "Appoggi statici"); Set(gravity, "m_SphereCastLayerMask", 1 << walkable); Dirty(gravity);
            Undo.RecordObject(origin, "Tracking dal pavimento");
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            origin.CameraYOffset = 1.58f; Dirty(origin);
            Undo.RecordObject(origin.CameraFloorOffsetObject.transform, "Offset Floor");
            origin.CameraFloorOffsetObject.transform.localPosition = Vector3.zero; Dirty(origin.CameraFloorOffsetObject.transform);
            Undo.RecordObject(body, "Capsula comfort");
            body.radius = .2f; body.height = 1.65f; body.skinWidth = .02f;
            body.stepOffset = .1f; body.center = new Vector3(0,.845f,0);
            body.excludeLayers = body.excludeLayers.value | (1 << objects) | (1 << target); Dirty(body);

            var heightCalibration = origin.GetComponent<PlayerHeightCalibration>();
            if (!heightCalibration) heightCalibration = Undo.AddComponent<PlayerHeightCalibration>(origin.gameObject);
            Undo.RecordObject(heightCalibration, "Calibrazione altezza XR");
            Set(heightCalibration, "origin", origin);
            Dirty(heightCalibration);

            var comfort = origin.GetComponent<ComfortRig>();
            if (!comfort) comfort = Undo.AddComponent<ComfortRig>(origin.gameObject);
            Undo.RecordObject(comfort, "Dissolvenza comfort");
            Set(comfort, "origin", origin); Set(comfort, "teleportation", teleport); Set(comfort, "body", body);
            Set(comfort, "teleportEnabled", true);
            Set(comfort, "fadeMaterial", fade);
            Set(comfort, "headObstacles", Physics.DefaultRaycastLayers & ~((1 << walkable) | (1 << target) | (1 << objects)));
            Dirty(comfort);

            foreach (var path in AssetDatabase.FindAssets("t:Prefab", new[]{"Assets/Prefabs/Fossils", "Assets/Prefabs/Tools"})
                         .Select(AssetDatabase.GUIDToAssetPath))
            {
                var prefab = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var grab = prefab.GetComponent<XRGrabInteractable>();
                    if (!grab) continue;
                    foreach (var t in prefab.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = objects;
                    grab.farAttachMode = path.StartsWith("Assets/Prefabs/Fossils/", StringComparison.Ordinal)
                        ? InteractableFarAttachMode.DeferToInteractor : InteractableFarAttachMode.Near;
                    PrefabUtility.SaveAsPrefabAsset(prefab, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(prefab); }
            }
            Physics.SyncTransforms();
            if (Physics.Raycast(origin.transform.position + Vector3.up * .5f, Vector3.down, out var floor, 4f,
                    1 << walkable, QueryTriggerInteraction.Ignore))
            {
                Undo.RecordObject(origin.transform, "Quota iniziale del pavimento");
                var position = origin.transform.position; position.y = floor.point.y;
                origin.transform.position = position; Dirty(origin.transform);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            Undo.CollapseUndoOperations(undo);
        }

        static void CreatePoint(int walkable, int target, Material material)
        {
            var root = new GameObject("TeleportPoint"); root.layer = target;
            try
            {
                var landing = new GameObject("LandingPoint"); landing.layer = target;
                landing.transform.SetParent(root.transform, false);
                var visual = GameObject.CreatePrimitive(PrimitiveType.Cylinder); visual.name = "Marker"; visual.layer = target;
                visual.transform.SetParent(root.transform, false);
                visual.transform.localPosition = new Vector3(0,.008f,0);
                visual.transform.localScale = new Vector3(.75f,.004f,.75f);
                Object.DestroyImmediate(visual.GetComponent<Collider>());
                var renderer = visual.GetComponent<MeshRenderer>(); renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; renderer.receiveShadows = false;
                var collider = root.AddComponent<BoxCollider>();
                collider.center = new Vector3(0,.008f,0); collider.size = new Vector3(.8f,.016f,.8f);
                var anchor = root.AddComponent<ComfortTeleportAnchor>();
                anchor.teleportAnchorTransform = landing.transform;
                anchor.interactionLayers = 1 << 31;
                anchor.matchOrientation = MatchOrientation.WorldSpaceUp;
                anchor.matchDirectionalInput = false;
                anchor.teleportTrigger = BaseTeleportationInteractable.TeleportTrigger.OnSelectExited;
                anchor.filterSelectionByHitNormal = true; anchor.upNormalToleranceDegrees = 30;
                anchor.colliders.Clear(); anchor.colliders.Add(collider);
                Set(anchor, "walkable", 1 << walkable);
                Set(anchor, "obstacles", Physics.DefaultRaycastLayers & ~((1 << walkable) | (1 << target) | (1 << LayerMask.NameToLayer("Grabbable"))));
                Set(anchor, "marker", renderer);
                PrefabUtility.SaveAsPrefabAsset(root, PointPath);
            }
            finally { Object.DestroyImmediate(root); }
        }

        public static void CheckConfiguration(Scene scene)
        {
            var origin = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<XROrigin>(true)).Single();
            CheckInteractionMasks(origin, LayerMask.NameToLayer("Grabbable"));
            var providers = origin.GetComponentsInChildren<LocomotionProvider>(true).Where(p => p.enabled).ToArray();
            if (providers.Length != 3 || providers.Any(p => !(p is SnapTurnProvider || p is TeleportationProvider || p is GravityProvider)))
                throw new InvalidOperationException("Provider di locomozione inattesi.");
            if (origin.GetComponentsInChildren<ControllerInputActionManager>(true).Any(c => c.smoothMotionEnabled || c.smoothTurnEnabled))
                throw new InvalidOperationException("Movimento continuo ancora attivo.");
            if (!origin.GetComponent<ComfortRig>() || !AssetDatabase.LoadAssetAtPath<GameObject>(PointPath))
                throw new InvalidOperationException("Manca la configurazione comfort.");
            var fossils = AssetDatabase.FindAssets("t:Prefab", new[]{"Assets/Prefabs/Fossils"});
            if (fossils.Length != 8) throw new InvalidOperationException("Attesi gli otto prefab fossili.");
            foreach (var guid in fossils)
            {
                var grab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)).GetComponent<XRGrabInteractable>();
                if (!grab || grab.farAttachMode != InteractableFarAttachMode.DeferToInteractor)
                    throw new InvalidOperationException("Presa a distanza del fossile diversa dal cubo di riferimento.");
            }
        }

        static void Set(Object target, string property, object value)
        {
            var so = new SerializedObject(target); var field = so.FindProperty(property);
            if (field == null) throw new MissingFieldException(target.GetType().Name, property);
            if (value is Object obj) field.objectReferenceValue = obj;
            else if (value is bool b) field.boolValue = b;
            else if (value is int i) field.intValue = i;
            else throw new ArgumentException(property);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        static void Dirty(Object target)
        { EditorUtility.SetDirty(target); if (PrefabUtility.IsPartOfPrefabInstance(target)) PrefabUtility.RecordPrefabInstancePropertyModifications(target); }
        static int EnsureLayer(string name)
        {
            int current = LayerMask.NameToLayer(name); if (current >= 0) return current;
            var so = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = so.FindProperty("layers");
            for (int i = 8; i < layers.arraySize; ++i)
            {
                if (!string.IsNullOrEmpty(layers.GetArrayElementAtIndex(i).stringValue)) continue;
                layers.GetArrayElementAtIndex(i).stringValue = name; so.ApplyModifiedPropertiesWithoutUndo(); return i;
            }
            throw new InvalidOperationException("Nessun layer libero per " + name);
        }
        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\','/');
            EnsureFolder(parent); AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
        static Material MaterialAsset(string path, string shaderName, Color color)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path); if (material) return material;
            var shader = Shader.Find(shaderName); if (!shader) throw new InvalidOperationException("Shader non trovato: " + shaderName);
            material = new Material(shader) { name = Path.GetFileNameWithoutExtension(path), enableInstancing = true };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(material, path); return material;
        }
    }
}
