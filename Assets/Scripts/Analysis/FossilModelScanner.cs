using System;
using FossilAR.Excavation;
using UnityEngine;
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
    bool hasSpecimen;
    int requestVersion;
    IFossilAnalysisTarget source;
    MeshRenderer[] sourceRenderers;
    bool[] sourceVisibility;
    FossilAnalysisTransfer transfer;
    FossilAnalysisHint hint;
    FossilAnalysisGripSession gripSession;
    FossilVoiceConversation voice;
    public RenderTexture ModelTexture => model?.Texture;
    public bool HasSpecimen => hasSpecimen;
    public bool IsBusy => client && client.IsBusy;
    public bool IsTransitioning => transfer != null;
    public FossilDialogueSession Dialogue => source?.Dialogue;
    public bool HasHeldSpecimen => source?.IsAvailableForAnalysis == true &&
        ((gripSession && gripSession.Owns(source.Grab)) || HeldByOurHands(source.Grab));

    void Awake() { client = GetComponent<LLMManager>(); }
    void Update()
    {
        if (resultUI && resultUI.IsVisible && !HasHeldSpecimen) resultUI.CloseResult();
    }
    void LateUpdate()
    {
        if (!presentation || !resultUI || !resultUI.IsReady) return;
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
                    if (!source.Dialogue.HasIntroduction)
                    {
                        resultUI.SetWaiting();
                        Ask(FossilDialogueSession.IntroductionId, resultUI.ReceiveAnswer);
                    }
                }
                catch (Exception exception) { Debug.LogException(exception, this); resultUI.CloseResult(); }
            }
            return;
        }
        var target = FindHeld(out var hand);
        if (target != null)
        {
            if (hint == null) hint = new FossilAnalysisHint(presentation);
            hint.Show(hand.transform, resultUI.centerEye, target.Dialogue.HasIntroduction);
        }
        else hint?.Hide();
    }
    public void ScanHeldFossil() => ScanTarget(FindHeld(out _));
    IFossilAnalysisTarget FindHeld(out XRBaseInteractor selectedHand)
    {
        // Prefer the right hand when two fossils are held; either hand can offer a specimen.
        for (int i = hands.Length - 1; i >= 0; i--)
        {
            var hand = hands[i]; if (!hand) continue;
            foreach (var selected in hand.interactablesSelected)
            {
                var target = selected.transform.GetComponent<IFossilAnalysisTarget>();
                if (target?.IsAvailableForAnalysis == true)
                { selectedHand = hand; return target; }
            }
        }
        selectedHand = null; return null;
    }
    bool HeldByOurHands(XRGrabInteractable grab)
    {
        foreach (var hand in hands) if (hand && hand.interactablesSelected.Contains(grab)) return true;
        return false;
    }

    public void Scan(FossilAssemblyPiece piece) => ScanTarget(piece);

    void ScanTarget(IFossilAnalysisTarget target)
    {
        if (target?.IsAvailableForAnalysis != true || !resultUI || !resultUI.IsReady || resultUI.IsVisible || !presentation) return;
        var grab = target.Grab;
        XRBaseInputInteractor selectedHand = null;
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
            model = new FossilModelPreview(grab.gameObject, presentation.previewResolution, target.AnalysisProfile);
            source = target;
            sourceRenderers = FossilModelPreview.SourceMeshes(grab.gameObject);
            sourceVisibility = new bool[sourceRenderers.Length];
            for (int i = 0; i < sourceRenderers.Length; i++) sourceVisibility[i] = sourceRenderers[i].enabled;
            hasSpecimen = true;
            model.RenderIfDirty();
            transfer = new FossilAnalysisTransfer(model, grab.transform, presentation);
            resultUI.ShowSpecimen(model.Texture, target.AnalysisDisplayName);
            gripSession.AllowPanelGrab(resultUI.PanelGrab);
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
        if (voice?.BlocksQuestions == true) { completed?.Invoke("Attendi che Gemma risponda alla domanda vocale.", false); return; }
        Ask(questionId, null, completed);
    }

    internal void BeginVoiceQuestion()
    {
        if (!isActiveAndEnabled || !resultUI || !resultUI.IsVisible || !HasHeldSpecimen || IsTransitioning) return;
        if (IsBusy || voice?.BlocksQuestions == true) return;
        if (Dialogue?.HasIntroduction != true)
        {
            resultUI.SetVoiceStatus("Completa l’analisi del reperto per fare una domanda vocale.", false);
            return;
        }
        voice ??= new FossilVoiceConversation(this);
        voice.Begin(client.Settings);
    }

    internal void EndVoiceQuestion() => voice?.End();
    internal void CancelVoiceQuestion() => voice?.Cancel();
    internal void AskSpoken(string transcript, Action<string, bool> completed) =>
        Ask(FossilDialogueSession.SpokenQuestionId, transcript, completed);

    void Ask(int questionId, string transcript, Action<string, bool> completed)
    {
        if (!HasHeldSpecimen || !hasSpecimen || model == null || IsTransitioning)
        { completed?.Invoke("Il modello non è pronto per l'analisi. Chiudi e riapri il pannello con il fossile impugnato.", false); return; }
        var target = source;
        var dialogue = target.Dialogue;
        bool spoken = questionId == FossilDialogueSession.SpokenQuestionId;
        if (spoken ? !dialogue.HasIntroduction || string.IsNullOrWhiteSpace(transcript) : !dialogue.CanAsk(questionId))
        { completed?.Invoke("Questa domanda non è disponibile.", false); return; }
        if (!client || !client.isActiveAndEnabled) { completed?.Invoke("Il servizio di analisi non è attivo.", false); return; }
        if (client.IsBusy) { completed?.Invoke("Attendi la risposta in corso.", false); return; }
        if (!client.HasApiKey) { completed?.Invoke("Configura la chiave " + client.ProviderName + " nelle impostazioni IA.", false); return; }
        var profile = target.AnalysisProfile;
        var prompt = target is FossilAnalyzable general ? general.AnalysisPrompt : (profile ? profile.prompt : null);
        if (string.IsNullOrWhiteSpace(prompt))
        { completed?.Invoke("Assegna un Analysis Profile con un prompt a questo fossile.", false); return; }
        int version = ++requestVersion;
        try
        {
            client.Analyze(dialogue.ContextFor(prompt), response =>
            {
                if (version != requestVersion || source != target || !HasHeldSpecimen || !resultUI || !resultUI.IsVisible) return;
                bool succeeded = client.LastAnalysisSucceeded && (spoken
                    ? dialogue.TryCompleteSpoken(transcript, response) : dialogue.TryComplete(questionId, response));
                completed?.Invoke(response, succeeded);
            }, spoken ? transcript : dialogue.PromptFor(questionId), dialogue.CreateHistory());
        }
        catch (Exception exception)
        { completed?.Invoke("Impossibile preparare l'analisi del modello.", false); Debug.LogException(exception, this); }
    }
    public void CancelPendingAnalysis() { ++requestVersion; if (client) client.Cancel(); }
    public void ReleaseSpecimen()
    {
        CancelVoiceQuestion();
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
    void OnApplicationPause(bool paused) { if (paused) CancelVoiceQuestion(); }
    void OnApplicationFocus(bool focused) { if (!focused) CancelVoiceQuestion(); }
    void OnDisable() { hint?.Dispose(); hint = null; resultUI?.CloseResult(); ReleaseSpecimen(); }
    void OnDestroy() { ReleaseSpecimen(); }
    public static string DisplayName(FossilPartId part) => FossilAssemblyPiece.GetDisplayName(part);
}
