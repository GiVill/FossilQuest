using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FossilAR.Excavation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;

namespace FossilAR.Editor
{
    internal static class ConfigureExcavationFinds
    {
        private const string Menu = "Tools/FossilAR/Configura reperti dello scavo";
        private const string Operation = "Configura reperti dello scavo";
        private const string AnalysisSettingsPath = "Assets/Settings/Analysis/FossilAnalysisSettings.asset";
        private const string FernOperation = "Riunisci le due metà della felce";
        private const string FernMenu = "Tools/FossilAR/" + FernOperation;
        private const string FernOpenedName = "B04_Roccia_02_Aperta";
        private const string FernCounterpartName = "B04_Roccia_02_Half_R_Unity";
        private const string FernProfilePath = "Assets/Settings/Analysis/FossilProfiles/Reperto_Felce_PRI_42681.asset";

        private static readonly Dictionary<string, string> Archaeology = new()
        {
            ["B01_S01_Denario_Romano"] = "Denario romano",
            ["B02_S01_Tetradramma_Siracusa"] = "Tetradramma di Siracusa",
            ["B02_S02_Vaso_aryballisque"] = "Vaso aryballisque",
            ["B04_S02_Lekythos_MET"] = "Lekythos",
            ["B05_S02_Kylix"] = "Kylix"
        };

        private static readonly Dictionary<string, string> RockFinds = new()
        {
            ["B01_Roccia_01"] = "Ammonite (Perisphinctes sp., PRI 70598)",
            ["B02_Roccia_02"] = "Trilobite (PRI 70754)",
            ["B03_Roccia_02"] = "Riccio fossile (PRI 78786)",
            ["B04_Roccia_01"] = "Brachiopode (PRI 76916)",
            ["B04_Roccia_02"] = "Felce fossile (Crenulopteris acadica, PRI 42681)",
            ["B05_Roccia_01"] = "Dente di megalodonte (PRI 55188)"
        };

        [MenuItem(Menu, true)]
        [MenuItem(FernMenu, true)]
        private static bool CanRun() => !EditorApplication.isPlayingOrWillChangePlaymode &&
            PrefabStageUtility.GetCurrentPrefabStage() == null;

        [MenuItem(FernMenu)]
        private static void CombineFernInScene()
        {
            var rocks = SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<BreakableExcavationRock>(true))
                .Select(rock => new SerializedObject(rock))
                .Where(rock => rock.FindProperty("opened").objectReferenceValue is GameObject opened &&
                    opened.name == FernOpenedName)
                .ToArray();
            if (rocks.Length != 1)
            {
                Debug.LogError("Apri la scena con una sola roccia B04_Roccia_02 configurata.");
                return;
            }

            var data = rocks[0];
            var variant = (GameObject)data.FindProperty("opened").objectReferenceValue;
            var grab = data.FindProperty("enclosedFind").objectReferenceValue as XRGrabInteractable;
            Undo.IncrementCurrentGroup();
            int groupId = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(FernOperation);
            try
            {
                ConfigureFernHalves(variant, grab);
                Undo.CollapseUndoOperations(groupId);
                Selection.activeGameObject = grab.gameObject;
                Debug.Log("Felce e controparte pronte per presa e analisi. Salva la scena per conservare la modifica.", grab);
            }
            catch (Exception error)
            {
                Undo.RevertAllDownToGroup(groupId);
                Debug.LogException(error, data.targetObject);
            }
        }

