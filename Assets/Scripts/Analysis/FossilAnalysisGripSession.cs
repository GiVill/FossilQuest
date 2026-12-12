using FossilAR.Triceratops;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Analysis
{
    /// <summary>Custodisce il reperto durante l'analisi e lo restituisce alla mano alla chiusura.</summary>
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class FossilAnalysisGripSession : MonoBehaviour, IXRSelectFilter, IXRInputButtonReader
    {
        XRBaseInputInteractor hand;
        XRGrabInteractable owner;
        XRGrabInteractable panelGrab;
        FossilAssemblyPiece piece;
        Rigidbody body;
        XRInputButtonReader selectInput;
        XRBaseInputInteractor.InputTriggerType originalTrigger;
        bool leased, panelOpen, panelGripReady, armed, dropping, parked, parking, bodySaved, physicalGrip;
        bool originalKeepSelected, originalThrow, originalKinematic, originalGravity, originalCollisions;
        public bool canProcess => leased;

        // Durante l'analisi la stessa mano può afferrare il pannello.
        // Al rilascio, l'alloggiamento dello scheletro può selezionare il reperto.
        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        {
            if (dropping) return interactor is XRSocketInteractor && ReferenceEquals(interactable, owner);
            if (!ReferenceEquals(interactor, hand)) return false;
            return panelOpen ? panelGrab && ReferenceEquals(interactable, panelGrab) : ReferenceEquals(interactable, owner);
        }
        public bool Owns(XRGrabInteractable fossil) => leased && !dropping && owner == fossil && owner && owner.isActiveAndEnabled;

        public static FossilAnalysisGripSession Acquire(XRBaseInputInteractor hand, XRGrabInteractable fossil)
        {
            if (!hand || !fossil || !hand.interactablesSelected.Contains(fossil) || !fossil.interactorsSelecting.Contains(hand)) return null;
            // La sessione vive sul reperto così continua anche se il controller si spegne.
            var session = fossil.GetComponent<FossilAnalysisGripSession>();
            if (session && session.leased)
            {
                if (session.hand != hand || session.dropping) return null;
                session.panelOpen = true;
                session.armed = false;
                session.Park();
                return session;
            }
            if (hand.isPerformingManualInteraction || hand.selectInput == null || hand.selectInput.bypass != null) return null;
            session = BeginLease(hand, fossil, session);
            session.Park();
            return session;
        }

        static FossilAnalysisGripSession BeginLease(XRBaseInputInteractor hand, XRGrabInteractable fossil, FossilAnalysisGripSession session)
        {
            if (!session) session = fossil.gameObject.AddComponent<FossilAnalysisGripSession>();
            session.hand = hand;
            session.owner = fossil;
            session.piece = fossil.GetComponent<FossilAssemblyPiece>();
            session.body = fossil.GetComponent<Rigidbody>();
            session.selectInput = hand.selectInput;
            session.originalKeepSelected = hand.keepSelectedTargetValid;
            session.originalTrigger = hand.selectActionTrigger;
            session.originalThrow = fossil.throwOnDetach;
            session.leased = true;
            session.panelOpen = true;
            session.dropping = false;
            session.armed = false;
            session.bodySaved = false;
            session.parked = false;
            session.enabled = true;
            hand.keepSelectedTargetValid = true;
            hand.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.State;
            session.selectInput.bypass = session;
            hand.selectFilters.Add(session);
            fossil.selectFilters.Add(session);
            if (session.piece) session.piece.SetAnalysisHeld(true);
            fossil.selectExited.AddListener(session.SelectionExited);
            return session;
        }

        public void FinishAnalysis()
        {
            if (!leased) return;
            AllowPanelGrab(null);
            panelOpen = false;
            // Il rilascio del reperto richiede una nuova pressione del Grip dopo la chiusura.
            armed = false;
            TryReequip();
        }

        internal void AllowPanelGrab(XRGrabInteractable grab)
        {
            panelGrab = grab;
            panelGripReady = false;
        }

        void LateUpdate()
        {
            if (!leased) return;
            if (!owner || !owner.isActiveAndEnabled || !hand)
            {
                Restore();
                return;
            }
            if (panelOpen)
            {
                Park();
                return;
            }
            if (!hand.isActiveAndEnabled)
            {
                Park();
                armed = false;
                return;
            }
            bool pressed = ReadPhysicalGrip();
            if (dropping)
            {
                if (!pressed) Restore();
                return;
            }
            if (!SelectedByHand())
            {
                Park();
                TryReequip();
                armed = false;
                return;
            }
            if (!pressed) armed = true;
            else if (armed)
            {
                dropping = true;
                if (piece) piece.SetAnalysisHeld(false);
                owner.throwOnDetach = originalThrow;
                hand.PreprocessInteractor(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
                Deselect();
            }
        }

        void SelectionExited(SelectExitEventArgs args)
        {
            if (leased && !dropping && !parking && ReferenceEquals(args.interactorObject, hand)) Park();
        }
        bool SelectedByHand() => hand && owner && hand.interactablesSelected.Contains(owner) && owner.interactorsSelecting.Contains(hand);
        void Deselect()
        {
            // Un'interruzione del tracking può avere già chiuso la selezione XR.
            if (SelectedByHand() && hand.interactionManager)
                hand.interactionManager.SelectExit((IXRSelectInteractor)hand, owner);
        }
        void Park()
        {
            if (parked || parking || !owner) return;
            parking = true;
            try
            {
                owner.throwOnDetach = false;
                Deselect();
                // Salva le impostazioni del Rigidbody dopo che XRI le ha ripristinate al distacco.
                if (body)
                {
                    if (!bodySaved)
                    {
                        originalKinematic = body.isKinematic; originalGravity = body.useGravity;
                        originalCollisions = body.detectCollisions; bodySaved = true;
                    }
                    if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
                    body.useGravity = false; body.isKinematic = true; body.detectCollisions = false;
                }
                parked = true;
            }
            finally { parking = false; }
        }
        void RestorePhysics()
        {
            if (!body || !bodySaved) return;
            body.isKinematic = originalKinematic; body.useGravity = originalGravity; body.detectCollisions = originalCollisions;
            if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
        }
        void TryReequip()
        {
            if (panelOpen || dropping || !hand || !hand.isActiveAndEnabled || !owner || !owner.isActiveAndEnabled ||
                !hand.interactionManager || hand.isPerformingManualInteraction || hand.hasSelection) return;
            if (!hand.interactionManager.isActiveAndEnabled || !hand.interactionManager.IsRegistered((IXRInteractor)hand) ||
                !hand.interactionManager.IsRegistered((IXRInteractable)owner)) return;
            RestorePhysics();
            parked = false;
            hand.PreprocessInteractor(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
            hand.interactionManager.SelectEnter((IXRSelectInteractor)hand, owner);
            if (!SelectedByHand()) Park();
        }

        bool ReadPhysicalGrip()
        {
            // Il lettore XR usa il bypass per registrare lo stato fisico del Grip.
            selectInput.ReadIsPerformed();
            return physicalGrip;
        }
        bool IXRInputButtonReader.ReadIsPerformed()
        {
            physicalGrip = selectInput.ReadIsPerformed();
            if (!leased || dropping) return false;
            if (!panelOpen || !panelGrab) return true;
            // Per afferrare il pannello, rilascia prima il Grip usato sul reperto.
            if (!physicalGrip) panelGripReady = true;
            return panelGripReady && physicalGrip;
        }
        bool IXRInputButtonReader.ReadWasPerformedThisFrame() => false;
        bool IXRInputButtonReader.ReadWasCompletedThisFrame() => false;
        float IXRInputValueReader<float>.ReadValue() => leased && !dropping ? 1 : 0;
        bool IXRInputValueReader<float>.TryReadValue(out float value)
        { value = leased && !dropping ? 1 : 0; return true; }

        void Restore()
        {
            if (!leased) return;
            leased = false;
            if (owner)
            {
                owner.selectExited.RemoveListener(SelectionExited);
                owner.selectFilters.Remove(this); owner.throwOnDetach = originalThrow;
                Deselect();
                if (parked && !owner.isSelected) RestorePhysics();
            }
            if (piece) piece.SetAnalysisHeld(false);
            if (hand)
            {
                if (selectInput != null && ReferenceEquals(selectInput.bypass, this)) selectInput.bypass = null;
                hand.keepSelectedTargetValid = originalKeepSelected; hand.selectActionTrigger = originalTrigger;
                hand.selectFilters.Remove(this);
            }
            hand = null; owner = null; piece = null; body = null; selectInput = null;
            AllowPanelGrab(null);
            panelOpen = false; armed = false; dropping = false; parked = false;
            enabled = false;
        }
        void OnDisable() { Restore(); }
        void OnDestroy() { Restore(); }
    }
}
