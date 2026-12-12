using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.Excavation
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(XRGrabInteractable))]
    public sealed class BuriedFossil : MonoBehaviour
    {
        [Tooltip("Assign every clod that covers or traps this fossil. All must be removed before pickup.")]
        [SerializeField] private MeshCollider[] coveringClods = Array.Empty<MeshCollider>();

        private StratifiedDigSite digSite;
        private Rigidbody body;
        private XRGrabInteractable grab;
        private Collider[] colliders;
        private bool[] enabledColliders;
        private Bounds buriedBounds;
        private bool hasBuriedBounds;
        private bool wasKinematic, wasDetectingCollisions, wasGrabbable;
        private bool subscribed;

        internal bool IsExposed { get; private set; }

        internal void AssignCoveringClodsRuntime(MeshCollider[] clods)
        {
            coveringClods = clods ?? Array.Empty<MeshCollider>();
        }

        // Salva lo stato dei collider, del Rigidbody e della presa, poi blocca il reperto.
        // Così resta in posizione e il giocatore può prenderlo solo dopo averlo liberato.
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
                if (colliders[i].enabled && !colliders[i].isTrigger && colliders[i].gameObject.activeInHierarchy)
                {
                    if (!hasBuriedBounds)
                    {
                        buriedBounds = colliders[i].bounds;
                        hasBuriedBounds = true;
                    }
                    else
                    {
                        buriedBounds.Encapsulate(colliders[i].bounds);
                    }
                }
                colliders[i].enabled = false;
            }

            if (!hasBuriedBounds)
            {
                foreach (var renderer in GetComponentsInChildren<Renderer>(false))
                {
                    if (!renderer.enabled)
                        continue;

                    if (!hasBuriedBounds)
                    {
                        buriedBounds = renderer.bounds;
                        hasBuriedBounds = true;
                    }
                    else
                    {
                        buriedBounds.Encapsulate(renderer.bounds);
                    }
                }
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

        // Verifica le zolle di copertura e ascolta gli aggiornamenti del sito per sapere quando ricontrollarle.
        private void Start()
        {
            if (!digSite || coveringClods.Length == 0 || Array.Exists(coveringClods, clod => !digSite.ContainsClod(clod)))
            {
                Debug.LogWarning("BuriedFossil: assign the covering clods from the parent StratifiedDigSite.", this);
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

        // Controlla se almeno una zolla tiene ancora sepolto il reperto.
        // Quando è libero, ripristina fisica e presa e salva il punto di recupero.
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

        private bool IsClodBlocking(MeshCollider clod)
        {
            return clod && !digSite.IsClodRemoved(clod) && clod.enabled && clod.gameObject.activeInHierarchy;
        }

        private void Unsubscribe()
        {
            if (subscribed && digSite)
                digSite.ClodChanged -= OnClodChanged;
            subscribed = false;
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }
    }
}
