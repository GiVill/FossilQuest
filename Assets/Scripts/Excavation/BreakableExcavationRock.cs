using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.Excavation
{
    public enum RockStrikeOutcome
    {
        None,
        Hit,
        Broken
    }

    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10)]
    public sealed class BreakableExcavationRock : MonoBehaviour
    {
        private const string GrabbableLayerName = "Grabbable";
        private const int IgnoreRaycastLayer = 2;
        private const float DefaultRockMass = 1.5f;
        private const float HalfMass = .45f;
        private const float ShardMass = .08f;
        private const float HalfLifetime = 7.5f;
        private const float HalfShrinkDuration = .7f;
        private const float ShardLifetime = 4.5f;
        private const float ShardShrinkDuration = .5f;
        private const float DebrisFallDestroyDepth = 6f;

        [SerializeField] private MeshCollider impactSurface;
        [SerializeField] private MeshRenderer whole;
        [SerializeField] private GameObject cracked;
        [SerializeField] private GameObject opened;
        [SerializeField] private XRGrabInteractable enclosedFind;

        private StratifiedDigSite digSite;
        private Rigidbody body;
        private XRGrabInteractable grab;
        private Pose initialPose;
        private bool isCracked;
        private bool isBroken;

        public bool IsBroken => isBroken;

        private void Awake()
        {
            if (!impactSurface || !whole || !cracked || !opened)
            {
                Debug.LogWarning("La roccia richiede un collider d’impatto e i tre stati visivi.", this);
                enabled = false;
                return;
            }

            digSite = GetComponentInParent<StratifiedDigSite>();
            initialPose = new Pose(transform.position, transform.rotation);

            cracked.SetActive(false);
            opened.SetActive(false);
            whole.enabled = true;

            impactSurface.convex = true;
            impactSurface.isTrigger = false;
            impactSurface.enabled = true;

            int grabbableLayer = LayerMask.NameToLayer(GrabbableLayerName);
            if (grabbableLayer >= 0)
            {
                gameObject.layer = grabbableLayer;
                impactSurface.gameObject.layer = grabbableLayer;
            }

            if (!TryGetComponent(out body))
            {
                body = gameObject.AddComponent<Rigidbody>();
                body.mass = DefaultRockMass;
                body.linearDamping = .05f;
                body.angularDamping = .2f;
                body.useGravity = true;
                body.isKinematic = false;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            }
            body.maxDepenetrationVelocity = Mathf.Min(body.maxDepenetrationVelocity, 1f);

            if (!TryGetComponent(out grab))
            {
                grab = gameObject.AddComponent<XRGrabInteractable>();
                grab.useDynamicAttach = true;
                grab.trackScale = false;
                grab.throwOnDetach = false;
            }
            else if (grab.colliders.Count == 0)
            {
                grab.colliders.Add(impactSurface);
            }
        }

        private void Start()
        {
            if (!digSite)
                digSite = GetComponentInParent<StratifiedDigSite>();

            if (TryGetComponent<BuriedFossil>(out _))
                return;

            var overlapping = digSite && impactSurface && impactSurface.enabled
                ? digSite.FindOverlappingClods(impactSurface.bounds)
                : Array.Empty<MeshCollider>();

            if (overlapping.Length > 0)
            {
                var buried = gameObject.AddComponent<BuriedFossil>();
                buried.AssignCoveringClodsRuntime(overlapping);
            }
            else if (body && grab)
            {
                ExcavationDropRecovery.Protect(body, grab, parkUntilGrabbed: false,
                    digSite ? digSite.RecoveryFloors : null);
            }
        }

        internal bool IsImpactSurface(Collider surface) =>
            isActiveAndEnabled && !isBroken && impactSurface && impactSurface.enabled && surface == impactSurface;

        internal bool TryStrike() => Strike() != RockStrikeOutcome.None;

        internal RockStrikeOutcome Strike() =>
            Strike(impactSurface ? impactSurface.bounds.center : transform.position);

        internal RockStrikeOutcome Strike(Vector3 hitPoint)
        {
            if (!IsImpactSurface(impactSurface))
                return RockStrikeOutcome.None;

            if (!isCracked)
            {
                isCracked = true;
                whole.enabled = false;
                cracked.SetActive(true);
                return RockStrikeOutcome.Hit;
            }

            isBroken = true;
            var rockCenter = impactSurface.bounds.center;
            var inheritedVelocity = body && !body.isKinematic ? body.linearVelocity : Vector3.zero;

            if (grab)
            {
                if (grab.isSelected && grab.interactionManager)
                    grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab);
                grab.enabled = false;
            }

            impactSurface.enabled = false;
            whole.enabled = false;
            cracked.SetActive(false);

            if (TryGetComponent<ExcavationDropRecovery>(out var rockRecovery))
                Destroy(rockRecovery);

            if (body)
            {
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                body.detectCollisions = false;
                body.isKinematic = true;
            }

            // Activate the opened variant at the rock's current world pose before detaching find and debris.
            opened.SetActive(true);

            var worldParent = digSite ? digSite.transform : null;
            if (enclosedFind)
            {
                enclosedFind.transform.SetParent(worldParent, worldPositionStays: true);
                if (enclosedFind.TryGetComponent<Rigidbody>(out var findBody))
                {
                    findBody.detectCollisions = true;
                    findBody.isKinematic = false;
                    findBody.useGravity = true;
                    findBody.linearVelocity = inheritedVelocity * .25f;
                    findBody.angularVelocity = Vector3.zero;
                    findBody.WakeUp();
                    ExcavationDropRecovery.Protect(findBody, enclosedFind, parkUntilGrabbed: false,
                        digSite ? digSite.RecoveryFloors : null, homePoseOverride: initialPose);
                }
            }

            ReleaseDebris(rockCenter, hitPoint, inheritedVelocity, worldParent);
            return RockStrikeOutcome.Broken;
        }

        private void ReleaseDebris(Vector3 rockCenter, Vector3 hitPoint, Vector3 inheritedVelocity, Transform worldParent)
        {
            int grabbableLayer = LayerMask.NameToLayer(GrabbableLayerName);
            int pitLocomotionLayer = LayerMask.NameToLayer(StratifiedDigSite.PitLocomotionLayerName);
            int debrisExcludeMask = (1 << IgnoreRaycastLayer) |
                (grabbableLayer >= 0 ? (1 << grabbableLayer) : 0) |
                (pitLocomotionLayer >= 0 ? (1 << pitLocomotionLayer) : 0);

            var filters = opened.GetComponentsInChildren<MeshFilter>(false);
            foreach (var filter in filters)
            {
                if (!filter || !filter.sharedMesh || !filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled)
                    continue;

                if (enclosedFind && (filter.transform == enclosedFind.transform ||
                    filter.transform.IsChildOf(enclosedFind.transform)))
                    continue;

                bool isShard = IsShardTransform(filter.transform);
                var piece = filter.gameObject;
                var pieceCenter = renderer.bounds.center;

                piece.transform.SetParent(worldParent, worldPositionStays: true);
                piece.layer = IgnoreRaycastLayer;

                var collider = EnsureDebrisCollider(piece, filter.sharedMesh, isShard);
                if (collider)
                    collider.excludeLayers |= debrisExcludeMask;

                if (!piece.TryGetComponent<Rigidbody>(out var pieceBody))
                    pieceBody = piece.AddComponent<Rigidbody>();

                pieceBody.mass = isShard ? ShardMass : HalfMass;
                pieceBody.useGravity = true;
                pieceBody.isKinematic = false;
                pieceBody.detectCollisions = true;
                pieceBody.linearDamping = .25f;
                pieceBody.angularDamping = .4f;
                pieceBody.maxDepenetrationVelocity = 1.2f;
                pieceBody.collisionDetectionMode = CollisionDetectionMode.Discrete;
                pieceBody.excludeLayers |= debrisExcludeMask;

                var awayFromCenter = pieceCenter - rockCenter;
                if (awayFromCenter.sqrMagnitude < .00001f)
                {
                    var randomFlat = UnityEngine.Random.insideUnitCircle.normalized;
                    awayFromCenter = new Vector3(randomFlat.x, 0f, randomFlat.y);
                }
                else
                {
                    awayFromCenter.Normalize();
                }

                var awayFromHit = pieceCenter - hitPoint;
                if (awayFromHit.sqrMagnitude > .0001f)
                    awayFromCenter = (awayFromCenter * .7f + awayFromHit.normalized * .3f).normalized;

                var launchDir = (awayFromCenter + Vector3.up * (isShard ? .45f : .25f)).normalized;
                float speed = isShard ? UnityEngine.Random.Range(.75f, 1.45f) : UnityEngine.Random.Range(.35f, .65f);
                pieceBody.linearVelocity = inheritedVelocity * .4f + launchDir * speed;
                pieceBody.angularVelocity = UnityEngine.Random.insideUnitSphere * (isShard ? 8f : 3.5f);
                pieceBody.WakeUp();

                var lifetime = piece.AddComponent<RockDebrisLifetime>();
                lifetime.Configure(
                    shrinkAndDestroy: true,
                    lifetimeSeconds: isShard ? ShardLifetime : HalfLifetime,
                    shrinkDurationSeconds: isShard ? ShardShrinkDuration : HalfShrinkDuration,
                    minY: rockCenter.y - DebrisFallDestroyDepth);
            }
        }

        private static bool IsShardTransform(Transform node)
        {
            if (node.name.IndexOf("_Shard_", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            for (var parent = node.parent; parent; parent = parent.parent)
                if (string.Equals(parent.name, "Schegge", StringComparison.OrdinalIgnoreCase))
                    return true;

            return false;
        }

        private static Collider EnsureDebrisCollider(GameObject piece, Mesh mesh, bool isShard)
        {
            if (piece.TryGetComponent<Collider>(out var existing))
            {
                if (existing is MeshCollider existingMesh)
                    existingMesh.convex = true;
                existing.isTrigger = false;
                existing.enabled = true;
                return existing;
            }

            if (!isShard && mesh && mesh.vertexCount >= 4)
            {
                try
                {
                    var meshCollider = piece.AddComponent<MeshCollider>();
                    meshCollider.sharedMesh = mesh;
                    meshCollider.convex = true;
                    meshCollider.isTrigger = false;
                    return meshCollider;
                }
                catch (Exception)
                {
                    // Fall back to a lightweight BoxCollider if convex hull cooking fails on a thin mesh.
                }
            }

            var box = piece.AddComponent<BoxCollider>();
            if (mesh)
            {
                var bounds = mesh.bounds;
                box.center = bounds.center;
                box.size = Vector3.Max(bounds.size, Vector3.one * .005f);
            }
            box.isTrigger = false;
            return box;
        }

        [AddComponentMenu("")]
        private sealed class RockDebrisLifetime : MonoBehaviour
        {
            private bool shrinkAndDestroy;
            private float lifetime;
            private float shrinkDuration;
            private float minY;
            private Vector3 initialScale;
            private float age;

            internal void Configure(bool shrinkAndDestroy, float lifetimeSeconds, float shrinkDurationSeconds, float minY)
            {
                this.shrinkAndDestroy = shrinkAndDestroy;
                lifetime = lifetimeSeconds;
                shrinkDuration = Mathf.Max(.05f, shrinkDurationSeconds);
                this.minY = minY;
                initialScale = transform.localScale;
            }

            private void Update()
            {
                if (transform.position.y < minY)
                {
                    Destroy(gameObject);
                    return;
                }

                if (!shrinkAndDestroy)
                    return;

                age += Time.deltaTime;
                if (age < lifetime)
                    return;

                float t = Mathf.Clamp01((age - lifetime) / shrinkDuration);
                transform.localScale = initialScale * (1f - Mathf.SmoothStep(0f, 1f, t));
                if (t >= 1f)
                    Destroy(gameObject);
            }
        }
    }
}
