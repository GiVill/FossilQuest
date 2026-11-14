using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

// Shared OpenAI-compatible transport. Keeps The Guest's coroutine/request structure.
public abstract class ChatCompletionClient : MonoBehaviour, ILLMClient
{
    protected AISettings Settings => GetComponent<LLMManager>()?.Settings;
    protected abstract AIProvider Provider { get; }
    public abstract string Model { get; }
    protected abstract string ApiUrl { get; }
    protected abstract string ProviderName { get; }
    protected virtual int MaxTokens => 512;
    UnityWebRequest activeRequest;
    public bool IsBusy { get; private set; }
    public bool LastAnalysisSucceeded { get; private set; }
    public double LastDurationSeconds { get; private set; }
    public long LastHttpCode { get; private set; }
    public int LastInputTokens { get; private set; } = -1;
    public int LastOutputTokens { get; private set; } = -1;
    public string LastRequestStatistics => "HTTP " + LastHttpCode + " · " + LastDurationSeconds.ToString("F2") + " s" +
        (LastInputTokens >= 0 ? " · token ingresso: " + LastInputTokens + ", uscita: " + LastOutputTokens : "");

    private string EffectiveApiKey => Settings?.GetApiKey(Provider) ?? "";
    public bool HasApiKey => !string.IsNullOrWhiteSpace(EffectiveApiKey);

