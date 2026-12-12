using System;
using System.Collections;
using FossilAR.AI;
using FossilAR.AI.Utilities;
using FossilAR.UI.Settings;
using FossilAR.UI.Shared;
using UnityEngine;
using UnityEngine.Networking;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace FossilAR.Analysis
{
    internal enum VoicePhase
    {
        Notice,
        Listening,
        RecordingLimit,
        Processing,
        Speaking
    }

    /// <summary>Registra le domande vocali e riproduce le risposte della guida.</summary>
    internal sealed class AnalysisVoiceChat : IDisposable
    {
        const int MaxSeconds = 20;
        const int SampleRate = 16000;
        readonly FossilAnalysisController scanner;
        Coroutine turn;
        UnityWebRequest request;
        AudioSource speaker;
        AudioClip recording;
        string microphone;
        bool released, analysisPending, pendingReveal, disposed;
        int activeMessageIndex = -1;
        bool activeMessageLoading;
#if UNITY_ANDROID && !UNITY_EDITOR
        bool permissionPending;
#endif

        internal bool BlocksQuestions { get; private set; }

        internal AnalysisVoiceChat(FossilAnalysisController scanner)
        {
            this.scanner = scanner;
            FossilSpeechAudioCache.Clearing += OnCacheClearing;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            FossilSpeechAudioCache.Clearing -= OnCacheClearing;
            Cancel();
        }

        void OnCacheClearing()
        {
            // Stacca la clip dal lettore prima che la cache la distrugga.
            if (turn != null && !BlocksQuestions)
            {
                Cancel();
            }
            else if (speaker)
            {
                speaker.Stop();
                speaker.clip = null;
            }
        }

        // Controlla chiave, permesso e microfono prima di registrare la domanda.
        internal void Begin(AISettings settings)
        {
            if (BlocksQuestions) return;
            Cancel();
            string groqKey = settings.GetGroqApiKey();
            if (string.IsNullOrWhiteSpace(groqKey))
            {
                Status("Serve la chiave Groq per trascrivere la domanda.");
                return;
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Microphone))
            {
                Status("Consenti l’accesso al microfono, poi tieni premuto A.");
                if (permissionPending) return;
                permissionPending = true;
                var callbacks = new PermissionCallbacks();
                callbacks.PermissionGranted += _ => { permissionPending = false; Status(null); };
                callbacks.PermissionDenied += _ =>
                {
                    permissionPending = false;
                    Status("Abilita il microfono per FossilRevive nelle impostazioni del visore.");
                };
                callbacks.PermissionRequestDismissed += _ =>
                {
                    permissionPending = false;
                    Status("Tieni premuto A per riprovare ad abilitare il microfono.");
                };
                Permission.RequestUserPermission(Permission.Microphone, callbacks);
                return;
            }
#endif
            string device = SettingsStore.ResolveMicrophone(out _);
            if (string.IsNullOrEmpty(device)) { Status("Microfono non disponibile."); return; }
            if (Microphone.IsRecording(device))
            {
                Status("Microfono già in uso. Termina la registrazione o il test e riprova.");
                return;
            }
            try
            {
                Microphone.GetDeviceCaps(device, out int minRate, out int maxRate);
                int rate = Mathf.Clamp(SampleRate, minRate, maxRate > 0 ? maxRate : int.MaxValue);
                // Il buffer è più lungo del limite per conservare gli ultimi campioni.
                recording = Microphone.Start(device, false, MaxSeconds + 2, rate);
            }
            catch (Exception)
            {
                Complete("Impossibile avviare il microfono.");
                return;
            }
            if (!recording) { Complete("Impossibile avviare il microfono."); return; }

            microphone = device;
            released = false;
            BlocksQuestions = true;
            MuseumUIAudio.PlayMicStart();
            Status("In ascolto… Rilascia A per inviare.", VoicePhase.Listening);
            turn = scanner.StartCoroutine(RunTurn(groqKey, settings.GetAzureSpeechKey()));
        }

        // Una nuova risposta aspetta l'audio prima di comparire. Un riascolto usa il testo già visibile.
        internal void SpeakExchange(int exchangeIndex, string answer, AISettings settings, bool revealWithAudio = false)
        {
            if (BlocksQuestions || string.IsNullOrWhiteSpace(answer)) return;
            if (!SettingsStore.VoiceSpeechEnabled)
            {
                if (revealWithAudio && scanner && scanner.resultUI && scanner.resultUI.IsVisible)
                    scanner.resultUI.RestoreDialogue();
                return;
            }

            Cancel();
            pendingReveal = revealWithAudio;
            BlocksQuestions = revealWithAudio;
            string azureKey = settings?.GetAzureSpeechKey();
            turn = scanner.StartCoroutine(RunMessagePlayback(exchangeIndex, answer, azureKey));
        }

        internal void ToggleExchangeAudio(int exchangeIndex, string answer, AISettings settings)
        {
            if (BlocksQuestions || string.IsNullOrWhiteSpace(answer)) return;
            if (!SettingsStore.VoiceSpeechEnabled) return;

            if (turn != null && activeMessageIndex == exchangeIndex)
            {
                Cancel();
                return;
            }

            SpeakExchange(exchangeIndex, answer, settings);
        }

        internal void End() => released = true;

        // Interrompe la registrazione o l'ascolto e annulla anche la richiesta a Groq, se è ancora in corso.
        internal void Cancel()
        {
            if (turn == null)
            {
                if (speaker) { speaker.Stop(); speaker.clip = null; }
                if (activeMessageIndex != -1 || activeMessageLoading)
                {
                    activeMessageIndex = -1;
                    activeMessageLoading = false;
                    NotifyPlaybackState();
                }
                return;
            }
            if (scanner) scanner.StopCoroutine(turn);
            if (analysisPending && scanner) scanner.CancelPendingAnalysis();
            Complete(null);
        }

        // Al rilascio del comando invia la registrazione a Groq per trascriverla.
        // Usa la trascrizione come domanda sul reperto e passa la risposta alla riproduzione.
        IEnumerator RunTurn(string groqKey, string azureKey)
        {
            float started = Time.realtimeSinceStartup;
            int limit = MaxSeconds * recording.frequency;
            int frames = 0;
            while (!released && frames < limit && Time.realtimeSinceStartup - started < MaxSeconds)
            {
                frames = Mathf.Max(frames, Microphone.GetPosition(microphone));
                if (frames == 0 && Time.realtimeSinceStartup - started > 2) break;
                yield return null;
            }
            frames = Mathf.Min(limit, Mathf.Max(frames, Microphone.GetPosition(microphone)));
            bool reachedLimit = frames >= limit || Time.realtimeSinceStartup - started >= MaxSeconds;
            StopMicrophone();
            if (reachedLimit && !released)
            {
                Status("Limite di 20 secondi. Rilascia A per inviare.", VoicePhase.RecordingLimit);
                while (!released) yield return null;
            }
            MuseumUIAudio.PlayMicStop();
            var wav = WavEncoder.Encode(recording, frames);
            DestroyClip(ref recording);
            if (wav == null)
            {
                Complete("Non ho sentito la domanda. Tieni premuto A mentre parli.");
                yield break;
            }

            Status("Trascrivo la domanda…", VoicePhase.Processing);
            request = FossilSpeechClient.Transcribe(wav, groqKey);
            yield return request.SendWebRequest();
            string transcript = request.result == UnityWebRequest.Result.Success
                ? FossilSpeechClient.ReadTranscript(request.downloadHandler.text) : null;
            if (transcript == null)
            {
                Complete(RequestError("Trascrizione Groq", request.responseCode));
                yield break;
            }
            DisposeRequest();
            if (transcript.Length == 0)
            {
                Complete("Non ho capito la domanda. Riprova tenendo premuto A.");
                yield break;
            }

            // Mostra subito la domanda trascritta mentre la guida prepara la risposta.
            if (scanner && scanner.resultUI && scanner.resultUI.IsVisible)
            {
                scanner.resultUI.ShowPendingUserQuestion(transcript);
                pendingReveal = true;
            }

            Status("La guida sta preparando la risposta…", VoicePhase.Processing);
            string answer = null;
            bool succeeded = false;
            analysisPending = true;
            scanner.AskSpoken(transcript, (response, success) =>
            {
                answer = response;
                succeeded = success;
                analysisPending = false;
            });
            while (analysisPending) yield return null;
            if (!succeeded) { Complete(answer ?? "La guida non è riuscita a rispondere. Riprova."); yield break; }

            int exchangeIndex = scanner.Dialogue != null ? scanner.Dialogue.Exchanges.Count - 1 : -1;
            yield return PlayAnswer(exchangeIndex, answer, azureKey);
        }

        IEnumerator RunMessagePlayback(int exchangeIndex, string answer, string azureKey)
        {
            yield return PlayAnswer(exchangeIndex, answer, azureKey);
        }

        // Recupera l'audio già pronto oppure lo chiede ad Azure.
        // Il pannello resta in attesa fino al momento in cui partono insieme testo e voce.
        IEnumerator PlayAnswer(int exchangeIndex, string answer, string azureKey)
        {
            if (!SettingsStore.VoiceSpeechEnabled)
            {
                Complete(null);
                yield break;
            }

            if (!FossilSpeechAudioCache.TryGet(answer, out var clip))
            {
                if (string.IsNullOrWhiteSpace(azureKey))
                {
                    Complete(pendingReveal
                        ? "Risposta in chat. Per ascoltarla, configura la chiave Azure Speech."
                        : "Per ascoltare la voce, configura la chiave Azure Speech.");
                    yield break;
                }

                if (!pendingReveal)
                {
                    activeMessageIndex = exchangeIndex;
                    activeMessageLoading = true;
                    NotifyPlaybackState();
                }
                Status("Preparo la voce della guida…", VoicePhase.Processing);

                try { request = FossilSpeechClient.Synthesize(answer, azureKey); }
                catch (ArgumentException)
                {
                    Complete("Impossibile leggere questa risposta. Puoi trovarla nella chat.");
                    yield break;
                }

                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Complete(RequestError("Sintesi vocale Azure", request.responseCode));
                    yield break;
                }

                clip = DownloadHandlerAudioClip.GetContent(request);
                DisposeRequest();
                if (!clip)
                {
                    Complete("Audio non disponibile. La risposta è nella chat.");
                    yield break;
                }

                FossilSpeechAudioCache.Store(answer, clip);
            }

            if (!speaker)
            {
                speaker = scanner.gameObject.AddComponent<AudioSource>();
                speaker.playOnAwake = false;
                speaker.spatialBlend = 0;
            }

            BlocksQuestions = false;
            RevealPendingDialogue();

            activeMessageIndex = exchangeIndex;
            activeMessageLoading = false;
            NotifyPlaybackState();

            speaker.clip = clip;
            speaker.Play();
            Status("La guida sta parlando…", VoicePhase.Speaking);
            while (speaker && speaker.isPlaying) yield return null;
            Complete(null);
        }

        static string RequestError(string service, long code) => code switch
        {
            401 or 403 => service + " · verifica la chiave del servizio.",
            429 => service + " · limite raggiunto. Riprova tra poco.",
            _ => service + " · servizio non disponibile. Riprova."
        };

        void StopMicrophone()
        {
            if (microphone == null) return;
            Microphone.End(microphone);
            microphone = null;
        }

        void DisposeRequest()
        {
            if (request == null) return;
            if (!request.isDone) request.Abort();
            request.Dispose();
            request = null;
        }

        static void DestroyClip(ref AudioClip clip)
        {
            if (clip) UnityEngine.Object.Destroy(clip);
            clip = null;
        }

        void RevealPendingDialogue()
        {
            if (!pendingReveal) return;
            pendingReveal = false;
            if (scanner && scanner.resultUI && scanner.resultUI.IsVisible)
                scanner.resultUI.RestoreDialogue();
        }

        // Chiude il turno e libera le risorse. Se l'audio manca o fallisce, mostra comunque il testo disponibile.
        void Complete(string message)
        {
            turn = null;
            analysisPending = false;
            BlocksQuestions = false;
            activeMessageIndex = -1;
            activeMessageLoading = false;
            StopMicrophone();
            DisposeRequest();
            if (speaker) { speaker.Stop(); speaker.clip = null; }
            DestroyClip(ref recording);
            RevealPendingDialogue();
            NotifyPlaybackState();
            Status(message);
        }

        void NotifyPlaybackState()
        {
            if (scanner && scanner.resultUI && scanner.resultUI.IsVisible)
                scanner.resultUI.SetMessageAudioState(activeMessageIndex, activeMessageLoading, activeMessageIndex >= 0 && !activeMessageLoading);
        }

        // La fase guida la grafica. Il blocco dei comandi distingue una nuova risposta dal riascolto.
        void Status(string message, VoicePhase phase = VoicePhase.Notice)
        {
            if (scanner && scanner.resultUI && scanner.resultUI.IsVisible)
                scanner.resultUI.SetVoiceStatus(phase, message, BlocksQuestions);
        }
    }
}
