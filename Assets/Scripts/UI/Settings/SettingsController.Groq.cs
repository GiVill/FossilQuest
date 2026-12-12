using System.Collections;
using FossilAR.UI.Shared;
using UnityEngine;

namespace FossilAR.UI.Settings
{
    public sealed partial class SettingsController
    {
        private Coroutine connectionTestRoutine;

        // I badge indicano quali servizi sono configurati. Il pulsante prova la connessione a Groq.
        private void RefreshAIServiceStatus()
        {
            if (!view) return;

            if (!llmManager)
            {
                view.SetServiceBadge(view.groqBadgeBg, view.groqBadgeDot, view.groqBadgeLabel, ServiceBadgeState.Missing, "Assente");
                view.SetServiceBadge(view.azureBadgeBg, view.azureBadgeDot, view.azureBadgeLabel, ServiceBadgeState.Missing, "Assente");
                view.SetDiagnosticText("LLMManager non trovato nella scena.", isError: true);
                return;
            }

            var settings = llmManager.Settings;
            bool hasGroq = !string.IsNullOrWhiteSpace(settings.GetGroqApiKey());
            bool hasAzure = !string.IsNullOrWhiteSpace(settings.GetAzureSpeechKey());

            view.SetServiceBadge(view.groqBadgeBg, view.groqBadgeDot, view.groqBadgeLabel,
                hasGroq ? ServiceBadgeState.Ready : ServiceBadgeState.Missing,
                hasGroq ? "Configurato" : "Chiave mancante");

            view.SetServiceBadge(view.azureBadgeBg, view.azureBadgeDot, view.azureBadgeLabel,
                hasAzure ? ServiceBadgeState.Ready : ServiceBadgeState.OptionalMissing,
                hasAzure ? "Configurato" : "Solo testo");

            if (connectionTestRoutine == null)
            {
                if (!hasGroq)
                    view.SetDiagnosticText("Configura la chiave Groq in Unity prima della build.", isError: true);
                else if (string.IsNullOrWhiteSpace(settings.Model))
                    view.SetDiagnosticText("Assegna un modello Groq nel LLM Manager.", isError: true);
                else
                    view.SetDiagnosticText($"Pronto · Groq ({settings.Model})");
            }
        }

        private void OnTestConnection()
        {
            if (!llmManager)
            {
                view?.SetDiagnosticText("LLMManager non trovato nella scena.", isError: true);
                return;
            }
            if (llmManager.IsBusy || connectionTestRoutine != null)
            {
                ShowActionFeedback("Verifica o richiesta IA già in corso.", isWarning: true);
                return;
            }

            if (!llmManager.HasApiKey)
            {
                RefreshAIServiceStatus();
                view?.SetDiagnosticText("Chiave Groq mancante (impostala da Unity).", isError: true);
                ShowActionFeedback("Impossibile verificare: chiave Groq mancante.", isWarning: true);
                return;
            }

            if (string.IsNullOrWhiteSpace(llmManager.Settings.Model))
            {
                RefreshAIServiceStatus();
                return;
            }

            connectionTestRoutine = StartCoroutine(RunConnectionTestRoutine());
        }

        private IEnumerator RunConnectionTestRoutine()
        {
            SetConnectionTestButton(testing: true);

            view?.SetDiagnosticText("Contatto Groq…");
            float startedAt = Time.unscaledTime;

            llmManager.TestTextOnly();
            yield return null;

            while (llmManager && llmManager.IsBusy)
                yield return null;

            float elapsed = Time.unscaledTime - startedAt;
            bool ok = llmManager && llmManager.LastAnalysisSucceeded;

            if (ok)
            {
                MuseumUIAudio.PlayConfirm();
                view?.SetDiagnosticText($"Groq attivo · OK ({elapsed:0.0} s)", isSuccess: true);
                ShowActionFeedback("Connessione Groq verificata con successo.");
            }
            else
            {
                MuseumUIAudio.PlayError();
                string diag = llmManager ? llmManager.LastDiagnostic : "Nessuna risposta.";
                view?.SetDiagnosticText(diag, isError: true);
                ShowActionFeedback("Verifica connessione non riuscita.", isWarning: true);
            }

            connectionTestRoutine = null;
            SetConnectionTestButton(testing: false);
        }

        // Alla disattivazione ferma l'aggiornamento della bacheca. LLMManager gestisce la richiesta.
        private void StopConnectionTestMonitor()
        {
            if (connectionTestRoutine == null) return;
            StopCoroutine(connectionTestRoutine);
            connectionTestRoutine = null;
            SetConnectionTestButton(testing: false);
            RefreshAIServiceStatus();
        }

        private void SetConnectionTestButton(bool testing)
        {
            if (!view) return;
            if (view.testConnectionButton) view.testConnectionButton.interactable = !testing;
            if (view.testConnectionLabel)
                view.testConnectionLabel.text = testing ? "Verifica in corso…" : "Verifica connessione";
        }
    }
}