        [MenuItem(Menu)]
        private static void Configure()
        {
            var scene = SceneManager.GetActiveScene();
            var roots = scene.GetRootGameObjects();
            var sites = roots.SelectMany(root => root.GetComponentsInChildren<StratifiedDigSite>())
                .Where(site => site.enabled).ToArray();
            var settings = AssetDatabase.LoadAssetAtPath<FossilAnalysisSettings>(AnalysisSettingsPath);
            if (sites.Length != 1 || !settings || !settings.hologramMaterial)
            {
                Debug.LogError("Apri la scena con un solo Stratified Dig Site attivo e verifica le impostazioni dell’effetto ciano.");
                return;
            }

            var site = sites[0];
            var clodsByPit = site.GetComponentsInChildren<MeshCollider>()
                .Where(site.IsExcavatableClod)
                .Select(clod => (Clod: clod, Pit: FindPit(clod.transform, site.transform)))
                .Where(item => item.Pit)
                .GroupBy(item => item.Pit)
                .ToDictionary(group => group.Key, group => group.OrderBy(item => item.Clod.name, StringComparer.Ordinal)
                    .Select(item => new ClodMeshContacts(item.Clod)).ToArray());
            if (clodsByPit.Count == 0)
            {
                Debug.LogWarning("Non trovo zolle scavabili nelle buche. Controlla i Mesh Collider e Solid Surfaces.", site);
                return;
            }

            var nodes = site.GetComponentsInChildren<Transform>();
            var rockOrigins = new HashSet<Transform>(nodes.Where(IsRockOrigin));
            var soilPlans = PlanSoilFinds(site, nodes, clodsByPit, rockOrigins);
            var rocks = PlanRocks(rockOrigins);

            Undo.IncrementCurrentGroup();
            int groupId = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(Operation);
            try
            {
                foreach (var plan in soilPlans)
                {
                    if (!plan.Root.GetComponent<FossilAssemblyPiece>())
                        ConfigurePickup(plan.Root, plan.DisplayName, settings, plan.Filters);
                    else
                        ConfigureVisual(plan.Root, settings);

                    SetCoveringClods(EnsureComponent<BuriedFossil>(plan.Root), plan.Clods);
                }

                foreach (var plan in rocks)
                    ConfigureRock(plan, settings, site, clodsByPit);

                int updatedRocks = 0;
                foreach (var origin in rockOrigins.OrderBy(origin => origin.name, StringComparer.Ordinal))
                {
                    if (UpdateExistingRockPhysics(origin, site, clodsByPit))
                        updatedRocks++;
                }

                int pitSurfaceCount = ConfigurePitCollisionLayers(roots, site);

                if (rocks.Count > 0 || updatedRocks > 0)
                    ConnectPickaxe(roots, site);

                Undo.CollapseUndoOperations(groupId);
                Debug.Log($"{Operation}: {soilPlans.Count} reperti nel terreno, " +
                    $"{soilPlans.Sum(plan => plan.Clods.Length)} riferimenti alle zolle, {rocks.Count} nuove rocce collegate, " +
                    $"{updatedRocks} rocce configurate per fisica e presa e {pitSurfaceCount} superfici buca separate (player/oggetti). " +
                    "Ctrl+Z annulla il comando. Salva la scena per conservare i collegamenti.", site);
            }
            catch (Exception error)
            {
                Undo.RevertAllDownToGroup(groupId);
                Debug.LogException(error, site);
            }
        }

        private static List<(GameObject Root, string DisplayName, MeshFilter[] Filters, MeshCollider[] Clods)>
            PlanSoilFinds(StratifiedDigSite site, Transform[] nodes,
            Dictionary<Transform, ClodMeshContacts[]> clodsByPit, HashSet<Transform> rockOrigins)
        {
            var plans = new List<(GameObject, string, MeshFilter[], MeshCollider[])>();
            var planned = new HashSet<Transform>();
            foreach (var node in nodes)
            {
                var displayName = Archaeology.GetValueOrDefault(node.name);
                bool isArchaeologyRoot = displayName != null && node.parent && node.parent.name != node.name;
                if (!isArchaeologyRoot && !node.GetComponent<FossilAssemblyPiece>() &&
                    !node.GetComponent<FossilAnalyzable>() && !node.GetComponent<BuriedFossil>())
                    continue;
                if (rockOrigins.Any(origin => node.IsChildOf(origin)))
                    continue;

                // The imported archaeological GLBs wrap their actual excavation pose in a container at the origin.
                var specimen = isArchaeologyRoot && node.childCount == 1 && node.GetChild(0).name == node.name &&
                    !node.GetComponent<XRGrabInteractable>() ? node.GetChild(0) : node;
                if (!planned.Add(specimen))
                    continue;
                var pit = FindPit(specimen, site.transform);
                if (!pit || !clodsByPit.TryGetValue(pit, out var clods))
                {
                    Debug.LogWarning($"{node.name}: metti il reperto sotto la buca che contiene le sue zolle.", node);
                    continue;
                }

                var filters = VisibleMeshes(specimen.gameObject);
                var contacts = ClodMeshContacts.Find(filters, clods);
                if (contacts.Length == 0)
                {
                    Debug.LogWarning($"{node.name}: nessuna zolla a contatto. Controlla la posa del reperto.", node);
                    continue;
                }

                plans.Add((specimen.gameObject, displayName ?? specimen.name, filters, contacts));
            }
            return plans;
        }

