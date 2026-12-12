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
        private bool isCracked;
        private bool isBroken;

        public bool IsBroken => isBroken;

        // Prepara il collider che riceve i colpi e rende afferrabile la roccia intatta.
        private void Awake()
        {
            if (!impactSurface || !whole || !cracked || !opened)
            {
                Debug.LogWarning("La roccia richiede un collider d’impatto e i tre stati visivi.", this);
                enabled = false;
                return;
            }

            digSite = GetComponentInParent<StratifiedDigSite>();

            cracked.SetActive(false);
            opened.SetActive(false);
            whole.enabled = true;

            if (!impactSurface.sharedMesh && whole.TryGetComponent<MeshFilter>(out var wholeFilter) && wholeFilter.sharedMesh)
                impactSurface.sharedMesh = wholeFilter.sharedMesh;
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
            else
            {
                body.linearDamping = Mathf.Max(body.linearDamping, .05f);
                body.angularDamping = Mathf.Max(body.angularDamping, .2f);
            }
            body.maxDepenetrationVelocity = Mathf.Min(body.maxDepenetrationVelocity, .75f);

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

        // Cerca le zolle che coprono la roccia. Una roccia già libera può cadere ed essere recuperata subito.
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
            else
            {
                ExcavationDropRecovery.Protect(body, grab);
            }
        }

        internal bool IsImpactSurface(Collider surface) =>
            isActiveAndEnabled && !isBroken && impactSurface && impactSurface.enabled && surface == impactSurface;

        // Il primo colpo mostra la crepa e rende visibile il progresso.
        // Il secondo apre la roccia, libera il reperto e mette in movimento i frammenti.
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

            BreakOpen(hitPoint);
            return RockStrikeOutcome.Broken;
        }

        // Ferma la roccia intera e attiva il modello aperto nella stessa posizione.
        // Il reperto e i frammenti da qui proseguono come oggetti fisici separati.
        private void BreakOpen(Vector3 hitPoint)
        {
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

            opened.SetActive(true);

            var worldParent = digSite ? digSite.transform : null;
            var enclosedFindBody = ReleaseEnclosedFind(worldParent, inheritedVelocity);
            ReleaseDebris(rockCenter, hitPoint, inheritedVelocity, worldParent, enclosedFindBody);
        }

        // Stacca il reperto senza spostarlo e lo lascia cadere con parte della velocità della roccia.
        // Il recupero salva il punto di rilascio, così il reperto può tornare lì se cade nel vuoto.
        private Rigidbody ReleaseEnclosedFind(Transform worldParent, Vector3 inheritedVelocity)
        {
            if (!enclosedFind)
                return null;

            var findTransform = enclosedFind.transform;
            findTransform.SetParent(worldParent, worldPositionStays: true);
            if (!enclosedFind.TryGetComponent<Rigidbody>(out var findBody))
                return null;

            findBody.detectCollisions = true;
            findBody.isKinematic = false;
            findBody.useGravity = true;
            findBody.linearVelocity = inheritedVelocity * .25f;
            findBody.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            findBody.ResetCenterOfMass();
            findBody.WakeUp();
            var home = new Pose(findTransform.position, findTransform.rotation);
            ExcavationDropRecovery.Protect(findBody, enclosedFind, homePoseOverride: home);
            return findBody;
        }

        // Stacca dal modello aperto le metà e le schegge. Imposta massa, collisioni e durata
        // diverse per i due tipi di frammento, poi li allontana dal punto d'impatto.
        private void ReleaseDebris(
            Vector3 rockCenter,
            Vector3 hitPoint,
            Vector3 inheritedVelocity,
            Transform worldParent,
            Rigidbody enclosedFindBody)
        {
            int grabbableLayer = LayerMask.NameToLayer(GrabbableLayerName);
            int pitLocomotionLayer = LayerMask.NameToLayer(StratifiedDigSite.PitLocomotionLayerName);
            int halfExcludeMask = (1 << IgnoreRaycastLayer) |
                (pitLocomotionLayer >= 0 ? (1 << pitLocomotionLayer) : 0);
            int shardExcludeMask = halfExcludeMask |
                (grabbableLayer >= 0 ? (1 << grabbableLayer) : 0);

            var filters = opened.GetComponentsInChildren<MeshFilter>(false);
            foreach (var filter in filters)
            {
                if (!filter || !filter.sharedMesh || !filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled)
                    continue;

                if (enclosedFind && (filter.transform == enclosedFind.transform ||
                    filter.transform.IsChildOf(enclosedFind.transform)))
                    continue;

                bool isShard = IsShardTransform(filter.transform);
                int pieceExcludeMask = isShard ? shardExcludeMask : halfExcludeMask;
                var piece = filter.gameObject;
                var pieceCenter = renderer.bounds.center;

                piece.transform.SetParent(worldParent, worldPositionStays: true);
                piece.layer = IgnoreRaycastLayer;

                var collider = EnsureDebrisCollider(piece, filter.sharedMesh, isShard);
                if (collider)
                    collider.excludeLayers = pieceExcludeMask;

                if (!piece.TryGetComponent<Rigidbody>(out var pieceBody))
                    pieceBody = piece.AddComponent<Rigidbody>();

                pieceBody.mass = isShard ? ShardMass : HalfMass;
                pieceBody.useGravity = true;
                pieceBody.isKinematic = false;
                pieceBody.detectCollisions = true;
                pieceBody.linearDamping = .25f;
                pieceBody.angularDamping = .4f;
                pieceBody.maxDepenetrationVelocity = isShard ? 1.2f : .65f;
                pieceBody.collisionDetectionMode = isShard
                    ? CollisionDetectionMode.Discrete
                    : CollisionDetectionMode.ContinuousSpeculative;
                pieceBody.excludeLayers = pieceExcludeMask;

                LaunchDebris(pieceBody, pieceCenter - rockCenter, pieceCenter - hitPoint, inheritedVelocity, isShard);

                var lifetime = piece.AddComponent<RockDebrisLifetime>();
                lifetime.Configure(
                    lifetimeSeconds: isShard ? ShardLifetime : HalfLifetime,
                    shrinkDurationSeconds: isShard ? ShardShrinkDuration : HalfShrinkDuration,
                    minY: rockCenter.y - DebrisFallDestroyDepth,
                    supportedBody: isShard ? null : enclosedFindBody);
            }
        }

        // Combina la direzione dal centro della roccia con quella dal punto colpito.
        // Le schegge partono più veloci e ruotano più delle metà.
        private static void LaunchDebris(Rigidbody pieceBody, Vector3 awayFromCenter, Vector3 awayFromHit,
            Vector3 inheritedVelocity, bool isShard)
        {
            if (awayFromCenter.sqrMagnitude < .00001f)
            {
                var randomFlat = UnityEngine.Random.insideUnitCircle.normalized;
                awayFromCenter = new Vector3(randomFlat.x, 0f, randomFlat.y);
            }
            else
            {
                awayFromCenter.Normalize();
            }

            if (awayFromHit.sqrMagnitude > .0001f)
                awayFromCenter = (awayFromCenter * .7f + awayFromHit.normalized * .3f).normalized;

            var launchDirection = (awayFromCenter + Vector3.up * (isShard ? .45f : .25f)).normalized;
            float speed = isShard ? UnityEngine.Random.Range(.75f, 1.45f) : UnityEngine.Random.Range(.35f, .65f);
            pieceBody.linearVelocity = inheritedVelocity * .4f + launchDirection * speed;
            pieceBody.angularVelocity = UnityEngine.Random.insideUnitSphere * (isShard ? 8f : 3.5f);
            pieceBody.WakeUp();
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

        // Usa un solo BoxCollider per frammento, così la caduta ha una forma di collisione semplice.
        private static BoxCollider EnsureDebrisCollider(GameObject piece, Mesh mesh, bool isShard)
        {
            BoxCollider box = null;
            foreach (var col in piece.GetComponents<Collider>())
            {
                if (!col) continue;
                if (col is BoxCollider existingBox && !box)
                {
                    box = existingBox;
                }
                else
                {
                    col.enabled = false;
                }
            }

            if (!box)
            {
                box = piece.AddComponent<BoxCollider>();
                if (mesh)
                {
                    var bounds = mesh.bounds;
                    box.center = bounds.center;
                    box.size = Vector3.Max(bounds.size, Vector3.one * (isShard ? .005f : .015f));
                }
            }

            box.isTrigger = false;
            box.enabled = true;
            return box;
        }

        [AddComponentMenu("")]
        private sealed class RockDebrisLifetime : MonoBehaviour
        {
            private float lifetime;
            private float shrinkDuration;
            private float minY;
            private Vector3 initialScale;
            private float age;
            private Rigidbody supportedBody;
            private bool wokeOnShrink;

            internal void Configure(
                float lifetimeSeconds,
                float shrinkDurationSeconds,
                float minY,
                Rigidbody supportedBody = null)
            {
                lifetime = lifetimeSeconds;
                shrinkDuration = Mathf.Max(.05f, shrinkDurationSeconds);
                this.minY = minY;
                this.supportedBody = supportedBody;
                wokeOnShrink = false;
                initialScale = transform.localScale;
            }

            private void WakeSupportedBody()
            {
                if (supportedBody && !supportedBody.isKinematic)
                    supportedBody.WakeUp();
            }

            // Rimuove i pezzi caduti nel vuoto e rimpicciolisce gli altri alla scadenza.
            // Se il reperto poggia su una metà, lo risveglia perché possa cadere quando questa sparisce.
            private void Update()
            {
                if (transform.position.y < minY)
                {
                    WakeSupportedBody();
                    Destroy(gameObject);
                    return;
                }

                age += Time.deltaTime;
                if (age < lifetime)
                    return;

                if (!wokeOnShrink)
                {
                    wokeOnShrink = true;
                    WakeSupportedBody();
                }

                float t = Mathf.Clamp01((age - lifetime) / shrinkDuration);
                transform.localScale = initialScale * (1f - Mathf.SmoothStep(0f, 1f, t));
                if (t >= 1f)
                {
                    WakeSupportedBody();
                    Destroy(gameObject);
                }
            }
        }
    }
}
