using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;

namespace FossilAR.Excavation
{
    [DisallowMultipleComponent]
    public sealed class StratifiedDigSite : MonoBehaviour
    {
        public const string PitLocomotionLayerName = "PitLocomotion";
        public const string PitGeometryLayerName = "PitGeometry";

        [Tooltip("Solid excavation surfaces. Include Walkable and Default, and exclude the shovel's layer.")]
        [SerializeField] private LayerMask solidSurfaces = Physics.DefaultRaycastLayers;
        [Tooltip("Floor colliders of the playable area used to recover dropped specimens.")]
        [SerializeField] private Collider[] recoveryFloors = Array.Empty<Collider>();
        [SerializeField, Range(.1f, .95f)] private float remainingWidth = .6f;
        [SerializeField, Range(.1f, .95f)] private float remainingHeight = .35f;

        private const float TipReach = .032f;
        private const float MinimumUpwardNormal = .22f;
        private const int LayerCount = 3;
        private const int IgnoreRaycastLayer = 2;
        private const string GrabbableLayerName = "Grabbable";

        private readonly Dictionary<MeshCollider, Clod> clods = new();
        private readonly Dictionary<Transform, Pit> pits = new();
        private readonly RaycastHit[] probeHits = new RaycastHit[16];
        private readonly Collider[] overlapHits = new Collider[32];
        private int grabbableLayerBit;
        private int pitGeometryLayerBit;

        internal event Action<MeshCollider> ClodChanged;
        internal event Action<MeshCollider> ClodRemoved;
        internal Collider[] RecoveryFloors => recoveryFloors;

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

            foreach (var collider in GetComponentsInChildren<MeshCollider>(true))
            {
                if (!IsExcavatableClod(collider))
                    continue;
                var layerRoot = collider.transform.parent;
                TryGetLayerIndex(layerRoot.name, out int index);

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
                // XR Origin's CharacterController lives on layer 2 (Ignore Raycast): keep it colliding with PitLocomotion.
                Physics.IgnoreLayerCollision(pitLocomotionLayer, IgnoreRaycastLayer, false);
            }

            // Ensure visual pit steps and walls have exact colliders for specimens, rocks, debris, and shovel piles.
            var exactPitFloors = new List<Collider>();
            foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter || !filter.sharedMesh)
                    continue;

                bool isFloor = IsPitStepFloorName(filter.name);
                bool isWall = !isFloor && IsPitWallName(filter.name);
                if (!isFloor && !isWall)
                    continue;

                if (!filter.TryGetComponent<MeshCollider>(out var meshCollider))
                    meshCollider = filter.gameObject.AddComponent<MeshCollider>();

                meshCollider.sharedMesh = filter.sharedMesh;
                meshCollider.convex = false;
                meshCollider.isTrigger = false;
                meshCollider.enabled = true;

                if (pitGeometryLayer >= 0)
                    filter.gameObject.layer = pitGeometryLayer;

