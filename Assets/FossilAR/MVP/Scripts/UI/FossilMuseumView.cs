using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Self-contained visual prototype. No camera access and no API requests.</summary>
public sealed class FossilMuseumView : IDisposable
{
    private readonly VisualElement root;
    private readonly VisualElement shell;
    private readonly VisualElement messages;
    private readonly ScrollView conversation;
    private readonly List<IVisualElementScheduledItem> tasks = new List<IVisualElementScheduledItem>();
    private readonly List<Button> actions = new List<Button>();
    private readonly List<Action> callbacks = new List<Action>();
    private IVisualElementScheduledItem pendingResponse;
    private readonly Action recenter;
    private readonly ScrollView suggestions;
    private bool busy;
    private bool disposed;
    private int pulse;
    private readonly Action<string> askQuestion;
    private Button hovered;
    private readonly VisualElement pointer;
    public string HoveredButton => hovered != null ? hovered.name : "nessun pulsante";


    public FossilMuseumView(VisualElement root, Action recenter, Action<string> askQuestion = null, Action close = null)
    {
        this.root = root;
        this.recenter = recenter;
        this.askQuestion = askQuestion;
        pointer = new VisualElement { pickingMode = PickingMode.Ignore };
        pointer.AddToClassList("controller-pointer");
        pointer.style.display = DisplayStyle.None;
        root.Add(pointer);
        shell = root.Q("museum-shell");
        messages = root.Q("messages");
        conversation = root.Q<ScrollView>("conversation");
        suggestions = root.Q<ScrollView>("suggestion-scroll");
        suggestions.RegisterCallback<WheelEvent>(OnSuggestionsWheel, TrickleDown.TrickleDown);


        Bind("recenter", () => this.recenter?.Invoke());
        Bind("close-result", () => close?.Invoke());
        Bind("question-1", () => Ask("Che cosa osservo?", "La descrizione del contenuto selezionato apparirà qui. In questa anteprima le risposte sono dimostrative."));
        Bind("question-2", () => Ask("Quali dettagli cerco?", "Osserva la forma, la superficie e le strutture ripetute. Sono dettagli utili per confrontare il reperto con la sua descrizione."));
        Bind("question-3", () => Ask("Una curiosità", "Un fossile può conservare anche una traccia dell'attività di un organismo, come un'impronta, e non solo una parte del suo corpo."));
        Bind("question-4", () => Ask("Come si conserva?", "La conservazione dipende dal materiale e dalle condizioni del reperto. Nel museo la scheda potrà descrivere gli interventi effettuati."));
        Bind("question-5", () => Ask("Come si studia?", "Si osservano forma e strutture, si eseguono confronti e si considera il contesto del ritrovamento. Una sola immagine non permette sempre un'identificazione precisa."));
        Bind("question-6", () => Ask("Spiegamelo semplice", "Possiamo partire da quello che vedi e spiegare un dettaglio alla volta. Questa conversazione dimostrativa mostra come sarà organizzata la risposta."));
        root.Q<Image>("specimen-image").scaleMode = ScaleMode.ScaleToFit;
        // The caller supplies the initial result after constructing the view.
        AnimateEntrance();
        tasks.Add(root.schedule.Execute(() =>
        {
            if (!busy) return;
            pulse = (pulse + 1) % 3;
            root.Q<Label>("thinking-dots").text = pulse == 0 ? "•" : pulse == 1 ? "•  •" : "•  •  •";
        }).Every(350));
    }

    private void Bind(string name, Action callback)
    {
        var button = root.Q<Button>(name);
        button.clicked += callback;
        actions.Add(button);
        callbacks.Add(callback);
    }

    public void AnimateEntrance()
    {
        shell.AddToClassList("entering");
        Later(() => shell.RemoveFromClassList("entering"), 80);
    }

    // Same entry point for a captured Texture2D or a model camera RenderTexture.
    // The caller retains ownership of the texture.
    public void ShowResult(Texture image, string title, string description)
    {
        pendingResponse?.Pause();
        SetBusy(false);
        root.Q<Image>("specimen-image").image = image;
        root.Q<Label>("specimen-title").text = title;
        messages.Clear();
        AddMessage(description, false);
        conversation.scrollOffset = Vector2.zero;
        suggestions.scrollOffset = Vector2.zero;
    }

    public void ScrollContent(Vector2 amount)
    {
        suggestions.scrollOffset = new Vector2(Mathf.Clamp(suggestions.scrollOffset.x + amount.x, 0, suggestions.horizontalScroller.highValue), 0);
        conversation.scrollOffset = new Vector2(0, Mathf.Clamp(conversation.scrollOffset.y + amount.y, 0, conversation.verticalScroller.highValue));
    }

