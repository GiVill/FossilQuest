using System;
using System.Collections;
using FossilAR.AI;
using FossilAR.UI.Settings;
using UnityEngine;
using UnityEngine.Networking;

namespace FossilAR.Analysis
{
    // Fasi esposte al pannello UI per aggiornare icone, colori e testo di stato della voce.
    internal enum VoicePhase
    {
        Notice,
        Listening,
        RecordingLimit,
        Processing,
        Speaking
    }

    /// <summary>
    /// Coordina il turno vocale con la guida IA in 4 passi sequenziali:
    /// 1) Registra microfono (VoiceRecorder)
    /// 2) Trascrive audio -> testo (Groq Whisper)
    /// 3) Chiede la risposta alla guida (FossilAnalysisController)
    /// 4) Riproduce la voce (SpeechAudioPlayer) sincronizzata con il testo in chat.
    /// </summary>
    internal sealed class AnalysisVoiceChat : IDisposable
    {
        // Stati interni del turno vocale (inattivo, registrazione, elaborazione rete, riproduzione voce).
        private enum ChatState { Idle, Recording, Processing, Speaking }

        private readonly FossilAnalysisController scanner;
        private readonly VoiceRecorder recorder = new();
        private readonly SpeechAudioPlayer audioPlayer;

        private ChatState state = ChatState.Idle;
        private Coroutine turn;                        // Coroutine attiva del turno vocale o del riascolto.
        private UnityWebRequest transcribeRequest;     // Richiesta HTTP attiva verso Groq Whisper.
        private bool waitingForLlm;                    // True mentre si attende la risposta di Groq LLM.
        private bool pendingReveal;                    // True se il nuovo testo in chat deve comparire insieme all'audio.
        private bool disposed;
        private int activeMessageIndex = -1;           // Indice del messaggio attualmente in caricamento/riproduzione.
        private bool activeMessageLoading;             // True mentre Azure TTS sta generando l'audio del messaggio.

        // True mentre una nuova domanda vocale o la prima introduzione bloccano altre domande.
        internal bool BlocksQuestions { get; private set; }

        internal AnalysisVoiceChat(FossilAnalysisController scanner)
        {
            this.scanner = scanner;
            audioPlayer = new SpeechAudioPlayer(scanner.gameObject);
            FossilSpeechAudioCache.Clearing += OnCacheClearing;
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            FossilSpeechAudioCache.Clearing -= OnCacheClearing;
            Cancel();
        }

        // Chiamato quando la cache audio viene svuotata: ferma il riascolto prima che le clip vengano distrutte.
        private void OnCacheClearing()
        {
            if (state != ChatState.Idle && !BlocksQuestions)
                Cancel();
            else
                audioPlayer.StopSpeakerOnly();
        }

        // Avvia una nuova domanda vocale tenendo premuto A.
        internal void Begin(AISettings settings)
        {
            if (BlocksQuestions)
                return;

            Cancel();
            string groqKey = settings.GetGroqApiKey();
            if (string.IsNullOrWhiteSpace(groqKey))
            {
                Status("Serve la chiave Groq per trascrivere la domanda.");
                return;
            }

            if (!recorder.TryStart(msg => Status(msg)))
                return;

            state = ChatState.Recording;
            BlocksQuestions = true;
            Status("In ascolto… Rilascia A per inviare.", VoicePhase.Listening);
            turn = scanner.StartCoroutine(RunVoiceTurn(groqKey, settings.GetAzureSpeechKey()));
        }

        // Riproduce una risposta: con revealWithAudio=true il testo in chat compare insieme alla voce.
        internal void SpeakExchange(int exchangeIndex, string answer, AISettings settings, bool revealWithAudio = false)
        {
            if (BlocksQuestions || string.IsNullOrWhiteSpace(answer))
                return;

            if (!SettingsStore.VoiceSpeechEnabled)
            {
                if (revealWithAudio && scanner)
                    scanner.ShowDialogue();
                return;
            }

            Cancel();
            pendingReveal = revealWithAudio;
            BlocksQuestions = revealWithAudio;
            state = ChatState.Processing;
            turn = scanner.StartCoroutine(PlayExchangeAudio(exchangeIndex, answer, settings?.GetAzureSpeechKey()));
        }

