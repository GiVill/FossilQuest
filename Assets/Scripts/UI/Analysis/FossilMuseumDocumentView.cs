using System;
using System.Collections.Generic;
using FossilAR.UI;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Connects the authored museum UXML to the existing analysis session.</summary>
internal sealed class FossilMuseumDocumentView : IFossilAnalysisView
{
    const string SpecimenHeaderTitle = "Reperto trovato";

    readonly UIDocument document;
    readonly VisualElement root, stage, handle, messages, requestStatus;
    readonly VisualElement specimenBadge, voiceCta, voiceKeyBadge;
    readonly Image specimen;
    readonly Label title, status, voiceMainLabel, voiceSubLabel;
    readonly ScrollView conversation;
    readonly Button retry, close, recenter, reset;
    readonly List<(Button button, Action action)> bindings = new();
    readonly HashSet<int> modelPointers = new();
    FossilDialogueSession dialogue;
    Action<int> ask;
    Action<Vector2> rotate;
    Action beginVoice, endVoice;
    IVisualElementScheduledItem waitingClock;
    bool busy, transferring, voiceBusy;
    string requestError, voiceStatus;
    int requestedQuestion = FossilDialogueSession.IntroductionId;
    float waitingSince;
    int dragPointer = int.MinValue;
    int voicePointer = int.MinValue;
    Vector2 lastPoint;

    public bool IsOverModel => modelPointers.Count != 0 || dragPointer != int.MinValue;

    private FossilMuseumDocumentView(UIDocument document, VisualElement root)
    {
        this.document = document;
        this.root = root;
        stage = root.Q("specimen-stage");
        handle = root.Q("panel-handle");
        specimen = root.Q<Image>("specimen-image");
        title = root.Q<Label>("specimen-title");
        specimenBadge = root.Q("specimen-badge");
        messages = root.Q("messages");
        requestStatus = root.Q("request-status");
        status = root.Q<Label>("thinking-status");
        conversation = root.Q<ScrollView>("conversation");
        retry = root.Q<Button>("retry");
        close = root.Q<Button>("close-result");
        recenter = root.Q<Button>("recenter");
        reset = root.Q<Button>("reset-model");
        voiceCta = root.Q("voice-cta");
        voiceMainLabel = root.Q<Label>("voice-main-label");
        voiceSubLabel = root.Q<Label>("voice-sub-label");
        voiceKeyBadge = root.Q("voice-key-badge");
    }

    public static bool TryCreate(UIDocument document, out FossilMuseumDocumentView view)
    {
        view = null;
        var root = document.rootVisualElement;
        if (!document.isActiveAndEnabled || !document.panelSettings || !document.visualTreeAsset ||
            root?.Q("museum-shell") == null)
            return false;

        var candidate = new FossilMuseumDocumentView(document, root);
        if (candidate.stage == null || candidate.handle == null || candidate.specimen == null || candidate.title == null ||
            candidate.messages == null || candidate.requestStatus == null || candidate.status == null ||
            candidate.conversation == null || candidate.retry == null || candidate.close == null ||
            candidate.recenter == null || candidate.reset == null || candidate.voiceCta == null ||
            candidate.voiceMainLabel == null || candidate.voiceSubLabel == null || candidate.voiceKeyBadge == null)
            return false;

        view = candidate;
        return true;
    }