        private static MeshFilter[] VisibleMeshes(GameObject root) =>
            root.GetComponentsInChildren<MeshFilter>(true).Where(filter => filter.sharedMesh &&
                filter.TryGetComponent<MeshRenderer>(out var renderer) && renderer.enabled &&
                IsActiveBelow(filter.transform, root.transform)).ToArray();

        private static bool IsActiveBelow(Transform node, Transform root)
        {
            for (; node != root; node = node.parent)
                if (!node.gameObject.activeSelf)
                    return false;
            return true;
        }

        private static Transform FindPit(Transform node, Transform site)
        {
            for (var parent = node.parent; parent && parent != site; parent = parent.parent)
                if (parent.name.StartsWith("Buca_", StringComparison.Ordinal) &&
                    int.TryParse(parent.name.AsSpan("Buca_".Length), out _))
                    return parent;
            return null;
        }

        private static bool IsRockOrigin(Transform node) =>
            node.name.EndsWith("_Origine", StringComparison.Ordinal) && node.parent &&
            node.name == node.parent.name + "_Origine" && node.parent.name.Contains("_Roccia_", StringComparison.Ordinal);

        private static List<(Transform Origin, MeshFilter Whole, MeshRenderer Renderer,
            GameObject Cracked, GameObject Opened, string DisplayName)> PlanRocks(IEnumerable<Transform> rockOrigins)
        {
            var plans = new List<(Transform, MeshFilter, MeshRenderer, GameObject, GameObject, string)>();
            foreach (var origin in rockOrigins.OrderBy(origin => origin.name, StringComparer.Ordinal))
            {
                if (origin.GetComponent<BreakableExcavationRock>())
                    continue;
                string rockName = origin.parent.name;
                string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(origin.gameObject);
                if (string.IsNullOrEmpty(path))
                {
                    Debug.LogWarning($"{rockName}: non riesco a individuare il GLB di questa roccia.", origin);
                    continue;
                }
                var whole = origin.Find(rockName + "_Whole");
                var variants = AssetDatabase.LoadAllAssetsAtPath(path).OfType<GameObject>().ToArray();
                var cracked = Array.Find(variants, variant => variant.name == rockName + "_Crepata");
                var opened = Array.Find(variants, variant => variant.name == rockName + "_Aperta");
                if (!whole || !whole.TryGetComponent<MeshFilter>(out var mesh) || !mesh.sharedMesh ||
                    !whole.TryGetComponent<MeshRenderer>(out var renderer) || !cracked || !opened)
                {
                    Debug.LogWarning($"{Path.GetFileName(path)}: servono le varianti Whole, Crepata e Aperta.", origin);
                    continue;
                }
                plans.Add((origin, mesh, renderer, cracked, opened, RockFinds.GetValueOrDefault(rockName)));
            }
            return plans;
        }

