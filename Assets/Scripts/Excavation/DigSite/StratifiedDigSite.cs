using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;

namespace FossilAR.Excavation
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    public sealed class StratifiedDigSite : MonoBehaviour
    {
        public const string PitLocomotionLayerName = "PitLocomotion";
        public const string PitGeometryLayerName = "PitGeometry";

        [Tooltip("Solid excavation surfaces. Include Walkable and Default, and exclude the shovel's layer.")]
        [SerializeField] private LayerMask solidSurfaces = Physics.DefaultRaycastLayers;
        [SerializeField, Range(.1f, .95f)] private float remainingWidth = .6f;
        [SerializeField, Range(.1f, .95f)] private float remainingHeight = .35f;

        private const float TipReach = .032f;
        private const float SoilProbeHeight = .26f;
        private const float MinimumUpwardNormal = .22f;
        private const int LayerCount = 3;
        private const int IgnoreRaycastLayer = 2;
        private const string GrabbableLayerName = "Grabbable";

        private readonly Dictionary<MeshCollider, Clod> clods = new();
        private readonly RaycastHit[] probeHits = new RaycastHit[16];
        private readonly Collider[] overlapHits = new Collider[32];
        private int grabbableLayerBit;
        private int pitGeometryLayerBit;

        internal event Action<MeshCollider> ClodChanged;

        private int RockRaycastMask => solidSurfaces.value | grabbableLayerBit | pitGeometryLayerBit;

        private void Reset()
        {
            solidSurfaces = LayerMask.GetMask("Default", "Walkable");
        }

        private void Awake()
        {
            int grabbableLayer = LayerMask.NameToLayer(GrabbableLayerName);
            grabbableLayerBit = grabbableLayer >= 0 ? 1 << grabbableLayer : 0;

            ConfigurePitCollisionLayers(grabbableLayer);
            RegisterClods();
        }

        // Raggruppa le zolle per buca e strato usando la gerarchia della scena.
        // Il sito usa questi gruppi per sapere quale strato si può scavare e quante zolle restano.
        private void RegisterClods()
        {
            var pits = new Dictionary<Transform, Pit>();
            foreach (var collider in GetComponentsInChildren<MeshCollider>(true))
            {
                if (!TryGetClodLayer(collider, out int index))
                    continue;
                var layerRoot = collider.transform.parent;

                var pitRoot = layerRoot.parent;
                if (!pits.TryGetValue(pitRoot, out var pit))
                {
                    pit = new Pit();
                    pits.Add(pitRoot, pit);
                }

                clods.Add(collider, new Clod(collider, pit, pit.Register(collider, layerRoot, index)));
            }

            if (clods.Count == 0)
                Debug.LogWarning("StratifiedDigSite: no soil clods found. Check the parent object, Mesh Colliders and Solid Surfaces.", this);

            foreach (var pit in pits.Values)
                pit.Initialize();
        }

        // Imposta le collisioni delle buche. Il giocatore cammina sulle rampe invisibili,
        // mentre attrezzi e reperti si fermano sui collider dei ripiani e del fondo.
        private void ConfigurePitCollisionLayers(int grabbableLayer)
        {
            int pitLocomotionLayer = LayerMask.NameToLayer(PitLocomotionLayerName);
            int pitGeometryLayer = LayerMask.NameToLayer(PitGeometryLayerName);
            pitGeometryLayerBit = pitGeometryLayer >= 0 ? 1 << pitGeometryLayer : 0;

            int ignoreRaycastBit = 1 << IgnoreRaycastLayer;
            if (pitLocomotionLayer >= 0)
            {
                if (grabbableLayer >= 0)
                    Physics.IgnoreLayerCollision(pitLocomotionLayer, grabbableLayer, true);
                // Il CharacterController del rig è sul layer Ignore Raycast.
                Physics.IgnoreLayerCollision(pitLocomotionLayer, IgnoreRaycastLayer, false);
            }

            // Le mesh dei collider sono assegnate in scena. Lo static batching può unire quelle grafiche.
            foreach (var meshCollider in GetComponentsInChildren<MeshCollider>(true))
            {
                if (!meshCollider.sharedMesh ||
                    (!IsPitStepFloorName(meshCollider.name) && !IsPitWallName(meshCollider.name)))
                    continue;

                meshCollider.convex = false;
                meshCollider.isTrigger = false;
                meshCollider.enabled = true;

                if (pitGeometryLayer >= 0)
                    meshCollider.gameObject.layer = pitGeometryLayer;
            }

            foreach (var collider in FindObjectsByType<MeshCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!collider || !IsPitLocomotionColliderName(collider.name))
                    continue;

                if (pitLocomotionLayer >= 0)
                    collider.gameObject.layer = pitLocomotionLayer;

                int exclude = (collider.excludeLayers.value | grabbableLayerBit) & ~ignoreRaycastBit;
                collider.excludeLayers = exclude;
            }

            if (pitGeometryLayer >= 0)
            {
                foreach (var controller in FindObjectsByType<CharacterController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (controller)
                        controller.excludeLayers |= pitGeometryLayerBit;
            }

            foreach (var gravity in FindObjectsByType<GravityProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!gravity)
                    continue;

                int mask = gravity.sphereCastLayerMask.value;
                if (pitLocomotionLayer >= 0)
                    mask |= 1 << pitLocomotionLayer;
                if (pitGeometryLayer >= 0)
                    mask &= ~pitGeometryLayerBit;
                gravity.sphereCastLayerMask = mask;
            }
        }

        private static bool IsPitStepFloorName(string name) =>
            !string.IsNullOrEmpty(name) && name.IndexOf("_Ripiani_e_fondo", StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool IsPitWallName(string name) =>
            !string.IsNullOrEmpty(name) && name.IndexOf("_Pareti_di_sedimento", StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool IsPitLocomotionColliderName(string name) =>
            !string.IsNullOrEmpty(name) && name.IndexOf("_COL_Locomozione_", StringComparison.OrdinalIgnoreCase) >= 0;

        private bool TryGetClodLayer(MeshCollider collider, out int index)
        {
            index = -1;
            if (!collider || !collider.enabled || !collider.gameObject.activeSelf ||
                collider.isTrigger || !collider.sharedMesh ||
                (solidSurfaces.value & (1 << collider.gameObject.layer)) == 0 ||
                !collider.name.Contains("_Zolla_", StringComparison.Ordinal))
                return false;

            var layer = collider.transform.parent;
            return layer && layer.parent && TryGetLayerIndex(layer.name, out index);
        }

        private static bool TryGetLayerIndex(string name, out int index)
        {
            index = -1;
            if (!name.StartsWith("Strato_", StringComparison.Ordinal) ||
                !int.TryParse(name.AsSpan("Strato_".Length), out int number))
                return false;

            index = number - 1;
            return index >= 0 && index < LayerCount;
        }

        internal bool ContainsClod(MeshCollider collider) => collider && clods.ContainsKey(collider);

        internal bool IsClodRemoved(MeshCollider collider) =>
            !collider || (clods.TryGetValue(collider, out var clod) && clod.IsRemoved);

        // Una zolla che fa solo da appoggio alla roccia non la tiene sepolta.
        internal MeshCollider[] FindOverlappingClods(Bounds worldBounds)
        {
            float supportTolerance = Mathf.Min(.012f, worldBounds.size.y * .25f);
            var result = new List<MeshCollider>();
            foreach (var pair in clods)
            {
                var collider = pair.Key;
                if (!collider || pair.Value.IsRemoved || !collider.enabled || !collider.gameObject.activeInHierarchy)
                    continue;

                var clodBounds = collider.bounds;
                if (clodBounds.Intersects(worldBounds) && clodBounds.max.y > worldBounds.min.y + supportTolerance)
                    result.Add(collider);
            }

            return result.ToArray();
        }

        // Controlla il tratto percorso dalla punta del piccone tra due frame.
        // Conta solo un impatto sulla roccia esposta, perché terra e pareti possono fermare il colpo.
        internal bool TryFindRockOnStroke(
            Vector3 from,
            Vector3 to,
            Transform ignoredToolRoot,
            out BreakableExcavationRock rock,
            out Vector3 hitPoint)
        {
            rock = null;
            hitPoint = to;
            var stroke = to - from;
            if (!isActiveAndEnabled || stroke.sqrMagnitude < .000001f)
                return false;

            int mask = RockRaycastMask;
            int hitCount = Physics.RaycastNonAlloc(
                from,
                stroke.normalized,
                probeHits,
                stroke.magnitude + TipReach,
                mask,
                QueryTriggerInteraction.Ignore);

            int closestIndex = -1;
            float smallestDistance = float.PositiveInfinity;
            for (int i = 0; i < hitCount; i++)
            {
                var hitCollider = probeHits[i].collider;
                if (IsIgnoredToolCollider(hitCollider, ignoredToolRoot))
                    continue;

                if (probeHits[i].distance < smallestDistance)
                {
                    smallestDistance = probeHits[i].distance;
                    closestIndex = i;
                }
            }

            if (closestIndex >= 0)
            {
                var hit = probeHits[closestIndex];
                var candidate = hit.collider.GetComponentInParent<BreakableExcavationRock>();
                if (!candidate || !candidate.IsImpactSurface(hit.collider))
                    return false;

                rock = candidate;
                hitPoint = hit.point;
                return true;
            }

            // Se il raggio è partito dentro la roccia, controlla il contatto attorno alla punta.
            int overlapCount = Physics.OverlapSphereNonAlloc(to, TipReach, overlapHits, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < overlapCount; i++)
            {
                var col = overlapHits[i];
                if (IsIgnoredToolCollider(col, ignoredToolRoot))
                    continue;

                var candidate = col.GetComponentInParent<BreakableExcavationRock>();
                if (!candidate || !candidate.IsImpactSurface(col))
                    continue;

                rock = candidate;
                hitPoint = col.ClosestPoint(to);
                return true;
            }

            return false;
        }

        private static bool IsIgnoredToolCollider(Collider collider, Transform ignoredToolRoot)
        {
            if (!collider)
                return true;

            if (ignoredToolRoot && (collider.transform == ignoredToolRoot || collider.transform.IsChildOf(ignoredToolRoot)))
                return true;

            return collider.GetComponentInParent<PickaxeTool>() || collider.GetComponentInParent<ShovelTool>();
        }

        // Cerca la superficie sopra la punta e verifica che appartenga a una zolla dello strato aperto.
        // Il contatto è valido quando la punta raggiunge la profondità richiesta.
        internal bool TryFindDiggableClod(Vector3 tip, float penetrationPercent, out RaycastHit hit)
        {
            hit = default;
            if (!isActiveAndEnabled ||
                !Physics.Raycast(tip + Vector3.up * SoilProbeHeight, Vector3.down, out hit,
                    SoilProbeHeight, solidSurfaces, QueryTriggerInteraction.Ignore) ||
                hit.normal.y < MinimumUpwardNormal ||
                hit.collider is not MeshCollider collider ||
                !clods.TryGetValue(collider, out var clod) || !clod.CanDig)
                return false;

            // Misura dalla superficie colpita usando l'altezza attuale della zolla.
            var bounds = collider.bounds;
            float requiredDepth = bounds.size.y * (penetrationPercent / 100f);
            return tip.y >= bounds.min.y && hit.point.y - tip.y >= requiredDepth;
        }

        // Riduce la zolla alla prima palata e la rimuove alla seconda.
        // Avvisa i reperti coperti e risveglia gli oggetti che si appoggiavano alla zolla.
        internal bool TryScoop(Collider target, out int soilLayer)
        {
            soilLayer = -1;
            if (!isActiveAndEnabled || target is not MeshCollider collider || !collider ||
                !collider.enabled || !collider.gameObject.activeInHierarchy ||
                !clods.TryGetValue(collider, out var clod) || !clod.CanDig)
                return false;

            soilLayer = clod.LayerIndex;
            var preScoopBounds = collider.bounds;
            if (clod.IsReduced)
                clod.Remove();
            else
                clod.Reduce(remainingWidth, remainingHeight);

            Physics.SyncTransforms();
            WakeBodiesAboveClod(preScoopBounds);
            ClodChanged?.Invoke(collider);
            return true;
        }

        private void WakeBodiesAboveClod(Bounds clodBounds)
        {
            // Risveglia gli oggetti che erano appoggiati alla zolla appena scavata.
            var center = clodBounds.center + Vector3.up * .12f;
            var halfExtents = clodBounds.extents + new Vector3(.08f, .18f, .08f);
            int count = Physics.OverlapBoxNonAlloc(center, halfExtents, overlapHits, Quaternion.identity,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var body = overlapHits[i] ? overlapHits[i].attachedRigidbody : null;
                if (body && !body.isKinematic)
                    body.WakeUp();
            }
        }

        private sealed class Clod
        {
            private readonly MeshCollider collider;
            private readonly Pit pit;
            private readonly SoilLayer layer;
            private readonly Vector3 baseCenter;

            public bool IsReduced { get; private set; }
            public bool IsRemoved { get; private set; }
            public bool CanDig => !IsRemoved && layer.IsOpen;
            public int LayerIndex => layer.Index;

            public Clod(MeshCollider collider, Pit pit, SoilLayer layer)
            {
                this.collider = collider;
                this.pit = pit;
                this.layer = layer;
                var bounds = collider.sharedMesh.bounds;
                baseCenter = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            }

            public void Reduce(float width, float height)
            {
                layer.RevealCracks();
                // Imported pivots can sit outside the clod. Pin the bottom center of the mesh instead.
                var transform = collider.transform;
                var basePosition = transform.TransformPoint(baseCenter);
                transform.localScale = Vector3.Scale(transform.localScale, new Vector3(width, height, width));
                transform.position += basePosition - transform.TransformPoint(baseCenter);
                IsReduced = true;
            }

            public void Remove()
            {
                IsRemoved = true;
                collider.enabled = false;
                collider.gameObject.SetActive(false);
                pit.OnClodRemoved(layer);
            }
        }

        private sealed class Pit
        {
            private readonly SoilLayer[] layers = new SoilLayer[LayerCount];

            public SoilLayer Register(MeshCollider collider, Transform root, int index)
            {
                var layer = layers[index] ??= new SoilLayer(root, index);
                layer.Clods.Add(collider);
                return layer;
            }

            public void Initialize()
            {
                bool open = true;
                foreach (var layer in layers)
                {
                    if (layer == null)
                        continue;

                    layer.Remaining = layer.Clods.Count;
                    layer.PrepareVisuals();
                    layer.IsOpen = open;
                    open = false;
                }
            }

            // Scala il numero di zolle rimaste. Quando arriva a zero, apre lo strato successivo
            // e mostra le crepe che indicano al giocatore dove può continuare a scavare.
            public void OnClodRemoved(SoilLayer layer)
            {
                if (--layer.Remaining != 0)
                    return;

                layer.IsOpen = false;
                for (int i = layer.Index + 1; i < layers.Length; i++)
                {
                    var next = layers[i];
                    if (next == null)
                        continue;

                    next.IsOpen = true;
                    next.RevealCracks();
                    break;
                }
            }
        }

        private sealed class SoilLayer
        {
            public readonly int Index;
            public readonly List<MeshCollider> Clods = new();
            public int Remaining;
            public bool IsOpen;

            private readonly Transform root;
            private SoilLayerVisuals visuals;

            public SoilLayer(Transform root, int index)
            {
                this.root = root;
                Index = index;
            }

            public void PrepareVisuals() => visuals = SoilLayerVisuals.Prepare(root, Clods);

            public void RevealCracks()
            {
                visuals?.RevealCracks();
                visuals = null;
            }
        }
    }
}