    public void Bind(Action closePanel, Action recenterPanel, Action<int> question,
        Action<Vector2> rotateModel, Action resetModel)
    {
        Unbind();
        ask = question;
        rotate = rotateModel;
        BindButton(close, closePanel);
        BindButton(recenter, () => { MuseumUIAudio.PlayClick(); recenterPanel?.Invoke(); });
        BindButton(reset, () => { MuseumUIAudio.PlayClick(); resetModel?.Invoke(); });
        BindButton(retry, () => { MuseumUIAudio.PlayClick(); Ask(requestedQuestion, retrying: true); });
        RegisterHoverAudio(close);
        RegisterHoverAudio(recenter);
        RegisterHoverAudio(reset);
        RegisterHoverAudio(retry);
        RegisterHoverAudio(voiceCta);
        stage.RegisterCallback<PointerEnterEvent>(OnPointerEnter);
        stage.RegisterCallback<PointerLeaveEvent>(OnPointerLeave);
        stage.RegisterCallback<PointerDownEvent>(OnPointerDown);
        stage.RegisterCallback<PointerMoveEvent>(OnPointerMove);
        stage.RegisterCallback<PointerUpEvent>(OnPointerUp);
        stage.RegisterCallback<PointerCancelEvent>(OnPointerCancel);
        stage.RegisterCallback<PointerCaptureOutEvent>(OnCaptureOut);
        voiceCta.RegisterCallback<PointerDownEvent>(OnVoicePointerDown);
        voiceCta.RegisterCallback<PointerUpEvent>(OnVoicePointerUp);
        voiceCta.RegisterCallback<PointerCancelEvent>(OnVoicePointerCancel);
        voiceCta.RegisterCallback<PointerCaptureOutEvent>(OnVoiceCaptureOut);
    }

    public void BindVoice(Action startVoice, Action stopVoice)
    {
        beginVoice = startVoice;
        endVoice = stopVoice;
    }

    void BindButton(Button button, Action action)
    {
        button.clicked += action;
        bindings.Add((button, action));
    }

    public void Unbind()
    {
        foreach (var (button, action) in bindings)
            button.clicked -= action;
        bindings.Clear();
        UnregisterHoverAudio(close);
        UnregisterHoverAudio(recenter);
        UnregisterHoverAudio(reset);
        UnregisterHoverAudio(retry);
        UnregisterHoverAudio(voiceCta);
        stage.UnregisterCallback<PointerEnterEvent>(OnPointerEnter);
        stage.UnregisterCallback<PointerLeaveEvent>(OnPointerLeave);
        stage.UnregisterCallback<PointerDownEvent>(OnPointerDown);
        stage.UnregisterCallback<PointerMoveEvent>(OnPointerMove);
        stage.UnregisterCallback<PointerUpEvent>(OnPointerUp);
        stage.UnregisterCallback<PointerCancelEvent>(OnPointerCancel);
        stage.UnregisterCallback<PointerCaptureOutEvent>(OnCaptureOut);
        voiceCta.UnregisterCallback<PointerDownEvent>(OnVoicePointerDown);
        voiceCta.UnregisterCallback<PointerUpEvent>(OnVoicePointerUp);
        voiceCta.UnregisterCallback<PointerCancelEvent>(OnVoicePointerCancel);
        voiceCta.UnregisterCallback<PointerCaptureOutEvent>(OnVoiceCaptureOut);
        StopWaiting();
        ResetPointers();
        ask = null;
        rotate = null;
        beginVoice = null;
        endVoice = null;
    }

    public void SetVisible(bool visible)
    {
        root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        if (visible) return;
        specimen.image = null;
        StopWaiting();
        ResetPointers();
    }

    public void ShowResult(Texture image, string specimenName, string description)
    {
        specimen.image = image;
        specimen.scaleMode = ScaleMode.ScaleToFit;
        // Keep the header generic so the specimen identity is never spoiled before the museum label quiz.
        title.text = SpecimenHeaderTitle;
        dialogue = null;
        requestError = null;
        voiceStatus = null;
        voiceBusy = false;
        requestedQuestion = FossilDialogueSession.IntroductionId;
        StopWaiting();
        messages.Clear();
        AddMessage(description, false);
        conversation.scrollOffset = Vector2.zero;
        RefreshControls();
    }

    public void ShowDialogue(FossilDialogueSession session)
    {
        if (session == null) return;
        dialogue = session;
        requestError = null;
        StopWaiting();
        messages.Clear();
        VisualElement latest = null;
        foreach (var exchange in session.Exchanges)
        {
            if (exchange.QuestionId != FossilDialogueSession.IntroductionId) AddMessage(exchange.Question, true);
            latest = AddMessage(exchange.Answer, false);
        }
        if (!session.HasIntroduction)
            latest = AddMessage("Il reperto è pronto per l'analisi.", false);
        RefreshControls();
        ScrollTo(latest);
    }