        // Avvia o interrompe il riascolto audio di un messaggio specifico già presente in chat.
        internal void ToggleExchangeAudio(int exchangeIndex, string answer, AISettings settings)
        {
            if (BlocksQuestions || string.IsNullOrWhiteSpace(answer) || !SettingsStore.VoiceSpeechEnabled)
                return;

            if (state != ChatState.Idle && activeMessageIndex == exchangeIndex)
            {
                Cancel();
                return;
            }

            SpeakExchange(exchangeIndex, answer, settings);
        }

        // Comunica al registratore che il giocatore ha rilasciato il pulsante A.
        internal void End() => recorder.RequestStop();

        // Interrompe subito qualsiasi operazione vocale (microfono, Whisper, LLM o riproduzione audio).
        internal void Cancel()
        {
            if (turn == null)
            {
                audioPlayer.Stop();
                if (activeMessageIndex != -1 || activeMessageLoading)
                {
                    activeMessageIndex = -1;
                    activeMessageLoading = false;
                    NotifyPlaybackState();
                }
                state = ChatState.Idle;
                return;
            }

            if (scanner)
                scanner.StopCoroutine(turn);
            if (waitingForLlm && scanner)
                scanner.CancelPendingAnalysis();
            Complete(null);
        }

        // Flusso completo della domanda vocale: 1. Registra -> 2. Trascrivi -> 3. Chiedi -> 4. Riproduci.
        private IEnumerator RunVoiceTurn(string groqKey, string azureKey)
        {
            // 1. Registrazione audio dal microfono.
            byte[] wav = null;
            yield return recorder.CaptureWav(
                onLimitReached: () => Status("Limite di 20 secondi. Rilascia A per inviare.", VoicePhase.RecordingLimit),
                onEncoded: bytes => wav = bytes);

            if (wav == null)
            {
                Complete("Non ho sentito la domanda. Tieni premuto A mentre parli.");
                yield break;
            }

            // 2. Trascrizione WAV -> testo tramite Groq Whisper.
            state = ChatState.Processing;
            Status("Trascrivo la domanda…", VoicePhase.Processing);
            string transcript = null;
            string transcribeError = null;
            yield return TranscribeWav(wav, groqKey, t => transcript = t, err => transcribeError = err);

            if (transcribeError != null)
            {
                Complete(transcribeError);
                yield break;
            }
            if (string.IsNullOrEmpty(transcript))
            {
                Complete("Non ho capito la domanda. Riprova tenendo premuto A.");
                yield break;
            }

            // Mostra subito la domanda trascritta nella chat mentre la guida elabora la risposta.
            if (scanner && scanner.resultUI && scanner.resultUI.IsVisible)
            {
                scanner.resultUI.ShowPendingUserQuestion(transcript);
                pendingReveal = true;
            }

            // 3. Invio della domanda al modello LLM tramite il controller.
            Status("La guida sta preparando la risposta…", VoicePhase.Processing);
            string answer = null;
            bool succeeded = false;
            waitingForLlm = true;
            scanner.AskSpoken(transcript, (response, ok) =>
            {
                answer = response;
                succeeded = ok;
                waitingForLlm = false;
            });
            while (waitingForLlm)
                yield return null;

            if (!succeeded)
            {
                Complete(answer ?? "La guida non è riuscita a rispondere. Riprova.");
                yield break;
            }

            // 4. Sintesi vocale e riproduzione della risposta.
            int exchangeIndex = scanner.Dialogue != null ? scanner.Dialogue.Exchanges.Count - 1 : -1;
            yield return PlayExchangeAudio(exchangeIndex, answer, azureKey);
        }

