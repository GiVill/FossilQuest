using System;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>World-locked Canvas viewer and chat using the existing museum rig.</summary>
public sealed class FossilMuseumPreview : MonoBehaviour, IXRSelectFilter
{
    public Transform centerEye;
    public Transform rightController;
    public FossilModelScanner scanner;
    public FossilMuseumView view;
    [Range(.9f, 2f)] public float distance = 1.5f;
    [Range(.8f, 1.3f)] public float panelScale = 1;
    [Tooltip("Locomotion providers paused while reading; gravity and XR UI input remain active.")]
    public Behaviour[] suspendWhileOpen = Array.Empty<Behaviour>();
    public InteractionAttachController[] attachments = Array.Empty<InteractionAttachController>();
    bool closeHeld, centerHeld;
    bool[] suspendedStates, manipulationStates, uiStates, uiBlockStates;
    bool inputLeased;
    public bool IsVisible { get; private set; }
    public bool canProcess => isActiveAndEnabled && IsVisible;
    public bool Process(IXRSelectInteractor hand, IXRSelectInteractable target) => hand.interactablesSelected.Contains(target);

    void OnEnable()
    {
        if (!view) return;
        if (centerEye) view.canvas.worldCamera = centerEye.GetComponent<Camera>();
        view.Bind(CloseResult, Recenter, AskQuestion, RotateModel, ResetModel);
        view.SetVisible(false); IsVisible = false;
        if (scanner) foreach (var hand in scanner.hands) if (hand) hand.selectFilters.Add(this);
    }
    public void ShowSpecimen(Texture image, string title)
    {
        if (!view) throw new InvalidOperationException("Canvas analisi non collegato. Usa Prepara analisi fossili 3D.");
        IsVisible = true; view.SetVisible(true); LeaseInput(); Recenter();
        view.ShowResult(image, title, "Preparazione del reperto per la guida IA..."); view.SetTransferring(true);
        closeHeld = Button(CommonUsages.secondaryButton, XRNode.RightHand);
        centerHeld = Button(CommonUsages.primaryButton, XRNode.LeftHand);
    }
    public void RestoreDialogue() { if (IsVisible && scanner) view.ShowDialogue(scanner.Dialogue); }
    public void ReceiveAnswer(string answer, bool succeeded)
    { if (!IsVisible) return; if (succeeded) RestoreDialogue(); else view.ReceiveError(answer); }
    public void FinishTransfer() { if (view) view.SetTransferring(false); }
    public void SetWaiting() { if (view) view.SetWaiting(); }
    public bool TryGetModelFrame(out Vector3 center, out float side)
    { center = default; side = 0; return view && view.TryGetModelFrame(out center, out side); }
    void AskQuestion(int questionId)
    { if (scanner) scanner.Ask(questionId, ReceiveAnswer); else ReceiveAnswer("Scanner non collegato.", false); }
    void RotateModel(Vector2 degrees) { if (scanner) scanner.RotateModel(degrees); }
    void ResetModel() { if (scanner) scanner.ResetModel(); }
    public void CloseResult()
    {
        IsVisible = false;
        if (view) view.SetVisible(false);
        if (scanner) scanner.ReleaseSpecimen(); RestoreInput();
    }
    public void Recenter()
    {
        if (!centerEye) return;
        var forward = Vector3.ProjectOnPlane(centerEye.forward, Vector3.up);
        if (forward.sqrMagnitude < .01f) forward = Vector3.forward;
        forward.Normalize();
        transform.localScale = Vector3.one * panelScale;
        transform.SetPositionAndRotation(centerEye.position + forward * distance, Quaternion.LookRotation(forward, Vector3.up));
    }
    void LeaseInput()
    {
        if (inputLeased) return;
        suspendedStates = new bool[suspendWhileOpen.Length]; manipulationStates = new bool[attachments.Length];
        uiStates = new bool[scanner ? scanner.hands.Length : 0];
        uiBlockStates = new bool[uiStates.Length];
        for (int i = 0; i < suspendWhileOpen.Length; i++)
            if (suspendWhileOpen[i]) { suspendedStates[i] = suspendWhileOpen[i].enabled; suspendWhileOpen[i].enabled = false; }
        for (int i = 0; i < attachments.Length; i++)
            if (attachments[i]) { manipulationStates[i] = attachments[i].useManipulationInput; attachments[i].useManipulationInput = false; }
        if (scanner) for (int i = 0; i < scanner.hands.Length; i++)
            if (scanner.hands[i] is NearFarInteractor hand)
            {
                uiStates[i] = hand.enableUIInteraction; uiBlockStates[i] = hand.blockUIOnInteractableSelection;
                hand.enableUIInteraction = true; hand.blockUIOnInteractableSelection = false;
            }
        inputLeased = true;
    }
    void RestoreInput()
    {
        if (!inputLeased) return;
        for (int i = suspendWhileOpen.Length - 1; i >= 0; i--)
            if (suspendWhileOpen[i]) suspendWhileOpen[i].enabled = suspendedStates[i];
        for (int i = 0; i < attachments.Length; i++)
            if (attachments[i]) attachments[i].useManipulationInput = manipulationStates[i];
        if (scanner) for (int i = 0; i < scanner.hands.Length && i < uiStates.Length; i++)
            if (scanner.hands[i] is NearFarInteractor hand)
            { hand.enableUIInteraction = uiStates[i]; hand.blockUIOnInteractableSelection = uiBlockStates[i]; }
        inputLeased = false;
    }
    static bool Button(InputFeatureUsage<bool> usage, XRNode node) => InputDevices.GetDeviceAtXRNode(node).TryGetFeatureValue(usage, out bool value) && value;
    void LateUpdate()
    {
        if (!view || !IsVisible) return;
        if (!scanner || !scanner.HasHeldSpecimen) { CloseResult(); return; }
        bool close = Button(CommonUsages.secondaryButton, XRNode.RightHand), center = Button(CommonUsages.primaryButton, XRNode.LeftHand);
        if (close && !closeHeld) { CloseResult(); return; }
        if (center && !centerHeld) Recenter();
        closeHeld = close; centerHeld = center;
        if (scanner.IsTransitioning) return;
        if (view.IsOverModel)
        {
            var device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (device.TryGetFeatureValue(CommonUsages.primary2DAxis, out var stick) && stick.magnitude > .2f)
                scanner.RotateModel(new Vector2(-stick.x, stick.y) * (90 * Time.unscaledDeltaTime));
        }
        scanner.RefreshPreview();
    }
    void OnDisable()
    {
        CloseResult();
        if (scanner) foreach (var hand in scanner.hands) if (hand) hand.selectFilters.Remove(this);
        if (view) view.Unbind();
    }
}