    void Ask(int id, bool retrying = false)
    {
        if (busy || voiceBusy || transferring || dialogue?.CanAsk(id) != true || ask == null) return;
        if (id >= 0 && !retrying) ScrollTo(AddMessage(dialogue.LabelFor(id), true));
        requestedQuestion = id;
        SetWaiting();
        ask(id);
    }

    public void SetWaiting()
    {
        if (!busy) waitingSince = Time.unscaledTime;
        busy = true;
        requestError = null;
        waitingClock?.Pause();
        waitingClock = root.schedule.Execute(UpdateWaitingText).Every(250);
        RefreshControls();
    }

    void UpdateWaitingText()
    {
        if (!busy) return;
        RefreshControls();
    }

    void StopWaiting()
    {
        waitingClock?.Pause();
        waitingClock = null;
        busy = false;
    }

    public void ReceiveError(string error)
    {
        StopWaiting();
        requestError = error;
        MuseumUIAudio.PlayError();
        RefreshControls();
    }

    public void SetTransferring(bool value)
    {
        transferring = value;
        specimen.style.visibility = value ? Visibility.Hidden : Visibility.Visible;
        if (value) ResetPointers();
        RefreshControls();
    }

    public void SetVoiceStatus(string message, bool blocksQuestions)
    {
        voiceStatus = message;
        voiceBusy = blocksQuestions;
        RefreshControls();
    }

    bool CanStartVoice() => !busy && !voiceBusy && !transferring && dialogue?.HasIntroduction == true;

    void RefreshControls()
    {
        bool analysed = dialogue?.HasIntroduction == true;
        specimenBadge?.EnableInClassList("hidden", !analysed);
        reset.SetEnabled(!transferring);

        bool failed = !string.IsNullOrEmpty(requestError);
        bool hasVoiceStatus = !string.IsNullOrEmpty(voiceStatus);
        bool isListening = voiceBusy && hasVoiceStatus &&
            (voiceStatus.Contains("ascolto", StringComparison.OrdinalIgnoreCase) ||
             voiceStatus.Contains("Limite di", StringComparison.OrdinalIgnoreCase));
        bool isSpeaking = !voiceBusy && hasVoiceStatus &&
            voiceStatus.Contains("parlando", StringComparison.OrdinalIgnoreCase);
        bool isPreparingVoice = !voiceBusy && hasVoiceStatus &&
            voiceStatus.Contains("Preparo la voce", StringComparison.OrdinalIgnoreCase);
        bool isThinking = !isListening && (busy || voiceBusy || transferring || isPreparingVoice);
        bool ready = !isListening && !isThinking && analysed;

        voiceCta.EnableInClassList("listening", isListening);
        voiceCta.EnableInClassList("thinking", isThinking);
        voiceCta.EnableInClassList("speaking", isSpeaking);
        voiceCta.EnableInClassList("disabled", !isListening && !isSpeaking && !ready);

        if (isListening)
        {
            voiceMainLabel.text = "Ti sto ascoltando…";
            voiceSubLabel.text = voiceStatus.Contains("Limite", StringComparison.OrdinalIgnoreCase)
                ? "Limite di 20 s raggiunto · rilascia per inviare"
                : "Parla ora · rilascia A o il pulsante per inviare";
            voiceKeyBadge.EnableInClassList("hidden", true);
        }
        else if (isThinking)
        {
            if (transferring)
            {
                voiceMainLabel.text = "Preparo il reperto…";
                voiceSubLabel.text = "Posizionamento nella vetrina di analisi";
            }
            else if (busy)
            {
                int seconds = Mathf.Max(0, Mathf.FloorToInt(Time.unscaledTime - waitingSince));
                voiceMainLabel.text = "Analizzo il reperto…";
                voiceSubLabel.text = "Attendo la guida IA · " + seconds + " s";
            }
            else
            {
                voiceMainLabel.text = voiceStatus;
                voiceSubLabel.text = "Un istante, la risposta apparirà nella chat";
            }
            voiceKeyBadge.EnableInClassList("hidden", true);
        }
        else if (isSpeaking)
        {
            voiceMainLabel.text = "La guida sta parlando…";
            voiceSubLabel.text = "Tieni premuto A o questo pulsante per un'altra domanda";
            voiceKeyBadge.EnableInClassList("hidden", false);
        }
        else if (ready)
        {
            voiceMainLabel.text = "Fai una domanda alla guida";
            voiceSubLabel.text = "Tieni premuto A o questo pulsante per parlare";
            voiceKeyBadge.EnableInClassList("hidden", false);
        }
        else
        {
            voiceMainLabel.text = "Domande vocali in attesa";
            voiceSubLabel.text = failed
                ? "Usa Riprova per completare l'analisi iniziale"
                : "Disponibile al termine dell'analisi iniziale";
            voiceKeyBadge.EnableInClassList("hidden", true);
        }

        // Only surface the secondary status strip for errors (with Retry) or non-active voice notices.
        bool showNotice = !failed && hasVoiceStatus && !isListening && !isThinking && !isSpeaking;
        requestStatus.EnableInClassList("error", failed);
        requestStatus.EnableInClassList("hidden", !failed && !showNotice);
        retry.EnableInClassList("hidden", !failed || dialogue?.CanAsk(requestedQuestion) != true);
        retry.SetEnabled(!busy && !voiceBusy && !transferring);
        if (failed) status.text = requestError;
        else if (showNotice) status.text = voiceStatus;
    }

