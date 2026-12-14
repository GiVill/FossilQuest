using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using FossilAR.AI.Utilities;
using UnityEngine;
using UnityEngine.Networking;

namespace FossilAR.AI
{
    /// <summary>
    /// Client HTTP verso l'API Chat Completions di Groq.
    /// Invia i messaggi serializzati da GroqJson, legge la risposta e gestisce timeout, errori e annullamento.
    /// </summary>
    public sealed class GroqClient : MonoBehaviour
    {
        private const string ApiUrl = "https://api.groq.com/openai/v1/chat/completions";

        private AISettings Settings => GetComponent<LLMManager>()?.Settings;
        private UnityWebRequest activeRequest;  // Richiesta HTTP attualmente in corso (null se libero).
        private double lastDurationSeconds;     // Durata dell'ultima richiesta (diagnostica Inspector).
        private long lastHttpCode;              // Codice HTTP dell'ultima risposta.
        private int lastInputTokens = -1;       // Token di ingresso consumati (-1 se non forniti).
        private int lastOutputTokens = -1;      // Token generati dal modello (-1 se non forniti).

        public bool IsBusy => activeRequest != null;
        public bool HasApiKey => !string.IsNullOrWhiteSpace(EffectiveApiKey);
        public string LastRequestStatistics => "HTTP " + lastHttpCode + " · " + lastDurationSeconds.ToString("F2") + " s" +
            (lastInputTokens >= 0 ? " · token ingresso: " + lastInputTokens + ", uscita: " + lastOutputTokens : "");

        private string EffectiveApiKey => Settings?.GetGroqApiKey() ?? "";

        // Valida stato, chiave e modello, poi avvia la chiamata POST asincrona verso Groq.
        internal void SendChat(List<LLMMessage> messages, Action<string, bool> onComplete)
        {
            if (IsBusy)
            {
                onComplete?.Invoke("Attendi la risposta in corso.", false);
                return;
            }

            lastInputTokens = -1;
            lastOutputTokens = -1;
            lastHttpCode = 0;
            lastDurationSeconds = 0;

            if (!isActiveAndEnabled)
            {
                onComplete?.Invoke("Il client Groq non è attivo.", false);
                return;
            }

            string apiKey = EffectiveApiKey;
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                onComplete?.Invoke("Configura la chiave Groq nelle impostazioni IA.", false);
                return;
            }

            string model = Settings?.Model;
            if (messages == null || messages.Count == 0 || string.IsNullOrWhiteSpace(model))
            {
                onComplete?.Invoke("Assegna un modello Groq e almeno un messaggio.", false);
                return;
            }

            StartCoroutine(PostRequest(model, apiKey, messages, onComplete));
        }

        // Esegue la POST JSON verso Groq, estrae il testo di risposta e registra tempi/token.
        private IEnumerator PostRequest(string model, string apiKey, List<LLMMessage> messages, Action<string, bool> onComplete)
        {
            using var request = new UnityWebRequest(ApiUrl, UnityWebRequest.kHttpVerbPOST);
            request.uploadHandler = new UploadHandlerRaw(GroqJson.BuildPayload(model, messages));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = 90;
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + apiKey);

            string answer;
            bool succeeded;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            activeRequest = request;
            try
            {
                yield return request.SendWebRequest();
                var response = GroqJson.Parse(request.downloadHandler.text);
                answer = request.result == UnityWebRequest.Result.Success
                    ? GroqJson.ReadAnswer(response, out lastInputTokens, out lastOutputTokens)
                    : null;
                succeeded = !string.IsNullOrWhiteSpace(answer);
                if (!succeeded)
                    answer = FormatError(request.responseCode, GroqJson.ReadErrorDetail(response), apiKey);

                lastHttpCode = request.responseCode;
                lastDurationSeconds = timer.Elapsed.TotalSeconds;
                string status = succeeded ? "risposta ricevuta" : "richiesta non riuscita";
                string diagnostic = $"[FossilAI] Groq / {model} — HTTP {lastHttpCode} — {lastDurationSeconds:F2} s — {status}";
                if (!succeeded)
                    Debug.LogWarning(diagnostic, this);
                else if (Debug.isDebugBuild)
                    Debug.Log(diagnostic, this);
            }
            finally
            {
                // Libera lo stato prima della callback così il chiamante può avviare subito un'altra richiesta.
                activeRequest = null;
            }

            onComplete?.Invoke(answer, succeeded);
        }

        // Converte il codice HTTP e l'eventuale dettaglio di Groq in un messaggio sicuro per l'utente.
        private static string FormatError(long code, string detail, string requestKey)
        {
            string message = code switch
            {
                0 => "Connessione assente o timeout. Riprova la domanda.",
                200 => "Groq: risposta vuota o non leggibile. Riprova.",
                401 or 403 => "Chiave Groq non valida, scaduta o priva di permessi.",
                429 => "Limite Groq raggiunto. Attendi e riprova.",
                502 or 503 or 504 => "Groq: servizio temporaneamente non disponibile. Riprova.",
                _ => $"Errore Groq HTTP {code}. Controlla modello e connessione."
            };

            if (string.IsNullOrWhiteSpace(detail))
                return message;

            // Oscura sempre eventuali chiavi API prima di mostrare il dettaglio tecnico.
            if (!string.IsNullOrEmpty(requestKey))
                detail = detail.Replace(requestKey, "[chiave rimossa]");
            detail = Regex.Replace(detail, @"gsk_[A-Za-z0-9_-]+", "[chiave rimossa]");
            if (detail.Length > 300)
                detail = detail.Substring(0, 300);

            return string.IsNullOrWhiteSpace(detail) ? message : message + "\n" + detail;
        }

        // Interrompe subito la richiesta HTTP in corso (es. alla chiusura del pannello).
        public void Cancel()
        {
            activeRequest?.Abort();
            StopAllCoroutines();
            activeRequest?.Dispose();
            activeRequest = null;
        }

        private void OnDisable() => Cancel();
        private void OnDestroy() => Cancel();
    }
}
