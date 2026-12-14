using System;
using System.Collections;
using FossilAR.AI;
using UnityEngine;
using UnityEngine.Networking;

namespace FossilAR.Analysis
{
    /// <summary>
    /// Sintetizza e riproduce la voce della guida IA: cerca prima la clip in FossilSpeechAudioCache,
    /// altrimenti la richiede ad Azure Speech (TTS) e la riproduce su un AudioSource 2D.
    /// </summary>
    internal sealed class SpeechAudioPlayer
    {
        private readonly GameObject speakerHost;  // GameObject su cui creare l'AudioSource 2D per la voce.
        private AudioSource speaker;              // AudioSource riutilizzato per tutte le risposte vocali.
        private UnityWebRequest ttsRequest;       // Richiesta HTTP attiva verso Azure Speech.

        internal SpeechAudioPlayer(GameObject speakerHost)
        {
            this.speakerHost = speakerHost;
        }

        // Recupera l'audio (dalla cache o da Azure TTS) e attende fino al termine della riproduzione.
        internal IEnumerator LoadAndPlay(
            string answer,
            string azureKey,
            bool isNewAnswer,
            Action onSynthesizing,
            Action onPlaybackStarting,
            Action<string> onError)
        {
            if (!FossilSpeechAudioCache.TryGet(answer, out var clip))
            {
                if (string.IsNullOrWhiteSpace(azureKey))
                {
                    onError?.Invoke(isNewAnswer
                        ? "Risposta in chat. Per ascoltarla, configura la chiave Azure Speech."
                        : "Per ascoltare la voce, configura la chiave Azure Speech.");
                    yield break;
                }

                onSynthesizing?.Invoke();

                try
                {
                    ttsRequest = FossilSpeechClient.Synthesize(answer, azureKey);
                }
                catch (ArgumentException)
                {
                    onError?.Invoke("Impossibile leggere questa risposta. Puoi trovarla nella chat.");
                    yield break;
                }

                yield return ttsRequest.SendWebRequest();
                if (ttsRequest.result != UnityWebRequest.Result.Success)
                {
                    long code = ttsRequest.responseCode;
                    DisposeRequest();
                    onError?.Invoke(FormatHttpError("Sintesi vocale Azure", code));
                    yield break;
                }

                clip = DownloadHandlerAudioClip.GetContent(ttsRequest);
                DisposeRequest();
                if (!clip)
                {
                    onError?.Invoke("Audio non disponibile. La risposta è nella chat.");
                    yield break;
                }

                FossilSpeechAudioCache.Store(answer, clip);
            }

            EnsureSpeaker();
            onPlaybackStarting?.Invoke();

            speaker.clip = clip;
            speaker.Play();
            while (speaker && speaker.isPlaying)
                yield return null;
        }

        // Interrompe sia un'eventuale richiesta TTS in corso sia l'audio in riproduzione.
        internal void Stop()
        {
            DisposeRequest();
            StopSpeakerOnly();
        }

        // Ferma solo l'AudioSource e stacca la clip (usato prima di svuotare la cache audio).
        internal void StopSpeakerOnly()
        {
            if (!speaker)
                return;
            speaker.Stop();
            speaker.clip = null;
        }

        // Crea l'AudioSource 2D la prima volta che serve riprodurre una risposta.
        private void EnsureSpeaker()
        {
            if (speaker || !speakerHost)
                return;

            speaker = speakerHost.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.spatialBlend = 0f;
        }

        private void DisposeRequest()
        {
            if (ttsRequest == null)
                return;
            if (!ttsRequest.isDone)
                ttsRequest.Abort();
            ttsRequest.Dispose();
            ttsRequest = null;
        }

        // Traduce i codici HTTP di errore più comuni (Whisper / Azure) in messaggi brevi per il giocatore.
        internal static string FormatHttpError(string service, long code) => code switch
        {
            401 or 403 => service + " · verifica la chiave del servizio.",
            429 => service + " · limite raggiunto. Riprova tra poco.",
            _ => service + " · servizio non disponibile. Riprova."
        };
    }
}