        private static void ConfigureRock((Transform Origin, MeshFilter Whole, MeshRenderer Renderer,
            GameObject Cracked, GameObject Opened, string DisplayName) plan, FossilAnalysisSettings settings,
            StratifiedDigSite site, Dictionary<Transform, ClodMeshContacts[]> clodsByPit)
        {
            var cracked = PlaceVariant(plan.Cracked, plan.Origin);
            var opened = PlaceVariant(plan.Opened, plan.Origin);
            var specimen = opened.transform.Find("Fossile");
            if (specimen && specimen.childCount == 1)
                specimen = specimen.GetChild(0);
            var grab = specimen ? ConfigurePickup(specimen.gameObject, plan.DisplayName ?? specimen.name, settings,
                VisibleMeshes(specimen.gameObject)) : null;
            if (opened.name == FernOpenedName)
                ConfigureFernHalves(opened, grab);

            var impact = EnsureComponent<MeshCollider>(plan.Whole.gameObject);
            Undo.RecordObject(impact, Operation);
            impact.sharedMesh = plan.Whole.sharedMesh;
            impact.convex = true;
            impact.isTrigger = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(impact);

            var rock = Undo.AddComponent<BreakableExcavationRock>(plan.Origin.gameObject);
            var data = new SerializedObject(rock);
            data.FindProperty("impactSurface").objectReferenceValue = impact;
            data.FindProperty("whole").objectReferenceValue = plan.Renderer;
            data.FindProperty("cracked").objectReferenceValue = cracked;
            data.FindProperty("opened").objectReferenceValue = opened;
            data.FindProperty("enclosedFind").objectReferenceValue = grab;
            data.ApplyModifiedProperties();

            ConfigureRockPhysicsAndBurial(plan.Origin, plan.Whole, impact, site, clodsByPit);
        }

        private static bool UpdateExistingRockPhysics(Transform origin, StratifiedDigSite site,
            Dictionary<Transform, ClodMeshContacts[]> clodsByPit)
        {
            if (!origin.TryGetComponent<BreakableExcavationRock>(out var rock))
                return false;

            var data = new SerializedObject(rock);
            var impact = data.FindProperty("impactSurface").objectReferenceValue as MeshCollider;
            if (!impact || !impact.TryGetComponent<MeshFilter>(out var wholeFilter) || !wholeFilter.sharedMesh)
                return false;

            ConfigureRockPhysicsAndBurial(origin, wholeFilter, impact, site, clodsByPit);
            return true;
        }

        private static void ConfigureRockPhysicsAndBurial(Transform origin, MeshFilter wholeFilter,
            MeshCollider impact, StratifiedDigSite site, Dictionary<Transform, ClodMeshContacts[]> clodsByPit)
        {
            Undo.RecordObject(impact, Operation);
            impact.sharedMesh = wholeFilter.sharedMesh;
            impact.convex = true;
            impact.isTrigger = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(impact);

            int grabbableLayer = LayerMask.NameToLayer("Grabbable");
            if (grabbableLayer >= 0)
            {
                if (origin.gameObject.layer != grabbableLayer)
                {
                    Undo.RecordObject(origin.gameObject, Operation);
                    origin.gameObject.layer = grabbableLayer;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(origin.gameObject);
                }

                if (impact.gameObject.layer != grabbableLayer)
                {
                    Undo.RecordObject(impact.gameObject, Operation);
                    impact.gameObject.layer = grabbableLayer;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(impact.gameObject);
                }
            }

            if (!origin.TryGetComponent<Rigidbody>(out var body))
            {
                body = Undo.AddComponent<Rigidbody>(origin.gameObject);
                Undo.RecordObject(body, Operation);
                body.mass = 1.5f;
                body.linearDamping = .05f;
                body.angularDamping = .2f;
                body.useGravity = true;
                body.isKinematic = false;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                PrefabUtility.RecordPrefabInstancePropertyModifications(body);
            }

            if (!origin.TryGetComponent<XRGrabInteractable>(out var grab))
            {
                grab = Undo.AddComponent<XRGrabInteractable>(origin.gameObject);
                Undo.RecordObject(grab, Operation);
                grab.useDynamicAttach = true;
                grab.trackScale = false;
                grab.throwOnDetach = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(grab);
            }

            if (grab.colliders.Count != 1 || grab.colliders[0] != impact)
            {
                var grabData = new SerializedObject(grab);
                var collidersProp = grabData.FindProperty("m_Colliders");
                collidersProp.arraySize = 1;
                collidersProp.GetArrayElementAtIndex(0).objectReferenceValue = impact;
                grabData.ApplyModifiedProperties();
            }

            var pit = FindPit(origin, site.transform);
            if (pit && clodsByPit.TryGetValue(pit, out var clods))
            {
                var contacts = ClodMeshContacts.Find(new[] { wholeFilter }, clods);
                if (contacts.Length > 0)
                    SetCoveringClods(EnsureComponent<BuriedFossil>(origin.gameObject), contacts);
            }
        }