                if (isFloor)
                    exactPitFloors.Add(meshCollider);
            }

            // Keep invisible locomotion ramps/walls exclusively for player movement and gravity grounding.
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

            // Replace invisible locomotion ramps in recoveryFloors with the exact visual pit floors when present.
            if (exactPitFloors.Count > 0 && recoveryFloors != null)
            {
                var updated = new List<Collider>(recoveryFloors.Length + exactPitFloors.Count);
                foreach (var floor in recoveryFloors)
                {
                    if (!floor || IsPitLocomotionColliderName(floor.name) || updated.Contains(floor))
                        continue;
                    updated.Add(floor);
                }

                foreach (var floor in exactPitFloors)
                    if (!updated.Contains(floor))
                        updated.Add(floor);

                recoveryFloors = updated.ToArray();
            }
        }

        public static bool IsPitStepFloorName(string name) =>
            !string.IsNullOrEmpty(name) && name.IndexOf("_Ripiani_e_fondo", StringComparison.OrdinalIgnoreCase) >= 0;

        public static bool IsPitWallName(string name) =>
            !string.IsNullOrEmpty(name) && name.IndexOf("_Pareti_di_sedimento", StringComparison.OrdinalIgnoreCase) >= 0;

        public static bool IsPitLocomotionColliderName(string name) =>
            !string.IsNullOrEmpty(name) && name.IndexOf("_COL_Locomozione_", StringComparison.OrdinalIgnoreCase) >= 0;

        public bool IsExcavatableClod(MeshCollider collider)
        {
            if (!collider || !collider.enabled || !collider.gameObject.activeSelf ||
                collider.isTrigger || !collider.sharedMesh ||
                (solidSurfaces.value & (1 << collider.gameObject.layer)) == 0 ||
                !collider.name.Contains("_Zolla_", StringComparison.Ordinal))
                return false;

            var layer = collider.transform.parent;
            return layer && layer.parent && TryGetLayerIndex(layer.name, out _);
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

        internal bool IsClodReduced(MeshCollider collider) =>
            collider && clods.TryGetValue(collider, out var clod) && clod.IsReduced;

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

        internal bool TryFindRockOnStroke(Vector3 from, Vector3 to, out BreakableExcavationRock rock, out Vector3 hitPoint) =>
            TryFindRockOnStroke(from, to, null, out rock, out hitPoint);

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

            // Handle strikes whose starting sample is already inside the convex rock collider.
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

            return collider.GetComponentInParent<DigTool>() || collider.GetComponentInParent<ShovelDigTool>();
        }

        internal bool TryProbeBladePenetration(Vector3 bladePoint, float probeAbove, out SoilPenetration penetration)
        {
            penetration = default;
            if (!isActiveAndEnabled || probeAbove <= 0f)
                return false;

            int hitCount = Physics.RaycastNonAlloc(
                bladePoint + Vector3.up * probeAbove,
                Vector3.down,
                probeHits,
                probeAbove,
                solidSurfaces,
                QueryTriggerInteraction.Ignore);

            if (hitCount <= 0)
                return false;

            int highestIndex = -1;
            float smallestDistance = float.PositiveInfinity;
            for (int i = 0; i < hitCount; i++)
            {
                if (probeHits[i].distance < smallestDistance)
                {
                    smallestDistance = probeHits[i].distance;
                    highestIndex = i;
                }
            }

            if (highestIndex < 0)
                return false;

            var hit = probeHits[highestIndex];
            if (hit.normal.y < MinimumUpwardNormal ||
                hit.collider is not MeshCollider collider ||
                !clods.TryGetValue(collider, out var clod) ||
                !clod.CanDig)
                return false;

            float depth = Mathf.Max(0f, hit.point.y - bladePoint.y);
            penetration = new SoilPenetration(
                new SoilContact(collider, clod.IsReduced),
                hit.point,
                hit.normal,
                depth,
                clod.LayerIndex);
            return true;
        }

        internal bool TryScoop(SoilContact contact, out int soilLayer)
        {
            soilLayer = -1;
            var collider = contact.Collider;
            if (!isActiveAndEnabled || !collider || !collider.enabled || !collider.gameObject.activeInHierarchy ||
                !clods.TryGetValue(collider, out var clod) || !clod.CanDig || clod.IsReduced != contact.WasReduced)
                return false;

            soilLayer = clod.LayerIndex;
            var preScoopBounds = collider.bounds;
            bool removed = clod.IsReduced;
            if (removed)
                clod.Remove();
            else
                clod.Reduce(remainingWidth, remainingHeight);

            Physics.SyncTransforms();
            WakeBodiesAboveClod(preScoopBounds);
            ClodChanged?.Invoke(collider);
            if (removed)
                ClodRemoved?.Invoke(collider);
            return true;
        }

        private void WakeBodiesAboveClod(Bounds clodBounds)
        {
            // PhysX may keep sleeping rigidbodies suspended when a static clod shrinks or disappears beneath them.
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

        internal readonly struct SoilContact
        {
            public MeshCollider Collider { get; }
            public bool WasReduced { get; }

            public SoilContact(MeshCollider collider, bool wasReduced)
            {
                Collider = collider;
                WasReduced = wasReduced;
            }
        }

        internal readonly struct SoilPenetration
        {
            public SoilContact Contact { get; }
            public Vector3 SurfacePoint { get; }
            public Vector3 SurfaceNormal { get; }
            public float Depth { get; }
            public int LayerIndex { get; }

            public SoilPenetration(SoilContact contact, Vector3 surfacePoint, Vector3 surfaceNormal, float depth, int layerIndex)
            {
                Contact = contact;
                SurfacePoint = surfacePoint;
                SurfaceNormal = surfaceNormal;
                Depth = depth;
                LayerIndex = layerIndex;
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