    VisualElement AddMessage(string text, bool user)
    {
        var row = new VisualElement();
        row.AddToClassList("message");
        row.AddToClassList(user ? "user" : "assistant");
        var role = new Label(user ? "TU" : "GUIDA IA") { enableRichText = false };
        role.AddToClassList("message-role");
        row.Add(role);
        var body = new Label(text) { enableRichText = false };
        body.AddToClassList("message-text");
        row.Add(body);
        messages.Add(row);
        return row;
    }

    void ScrollTo(VisualElement message)
    {
        if (message != null)
            message.schedule.Execute(() => { if (message.parent == messages) conversation.ScrollTo(message); });
    }

    public bool TryGetModelFrame(out Vector3 center, out float side)
    {
        center = default;
        side = 0;
        var frame = stage.contentRect;
        if (root.panel == null || !float.IsFinite(frame.width) || !float.IsFinite(frame.height) ||
            frame.width <= 0 || frame.height <= 0)
            return false;

        // UI Toolkit applies the document's pivot, Y flip and pixel scale in the visual tree.
        var toWorld = document.transform.localToWorldMatrix * stage.worldTransform;
        center = toWorld.MultiplyPoint3x4(frame.center);
        var width = toWorld.MultiplyVector(Vector3.right * frame.width).magnitude;
        var height = toWorld.MultiplyVector(Vector3.up * frame.height).magnitude;
        side = Mathf.Min(width, height);
        return side > .001f;
    }

    public bool TryGetGrabBounds(out Bounds bounds)
    {
        bounds = default;
        var rect = handle.contentRect;
        if (handle.panel == null || !float.IsFinite(rect.width) || !float.IsFinite(rect.height) ||
            rect.width <= 0 || rect.height <= 0)
            return false;

        var matrix = handle.worldTransform;
        var center = matrix.MultiplyPoint3x4(rect.center);
        var width = matrix.MultiplyVector(Vector3.right * rect.width).magnitude;
        var height = matrix.MultiplyVector(Vector3.up * rect.height).magnitude;
        if (width <= .001f || height <= .001f) return false;

        const float thickness = .012f;
        // In front of the UIDocument collider so XRI can select the hit on the title.
        center.z -= thickness;
        bounds = new Bounds(center, new Vector3(width, height, thickness));
        return true;
    }