        private static void ConfigureFernHalves(GameObject opened, XRGrabInteractable grab)
        {
            if (!grab || !grab.transform.IsChildOf(opened.transform) ||
                !grab.TryGetComponent<FossilAnalyzable>(out var analyzable))
                throw new InvalidOperationException("La roccia della felce deve avere il reperto analizzabile in Enclosed Find.");

            var counterpart = grab.transform.Find(FernCounterpartName) ??
                opened.transform.Find("Meta_roccia/" + FernCounterpartName);
            if (!counterpart || !counterpart.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh ||
                !counterpart.TryGetComponent<MeshRenderer>(out _))
                throw new InvalidOperationException("Non trovo la mesh della controparte nella variante aperta della felce.");

            var profile = AssetDatabase.LoadAssetAtPath<FossilAnalysisProfile>(FernProfilePath);
            if (!profile)
                throw new InvalidOperationException("Manca il profilo di analisi Reperto_Felce_PRI_42681.");

            if (counterpart.parent != grab.transform)
                Undo.SetTransformParent(counterpart, grab.transform, worldPositionStays: true, FernOperation);

            var counterpartColliders = PickupColliders(counterpart).ToArray();
            if (counterpartColliders.Length == 0)
            {
                var box = Undo.AddComponent<BoxCollider>(counterpart.gameObject);
                var bounds = filter.sharedMesh.bounds;
                Undo.RecordObject(box, FernOperation);
                box.center = bounds.center;
                box.size = Vector3.Max(bounds.size, Vector3.one * .001f);
                counterpartColliders = new Collider[] { box };
            }

            foreach (var collider in counterpartColliders)
            {
                if (collider.gameObject.layer == grab.gameObject.layer)
                    continue;
                Undo.RecordObject(collider.gameObject, FernOperation);
                collider.gameObject.layer = grab.gameObject.layer;
                PrefabUtility.RecordPrefabInstancePropertyModifications(collider.gameObject);
            }

            var registered = (grab.colliders.Count == 0
                ? PickupColliders(grab.transform)
                : grab.colliders.Concat(counterpartColliders).Distinct()).ToArray();
            if (!registered.SequenceEqual(grab.colliders))
            {
                var data = new SerializedObject(grab);
                var colliders = data.FindProperty("m_Colliders");
                colliders.arraySize = registered.Length;
                for (int i = 0; i < registered.Length; i++)
                    colliders.GetArrayElementAtIndex(i).objectReferenceValue = registered[i];
                data.ApplyModifiedProperties();
            }

            if (!analyzable.AnalysisProfile)
            {
                var data = new SerializedObject(analyzable);
                data.FindProperty("analysisProfile").objectReferenceValue = profile;
                data.ApplyModifiedProperties();
            }
        }

        private static IEnumerable<Collider> PickupColliders(Transform root) =>
            root.GetComponentsInChildren<Collider>(true).Where(collider => collider.enabled &&
                !collider.isTrigger && IsActiveBelow(collider.transform, root));

        private static GameObject PlaceVariant(GameObject asset, Transform origin)
        {
            // glTF scenes are separate sub-assets. Copy the requested hierarchy and keep its mesh references.
            var variant = UnityEngine.Object.Instantiate(asset, origin, false);
            variant.name = asset.name;
            variant.SetActive(false);
            Undo.RegisterCreatedObjectUndo(variant, Operation);
            return variant;
        }

