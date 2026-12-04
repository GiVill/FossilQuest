using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>Authored uGUI view. Fossil sessions and network requests stay in the scanner.</summary>
[DisallowMultipleComponent]
public sealed class FossilMuseumView : MonoBehaviour, IFossilAnalysisView
{
    public Canvas canvas;
    public CanvasGroup visibility;
    public RawImage specimen;
    public FossilModelViewport modelInput;
    public TMP_Text specimenTitle, progress, status;
    public ScrollRect conversation;
    public RectTransform messageContent;
    public FossilChatMessage messageTemplate;
    public Button closeButton, recenterButton, introductionButton;
    public Button[] rotationButtons = Array.Empty<Button>();
    public Button[] questionButtons = Array.Empty<Button>();
    readonly List<FossilChatMessage> messages = new List<FossilChatMessage>();
    readonly List<(Button button, UnityAction action)> bindings = new List<(Button, UnityAction)>();
    FossilDialogueSession dialogue;
    Action<int> ask;
    bool busy, transferring, voiceBusy;
    string voiceStatus;
    float waitingSince;
    int shownSeconds = -1;
    public bool IsOverModel => modelInput && modelInput.IsHovered;

    public void Bind(Action close, Action recenter, Action<int> question, Action<Vector2> rotate, Action reset)
    {
        Unbind(); ask = question; messageTemplate.gameObject.SetActive(false);
        BindButton(closeButton, () => close?.Invoke()); BindButton(recenterButton, () => recenter?.Invoke());
        BindButton(introductionButton, () => Ask(FossilDialogueSession.IntroductionId));
        var directions = new[] { new Vector2(-30, 0), new Vector2(30, 0), new Vector2(0, -25), new Vector2(0, 25) };
        for (int i = 0; i < rotationButtons.Length; i++)
        {
            int index = i;
            BindButton(rotationButtons[i], () => { if (index < directions.Length) rotate?.Invoke(directions[index]); else reset?.Invoke(); });
        }
        for (int i = 0; i < questionButtons.Length; i++)
        {
            int id = i;
            questionButtons[i].GetComponentInChildren<TMP_Text>().text = FossilDialogueSession.GetLabel(id);
            BindButton(questionButtons[i], () => Ask(id));
        }
        if (modelInput) modelInput.Rotate = rotate;
    }
    void BindButton(Button button, UnityAction action)
    { if (!button) return; button.onClick.AddListener(action); bindings.Add((button, action)); }
    public void Unbind()
    {
        foreach (var binding in bindings) if (binding.button) binding.button.onClick.RemoveListener(binding.action);
        bindings.Clear(); ask = null;
        if (modelInput) modelInput.Rotate = null;
    }
    public void SetVisible(bool value)
    {
        if (!value) ClearImage();
        gameObject.SetActive(value);
        if (visibility) { visibility.alpha = 1; visibility.interactable = value; visibility.blocksRaycasts = value; }
    }
    public void ShowResult(Texture image, string title, string description)
    {
        specimen.texture = image; specimen.color = image ? Color.white : Color.clear; specimenTitle.text = title;
        dialogue = null; ClearMessages(); AddMessage(description, false);
        busy = false; voiceBusy = false; voiceStatus = null; RefreshControls();
    }
    public void ShowDialogue(FossilDialogueSession session)
    {
        if (session == null) return;
        dialogue = session; ClearMessages();
        FossilChatMessage latest = null;
        foreach (var exchange in session.Exchanges)
        {
            if (exchange.QuestionId != FossilDialogueSession.IntroductionId) AddMessage(exchange.Question, true);
            latest = AddMessage(exchange.Answer, false);
        }
        if (!session.HasIntroduction) AddMessage("Il reperto è pronto per l'analisi.", false);
        busy = false; RefreshControls(); ScrollToStart(latest);
    }
    void Ask(int id)
    {
        if (busy || voiceBusy || transferring || dialogue == null || !dialogue.CanAsk(id) || ask == null) return;
        if (id >= 0) AddMessage(dialogue.LabelFor(id), true);
        SetWaiting(); ask(id);
    }
    public void SetWaiting()
    { if (!busy) waitingSince = Time.unscaledTime; busy = true; shownSeconds = -1; RefreshControls(); }
    public void ReceiveError(string error)
    { busy = false; RefreshControls(); ScrollToStart(AddMessage(error, false, true)); }
    public void SetTransferring(bool value)
    { transferring = value; specimen.enabled = !value; if (modelInput) modelInput.enabled = !value; RefreshControls(); }
    public void SetVoiceStatus(string message, bool blocksQuestions)
    { voiceStatus = message; voiceBusy = blocksQuestions; RefreshControls(); }
    public void ClearImage()
    { if (specimen) { specimen.texture = null; specimen.color = Color.clear; } busy = false; if (modelInput) modelInput.ResetPointer(); }
    public bool TryGetModelFrame(out Vector3 center, out float side)
    {
        var rect = specimen.rectTransform; center = rect.TransformPoint(rect.rect.center);
        side = Mathf.Min(rect.rect.width * rect.lossyScale.x, rect.rect.height * rect.lossyScale.y);
        return side > .001f;
    }
    void LateUpdate()
    {
        if (!busy) return;
        int seconds = Mathf.FloorToInt(Time.unscaledTime - waitingSince);
        if (seconds == shownSeconds) return;
        shownSeconds = seconds; status.text = "Attendo la guida IA  /  " + seconds + " s";
    }
    void RefreshControls()
    {
        for (int i = 0; i < questionButtons.Length; i++)
        {
            bool available = dialogue != null && dialogue.CanAsk(i);
            questionButtons[i].interactable = !busy && !voiceBusy && !transferring && available;
            var label = questionButtons[i].GetComponentInChildren<TMP_Text>();
            label.text = (dialogue?.LabelFor(i) ?? FossilDialogueSession.GetLabel(i)) +
                (dialogue != null && dialogue.HasIntroduction && !available ? "  /  Letta" : "");
        }
        foreach (var button in rotationButtons) button.interactable = !transferring;
        introductionButton.interactable = !busy && !voiceBusy && !transferring && dialogue != null && dialogue.CanAsk(FossilDialogueSession.IntroductionId);
        introductionButton.gameObject.SetActive(!transferring && dialogue?.HasIntroduction != true);
        int count = dialogue?.AnsweredCount ?? 0;
        progress.text = count == FossilDialogueSession.QuestionCount ? "Tutti gli approfondimenti sono nella chat" : "Esplora il reperto  /  " + count + " di 3";
        if (!busy) status.text = transferring ? "Preparazione del reperto..." : voiceStatus ??
            "Tieni premuto A per parlare  /  Grilletto: seleziona  /  Stick: scorri  /  B: chiudi  /  X: centra";
    }
    FossilChatMessage AddMessage(string text, bool user, bool error = false)
    {
        var message = Instantiate(messageTemplate, messageContent);
        message.gameObject.name = user ? "Domanda" : error ? "Errore" : "Risposta guida";
        message.role.text = user ? "TU" : error ? "RIPROVA" : "GUIDA IA";
        message.body.text = text; message.body.richText = false;
        message.background.color = user ? new Color(.12f, .22f, .27f) : error ? new Color(.28f, .13f, .12f) : new Color(.10f, .15f, .18f);
        message.gameObject.SetActive(true); messages.Add(message); return message;
    }
    void ClearMessages()
    {
        foreach (var message in messages) if (message)
        {
            message.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(message.gameObject); else DestroyImmediate(message.gameObject);
        }
        messages.Clear();
    }
    void ScrollToStart(FossilChatMessage message)
    {
        Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate(messageContent);
        float overflow = Mathf.Max(0, messageContent.rect.height - conversation.viewport.rect.height);
        float offset = message ? Mathf.Max(0, -((RectTransform)message.transform).anchoredPosition.y) : 0;
        conversation.StopMovement(); conversation.verticalNormalizedPosition = overflow > 0 ? 1 - Mathf.Clamp01(offset / overflow) : 1;
    }
    void OnDestroy() { Unbind(); }
}
