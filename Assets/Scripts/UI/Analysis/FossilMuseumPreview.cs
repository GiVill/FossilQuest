using System;
using FossilAR.UI;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>World-locked analysis view and chat using the existing museum rig.</summary>
public sealed class FossilMuseumPreview : MonoBehaviour, IXRSelectFilter
{
    public Transform centerEye;
    public Transform rightController;
    public FossilModelScanner scanner;
    public FossilMuseumView view;
    [Range(.9f, 2f)] public float distance = 1.5f;
    [Range(.8f, 1.3f)] public float panelScale = 1;
    public InteractionAttachController[] attachments = Array.Empty<InteractionAttachController>();
    bool[] manipulationStates, uiStates, uiBlockStates;
    Vector2 leftStick, rightStick;
    bool inputLeased;
    IFossilAnalysisView activeView;
    FossilMuseumDocumentInput documentInput;
    public event Action<bool> VisibilityChanged;
    public bool IsVisible { get; private set; }
    internal bool IsReady => activeView != null;
    internal XRGrabInteractable PanelGrab => documentInput?.Grab;
    public bool canProcess => isActiveAndEnabled && IsVisible;
    public bool Process(IXRSelectInteractor hand, IXRSelectInteractable target) =>
        ReferenceEquals(target, PanelGrab) || hand.interactablesSelected.Contains(target);

    void OnEnable()
    {
        FossilMuseumDocumentView boundDocumentView = null;
        if (view)
        {
            activeView = view;
            if (centerEye) view.canvas.worldCamera = centerEye.GetComponent<Camera>();
        }
        else if (TryGetComponent<UIDocument>(out var document) &&
                 FossilMuseumDocumentView.TryCreate(document, out var documentView))
        {
            activeView = documentView;
            boundDocumentView = documentView;
            documentInput = new FossilMuseumDocumentInput(document, documentView);
        }
        if (!IsReady)
        {
            Debug.LogWarning("FossilAnalysis richiede il documento UI Toolkit del museo o una vista Canvas collegata.", this);
            return;
        }
        activeView.Bind(CloseResult, Recenter, AskQuestion, RotateModel, ResetModel);
        boundDocumentView?.BindVoice(BeginVoiceFromUI, EndVoiceFromUI);
        activeView.SetVisible(false); IsVisible = false;
        if (scanner) foreach (var hand in scanner.hands) if (hand) hand.selectFilters.Add(this);
    }
    public void ShowSpecimen(Texture image, string title)
    {
        if (!IsReady) throw new InvalidOperationException("Pannello di analisi non collegato.");
        bool wasVisible = IsVisible;
        IsVisible = true; activeView.SetVisible(true); LeaseInput(); Recenter();
        activeView.ShowResult(image, title, "Preparazione del reperto per la guida IA..."); activeView.SetTransferring(true);
        if (!wasVisible)
        {
            MuseumUIAudio.PlayPanelOpen();
            VisibilityChanged?.Invoke(true);
        }
    }
    public void RestoreDialogue() { if (IsVisible && scanner) activeView.ShowDialogue(scanner.Dialogue); }
    public void ReceiveAnswer(string answer, bool succeeded)
    { if (!IsVisible) return; if (succeeded) RestoreDialogue(); else activeView.ReceiveError(answer); }
    public void FinishTransfer() => activeView?.SetTransferring(false);
    public void SetWaiting() => activeView?.SetWaiting();
    internal void SetVoiceStatus(string message, bool blocksQuestions) => activeView?.SetVoiceStatus(message, blocksQuestions);
    public bool TryGetModelFrame(out Vector3 center, out float side)
    { center = default; side = 0; return IsReady && activeView.TryGetModelFrame(out center, out side); }
    void AskQuestion(int questionId)
    { if (scanner) scanner.Ask(questionId, ReceiveAnswer); else ReceiveAnswer("Scanner non collegato.", false); }
    void BeginVoiceFromUI() { if (scanner) scanner.BeginVoiceQuestion(); }
    void EndVoiceFromUI() { if (scanner) scanner.EndVoiceQuestion(); }
    void RotateModel(Vector2 degrees) { if (scanner) scanner.RotateModel(degrees); }
    void ResetModel() { if (scanner) scanner.ResetModel(); }
    public void CloseResult()
    {
        bool wasVisible = IsVisible;
        IsVisible = false;
        leftStick = rightStick = Vector2.zero;
        activeView?.SetVisible(false);
        RestoreInput();
        if (scanner) scanner.ReleaseSpecimen();
        if (wasVisible)
        {
            MuseumUIAudio.PlayPanelClose();
            VisibilityChanged?.Invoke(false);
        }
    }
    public void Recenter()
    {
        if (!centerEye) return;
        documentInput?.ReleaseGrab();
        var forward = Vector3.ProjectOnPlane(centerEye.forward, Vector3.up);
        if (forward.sqrMagnitude < .01f) forward = Vector3.forward;
        forward.Normalize();
        transform.localScale = Vector3.one * panelScale;
        transform.SetPositionAndRotation(centerEye.position + forward * distance, Quaternion.LookRotation(forward, Vector3.up));
    }
    void LeaseInput()
    {
        if (inputLeased) return;
        manipulationStates = new bool[attachments.Length];
        uiStates = new bool[scanner ? scanner.hands.Length : 0];
        uiBlockStates = new bool[uiStates.Length];
        for (int i = 0; i < attachments.Length; i++)
            if (attachments[i]) { manipulationStates[i] = attachments[i].useManipulationInput; attachments[i].useManipulationInput = false; }
        if (scanner) for (int i = 0; i < scanner.hands.Length; i++)
            if (scanner.hands[i] is NearFarInteractor hand)
            {
                uiStates[i] = hand.enableUIInteraction; uiBlockStates[i] = hand.blockUIOnInteractableSelection;
                hand.enableUIInteraction = true; hand.blockUIOnInteractableSelection = false;
            }
        inputLeased = true;
        documentInput?.Open(scanner ? scanner.hands : Array.Empty<XRBaseInteractor>());
    }
    void RestoreInput()
    {
        if (!inputLeased) return;
        documentInput?.Close();
        for (int i = 0; i < attachments.Length; i++)
            if (attachments[i]) attachments[i].useManipulationInput = manipulationStates[i];
        if (scanner) for (int i = 0; i < scanner.hands.Length && i < uiStates.Length; i++)
            if (scanner.hands[i] is NearFarInteractor hand)
            { hand.enableUIInteraction = uiStates[i]; hand.blockUIOnInteractableSelection = uiBlockStates[i]; }
        inputLeased = false;
    }
    internal void SetStickInput(Vector2 left, Vector2 right)
    {
        leftStick = left;
        rightStick = right;
    }
    void LateUpdate()
    {
        if (!IsReady || !IsVisible) return;
        if (!scanner || !scanner.HasHeldSpecimen) { CloseResult(); return; }
        if (scanner.IsTransitioning) return;
        documentInput?.Update(Time.unscaledDeltaTime, leftStick, rightStick);
        if (view && activeView.IsOverModel && rightStick.magnitude > .2f)
            scanner.RotateModel(new Vector2(-rightStick.x, rightStick.y) * (90 * Time.unscaledDeltaTime));
        scanner.RefreshPreview();
    }
    void OnDisable()
    {
        CloseResult();
        if (scanner) foreach (var hand in scanner.hands) if (hand) hand.selectFilters.Remove(this);
        documentInput?.Dispose();
        activeView?.Unbind();
        activeView = null;
        documentInput = null;
    }
}