        private static XRGrabInteractable ConfigurePickup(GameObject root, string displayName,
            FossilAnalysisSettings settings, MeshFilter[] filters)
        {
            var solid = root.GetComponentsInChildren<Collider>(true).Any(collider =>
                collider.enabled && !collider.isTrigger && IsActiveBelow(collider.transform, root.transform));
            if (!solid && filters.Length > 0)
            {
                var box = Undo.AddComponent<BoxCollider>(root);
                var bounds = new Bounds();
                for (int i = 0; i < filters.Length; i++)
                {
                    var filter = filters[i];
                    var local = ClodMeshContacts.TransformBounds(filter.sharedMesh.bounds,
                        root.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix);
                    if (i == 0) bounds = local;
                    else bounds.Encapsulate(local);
                }
                Undo.RecordObject(box, Operation);
                box.center = bounds.center;
                box.size = Vector3.Max(bounds.size, Vector3.one * .001f);
                Undo.RecordObject(root, Operation);
                int layer = LayerMask.NameToLayer("Grabbable");
                if (layer >= 0)
                    root.layer = layer;
                PrefabUtility.RecordPrefabInstancePropertyModifications(root);
                PrefabUtility.RecordPrefabInstancePropertyModifications(box);
            }

            EnsureComponent<Rigidbody>(root);
            if (!root.TryGetComponent<XRGrabInteractable>(out var grab))
            {
                grab = Undo.AddComponent<XRGrabInteractable>(root);
                Undo.RecordObject(grab, Operation);
                grab.useDynamicAttach = true;
                grab.trackScale = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(grab);
            }
            if (!root.GetComponent<FossilAnalyzable>())
            {
                var analyzable = Undo.AddComponent<FossilAnalyzable>(root);
                var data = new SerializedObject(analyzable);
                data.FindProperty("displayName").stringValue = displayName;
                data.ApplyModifiedProperties();
            }
            ConfigureVisual(root, settings);
            return grab;
        }

        private static void ConfigureVisual(GameObject root, FossilAnalysisSettings settings)
        {
            var visual = EnsureComponent<FossilAnalysisVisual>(root);
            if (visual.settings)
                return;
            var data = new SerializedObject(visual);
            data.FindProperty("settings").objectReferenceValue = settings;
            data.ApplyModifiedProperties();
        }