    public bool IsOverConversation(Vector3 hit)
    {
        if (conversation.panel == null) return false;
        var worldToView = (document.transform.localToWorldMatrix * conversation.worldTransform).inverse;
        return conversation.contentRect.Contains(worldToView.MultiplyPoint3x4(hit));
    }

    public void ScrollConversation(float amount)
    {
        var bar = conversation.verticalScroller;
        bar.value = Mathf.Clamp(bar.value + amount, bar.lowValue, bar.highValue);
    }

    public void SetGrabbed(bool grabbed)
    {
        handle.EnableInClassList("grabbed", grabbed);
        if (grabbed) ResetPointers();
    }

    void OnPointerEnter(PointerEnterEvent evt) => modelPointers.Add(evt.pointerId);
    void OnPointerLeave(PointerLeaveEvent evt) => modelPointers.Remove(evt.pointerId);

    void RegisterHoverAudio(VisualElement element) => element?.RegisterCallback<PointerEnterEvent>(OnControlHoverEnter);
    void UnregisterHoverAudio(VisualElement element) => element?.UnregisterCallback<PointerEnterEvent>(OnControlHoverEnter);

    void OnControlHoverEnter(PointerEnterEvent evt)
    {
        if (evt.currentTarget is VisualElement el && el.enabledInHierarchy && !el.ClassListContains("disabled"))
            MuseumUIAudio.PlayHover();
    }

    void OnPointerDown(PointerDownEvent evt)
    {
        if (transferring || evt.button != 0 || dragPointer != int.MinValue) return;
        dragPointer = evt.pointerId;
        lastPoint = evt.localPosition;
        stage.CapturePointer(dragPointer);
    }

    void OnPointerMove(PointerMoveEvent evt)
    {
        if (dragPointer != evt.pointerId) return;
        Vector2 point = evt.localPosition;
        var delta = point - lastPoint;
        lastPoint = point;
        rotate?.Invoke(new Vector2(-delta.x, -delta.y) * .25f);
    }

    void OnPointerUp(PointerUpEvent evt) { if (dragPointer == evt.pointerId) ReleasePointer(); }
    void OnPointerCancel(PointerCancelEvent evt) { if (dragPointer == evt.pointerId) ReleasePointer(); }
    void OnCaptureOut(PointerCaptureOutEvent evt) { if (dragPointer == evt.pointerId) dragPointer = int.MinValue; }

    void OnVoicePointerDown(PointerDownEvent evt)
    {
        if (evt.button != 0 || voicePointer != int.MinValue || !CanStartVoice()) return;
        voicePointer = evt.pointerId;
        voiceCta.CapturePointer(voicePointer);
        beginVoice?.Invoke();
    }

    void OnVoicePointerUp(PointerUpEvent evt) { if (voicePointer == evt.pointerId) ReleaseVoicePointer(notifyEnd: true); }
    void OnVoicePointerCancel(PointerCancelEvent evt) { if (voicePointer == evt.pointerId) ReleaseVoicePointer(notifyEnd: true); }
    void OnVoiceCaptureOut(PointerCaptureOutEvent evt)
    {
        if (voicePointer != evt.pointerId) return;
        voicePointer = int.MinValue;
        endVoice?.Invoke();
    }

    void ResetPointers()
    {
        ReleasePointer();
        ReleaseVoicePointer(notifyEnd: true);
        modelPointers.Clear();
    }

    void ReleasePointer()
    {
        int pointer = dragPointer;
        dragPointer = int.MinValue;
        if (pointer != int.MinValue && stage.HasPointerCapture(pointer))
            stage.ReleasePointer(pointer);
    }

    void ReleaseVoicePointer(bool notifyEnd)
    {
        int pointer = voicePointer;
        voicePointer = int.MinValue;
        if (pointer == int.MinValue) return;
        if (voiceCta != null && voiceCta.HasPointerCapture(pointer))
            voiceCta.ReleasePointer(pointer);
        if (notifyEnd)
            endVoice?.Invoke();
    }
}
