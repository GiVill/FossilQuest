using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent, RequireComponent(typeof(GroqClient), typeof(GoogleAIStudioClient))]
public sealed class LLMManager : MonoBehaviour
{
    [SerializeField] AISettings settings = new AISettings();
    public AISettings Settings => settings;
    GroqClient groqClient;
    GoogleAIStudioClient googleClient;
    ILLMClient pendingClient;
    int requestVersion;
    public bool IsBusy => pendingClient?.IsBusy == true;
    public bool LastAnalysisSucceeded { get; private set; }
    public string LastDiagnostic { get; private set; } = "Nessun test eseguito.";
    public string LastRequestStatistics { get; private set; } = "Nessuna richiesta misurata.";
    public string ProviderName => Settings.ProviderName;
    public bool HasApiKey => ActiveClient && ActiveClient.isActiveAndEnabled && ActiveClient.HasApiKey;

    // Existing scenes can predate RequireComponent; add only missing transports at runtime.
    void Awake()
    {
        groqClient = GetComponent<GroqClient>() ?? gameObject.AddComponent<GroqClient>();
        googleClient = GetComponent<GoogleAIStudioClient>() ?? gameObject.AddComponent<GoogleAIStudioClient>();
    }
    ChatCompletionClient ActiveClient => Settings.provider switch
    {
        AIProvider.GoogleAIStudio => googleClient ? googleClient : GetComponent<GoogleAIStudioClient>(),
        AIProvider.GroqFast => groqClient ? groqClient : GetComponent<GroqClient>(),
        _ => null
    };
    // Same provider-selection pattern as LLMManager in The Guest.
    public void SendChat(List<OllamaMessage> history, Action<string> onComplete)
    {
        if (IsBusy) { onComplete?.Invoke("Attendi la risposta in corso."); return; }
        LastAnalysisSucceeded = false;
        ILLMClient activeClient = ActiveClient;
        if (!isActiveAndEnabled || activeClient == null)
        { onComplete?.Invoke("Il servizio di analisi selezionato non è attivo."); return; }
        int version = ++requestVersion;
        string provider = ProviderName;
        LastDiagnostic = provider + ": richiesta in corso…";
        pendingClient = activeClient;
        activeClient.SendChat(history, response =>
        {
            if (version != requestVersion) return;
            LastAnalysisSucceeded = activeClient.LastAnalysisSucceeded;
            if (activeClient is ChatCompletionClient transport) LastRequestStatistics = transport.LastRequestStatistics;
            pendingClient = null;
            LastDiagnostic = provider + ": " + response;
            onComplete?.Invoke(response);
        });
    }
    public void Analyze(string fossilPrompt, Action<string> completed, string question = null,
        IReadOnlyList<OllamaMessage> history = null)
    {
        if (IsBusy) { completed?.Invoke("Attendi la risposta in corso."); return; }
        LastAnalysisSucceeded = false;
        if (string.IsNullOrWhiteSpace(fossilPrompt)) { completed?.Invoke("Configura il prompt del profilo del fossile."); return; }
        string systemPrompt = Settings.BuildSystemPrompt(fossilPrompt);
        string userQuestion = string.IsNullOrWhiteSpace(question) ? "Descrivi il reperto selezionato." : question;
        // History is supplied by the fossil, never shared between specimens or
        // truncated on panel close. At most four successful exchanges per fossil.
        var messages = new List<OllamaMessage>((history?.Count ?? 0) + 2) { new OllamaMessage("system", systemPrompt) };
        if (history != null) messages.AddRange(history);
        messages.Add(new OllamaMessage("user", userQuestion));
        SendChat(messages, completed);
    }
    public void TestTextOnly()
    {
        if (!Application.isPlaying || !isActiveAndEnabled || IsBusy) return;
        string provider = ProviderName;
        LastDiagnostic = "Test " + provider + " in corso…";
        SendChat(new List<OllamaMessage> { new OllamaMessage("user", "Rispondi soltanto OK.") },
            response => LastDiagnostic = provider + ": " + response);
    }
    public void Cancel()
    {
        ++requestVersion; LastAnalysisSucceeded = false;
        pendingClient?.Cancel(); pendingClient = null;
    }
    void OnDisable() { Cancel(); }
    void OnDestroy() { Cancel(); }
}
