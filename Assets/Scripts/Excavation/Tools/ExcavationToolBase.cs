using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Classe base comune per gli attrezzi da scavo (Pala, Piccone, Pennello).
    /// Centralizza presa XR in modalità toggle, protezione dalle cadute, vibrazione aptica
    /// e tracciamento del movimento della punta relativo al rig del giocatore.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(XRGrabInteractable))]
    public abstract class ExcavationToolBase : MonoBehaviour
    {
        [Tooltip("Premi Grip per equipaggiare; premi di nuovo Grip per lasciare andare lo strumento.")]
        [SerializeField] protected bool toggleEquip = true;

        protected XRGrabInteractable Grab { get; private set; }      // Componente XR per la presa dell'attrezzo.
        protected XRBaseInputInteractor Hand { get; private set; }   // Mano XR che sta attualmente impugnando l'attrezzo.

        // Proprietà sovrascrivibili da ciascuno strumento per punta e tolleranze del gesto.
        protected abstract Transform ToolTip { get; }
        protected virtual float EquipSettleTime => 0.2f;             // Attesa iniziale dopo la presa per evitare falsi colpi.
        protected virtual float MaxFrameTravel => 0.5f;              // Spostamento massimo in un frame (filtra teletrasporti).
        protected virtual float MaxSampleDeltaTime => 0.15f;         // Delta time massimo valido tra due campioni consecutivi.

        private ToolEquipToggleSession equipSession;                 // Sessione che mantiene la presa Toggle sul controller.
        private Transform trackingRig;                               // Root XROrigin usata per misurare la punta rispetto al giocatore.
        private Vector3 previousLocalTip;                            // Posizione della punta nel frame precedente (spazio del rig).
        private Quaternion previousRigRotation;                      // Rotazione del rig nel frame precedente (filtra snap turn).
        private bool hasPreviousTip;                                 // True dopo il primo campione valido dalla presa.
        private float readyAt;                                       // Istante (Time.time) da cui lo strumento accetta gesti.

        protected virtual void Awake()
        {
            Grab = GetComponent<XRGrabInteractable>();
            ExcavationDropRecovery.IgnoreGrabbableCollisions(gameObject);
            if (TryGetComponent<Rigidbody>(out var body))
                ExcavationDropRecovery.Protect(body, Grab);

            OnToolAwake();
        }

        protected virtual void OnEnable()
        {
            if (!Grab)
                Grab = GetComponent<XRGrabInteractable>();

            Grab.selectEntered.AddListener(HandleSelected);
            Grab.selectExited.AddListener(HandleReleased);

            // Se l'attrezzo è già impugnato alla riattivazione, ripristina lo stato di presa.
            foreach (var selector in Grab.interactorsSelecting)
            {
                if (selector is XRBaseInputInteractor input)
                {
                    BeginHolding(input);
                    break;
                }
            }
        }

        protected virtual void OnDisable()
        {
            if (Grab)
            {
                Grab.selectEntered.RemoveListener(HandleSelected);
                Grab.selectExited.RemoveListener(HandleReleased);
            }
            StopHolding();
        }

        private void HandleSelected(SelectEnterEventArgs args)
        {
            if (!Hand && args.interactorObject is XRBaseInputInteractor input)
                BeginHolding(input);
        }

        private void HandleReleased(SelectExitEventArgs args)
        {
            if (!ReferenceEquals(args.interactorObject, Hand))
                return;

            OnToolReleased(args);
            StopHolding();
        }

        // Attiva la sessione di presa Toggle sulla mano e avvia il breve tempo di assestamento.
        private void BeginHolding(XRBaseInputInteractor input)
        {
            Hand = input;
            var origin = input.GetComponentInParent<XROrigin>();
            trackingRig = origin ? origin.transform : null;
            if (toggleEquip)
                equipSession = ToolEquipToggleSession.Acquire(input, Grab);

            // Attende l'assestamento del modello nella mano prima di leggere i gesti.
            readyAt = Time.time + EquipSettleTime;
            hasPreviousTip = false;
            OnToolEquipped();
        }

        // Rilascia la sessione Toggle, azzera il tracciamento della punta e avvisa la sottoclasse.
        private void StopHolding()
        {
            ReleaseEquipSession();
            Hand = null;
            trackingRig = null;
            hasPreviousTip = false;
            OnToolStoppedHolding();
        }

        private void ReleaseEquipSession()
        {
            if (equipSession)
                equipSession.Release(Grab);
            equipSession = null;
        }

        // Esegue la logica dello strumento solo quando è effettivamente impugnato e assestato.
        private void LateUpdate()
        {
            if (!toggleEquip && equipSession)
                ReleaseEquipSession();

            if (!Hand || !Hand.isActiveAndEnabled || !Grab || !Grab.isSelected || !ToolTip || Time.time < readyAt)
            {
                hasPreviousTip = false;
                OnToolNotReady();
                return;
            }

            OnToolTick(Time.deltaTime);
        }

        /// <summary>
        /// Calcola lo spostamento della punta nell'ultimo frame rispetto al rig del giocatore,
        /// scartando il movimento con lo stick, le rotazioni brusche e i salti di tracking.
        /// </summary>
        protected bool TrySampleTipMotion(
            out Vector3 fromWorld,
            out Vector3 toWorld,
            out Vector3 rigDelta,
            out float deltaTime)
        {
            toWorld = ToolTip.position;
            fromWorld = trackingRig ? trackingRig.TransformPoint(previousLocalTip) : previousLocalTip;
            var rigRotation = trackingRig ? trackingRig.rotation : Quaternion.identity;
            rigDelta = toWorld - fromWorld;
            deltaTime = Time.deltaTime;

            bool valid = hasPreviousTip &&
                deltaTime > 0f &&
                deltaTime <= MaxSampleDeltaTime &&
                rigDelta.sqrMagnitude <= MaxFrameTravel * MaxFrameTravel &&
                Quaternion.Angle(previousRigRotation, rigRotation) < 15f;

            previousLocalTip = trackingRig ? trackingRig.InverseTransformPoint(toWorld) : toWorld;
            previousRigRotation = rigRotation;
            hasPreviousTip = true;
            return valid;
        }

        protected void ResetTipTracking() => hasPreviousTip = false;

        // Invia un breve impulso di vibrazione aptica al controller che impugna lo strumento.
        protected void SendHaptic(float amplitude, float duration)
        {
            if (Hand)
                Hand.SendHapticImpulse(amplitude, duration);
        }

        protected virtual void OnToolAwake() { }
        protected virtual void OnToolEquipped() { }
        protected virtual void OnToolReleased(SelectExitEventArgs args) { }
        protected virtual void OnToolStoppedHolding() { }
        protected virtual void OnToolNotReady() { }
        protected virtual void OnToolTick(float deltaTime) { }
    }
}
