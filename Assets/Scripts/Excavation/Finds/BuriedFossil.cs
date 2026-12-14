using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Blocca un fossile (o una roccia) sepolto finché tutte le zolle di copertura assegnate
    /// non vengono rimosse dallo StratifiedDigSite. Appena libero, ripristina fisica, presa XR
    /// e protezione anti-caduta.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(XRGrabInteractable))]
    public sealed class BuriedFossil : MonoBehaviour
    {
        [Tooltip("Assegna tutte le zolle che coprono questo reperto. Devono essere rimosse tutte prima della presa.")]
        [SerializeField] private MeshCollider[] coveringClods = Array.Empty<MeshCollider>();

        private StratifiedDigSite digSite;
        private Rigidbody body;
        private XRGrabInteractable grab;
        private Collider[] colliders;        // Tutti i collider del reperto disattivati finché resta sepolto.
        private bool[] enabledColliders;     // Stato originale di ogni collider da ripristinare allo sblocco.
        private bool wasKinematic, wasDetectingCollisions, wasGrabbable;
        private bool subscribed;

        // True quando tutte le zolle di copertura sono state rimosse e il reperto è libero.
        internal bool IsExposed { get; private set; }

        internal void AssignCoveringClodsRuntime(MeshCollider[] clods)
        {
            coveringClods = clods ?? Array.Empty<MeshCollider>();
        }

        // Salva lo stato iniziale di collider, Rigidbody e presa, poi congela il reperto sotto terra.
        private void Awake()
        {
            digSite = GetComponentInParent<StratifiedDigSite>();
            body = GetComponent<Rigidbody>();
            grab = GetComponent<XRGrabInteractable>();
            wasKinematic = body.isKinematic;
            wasDetectingCollisions = body.detectCollisions;
            wasGrabbable = grab.enabled;

            colliders = GetComponentsInChildren<Collider>(true);
            enabledColliders = new bool[colliders.Length];
            for (int i = 0; i < colliders.Length; i++)
            {
                enabledColliders[i] = colliders[i].enabled;
                colliders[i].enabled = false;
            }

            grab.enabled = false;
            body.detectCollisions = false;
            if (!wasKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }
        }

        private void Start()
        {
            if (!digSite || coveringClods.Length == 0 || Array.Exists(coveringClods, clod => !digSite.ContainsClod(clod)))
            {
                Debug.LogWarning("BuriedFossil: assegna le zolle di copertura dallo StratifiedDigSite genitore.", this);
                return;
            }

            digSite.ClodChanged += OnClodChanged;
            subscribed = true;
            TryExpose();
        }

        private void OnClodChanged(MeshCollider clod)
        {
            if (Array.IndexOf(coveringClods, clod) >= 0)
                TryExpose();
        }

        // Quando nessuna zolla copre più il reperto, riattiva collider, fisica e presa XR.
        private void TryExpose()
        {
            if (IsExposed)
                return;

            foreach (var clod in coveringClods)
                if (IsClodBlocking(clod))
                    return;

            Unsubscribe();
            IsExposed = true;

            for (int i = 0; i < colliders.Length; i++)
                if (colliders[i])
                    colliders[i].enabled = enabledColliders[i];

            body.detectCollisions = wasDetectingCollisions;
            body.isKinematic = wasKinematic;
            Physics.SyncTransforms();

            if (!body.isKinematic)
            {
                body.ResetCenterOfMass();
                body.ResetInertiaTensor();
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.WakeUp();
            }

            ExcavationDropRecovery.Protect(body, grab);
            grab.enabled = wasGrabbable;
        }

        // Controlla se una singola zolla di copertura è ancora presente e blocca il reperto.
        private bool IsClodBlocking(MeshCollider clod) =>
            clod && !digSite.IsClodRemoved(clod) && clod.enabled && clod.gameObject.activeInHierarchy;

        private void Unsubscribe()
        {
            if (subscribed && digSite)
                digSite.ClodChanged -= OnClodChanged;
            subscribed = false;
        }

        private void OnDestroy() => Unsubscribe();
    }
}
