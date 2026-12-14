using System;
using System.Collections.Generic;
using UnityEngine;

namespace FossilAR.AI
{
    /// <summary>
    /// Punto di accesso principale per interrogare la guida IA: costruisce la lista messaggi
    /// (system prompt + scheda reperto + storico + domanda) e delega l'invio a GroqClient.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(GroqClient))]
    public sealed class LLMManager : MonoBehaviour
    {
        [SerializeField] AISettings settings = new AISettings();
        public AISettings Settings => settings;

        GroqClient groqClient;          // Client HTTP Groq sullo stesso GameObject.
        int requestVersion;             // Contatore per scartare callback di richieste annullate.

        public bool IsBusy => groqClient && groqClient.IsBusy;
        public bool LastAnalysisSucceeded { get; private set; }
        public string LastDiagnostic { get; private set; } = "Nessun test eseguito.";
        public string LastRequestStatistics { get; private set; } = "Nessuna richiesta misurata.";
        public bool HasApiKey => groqClient && groqClient.isActiveAndEnabled && groqClient.HasApiKey;

        void Awake() => groqClient = GetComponent<GroqClient>();

        // Aggiorna i dati per la diagnostica e passa il risultato al chiamante.
        void SendChat(List<LLMMessage> messages, Action<string, bool> onComplete)
        {
            LastAnalysisSucceeded = false;
            if (!isActiveAndEnabled || !groqClient)
            {
                onComplete?.Invoke("Il servizio di analisi Groq non è attivo.", false);
                return;
            }

            int version = ++requestVersion;
            LastDiagnostic = "Groq: richiesta in corso…";
            groqClient.SendChat(messages, (response, succeeded) =>
            {
                if (version != requestVersion) return;
                LastAnalysisSucceeded = succeeded;
                LastRequestStatistics = groqClient.LastRequestStatistics;
                LastDiagnostic = "Groq: " + response;
                onComplete?.Invoke(response, succeeded);
            });
        }

        // Prepara il contesto della guida, lo storico del reperto e la domanda corrente.
        public void Analyze(string fossilPrompt, Action<string, bool> completed, string question,
            IReadOnlyList<LLMMessage> history = null)
        {
            if (IsBusy)
            {
                completed?.Invoke("Attendi la risposta in corso.", false);
                return;
            }

            if (string.IsNullOrWhiteSpace(fossilPrompt))
            {
                LastAnalysisSucceeded = false;
                completed?.Invoke("Configura il prompt del profilo del fossile.", false);
                return;
            }

            if (string.IsNullOrWhiteSpace(question))
            {
                LastAnalysisSucceeded = false;
                completed?.Invoke("Manca la domanda da inviare alla guida.", false);
                return;
            }

            string systemPrompt = Settings.BuildSystemPrompt(fossilPrompt);
            var messages = new List<LLMMessage>((history?.Count ?? 0) + 2) { new LLMMessage("system", systemPrompt) };
            if (history != null) messages.AddRange(history);
            messages.Add(new LLMMessage("user", question));
            SendChat(messages, completed);
        }
        // Verifica la connessione a Groq con una domanda breve, indipendente dal reperto.
        public void TestTextOnly()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || IsBusy) return;
            SendChat(new List<LLMMessage> { new LLMMessage("user", "Rispondi soltanto OK.") }, null);
        }

        // Invalida la richiesta corrente così una risposta tardiva non aggiorna più la sessione.
        public void Cancel()
        {
            ++requestVersion;
            LastAnalysisSucceeded = false;
            if (groqClient) groqClient.Cancel();
        }
        void OnDisable() => Cancel();
        void OnDestroy() => Cancel();
    }
}
