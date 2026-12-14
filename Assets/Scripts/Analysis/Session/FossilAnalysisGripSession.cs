using FossilAR.Triceratops;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Analysis
{
    /// <summary>
    /// Gestisce la custodia temporanea del reperto durante l'analisi tramite una macchina a 5 stati:
    /// Inactive -> PanelOpen (fossile parcheggiato, la mano può spostare il pannello)
    ///          -> Holding (pannello chiuso, fossile restituito alla mano)
    ///          -> ArmedToDrop (il giocatore ha lasciato Grip, pronto al rilascio definitivo)
    ///          -> Dropping (il giocatore ha ripremuto Grip per posare il fossile).
    /// </summary>
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class FossilAnalysisGripSession : MonoBehaviour, IXRSelectFilter, IXRInputButtonReader
    {
        private enum SessionState
        {
            Inactive,     // Nessuna custodia attiva: mano e reperto funzionano normalmente.
            PanelOpen,    // Pannello aperto: il reperto è parcheggiato e la mano può afferrare il pannello.
            Holding,      // Pannello chiuso: il reperto è tornato in mano, ma il Grip della sessione è ancora premuto.
            ArmedToDrop,  // Il giocatore ha rilasciato il Grip: la prossima pressione poserà il reperto.
            Dropping      // Rilascio definitivo in corso (attende il rilascio del tasto per chiudere la sessione).
        }

        // Impostazioni originali dell'interactor e della presa da ripristinare alla chiusura.
        private struct SavedHandSettings
        {
            public XRBaseInputInteractor.InputTriggerType TriggerType;
            public bool KeepSelectedTargetValid;
            public bool ThrowOnDetach;
        }

        // Stato fisico originale del Rigidbody prima del parcheggio.
        private struct SavedBodySettings
        {
            public bool Saved;
            public bool IsKinematic;
            public bool UseGravity;
            public bool DetectCollisions;
        }

        private SessionState state = SessionState.Inactive;
        private XRBaseInputInteractor hand;        // Mano XR che stava impugnando il reperto.
        private XRGrabInteractable owner;          // Reperto custodito durante l'analisi.
        private XRGrabInteractable panelGrab;      // Maniglia del pannello UI afferrabile a pannello aperto.
        private FossilAssemblyPiece piece;         // Eventuale pezzo del Triceratopo (per bloccarne lo snap mentre è in analisi).
        private Rigidbody body;                    // Rigidbody del reperto congelato durante il parcheggio.
        private XRInputButtonReader selectInput;   // Lettore del tasto Grip della mano su cui installiamo il bypass.

        private SavedHandSettings savedHand;
        private SavedBodySettings savedBody;
        private bool panelGripReady;               // True dopo che il Grip iniziale è stato rilasciato (abilita la presa del pannello).
        private bool parked;                       // True mentre il reperto è scollegato dalla mano con fisica congelata.
        private bool parking;                      // Evita ricorsioni durante la Deselect() chiamata da Park().
        private bool physicalGrip;                 // Stato reale del pulsante Grip letto tramite il bypass.

        public bool canProcess => state != SessionState.Inactive;

        public bool Owns(XRGrabInteractable fossil) =>
            state is SessionState.PanelOpen or SessionState.Holding or SessionState.ArmedToDrop &&
            owner == fossil && owner && owner.isActiveAndEnabled;

        // Filtra le selezioni XR: a pannello aperto permette solo il pannello;
        // in rilascio permette agli socket dello scheletro di agganciare il reperto.
        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        {
            if (state == SessionState.Dropping)
                return interactor is XRSocketInteractor && ReferenceEquals(interactable, owner);

            if (!ReferenceEquals(interactor, hand))
                return false;

            return state == SessionState.PanelOpen
                ? panelGrab && ReferenceEquals(interactable, panelGrab)
                : ReferenceEquals(interactable, owner);
        }

        // Avvia (o riapre) la custodia XR sul reperto impugnato dalla mano e lo parcheggia subito.
        public static FossilAnalysisGripSession Acquire(XRBaseInputInteractor hand, XRGrabInteractable fossil)
        {
            if (!hand || !fossil || !hand.interactablesSelected.Contains(fossil) || !fossil.interactorsSelecting.Contains(hand))
                return null;

            // La sessione vive sul reperto così resta valida anche se il controller perde tracking.
            var session = fossil.GetComponent<FossilAnalysisGripSession>();
            if (session && session.state != SessionState.Inactive)
            {
                if (session.hand != hand || session.state == SessionState.Dropping)
                    return null;

                session.state = SessionState.PanelOpen;
                session.Park();
                return session;
            }

            if (hand.isPerformingManualInteraction || hand.selectInput == null || hand.selectInput.bypass != null)
                return null;

            session = BeginLease(hand, fossil, session);
            session.Park();
            return session;
        }

        // Installa il filtro di selezione e il bypass del Grip sulla mano, salvando le impostazioni originali.
        private static FossilAnalysisGripSession BeginLease(
            XRBaseInputInteractor hand,
            XRGrabInteractable fossil,
            FossilAnalysisGripSession session)
        {
            if (!session)
                session = fossil.gameObject.AddComponent<FossilAnalysisGripSession>();

            session.hand = hand;
            session.owner = fossil;
            session.piece = fossil.GetComponent<FossilAssemblyPiece>();
            session.body = fossil.GetComponent<Rigidbody>();
            session.selectInput = hand.selectInput;
            session.savedHand = new SavedHandSettings
            {
                KeepSelectedTargetValid = hand.keepSelectedTargetValid,
                TriggerType = hand.selectActionTrigger,
                ThrowOnDetach = fossil.throwOnDetach
            };
            session.savedBody = default;
            session.parked = false;
            session.state = SessionState.PanelOpen;
            session.enabled = true;

            hand.keepSelectedTargetValid = true;
            hand.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.State;
            session.selectInput.bypass = session;
            hand.selectFilters.Add(session);
            fossil.selectFilters.Add(session);

            if (session.piece)
                session.piece.SetAnalysisHeld(true);
            fossil.selectExited.AddListener(session.OnSelectionExited);
            return session;
        }

        // Chiamato alla chiusura del pannello: disabilita la presa del pannello e rimette il reperto in mano.
        public void FinishAnalysis()
        {
            if (state == SessionState.Inactive)
                return;

            AllowPanelGrab(null);
            state = SessionState.Holding;
            TryReequip();
        }

        // Registra (o rimuove) la maniglia del pannello UI che la mano può afferrare mentre il reperto è parcheggiato.
        internal void AllowPanelGrab(XRGrabInteractable grab)
        {
            panelGrab = grab;
            panelGripReady = false;
        }

        // Aggiorna la macchina a stati: mantiene parcheggiato il reperto a pannello aperto e gestisce il rilascio tramite Grip.
        private void LateUpdate()
        {
            if (state == SessionState.Inactive)
                return;

            if (!owner || !owner.isActiveAndEnabled || !hand)
            {
                Restore();
                return;
            }

            if (state == SessionState.PanelOpen)
            {
                Park();
                return;
            }

            if (!hand.isActiveAndEnabled)
            {
                Park();
                state = SessionState.Holding;
                return;
            }

            bool pressed = ReadPhysicalGrip();
            if (state == SessionState.Dropping)
            {
                if (!pressed)
                    Restore();
                return;
            }

            if (!SelectedByHand())
            {
                Park();
                TryReequip();
                state = SessionState.Holding;
                return;
            }

            // Dopo la chiusura del pannello, rilascia il reperto solo alla pressione successiva del Grip.
            if (state == SessionState.Holding)
            {
                if (!pressed)
                    state = SessionState.ArmedToDrop;
            }
            else if (state == SessionState.ArmedToDrop && pressed)
            {
                state = SessionState.Dropping;
                if (piece)
                    piece.SetAnalysisHeld(false);
                owner.throwOnDetach = savedHand.ThrowOnDetach;
                hand.PreprocessInteractor(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
                Deselect();
            }
        }

        private void OnSelectionExited(SelectExitEventArgs args)
        {
            if (state != SessionState.Inactive &&
                state != SessionState.Dropping &&
                !parking &&
                ReferenceEquals(args.interactorObject, hand))
            {
                Park();
            }
        }

        private bool SelectedByHand() =>
            hand && owner && hand.interactablesSelected.Contains(owner) && owner.interactorsSelecting.Contains(hand);

        private void Deselect()
        {
            if (SelectedByHand() && hand.interactionManager)
                hand.interactionManager.SelectExit((IXRSelectInteractor)hand, owner);
        }

        // Parcheggia temporaneamente il reperto congelandone la fisica mentre il pannello è aperto.
        private void Park()
        {
            if (parked || parking || !owner)
                return;

            parking = true;
            try
            {
                owner.throwOnDetach = false;
                Deselect();

                if (body)
                {
                    if (!savedBody.Saved)
                    {
                        savedBody = new SavedBodySettings
                        {
                            Saved = true,
                            IsKinematic = body.isKinematic,
                            UseGravity = body.useGravity,
                            DetectCollisions = body.detectCollisions
                        };
                    }

                    if (!body.isKinematic)
                    {
                        body.linearVelocity = Vector3.zero;
                        body.angularVelocity = Vector3.zero;
                    }
                    body.useGravity = false;
                    body.isKinematic = true;
                    body.detectCollisions = false;
                }

                parked = true;
            }
            finally
            {
                parking = false;
            }
        }

        private void RestorePhysics()
        {
            if (!body || !savedBody.Saved)
                return;

            body.isKinematic = savedBody.IsKinematic;
            body.useGravity = savedBody.UseGravity;
            body.detectCollisions = savedBody.DetectCollisions;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        // Riattiva la fisica del reperto e lo riassegna programmaticamente alla mano tramite l'InteractionManager XR.
        private void TryReequip()
        {
            if (state is SessionState.PanelOpen or SessionState.Dropping ||
                !hand || !hand.isActiveAndEnabled || !owner || !owner.isActiveAndEnabled ||
                !hand.interactionManager || hand.isPerformingManualInteraction || hand.hasSelection)
                return;

            if (!hand.interactionManager.isActiveAndEnabled ||
                !hand.interactionManager.IsRegistered((IXRInteractor)hand) ||
                !hand.interactionManager.IsRegistered((IXRInteractable)owner))
                return;

            RestorePhysics();
            parked = false;
            hand.PreprocessInteractor(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
            hand.interactionManager.SelectEnter((IXRSelectInteractor)hand, owner);
            if (!SelectedByHand())
                Park();
        }

        private bool ReadPhysicalGrip()
        {
            // Invoca il lettore XR che richiama il bypass e aggiorna physicalGrip.
            selectInput.ReadIsPerformed();
            return physicalGrip;
        }

        // Bypass del pulsante Grip per XRI: tiene viva la presa virtuale sul reperto o la dirotta sul pannello UI.
        bool IXRInputButtonReader.ReadIsPerformed()
        {
            physicalGrip = selectInput.ReadIsPerformed();
            if (state is SessionState.Inactive or SessionState.Dropping)
                return false;

            if (state != SessionState.PanelOpen || !panelGrab)
                return true;

            // Per afferrare il pannello occorre prima rilasciare il Grip con cui si teneva il reperto.
            if (!physicalGrip)
                panelGripReady = true;
            return panelGripReady && physicalGrip;
        }

        bool IXRInputButtonReader.ReadWasPerformedThisFrame() => false;
        bool IXRInputButtonReader.ReadWasCompletedThisFrame() => false;
        float IXRInputValueReader<float>.ReadValue() => state is SessionState.Inactive or SessionState.Dropping ? 0f : 1f;

        bool IXRInputValueReader<float>.TryReadValue(out float value)
        {
            value = state is SessionState.Inactive or SessionState.Dropping ? 0f : 1f;
            return true;
        }

        // Ripristina completamente filtri, bypass Grip, fisica del reperto e stato della mano al termine della custodia.
        private void Restore()
        {
            if (state == SessionState.Inactive)
                return;

            state = SessionState.Inactive;
            if (owner)
            {
                owner.selectExited.RemoveListener(OnSelectionExited);
                owner.selectFilters.Remove(this);
                owner.throwOnDetach = savedHand.ThrowOnDetach;
                Deselect();
                if (parked && !owner.isSelected)
                    RestorePhysics();
            }

            if (piece)
                piece.SetAnalysisHeld(false);

            if (hand)
            {
                if (selectInput != null && ReferenceEquals(selectInput.bypass, this))
                    selectInput.bypass = null;
                hand.keepSelectedTargetValid = savedHand.KeepSelectedTargetValid;
                hand.selectActionTrigger = savedHand.TriggerType;
                hand.selectFilters.Remove(this);
            }

            hand = null;
            owner = null;
            piece = null;
            body = null;
            selectInput = null;
            AllowPanelGrab(null);
            parked = false;
            enabled = false;
        }

        private void OnDisable() => Restore();
        private void OnDestroy() => Restore();
    }
}
