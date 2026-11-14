using FossilAR.Excavation;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>Keeps the analysed fossil safe independently of controller tracking or sleep.</summary>
[DisallowMultipleComponent, AddComponentMenu("")]
public sealed class FossilAnalysisGripSession : MonoBehaviour, IXRSelectFilter, IXRInputButtonReader
{
    XRBaseInputInteractor hand;
    XRGrabInteractable owner;
    FossilAssemblyPiece piece;
    Rigidbody body;
    XRInputButtonReader selectInput;
    XRBaseInputInteractor.InputTriggerType originalTrigger;
    bool leased, panelOpen, armed, dropping, parked, parking, bodySaved, physicalGrip;
    bool originalKeepSelected, originalThrow, originalKinematic, originalGravity, originalCollisions;
    public bool canProcess => leased;
    public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        => !panelOpen && !dropping && ReferenceEquals(interactor, hand) && ReferenceEquals(interactable, owner);
    public bool Owns(XRGrabInteractable fossil) => leased && !dropping && owner == fossil && owner && owner.isActiveAndEnabled;

    public static FossilAnalysisGripSession Acquire(XRBaseInputInteractor hand, XRGrabInteractable fossil)
    {
        if (!hand || !fossil || !hand.interactablesSelected.Contains(fossil) || !fossil.interactorsSelecting.Contains(hand)) return null;
        // The session lives on the fossil, not the controller that the modality manager may disable.
        var session = fossil.GetComponent<FossilAnalysisGripSession>();
        if (session && session.leased)
        {
            if (session.hand != hand || session.dropping) return null;
            session.panelOpen = true; session.armed = false; session.Park(); return session;
        }
        if (hand.isPerformingManualInteraction || hand.selectInput == null || hand.selectInput.bypass != null) return null;
        if (!session) session = fossil.gameObject.AddComponent<FossilAnalysisGripSession>();
        session.hand = hand; session.owner = fossil; session.piece = fossil.GetComponent<FossilAssemblyPiece>();
        session.body = fossil.GetComponent<Rigidbody>(); session.selectInput = hand.selectInput;
        session.originalKeepSelected = hand.keepSelectedTargetValid; session.originalTrigger = hand.selectActionTrigger;
        session.originalThrow = fossil.throwOnDetach;
        session.leased = true; session.panelOpen = true; session.dropping = false; session.armed = false;
        session.bodySaved = false; session.parked = false; session.enabled = true;
        hand.keepSelectedTargetValid = true; hand.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.State;
        session.selectInput.bypass = session;
        hand.selectFilters.Add(session); fossil.selectFilters.Add(session);
        if (session.piece) session.piece.SetAnalysisHeld(true);
        session.Park();
        fossil.selectExited.AddListener(session.SelectionExited);
        return session;
    }

    public void FinishAnalysis()
    {
        if (!leased) return;
        panelOpen = false; armed = false;
        TryReequip();
        // A Grip already held when B is pressed must first be released.
    }

    void LateUpdate()
    {
        if (!leased) return;
        if (!owner || !owner.isActiveAndEnabled || !hand) { Restore(); return; }
        if (panelOpen) { if (!parked) Park(); return; }
        if (!hand.isActiveAndEnabled) { Park(); armed = false; return; }
        bool pressed = ReadPhysicalGrip();
        if (dropping) { if (!pressed) Restore(); return; }
        if (!SelectedByHand()) { Park(); TryReequip(); armed = false; return; }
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
        // XRI may already have cancelled the selection during a disconnect. Never send a second exit.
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
            // Read the original physical settings after XRI has restored them on Select Exit.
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
    bool TryReequip()
    {
        if (panelOpen || dropping || !hand || !hand.isActiveAndEnabled || !owner || !owner.isActiveAndEnabled ||
            !hand.interactionManager || hand.isPerformingManualInteraction || hand.hasSelection) return false;
        if (!hand.interactionManager.isActiveAndEnabled || !hand.interactionManager.IsRegistered((IXRInteractor)hand) ||
            !hand.interactionManager.IsRegistered((IXRInteractable)owner)) return false;
        RestorePhysics(); parked = false;
        hand.PreprocessInteractor(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
        hand.interactionManager.SelectEnter((IXRSelectInteractor)hand, owner);
        if (SelectedByHand()) return true;
        Park(); return false;
    }

    bool ReadPhysicalGrip()
    {
        // XRInputButtonReader's bypass scope lets our implementation sample the raw reader safely.
        selectInput.ReadIsPerformed(); return physicalGrip;
    }
    bool IXRInputButtonReader.ReadIsPerformed()
    { physicalGrip = selectInput.ReadIsPerformed(); return leased && !dropping; }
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
        panelOpen = false; armed = false; dropping = false; parked = false;
        enabled = false;
    }
    void OnDisable() { Restore(); }
    void OnDestroy() { Restore(); }
}
