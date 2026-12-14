using System;
using FossilAR.AI;
using FossilAR.UI.Settings;
using UnityEngine;

namespace FossilAR.Analysis
{
    /// <summary>
    /// Parte dialogica di FossilAnalysisController: gestisce la prima spiegazione del reperto,
    /// le domande vocali (AnalysisVoiceChat) e l'invio dei messaggi al modello tramite LLMManager.
    /// </summary>
    public sealed partial class FossilAnalysisController
    {
        // Riferimento al gestore LLM (Groq) sullo stesso GameObject.
        private LLMManager client;
        // Coordinatore del turno vocale (creato al primo utilizzo vocale).
        private AnalysisVoiceChat voice;
        // Contatore incrementale usato per scartare risposte HTTP arrivate dopo la chiusura del pannello.
        private int requestVersion;

        internal FossilDialogueHistory Dialogue => session?.Target.Dialogue;
        private bool IsBusy => client && client.IsBusy;

        // Le domande si sbloccano quando l'animazione iniziale è finita e il reperto è ancora custodito.
        private bool CanUsePanel =>
            isActiveAndEnabled && resultUI && resultUI.IsVisible &&
            session != null && session.Transfer == null && session.HasSpecimen;

        // Aggiorna la chat sul pannello UI con lo storico attuale del reperto.
        internal void ShowDialogue()
        {
            if (resultUI)
                resultUI.ShowDialogue(Dialogue);
        }

        // Richiede la prima spiegazione automatica del reperto appena il modello arriva nel pannello.
        internal void RequestIntroduction()
        {
            if (voice?.BlocksQuestions == true)
            {
                if (resultUI)
                    resultUI.ShowRequestError("Attendi la risposta alla domanda vocale.");
                return;
            }

            if (!CanUsePanel || Dialogue.HasIntroduction)
            {
                if (resultUI)
                    resultUI.ShowRequestError("Questa domanda non è disponibile.");
                return;
            }

            var dialogue = Dialogue;
            resultUI.SetWaiting();
            SendPromptToGuide(FossilDialogueHistory.IntroductionPrompt, (response, succeeded) =>
            {
                bool saved = succeeded && dialogue.TryCompleteIntroduction(response);
                if (!saved)
                {
                    if (resultUI)
                        resultUI.ShowRequestError(response);
                    return;
                }

                // Se la voce è attiva, il testo della prima spiegazione compare sincronizzato con l'audio.
                if (SettingsStore.VoiceSpeechEnabled)
                {
                    voice ??= new AnalysisVoiceChat(this);
                    voice.SpeakExchange(0, response, client.Settings, revealWithAudio: true);
                }
                else
                {
                    ShowDialogue();
                }
            });
        }

        // Invia una domanda vocale già trascritta da AnalysisVoiceChat e salva la risposta nello storico.
        internal void AskSpoken(string transcript, Action<string, bool> completed)
        {
            if (!CanUsePanel || !Dialogue.HasIntroduction || string.IsNullOrWhiteSpace(transcript))
            {
                completed?.Invoke("Questa domanda non è disponibile.", false);
                return;
            }

            var dialogue = Dialogue;
            SendPromptToGuide(transcript, (response, succeeded) =>
            {
                bool saved = succeeded && dialogue.TryCompleteSpoken(transcript, response);
                completed?.Invoke(response, saved);
            });
        }

        // Avvia la registrazione di una domanda vocale (chiamato alla pressione del pulsante A).
        internal void BeginVoiceQuestion()
        {
            if (!CanUsePanel || !client || IsBusy || voice?.BlocksQuestions == true)
                return;

            if (Dialogue?.HasIntroduction != true)
            {
                resultUI.SetVoiceStatus(VoicePhase.Notice, "Completa l’analisi del reperto per fare una domanda vocale.", false);
                return;
            }

            voice ??= new AnalysisVoiceChat(this);
            voice.Begin(client.Settings);
        }

        // Segnala il rilascio del pulsante A per fermare la registrazione e inviare la domanda.
        internal void EndVoiceQuestion() => voice?.End();
        // Interrompe subito qualsiasi registrazione, trascrizione o riproduzione vocale in corso.
        internal void CancelVoiceQuestion() => voice?.Cancel();

        // Avvia o ferma il riascolto vocale di una specifica risposta nella cronologia della chat.
        internal void ToggleMessageAudio(int exchangeIndex)
        {
            if (!CanUsePanel || IsBusy || voice?.BlocksQuestions == true || !SettingsStore.VoiceSpeechEnabled)
                return;

            var dialogue = Dialogue;
            if (dialogue == null || exchangeIndex < 0 || exchangeIndex >= dialogue.Exchanges.Count)
                return;

            voice ??= new AnalysisVoiceChat(this);
            voice.ToggleExchangeAudio(exchangeIndex, dialogue.Exchanges[exchangeIndex].Answer, client ? client.Settings : null);
        }

        // Invia la scheda del reperto, lo storico e la domanda a LLMManager, filtrando risposte tardive.
        private void SendPromptToGuide(string question, Action<string, bool> onResponse)
        {
            if (!client)
            {
                onResponse?.Invoke("Il servizio di analisi non è attivo.", false);
                return;
            }

            var requestSession = session;
            var target = requestSession.Target;
            int version = ++requestVersion;

            try
            {
                client.Analyze(target.AnalysisPrompt, (response, succeeded) =>
                {
                    // Ignora risposte arrivate dopo che il pannello è stato chiuso o cambiato reperto.
                    if (version != requestVersion || session != requestSession || !CanUsePanel)
                        return;

                    onResponse?.Invoke(response, succeeded);
                }, question, target.Dialogue.CreateHistory());
            }
            catch (Exception exception)
            {
                onResponse?.Invoke("Impossibile preparare l'analisi del modello.", false);
                Debug.LogException(exception, this);
            }
        }

        // Annulla la richiesta LLM in corso e invalida la sua callback tramite requestVersion.
        internal void CancelPendingAnalysis()
        {
            ++requestVersion;
            if (client)
                client.Cancel();
        }

        // Se il visore va in pausa o perde il focus, interrompe il microfono per non lasciarlo bloccato.
        private void OnApplicationPause(bool paused)
        {
            if (paused)
                CancelVoiceQuestion();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
                CancelVoiceQuestion();
        }
    }
}
