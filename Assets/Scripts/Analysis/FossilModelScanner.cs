using System;
using FossilAR.Excavation;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>Explicit analysis of virtual fossils; never accesses passthrough cameras.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(LLMManager))]
public sealed class FossilModelScanner : MonoBehaviour
{
    public FossilMuseumPreview resultUI;
    public XRBaseInteractor[] hands = Array.Empty<XRBaseInteractor>();
    public FossilAnalysisSettings presentation;
    LLMManager client;
    FossilModelPreview model;
    FossilPartId currentPart;
    bool hasSpecimen, scanPressed;
    int requestVersion;
    FossilAssemblyPiece source;
    MeshRenderer[] sourceRenderers;
    bool[] sourceVisibility;
    FossilAnalysisTransfer transfer;
    FossilAnalysisHint hint;
    FossilAnalysisGripSession gripSession;
    public RenderTexture ModelTexture => model?.Texture;
    public bool HasSpecimen => hasSpecimen;
    public bool IsBusy => client && client.IsBusy;
    public bool IsTransitioning => transfer != null;
    public FossilDialogueSession Dialogue => source ? source.Dialogue : null;
    public bool HasHeldSpecimen => source &&
        ((gripSession && gripSession.Owns(source.GetComponent<XRGrabInteractable>())) || HeldByOurHands(source));

    void Awake() { client = GetComponent<LLMManager>(); }
    void Update()
    {
        bool pressed = InputDevices.GetDeviceAtXRNode(XRNode.RightHand)
            .TryGetFeatureValue(CommonUsages.primaryButton, out bool value) && value;
        if (resultUI && resultUI.IsVisible && !HasHeldSpecimen) resultUI.CloseResult();
        if (pressed && !scanPressed && resultUI && !resultUI.IsVisible) ScanHeldFossil();
        scanPressed = pressed;
    }
    void LateUpdate()
    {
        if (!presentation || !resultUI) return;
        if (resultUI.IsVisible)
        {
            hint?.Hide();
            if (transfer != null)
            {
                try
                {
                    if (!HasHeldSpecimen) { resultUI.CloseResult(); return; }
                    if (!transfer.Tick(resultUI)) return;
                    transfer.Dispose(); transfer = null; resultUI.FinishTransfer();
                    resultUI.RestoreDialogue();
                    if (!source.IsAnalyzed)
                    {
                        resultUI.SetWaiting();
                        Ask(FossilDialogueSession.IntroductionId, resultUI.ReceiveAnswer);
                    }
                }
                catch (Exception exception) { Debug.LogException(exception, this); resultUI.CloseResult(); }
            }
            return;
        }
        var piece = FindHeld(out var hand);
        if (piece)
        {
            if (hint == null) hint = new FossilAnalysisHint(presentation);
            hint.Show(hand.transform, resultUI.centerEye, piece.IsAnalyzed);
        }
        else hint?.Hide();
    }
    public void ScanHeldFossil() { var piece = FindHeld(out _); if (piece) Scan(piece); }
    FossilAssemblyPiece FindHeld(out XRBaseInteractor selectedHand)
    {
        // Prefer the right hand when two fossils are held; either hand can offer a specimen.
        for (int i = hands.Length - 1; i >= 0; i--)
        {
            var hand = hands[i]; if (!hand) continue;
            foreach (var selected in hand.interactablesSelected)
            {
                var piece = selected.transform.GetComponent<FossilAssemblyPiece>();
                if (Collectable(piece)) { selectedHand = hand; return piece; }
            }
        }
        selectedHand = null; return null;
    }
    bool HeldByOurHands(FossilAssemblyPiece piece)
    {
        if (!Collectable(piece)) return false;
        var grab = piece.GetComponent<XRGrabInteractable>();
        foreach (var hand in hands) if (hand && hand.interactablesSelected.Contains(grab)) return true;
        return false;
    }
    static bool Collectable(FossilAssemblyPiece piece) => piece && piece.isActiveAndEnabled &&
        !piece.IsPlaced && piece.TryGetComponent<XRGrabInteractable>(out var grab) && grab.isActiveAndEnabled;

