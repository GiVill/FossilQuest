using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using FossilAR.AI.Utilities;
using UnityEngine;
using UnityEngine.Networking;

namespace FossilAR.AI
{
    public sealed class GroqClient : MonoBehaviour
    {
        private AISettings Settings => GetComponent<LLMManager>()?.Settings;
        const string ApiUrl = "https://api.groq.com/openai/v1/chat/completions";
        const string ProviderName = "Groq";

        UnityWebRequest activeRequest;
        double lastDurationSeconds;
        long lastHttpCode;
        int lastInputTokens = -1;
        int lastOutputTokens = -1;

        public bool IsBusy => activeRequest != null;
        public string LastRequestStatistics => "HTTP " + lastHttpCode + " · " + lastDurationSeconds.ToString("F2") + " s" +
            (lastInputTokens >= 0 ? " · token ingresso: " + lastInputTokens + ", uscita: " + lastOutputTokens : "");

        private string EffectiveApiKey => Settings?.GetGroqApiKey() ?? "";
        public bool HasApiKey => !string.IsNullOrWhiteSpace(EffectiveApiKey);

        // Verifica chiave, modello e messaggi prima di aprire la connessione.
        // Lascia terminare la richiesta in corso prima di accettarne un'altra.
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

        // Invia la cronologia a Groq, misura la richiesta e restituisce al chiamante testo ed esito.
        // Il pannello e l'eventuale lettura vocale vengono gestiti da chi riceve il risultato.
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
                    answer = ReadError(request.responseCode, GroqJson.ReadErrorDetail(response), apiKey);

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
                // Il chiamante può avviare un'altra richiesta appena riceve il risultato.
                activeRequest = null;
            }

            onComplete?.Invoke(answer, succeeded);
        }

        // Aggiunge al messaggio per il giocatore il dettaglio di Groq, dopo aver rimosso eventuali chiavi.
        private static string ReadError(long code, string detail, string requestKey)
        {
            string message = DescribeError(code);
            if (string.IsNullOrWhiteSpace(detail))
                return message;

            if (!string.IsNullOrEmpty(requestKey))
                detail = detail.Replace(requestKey, "[chiave rimossa]");
            detail = Regex.Replace(detail, @"gsk_[A-Za-z0-9_-]+", "[chiave rimossa]");
            if (detail.Length > 300)
                detail = detail.Substring(0, 300);

            return string.IsNullOrWhiteSpace(detail) ? message : message + "\n" + detail;
        }

        private static string DescribeError(long code) => code switch
        {
            0 => "Connessione assente o timeout. Riprova la domanda.",
            200 => ProviderName + ": risposta vuota o non leggibile. Riprova.",
            400 => ProviderName + ": richiesta rifiutata. Controlla il modello e il prompt.",
            401 => "Chiave " + ProviderName + " non valida o scaduta.",
            402 => ProviderName + ": credito o quota account insufficienti.",
            403 => ProviderName + ": accesso negato. Controlla permessi e impostazioni account.",
            404 => ProviderName + ": modello non disponibile. Controlla Model.",
            429 => "Limite " + ProviderName + " raggiunto. Attendi e riprova.",
            502 or 503 or 504 => ProviderName + ": il servizio del modello non è disponibile o non risponde. Attendi e riprova la domanda.",
            _ => "Errore " + ProviderName + " HTTP " + code + ". Riprova più tardi."
        };

        // Ferma la richiesta HTTP e la coroutine quando si chiude l'analisi o si esce dalla scena.
        public void Cancel()
        {
            activeRequest?.Abort();
            StopAllCoroutines();
            activeRequest?.Dispose();
            activeRequest = null;
        }

        void OnDisable() => Cancel();
        void OnDestroy() => Cancel();
    }
}