    private void OnSuggestionsWheel(WheelEvent evt)
    {
        ScrollContent(new Vector2((Mathf.Abs(evt.delta.x) > 0.01f ? evt.delta.x : evt.delta.y) * 35, 0));
        evt.StopImmediatePropagation();
    }

    private void Ask(string question, string answer)
    {
        if (busy || disposed) return;
        AddMessage(question, true);
        SetBusy(true);
        if (askQuestion != null) { askQuestion(question); return; }
        pendingResponse = root.schedule.Execute(() =>
        {
            if (disposed) return;
            SetBusy(false);
            AddMessage(answer, false);
        }).StartingIn(1400);
    }

    private void SetBusy(bool value)
    {
        busy = value;
        root.Q("thinking").EnableInClassList("hidden", !busy);

        for (int i = 1; i <= 6; i++) root.Q<Button>("question-" + i).SetEnabled(!busy);

    }

    public void SetWaiting() { SetBusy(true); }
    public void ReceiveAnswer(string answer)
    {
        if (disposed) return;
        SetBusy(false);
        AddMessage(answer, false);
    }

    // Explicit controller interaction for this panel's buttons; scrolling uses the thumbstick.
    public void PointAt(Vector2 point, bool click)
    {
        Button target = null;
        var rootPoint = root.worldTransform.MultiplyPoint3x4(new Vector3(point.x, point.y, 0));
        foreach (var button in actions)
        {
            if (!button.enabledInHierarchy) continue;
            // Keep Z until the point is in the button's local space.
            var localPoint = button.worldTransform.inverse.MultiplyPoint3x4(rootPoint);
            if (!new Rect(Vector2.zero, button.layout.size).Contains(new Vector2(localPoint.x, localPoint.y))) continue;
            if (button.ClassListContains("suggestion"))
            {
                var viewport = suggestions.contentViewport;
                var viewportPoint = viewport.worldTransform.inverse.MultiplyPoint3x4(rootPoint);
                if (!new Rect(Vector2.zero, viewport.layout.size).Contains(new Vector2(viewportPoint.x, viewportPoint.y))) continue;
            }
            target = button;
            break;
        }
        hovered?.RemoveFromClassList("controller-hover");
        hovered = target;
        hovered?.AddToClassList("controller-hover");
        if (click && target != null) callbacks[actions.IndexOf(target)]();
    }

    public void SetPointerVisible(bool visible, Vector2 position = default)
    {
        pointer.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        if (!visible) return;
        pointer.style.left = position.x - 6;
        pointer.style.top = position.y - 6;
        pointer.EnableInClassList("on-button", hovered != null);
        pointer.BringToFront();
    }

    public void SetInteractionHint(string text)
    {
        var hint = root.Q<Label>("interaction-hint");
        if (hint != null) hint.text = text;
    }

    private void AddMessage(string text, bool user)
    {
        while (messages.childCount >= 12) messages.RemoveAt(0);
        var bubble = new VisualElement();
        bubble.AddToClassList("message");
        bubble.AddToClassList(user ? "user" : "assistant");
        bubble.AddToClassList("pending");
        var role = new Label(user ? "TU" : askQuestion != null ? "GEMMA" : "GEMMA · DEMO");
        role.AddToClassList("message-role");
        bubble.Add(role);
        var label = new Label(text) { enableRichText = false };
        label.AddToClassList("message-text");
        bubble.Add(label);
        messages.Add(bubble);
        Later(() =>
        {
            // ShowResult can clear the conversation before this delayed animation runs.
            // Old bubbles may also be removed by the message limit.
            if (!conversation.contentContainer.Contains(bubble)) return;
            bubble.RemoveFromClassList("pending");
            if (conversation.panel != null) conversation.ScrollTo(bubble);
        }, 50);
    }

    private void Later(Action action, long delay)
    {
        IVisualElementScheduledItem item = null;
        item = root.schedule.Execute(() =>
        {
            tasks.Remove(item);
            if (!disposed) action();
        }).StartingIn(delay);
        tasks.Add(item);
    }

    public void Dispose()
    {
        disposed = true;
        pendingResponse?.Pause();
        foreach (var task in tasks) task.Pause();
        tasks.Clear();
        for (int i = 0; i < actions.Count; i++) actions[i].clicked -= callbacks[i];
        suggestions.UnregisterCallback<WheelEvent>(OnSuggestionsWheel, TrickleDown.TrickleDown);
        pointer.RemoveFromHierarchy();

    }
}

