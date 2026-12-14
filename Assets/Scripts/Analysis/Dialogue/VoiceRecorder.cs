using System;
using System.Collections;
using FossilAR.AI.Utilities;
using FossilAR.UI.Settings;
using FossilAR.UI.Shared;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace FossilAR.Analysis
{
    /// <summary>
    /// Gestisce la cattura audio dal microfono per le domande vocali:
    /// verifica il permesso Android, avvia la registrazione con limite di 20 secondi
    /// e codifica il risultato in un buffer WAV pronto per Groq Whisper.
    /// </summary>
    internal sealed class VoiceRecorder
    {
        private const int MaxSeconds = 20;      // Durata massima di una domanda vocale.
        private const int SampleRate = 16000;   // Frequenza ottimale richiesta da Whisper (16 kHz).

        private AudioClip recording;            // Buffer audio temporaneo registrato dal microfono.
        private string microphone;              // Nome del dispositivo microfono attualmente attivo.
        private bool stopRequested;             // Impostato a true quando il giocatore rilascia il pulsante A.
#if UNITY_ANDROID && !UNITY_EDITOR
        private bool permissionPending;         // Evita di aprire più popup di permesso contemporaneamente su Quest.
#endif

        // Verifica permesso e disponibilità del microfono, poi avvia la registrazione.
        internal bool TryStart(Action<string> onStatus)
        {
            Cancel();

#if UNITY_ANDROID && !UNITY_EDITOR
            if (!EnsureAndroidPermission(onStatus))
                return false;
#endif

            string device = SettingsStore.ResolveMicrophone(out _);
            if (string.IsNullOrEmpty(device))
            {
                onStatus?.Invoke("Microfono non disponibile.");
                return false;
            }
            if (Microphone.IsRecording(device))
            {
                onStatus?.Invoke("Microfono già in uso. Termina la registrazione o il test e riprova.");
                return false;
            }

            try
            {
                Microphone.GetDeviceCaps(device, out int minRate, out int maxRate);
                int rate = Mathf.Clamp(SampleRate, minRate, maxRate > 0 ? maxRate : int.MaxValue);
                // Buffer leggermente più lungo di 20s per non perdere gli ultimi campioni.
                recording = Microphone.Start(device, false, MaxSeconds + 2, rate);
            }
            catch (Exception)
            {
                onStatus?.Invoke("Impossibile avviare il microfono.");
                return false;
            }

            if (!recording)
            {
                onStatus?.Invoke("Impossibile avviare il microfono.");
                return false;
            }

            microphone = device;
            stopRequested = false;
            MuseumUIAudio.PlayMicStart();
            return true;
        }

        // Richiede la chiusura della registrazione (chiamato al rilascio del pulsante A).
        internal void RequestStop() => stopRequested = true;

        // Attende il rilascio del pulsante (o il limite di 20 secondi), ferma il microfono e restituisce il WAV.
        internal IEnumerator CaptureWav(Action onLimitReached, Action<byte[]> onEncoded)
        {
            float started = Time.realtimeSinceStartup;
            int limit = MaxSeconds * recording.frequency;
            int frames = 0;

            while (!stopRequested && frames < limit && Time.realtimeSinceStartup - started < MaxSeconds)
            {
                frames = Mathf.Max(frames, Microphone.GetPosition(microphone));
                if (frames == 0 && Time.realtimeSinceStartup - started > 2f)
                    break;
                yield return null;
            }

            frames = Mathf.Min(limit, Mathf.Max(frames, Microphone.GetPosition(microphone)));
            bool reachedLimit = frames >= limit || Time.realtimeSinceStartup - started >= MaxSeconds;
            StopMicrophone();

            if (reachedLimit && !stopRequested)
            {
                onLimitReached?.Invoke();
                while (!stopRequested)
                    yield return null;
            }

            MuseumUIAudio.PlayMicStop();
            byte[] wav = WavEncoder.Encode(recording, frames);
            DestroyRecording();
            onEncoded(wav);
        }

        // Interrompe subito il microfono e libera l'AudioClip temporaneo.
        internal void Cancel()
        {
            StopMicrophone();
            DestroyRecording();
            stopRequested = false;
        }

        private void StopMicrophone()
        {
            if (microphone == null)
                return;
            Microphone.End(microphone);
            microphone = null;
        }

        private void DestroyRecording()
        {
            if (recording)
                UnityEngine.Object.Destroy(recording);
            recording = null;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        // Su Meta Quest (Android) verifica il permesso microfono e, se manca, apre la richiesta di sistema.
        private bool EnsureAndroidPermission(Action<string> onStatus)
        {
            if (Permission.HasUserAuthorizedPermission(Permission.Microphone))
                return true;

            onStatus?.Invoke("Consenti l’accesso al microfono, poi tieni premuto A.");
            if (permissionPending)
                return false;

            permissionPending = true;
            var callbacks = new PermissionCallbacks();
            callbacks.PermissionGranted += _ => { permissionPending = false; onStatus?.Invoke(null); };
            callbacks.PermissionDenied += _ =>
            {
                permissionPending = false;
                onStatus?.Invoke("Abilita il microfono per FossilRevive nelle impostazioni del visore.");
            };
            callbacks.PermissionRequestDismissed += _ =>
            {
                permissionPending = false;
                onStatus?.Invoke("Tieni premuto A per riprovare ad abilitare il microfono.");
            };
            Permission.RequestUserPermission(Permission.Microphone, callbacks);
            return false;
        }
#endif
    }
}
