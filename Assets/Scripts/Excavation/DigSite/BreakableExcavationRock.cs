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

    /// <summary>
    /// Roccia frantumabile con il piccone: al primo colpo mostra la versione crepata,
    /// al secondo si apre liberando il fossile contenuto e delegando i frammenti a RockDebrisSpawner.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10)]
    public sealed class BreakableExcavationRock : MonoBehaviour
    {
        private const string GrabbableLayerName = "Grabbable";
        private const float DefaultRockMass = 1.5f;

        [SerializeField] private MeshCollider impactSurface;       // Collider della roccia intera che riceve i colpi del piccone.
        [SerializeField] private MeshRenderer whole;               // Mesh visiva dello stato intatto.
        [SerializeField] private GameObject cracked;               // Modello mostrato dopo il 1° colpo di piccone.
        [SerializeField] private GameObject opened;                // Contenitore con metà e schegge attivato al 2° colpo.
        [SerializeField] private XRGrabInteractable enclosedFind;  // Fossile racchiuso nella roccia da liberare alla rottura.

        private StratifiedDigSite digSite;
        private Rigidbody body;
        private XRGrabInteractable grab;
        private bool isCracked;  // True dopo il 1° colpo valido.
        private bool isBroken;   // True dopo il 2° colpo (roccia definitivamente aperta).

        public bool IsBroken => isBroken;

        // Prepara il collider d'impatto, il Rigidbody e la presa XR sulla roccia intatta.
        private void Awake()
        {
            if (!impactSurface || !whole || !cracked || !opened)
            {
                Debug.LogWarning("La roccia richiede un collider d'impatto e i tre stati visivi.", this);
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
                body.useGravity = true;
                body.isKinematic = false;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            }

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

        // Se la roccia è coperta da zolle, aggiunge BuriedFossil per bloccarla finché non viene scavata.
        private void Start()
        {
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

        // Verifica che il collider colpito dal piccone appartenga a questa roccia ancora intatta/crepata.
        internal bool IsImpactSurface(Collider surface) =>
            isActiveAndEnabled && !isBroken && impactSurface && impactSurface.enabled && surface == impactSurface;

        // Primo colpo: passa allo stato crepato. Secondo colpo: apre la roccia e libera reperto e schegge.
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

        // Disabilita la roccia intera, attiva il modello aperto e separa fisicamente fossile e frammenti.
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
            RockDebrisSpawner.Release(opened, enclosedFind, rockCenter, hitPoint, inheritedVelocity, worldParent, enclosedFindBody);
        }

        // Stacca il fossile contenuto nella roccia e attiva il recupero anti-caduta nel punto di rilascio.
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
            findBody.linearVelocity = inheritedVelocity * 0.25f;
            findBody.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            findBody.ResetCenterOfMass();
            findBody.WakeUp();

            var home = new Pose(findTransform.position, findTransform.rotation);
            ExcavationDropRecovery.Protect(findBody, enclosedFind, homePoseOverride: home);
            return findBody;
        }
    }
}