    public void Scan(FossilAssemblyPiece piece)
    {
        if (!HeldByOurHands(piece) || !resultUI || resultUI.IsVisible || !presentation) return;
        XRBaseInputInteractor selectedHand = null;
        var grab = piece.GetComponent<XRGrabInteractable>();
        foreach (var hand in hands)
            if (hand is XRBaseInputInteractor inputHand && hand.interactablesSelected.Contains(grab))
            { selectedHand = inputHand; break; }
        if (!selectedHand) return;
        gripSession = FossilAnalysisGripSession.Acquire(selectedHand, grab);
        if (!gripSession) return;
        CancelPendingAnalysis();
        model?.Dispose(); model = null; hasSpecimen = false;
        try
        {
            model = new FossilModelPreview(piece.gameObject, presentation.previewResolution);
            source = piece;
            sourceRenderers = FossilModelPreview.SourceMeshes(piece.gameObject);
            sourceVisibility = new bool[sourceRenderers.Length];
            for (int i = 0; i < sourceRenderers.Length; i++) sourceVisibility[i] = sourceRenderers[i].enabled;
            currentPart = piece.PartId; hasSpecimen = true;
            model.RenderIfDirty();
            transfer = new FossilAnalysisTransfer(model, piece.transform, presentation);
            resultUI.ShowSpecimen(model.Texture, DisplayName(currentPart));
            foreach (var renderer in sourceRenderers) if (renderer) renderer.enabled = false;
            hint?.Hide();
        }
        catch (Exception exception)
        {
            resultUI.CloseResult();
            Debug.LogException(exception, this);
        }
    }
    public void RotateModel(Vector2 degrees) { model?.Rotate(degrees); }
    public void ResetModel() { model?.ResetRotation(); }
    public void RefreshPreview() { model?.RenderIfDirty(); }
    public void Ask(int questionId, Action<string, bool> completed)
    {
        if (!HasHeldSpecimen || !hasSpecimen || model == null || IsTransitioning)
        { completed?.Invoke("Il modello non è pronto per l'analisi. Chiudi e riapri il pannello con il fossile impugnato.", false); return; }
        var piece = source;
        var dialogue = piece.Dialogue;
        if (!dialogue.CanAsk(questionId)) { completed?.Invoke("Questa domanda non è disponibile.", false); return; }
        if (!client || !client.isActiveAndEnabled) { completed?.Invoke("Il servizio di analisi non è attivo.", false); return; }
        if (client.IsBusy) { completed?.Invoke("Attendi la risposta in corso.", false); return; }
        if (!client.HasApiKey) { completed?.Invoke("Configura la chiave " + client.ProviderName + " nelle impostazioni IA.", false); return; }
        var profile = source.AnalysisProfile;
        if (!profile || string.IsNullOrWhiteSpace(profile.prompt))
        { completed?.Invoke("Assegna un Analysis Profile con un prompt a questo fossile.", false); return; }
        int version = ++requestVersion;
        try
        {
            client.Analyze(profile.prompt, response =>
            {
                if (version != requestVersion || source != piece || !HasHeldSpecimen || !resultUI || !resultUI.IsVisible) return;
                bool succeeded = client.LastAnalysisSucceeded && dialogue.TryComplete(questionId, response);
                completed?.Invoke(response, succeeded);
            }, FossilDialogueSession.GetPrompt(questionId), dialogue.CreateHistory());
        }
        catch (Exception exception)
        { completed?.Invoke("Impossibile preparare l'analisi del modello.", false); Debug.LogException(exception, this); }
    }
    public void CancelPendingAnalysis() { ++requestVersion; if (client) client.Cancel(); }
    public void ReleaseSpecimen()
    {
        CancelPendingAnalysis();
        if (gripSession) gripSession.FinishAnalysis();
        gripSession = null;
        transfer?.Dispose(); transfer = null;
        if (sourceRenderers != null)
            for (int i = 0; i < sourceRenderers.Length; i++)
                if (sourceRenderers[i]) sourceRenderers[i].enabled = sourceVisibility[i];
        sourceRenderers = null; sourceVisibility = null; source = null;
        hasSpecimen = false; model?.Dispose(); model = null;
    }
    void OnDisable() { hint?.Dispose(); hint = null; resultUI?.CloseResult(); ReleaseSpecimen(); }
    void OnDestroy() { ReleaseSpecimen(); }
    public static string DisplayName(FossilPartId part) => part switch
    {
        FossilPartId.Head => "Cranio", FossilPartId.Torso => "Torace",
        FossilPartId.Pelvis => "Bacino", FossilPartId.Tail => "Coda",
        FossilPartId.Foreleg_L => "Zampa anteriore sinistra", FossilPartId.Foreleg_R => "Zampa anteriore destra",
        FossilPartId.Hindleg_L => "Zampa posteriore sinistra", FossilPartId.Hindleg_R => "Zampa posteriore destra",
        _ => "Reperto"
    };
}