    public void SendChat(List<OllamaMessage> history, Action<string> onComplete)
    {
        if (IsBusy) { onComplete?.Invoke("Attendi la risposta in corso."); return; }
        LastAnalysisSucceeded = false;
        LastInputTokens = -1; LastOutputTokens = -1; LastHttpCode = 0; LastDurationSeconds = 0;
        if (!isActiveAndEnabled) { onComplete?.Invoke("Il client " + ProviderName + " non è attivo."); return; }
        if (Settings == null) { onComplete?.Invoke("Configura LLM Manager sullo stesso oggetto del client IA."); return; }
        StartCoroutine(PostRequest(history, onComplete));
    }
    private IEnumerator PostRequest(List<OllamaMessage> history, Action<string> onComplete)
    {
        string cleanKey = EffectiveApiKey.Trim();
        if (string.IsNullOrEmpty(cleanKey))
        { onComplete?.Invoke("Configura la API key di " + ProviderName + " nelle impostazioni IA."); yield break; }
        if (history == null || history.Count == 0 || string.IsNullOrWhiteSpace(Model))
        { onComplete?.Invoke("Assegna un modello " + ProviderName + " e almeno un messaggio."); yield break; }
        string cleanModel = Model.Trim();

        StringBuilder jsonBuilder = new StringBuilder();
        jsonBuilder.Append("{\"model\":").Append(EscapeJsonString(cleanModel)).Append(",\"messages\":[");
        var messages = ConvertHistory(history);
        for (int i = 0; i < messages.Count; i++)
        {
            var message = messages[i];
            jsonBuilder.Append("{\"role\":").Append(EscapeJsonString(message.role)).Append(",\"content\":");
            jsonBuilder.Append(EscapeJsonString(message.content));
            jsonBuilder.Append('}');
            if (i < messages.Count - 1) jsonBuilder.Append(',');
        }
        jsonBuilder.Append("],\"stream\":false,\"temperature\":0.6,\"max_tokens\":").Append(MaxTokens);
        AppendModelOptions(jsonBuilder, cleanModel);
        jsonBuilder.Append('}');

        string result;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        using (UnityWebRequest www = new UnityWebRequest(ApiUrl, "POST"))
        {
            www.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonBuilder.ToString()));
            www.downloadHandler = new DownloadHandlerBuffer();
            www.timeout = 90;
            www.SetRequestHeader("Content-Type", "application/json");
            www.SetRequestHeader("Authorization", "Bearer " + cleanKey);
            activeRequest = www; IsBusy = true;
            try
            {
                yield return www.SendWebRequest();
                if (www.result != UnityWebRequest.Result.Success) result = ReadError(www, cleanKey);
                else
                {
                    result = ParseResponse(www.downloadHandler.text);
                    LastAnalysisSucceeded = !string.IsNullOrWhiteSpace(result);
                    if (!LastAnalysisSucceeded) result = ReadError(www, cleanKey);
                }
            }
            finally { activeRequest = null; IsBusy = false; }
            LastHttpCode = www.responseCode; LastDurationSeconds = timer.Elapsed.TotalSeconds;
            // Status only: never log credentials, images, prompts or model replies.
            string diagnostic = "[FossilAI] " + ProviderName + " / " + cleanModel + " — HTTP " + www.responseCode +
                " — " + LastDurationSeconds.ToString("F2") + " s — " + (LastAnalysisSucceeded ? "risposta ricevuta" : "richiesta non riuscita");
            if (LastAnalysisSucceeded) Debug.Log(diagnostic, this); else Debug.LogWarning(diagnostic, this);
        }
        onComplete?.Invoke(result);
    }
    protected virtual void AppendModelOptions(StringBuilder json, string model) { }
    private List<ChatMessage> ConvertHistory(List<OllamaMessage> history)
    {
        var converted = new List<ChatMessage>(history.Count);
        foreach (var msg in history)
            converted.Add(new ChatMessage { role = msg.role, content = msg.content });
        return converted;
    }
    private string EscapeJsonString(string s)
    {
        if (string.IsNullOrEmpty(s)) return "\"\"";
        StringBuilder sb = new StringBuilder(); sb.Append('"');
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }
    private string ParseResponse(string json)
    {
        try
        {
            var root = JObject.Parse(json);
            if (root["error"] != null && root["error"].Type != JTokenType.Null) return "";
            if (root["usage"] is JObject usage)
            {
                if (usage["prompt_tokens"]?.Type == JTokenType.Integer) LastInputTokens = usage["prompt_tokens"].Value<int>();
                if (usage["completion_tokens"]?.Type == JTokenType.Integer) LastOutputTokens = usage["completion_tokens"].Value<int>();
            }
            if (root["choices"] is JArray choices && choices.Count > 0 && choices[0] is JObject choice && choice["message"] is JObject message)
            {
                var content = message["content"];
                if (content?.Type == JTokenType.String) return content.Value<string>()?.Trim();
            }
        }
        catch (JsonException) { }
        return "";
    }
    private string ReadError(UnityWebRequest request, string requestKey)
    {
        string detail = "";
        try
        {
            if (JObject.Parse(request.downloadHandler.text)["error"] is JObject error && error["message"]?.Type == JTokenType.String)
                detail = error["message"].Value<string>() ?? "";
        }
        catch (JsonException) { }
        if (!string.IsNullOrEmpty(requestKey)) detail = detail.Replace(requestKey, "[chiave rimossa]");
        detail = Regex.Replace(detail, @"(?:gsk_|sk-or-|AIza)[A-Za-z0-9_-]+", "[chiave rimossa]");
        detail = Regex.Replace(detail, @"data:image/[^\s""']+", "[immagine rimossa]");
        if (detail.Length > 300) detail = detail.Substring(0, 300);
        string message = request.responseCode == 200 ? ProviderName + ": risposta vuota o non leggibile. Riprova." : DescribeError(request.responseCode);
        return string.IsNullOrWhiteSpace(detail) ? message : message + "\n" + detail;
    }
    private string DescribeError(long code) => code switch
    {
        0 => "Connessione assente o timeout. Riprova la domanda.",
        400 => ProviderName + ": richiesta rifiutata. Controlla il modello e il prompt.",
        401 => "Chiave " + ProviderName + " non valida o scaduta.",
        402 => ProviderName + ": credito o quota account insufficienti.",
        403 => ProviderName + ": accesso negato. Controlla permessi e impostazioni account.",
        404 => ProviderName + ": modello non disponibile. Controlla Model.",
        429 => "Limite " + ProviderName + " raggiunto. Attendi e riprova.",
        502 or 503 or 504 => ProviderName + ": il servizio del modello non è disponibile o non risponde. Attendi e riprova la domanda.",
        _ => "Errore " + ProviderName + " HTTP " + code + ". Riprova più tardi."
    };
    public void Cancel()
    {
        LastAnalysisSucceeded = false;
        if (activeRequest != null) activeRequest.Abort();
        StopAllCoroutines();
        activeRequest?.Dispose(); activeRequest = null; IsBusy = false;
    }
    protected void OnDisable() { Cancel(); }
    protected void OnDestroy() { Cancel(); }

    [Serializable] private class ChatMessage { public string role; public string content; }
}
