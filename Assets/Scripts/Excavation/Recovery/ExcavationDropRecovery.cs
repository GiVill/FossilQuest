using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Protegge attrezzi, rocce e fossili durante lo scavo: imposta attrito e collisioni sicure,
    /// gestisce l'aggancio degli attrezzi sul rastrello e riporta alla posizione iniziale gli oggetti
    /// caduti nel vuoto o richiamati dal menu Impostazioni.
    /// </summary>
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class ExcavationDropRecovery : MonoBehaviour
    {
        private const float AbyssFallDepth = 8f;       // Metri sotto la quota iniziale oltre cui l'oggetto torna a casa.
        private const float MaxDepenetrationSpeed = .75f;
        private const string GrabbableLayerName = "Grabbable";

        // Materiali fisici ad alto attrito condivisi tra tutti i reperti, le rocce e gli attrezzi.
        private static PhysicsMaterial specimenFrictionMaterial;
        private static PhysicsMaterial rockFrictionMaterial;
        private static PhysicsMaterial toolFrictionMaterial;

        private Rigidbody body;
        private XRGrabInteractable grab;
        private Collider[] cachedColliders;
        private Pose homePose;                  // Posizione/rotazione iniziale di ritorno (usata se non ha un rastrello).
        private float homeCenterY;              // Quota iniziale di riferimento per rilevare cadute nel vuoto.
        private Transform dockPose;             // Slot sul rastrello (solo per gli attrezzi).
        private Vector3 dockContact;            // Punto locale dell'impugnatura usato per misurare la vicinanza allo slot.
        private float dockRadiusSquared;        // Raggio al quadrato entro cui l'attrezzo si aggancia al rilascio.
        private bool dockOnRelease;             // Flag consumato in LateUpdate dopo il rilascio XR.
        // Contiene i vincoli originali solo mentre l'attrezzo è bloccato sul rastrello.
        private RigidbodyConstraints? constraintsBeforeDocking;

        // Evita che gli attrezzi spingano rocce e reperti durante lo scavo.
        // Il filtro riguarda le collisioni fisiche. Le prese XR e i contatti col fondo continuano a funzionare.
        internal static void IgnoreGrabbableCollisions(GameObject toolRoot)
        {
            if (!toolRoot)
                return;

            int grabbableLayer = LayerMask.NameToLayer(GrabbableLayerName);
            if (grabbableLayer < 0)
                return;

            int grabbableMask = 1 << grabbableLayer;
            if (toolRoot.TryGetComponent<Rigidbody>(out var toolBody))
                toolBody.excludeLayers |= grabbableMask;

            foreach (var collider in toolRoot.GetComponentsInChildren<Collider>(true))
                collider.excludeLayers |= grabbableMask;
        }

        // Registra l'oggetto una volta sola. Salva il punto e la quota di ritorno,
        // imposta le collisioni durante la caduta e collega gli eventi di presa e rilascio.
        internal static void Protect(Rigidbody body, XRGrabInteractable grab, Pose? homePoseOverride = null)
        {
            if (!body || !grab || body.TryGetComponent<ExcavationDropRecovery>(out _))
                return;

            var recovery = body.gameObject.AddComponent<ExcavationDropRecovery>();
            recovery.body = body;
            recovery.grab = grab;
            recovery.homePose = homePoseOverride ?? new Pose(body.transform.position, body.transform.rotation);
            recovery.cachedColliders = body.GetComponentsInChildren<Collider>(true);

            grab.throwOnDetach = false;
            body.maxDepenetrationVelocity = Mathf.Min(body.maxDepenetrationVelocity, MaxDepenetrationSpeed);
            body.interpolation = RigidbodyInterpolation.Interpolate;

            Physics.SyncTransforms();
            if (!body.isKinematic)
                body.ResetCenterOfMass();
            body.collisionDetectionMode = body.isKinematic
                ? CollisionDetectionMode.ContinuousSpeculative
                : CollisionDetectionMode.ContinuousDynamic;

            recovery.ConfigurePhysicsMaterialAndDamping();
            recovery.homeCenterY = recovery.GetCenterY();

            grab.firstSelectEntered.AddListener(recovery.OnGrabbed);
            grab.lastSelectExited.AddListener(recovery.OnReleased);
        }

        // Assegna attrito e smorzamento in base al tipo di oggetto, rispettando i materiali già assegnati.
        private void ConfigurePhysicsMaterialAndDamping()
        {
            bool isTool = body.GetComponent<ExcavationToolBase>();
            body.linearDamping = Mathf.Max(body.linearDamping, isTool ? 0f : .05f);
            body.angularDamping = Mathf.Max(body.angularDamping, isTool ? .05f : .2f);

            PhysicsMaterial material;
            if (isTool)
                material = GetFrictionMaterial(ref toolFrictionMaterial, "ExcavationToolFriction",
                    .72f, .82f, PhysicsMaterialCombine.Average);
            else if (body.GetComponent<BreakableExcavationRock>())
                material = GetFrictionMaterial(ref rockFrictionMaterial, "ExcavationRockFriction",
                    .85f, .92f, PhysicsMaterialCombine.Maximum);
            else
                material = GetFrictionMaterial(ref specimenFrictionMaterial, "ExcavationSpecimenFriction",
                    .75f, .85f, PhysicsMaterialCombine.Average);

            foreach (var collider in cachedColliders)
            {
                if (collider && !collider.isTrigger && !collider.sharedMaterial)
                    collider.sharedMaterial = material;
            }
        }

        private static PhysicsMaterial GetFrictionMaterial(ref PhysicsMaterial material, string name,
            float dynamicValue, float staticValue, PhysicsMaterialCombine combine)
        {
            if (material)
                return material;

            material = new PhysicsMaterial(name)
            {
                dynamicFriction = dynamicValue,
                staticFriction = staticValue,
                bounciness = 0f,
                frictionCombine = combine,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
            return material;
        }

        // Lascia che l'oggetto cada normalmente. Lo riporta indietro solo se scende
        // più di otto metri sotto la quota di partenza.
        private void FixedUpdate()
        {
            if (constraintsBeforeDocking.HasValue || !grab || !grab.isActiveAndEnabled || grab.isSelected ||
                !body || body.isKinematic || !body.detectCollisions || body.IsSleeping())
                return;

            if (GetCenterY() < homeCenterY - AbyssFallDepth)
                ReturnHome();
        }

        // Usa il punto medio tra la base e la cima dei collider attivi anche se il pivot è spostato.
        private float GetCenterY()
        {
            if (cachedColliders == null || cachedColliders.Length == 0)
                cachedColliders = GetComponentsInChildren<Collider>(true);

            float bottom = float.PositiveInfinity;
            float top = float.NegativeInfinity;
            foreach (var col in cachedColliders)
            {
                if (!col || col.isTrigger || !col.enabled || !col.gameObject.activeInHierarchy)
                    continue;

                var bounds = col.bounds;
                bottom = Mathf.Min(bottom, bounds.min.y);
                top = Mathf.Max(top, bounds.max.y);
            }
            return bottom <= top ? (bottom + top) * .5f : body.worldCenterOfMass.y;
        }

        public bool IsHeld => grab && grab.isSelected;
        public bool IsInAnalysisCustody => body && !body.detectCollisions;

        // Assegna all'attrezzo il suo posto sul rastrello e aggiorna la quota da cui misurare la caduta.
        internal void BindDock(Transform pose, Vector3 contactInToolSpace, float radius)
        {
            dockPose = pose;
            dockContact = contactInToolSpace;
            dockRadiusSquared = radius * radius;
            ReturnHome();
            homeCenterY = GetCenterY();
        }

        // Gestisce il recupero dal menu. Può liberare un oggetto dalla mano se richiesto.
        // Un oggetto con le collisioni sospese, ad esempio durante l'analisi, resta dov'è.
        public bool TryReturnHome(bool forceReleaseIfHeld)
        {
            if (!body || !grab || !gameObject.activeInHierarchy)
                return false;

            if (grab.isSelected)
            {
                var manager = grab.interactionManager;
                if (!forceReleaseIfHeld || !manager)
                    return false;

                manager.CancelInteractableSelection((IXRSelectInteractable)grab);
                if (grab.isSelected)
                    return false;
            }

            if (!body.detectCollisions)
                return false;

            ReturnHome();
            return true;
        }

        // Riposiziona l'oggetto e ferma la caduta. Sul rastrello lo blocca fino alla prossima presa.
        private void ReturnHome()
        {
            dockOnRelease = false;
            RestoreConstraints();

            var pose = dockPose ? new Pose(dockPose.position, dockPose.rotation) : homePose;
            StopMotion();
            body.transform.SetPositionAndRotation(pose.position, pose.rotation);
            body.position = pose.position;
            body.rotation = pose.rotation;
            Physics.SyncTransforms();

            if (dockPose)
            {
                constraintsBeforeDocking = body.constraints;
                body.constraints = RigidbodyConstraints.FreezeAll;
                return;
            }

            ResumeDynamicCollisions();
        }

        // Ripristina i vincoli fisici dell'attrezzo quando il giocatore lo prende dal rastrello.
        private void OnGrabbed(SelectEnterEventArgs args)
        {
            dockOnRelease = false;
            if (body)
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            RestoreConstraints();
        }

        private void RestoreConstraints()
        {
            if (!constraintsBeforeDocking.HasValue)
                return;

            body.constraints = constraintsBeforeDocking.Value;
            constraintsBeforeDocking = null;
        }

        // Riattiva la fisica di caduta e controlla la distanza tra impugnatura e posto sul rastrello.
        // Se l'attrezzo è abbastanza vicino, programma il riposizionamento a fine frame.
        private void OnReleased(SelectExitEventArgs args)
        {
            StopMotion();
            ResumeDynamicCollisions();

            if (!dockPose || args.isCanceled || args.interactorObject is not XRBaseInputInteractor)
                return;

            var releasedContact = transform.TransformPoint(dockContact);
            var targetContact = dockPose.TransformPoint(dockContact);
            dockOnRelease = (releasedContact - targetContact).sqrMagnitude <= dockRadiusSquared;
        }

        // Riposiziona l'attrezzo dopo che XR ha finito di gestire il rilascio.
        private void LateUpdate()
        {
            if (!dockOnRelease)
                return;

            dockOnRelease = false;
            if (dockPose && grab && !grab.isSelected && body && body.detectCollisions)
                ReturnHome();
        }

        private void ResumeDynamicCollisions()
        {
            if (!body || body.isKinematic)
                return;

            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.WakeUp();
        }

        private void StopMotion()
        {
            if (body && !body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        private void OnDestroy()
        {
            if (grab)
            {
                grab.firstSelectEntered.RemoveListener(OnGrabbed);
                grab.lastSelectExited.RemoveListener(OnReleased);
            }
        }
    }
}