        // Invia il WAV registrato a Groq Whisper e restituisce il testo trascritto (o un errore leggibile).
        private IEnumerator TranscribeWav(byte[] wav, string groqKey, Action<string> onTranscript, Action<string> onError)
        {
            transcribeRequest = FossilSpeechClient.Transcribe(wav, groqKey);
            yield return transcribeRequest.SendWebRequest();

            if (transcribeRequest.result != UnityWebRequest.Result.Success)
            {
                long code = transcribeRequest.responseCode;
                DisposeTranscribeRequest();
                onError(SpeechAudioPlayer.FormatHttpError("Trascrizione Groq", code));
                yield break;
            }

            string text = FossilSpeechClient.ReadTranscript(transcribeRequest.downloadHandler.text);
            DisposeTranscribeRequest();
            onTranscript(text);
        }

        // Riproduce la voce della risposta tramite SpeechAudioPlayer e sincronizza lo stato del pannello UI.
        private IEnumerator PlayExchangeAudio(int exchangeIndex, string answer, string azureKey)
        {
            if (!SettingsStore.VoiceSpeechEnabled)
            {
                Complete(null);
                yield break;
            }

            string playbackError = null;
            yield return audioPlayer.LoadAndPlay(
                answer,
                azureKey,
                isNewAnswer: pendingReveal,
                onSynthesizing: () =>
                {
                    if (!pendingReveal)
                    {
                        activeMessageIndex = exchangeIndex;
                        activeMessageLoading = true;
                        NotifyPlaybackState();
                    }
                    Status("Preparo la voce della guida…", VoicePhase.Processing);
                },
                onPlaybackStarting: () =>
                {
                    state = ChatState.Speaking;
                    BlocksQuestions = false;
                    RevealPendingDialogue();

                    activeMessageIndex = exchangeIndex;
                    activeMessageLoading = false;
                    NotifyPlaybackState();
                    Status("La guida sta parlando…", VoicePhase.Speaking);
                },
                onError: err => playbackError = err);

            Complete(playbackError);
        }

        private void DisposeTranscribeRequest()
        {
            if (transcribeRequest == null)
                return;
            if (!transcribeRequest.isDone)
                transcribeRequest.Abort();
            transcribeRequest.Dispose();
            transcribeRequest = null;
        }

        // Mostra finalmente il nuovo messaggio nella chat (usato sia all'avvio audio sia in caso di errore audio).
        private void RevealPendingDialogue()
        {
            if (!pendingReveal)
                return;
            pendingReveal = false;
            if (scanner)
                scanner.ShowDialogue();
        }

        // Chiude il turno e rilascia tutte le risorse; se l'audio fallisce mostra comunque il testo in chat.
        private void Complete(string message)
        {
            turn = null;
            state = ChatState.Idle;
            waitingForLlm = false;
            BlocksQuestions = false;
            activeMessageIndex = -1;
            activeMessageLoading = false;

            recorder.Cancel();
            DisposeTranscribeRequest();
            audioPlayer.Stop();

            RevealPendingDialogue();
            NotifyPlaybackState();
            Status(message);
        }

        // Aggiorna le icone play/caricamento/stop sul singolo messaggio della chat.
        private void NotifyPlaybackState()
        {
            if (scanner && scanner.resultUI && scanner.resultUI.IsVisible)
                scanner.resultUI.SetMessageAudioState(activeMessageIndex, activeMessageLoading, activeMessageIndex >= 0 && !activeMessageLoading);
        }

        // Aggiorna la barra di stato vocale sul pannello UI.
        private void Status(string message, VoicePhase phase = VoicePhase.Notice)
        {
            if (scanner && scanner.resultUI && scanner.resultUI.IsVisible)
                scanner.resultUI.SetVoiceStatus(phase, message, BlocksQuestions);
        }
    }
}