        private static void SetCoveringClods(BuriedFossil fossil, MeshCollider[] clods)
        {
            var data = new SerializedObject(fossil);
            var list = data.FindProperty("coveringClods");
            list.arraySize = clods.Length;
            for (int i = 0; i < clods.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = clods[i];
            data.ApplyModifiedProperties();
        }

        private static int ConfigurePitCollisionLayers(GameObject[] roots, StratifiedDigSite site)
        {
            int pitLocomotionLayer = LayerMask.NameToLayer(StratifiedDigSite.PitLocomotionLayerName);
            int pitGeometryLayer = LayerMask.NameToLayer(StratifiedDigSite.PitGeometryLayerName);
            int grabbableLayer = LayerMask.NameToLayer("Grabbable");
            int grabbableMask = grabbableLayer >= 0 ? (1 << grabbableLayer) : 0;
            int ignoreRaycastBit = 1 << 2;

            int configured = 0;
            var exactPitFloors = new List<Collider>();
            foreach (var filter in site.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter || !filter.sharedMesh)
                    continue;

                bool isFloor = StratifiedDigSite.IsPitStepFloorName(filter.name);
                bool isWall = !isFloor && StratifiedDigSite.IsPitWallName(filter.name);
                if (!isFloor && !isWall)
                    continue;

                var meshCollider = EnsureComponent<MeshCollider>(filter.gameObject);
                Undo.RecordObject(meshCollider, Operation);
                meshCollider.sharedMesh = filter.sharedMesh;
                meshCollider.convex = false;
                meshCollider.isTrigger = false;
                meshCollider.enabled = true;
                PrefabUtility.RecordPrefabInstancePropertyModifications(meshCollider);

                if (pitGeometryLayer >= 0 && filter.gameObject.layer != pitGeometryLayer)
                {
                    Undo.RecordObject(filter.gameObject, Operation);
                    filter.gameObject.layer = pitGeometryLayer;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(filter.gameObject);
                }

                if (isFloor)
                    exactPitFloors.Add(meshCollider);
                configured++;
            }

            foreach (var collider in roots.SelectMany(root => root.GetComponentsInChildren<MeshCollider>(true)))
            {
                if (!collider || !StratifiedDigSite.IsPitLocomotionColliderName(collider.name))
                    continue;

                if (pitLocomotionLayer >= 0 && collider.gameObject.layer != pitLocomotionLayer)
                {
                    Undo.RecordObject(collider.gameObject, Operation);
                    collider.gameObject.layer = pitLocomotionLayer;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(collider.gameObject);
                }

                int targetExclude = (collider.excludeLayers.value | grabbableMask) & ~ignoreRaycastBit;
                if (collider.excludeLayers.value != targetExclude)
                {
                    Undo.RecordObject(collider, Operation);
                    collider.excludeLayers = targetExclude;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
                }
                configured++;
            }

            if (pitGeometryLayer >= 0)
            {
                int pitGeometryBit = 1 << pitGeometryLayer;
                foreach (var controller in roots.SelectMany(root => root.GetComponentsInChildren<CharacterController>(true)))
                {
                    if ((controller.excludeLayers.value & pitGeometryBit) != pitGeometryBit)
                    {
                        Undo.RecordObject(controller, Operation);
                        controller.excludeLayers |= pitGeometryBit;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(controller);
                    }
                }
            }

            foreach (var gravity in roots.SelectMany(root => root.GetComponentsInChildren<GravityProvider>(true)))
            {
                int mask = gravity.sphereCastLayerMask.value;
                int updatedMask = mask;
                if (pitLocomotionLayer >= 0)
                    updatedMask |= 1 << pitLocomotionLayer;
                if (pitGeometryLayer >= 0)
                    updatedMask &= ~(1 << pitGeometryLayer);

                if (updatedMask != mask)
                {
                    Undo.RecordObject(gravity, Operation);
                    gravity.sphereCastLayerMask = updatedMask;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(gravity);
                }
            }

            if (exactPitFloors.Count > 0)
            {
                var siteData = new SerializedObject(site);
                var floorsProp = siteData.FindProperty("recoveryFloors");
                var kept = new List<Collider>();
                for (int i = 0; i < floorsProp.arraySize; i++)
                {
                    var existing = floorsProp.GetArrayElementAtIndex(i).objectReferenceValue as Collider;
                    if (!existing || StratifiedDigSite.IsPitLocomotionColliderName(existing.name) || kept.Contains(existing))
                        continue;
                    kept.Add(existing);
                }

                foreach (var floor in exactPitFloors)
                    if (!kept.Contains(floor))
                        kept.Add(floor);

                floorsProp.arraySize = kept.Count;
                for (int i = 0; i < kept.Count; i++)
                    floorsProp.GetArrayElementAtIndex(i).objectReferenceValue = kept[i];
                siteData.ApplyModifiedProperties();
            }

            return configured;
        }

        private static void ConnectPickaxe(GameObject[] roots, StratifiedDigSite site)
        {
            var pickaxes = roots.SelectMany(root => root.GetComponentsInChildren<XRGrabInteractable>())
                .Where(grab => grab.name == "Tool_Pickaxe" && grab.transform.Find("ToolTip")).ToArray();
            if (pickaxes.Length == 0)
                Debug.LogWarning("Piccone assente. Aggiungi Dig Tool al piccone e collega Stratified Site e Tool Tip.", site);
            foreach (var pickaxe in pickaxes)
            {
                var tool = EnsureComponent<DigTool>(pickaxe.gameObject);
                var data = new SerializedObject(tool);
                data.FindProperty("stratifiedSite").objectReferenceValue = site;
                var tip = data.FindProperty("toolTip");
                if (!tip.objectReferenceValue)
                    tip.objectReferenceValue = pickaxe.transform.Find("ToolTip");
                data.ApplyModifiedProperties();
            }
        }

        private static T EnsureComponent<T>(GameObject root) where T : Component =>
            root.TryGetComponent<T>(out var existing) ? existing : Undo.AddComponent<T>(root);
    }
}
