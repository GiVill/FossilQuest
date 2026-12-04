using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

/// <summary>One push-to-talk turn for the currently open analysis panel.</summary>
internal sealed class FossilVoiceConversation
{
    const int MaxSeconds = 20;
    const int SampleRate = 16000;
    readonly FossilModelScanner scanner;
    Coroutine turn;
    UnityWebRequest request;
    AudioSource speaker;
    AudioClip recording, speech;
    string microphone;
    bool released, analysisPending;
#if UNITY_ANDROID && !UNITY_EDITOR
    bool permissionPending;
#endif

    internal bool BlocksQuestions { get; private set; }

    internal FossilVoiceConversation(FossilModelScanner scanner) => this.scanner = scanner;

    internal void Begin(AISettings settings)
    {
        if (BlocksQuestions) return;
        Cancel();
        string groqKey = settings.GetApiKey(AIProvider.GroqFast);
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
        microphone = FossilAR.UI.Settings.MuseumSettingsStore.ResolveMicrophone(out var devices);
        if (devices.Length == 0 || string.IsNullOrEmpty(microphone)) { Status("Microfono non disponibile."); return; }
        try
        {
            Microphone.GetDeviceCaps(microphone, out int minRate, out int maxRate);
            int rate = Mathf.Clamp(SampleRate, minRate, maxRate > 0 ? maxRate : int.MaxValue);
            // Leave room beyond the recording limit so the buffer cannot wrap at the cap.
            recording = Microphone.Start(microphone, false, MaxSeconds + 2, rate);
        }
        catch (Exception)
        {
            Complete("Impossibile avviare il microfono.");
            return;
        }
        if (!recording) { Complete("Impossibile avviare il microfono."); return; }

        released = false;
        BlocksQuestions = true;
        FossilAR.UI.MuseumUIAudio.PlayMicStart();
        Status("In ascolto… Rilascia A per inviare.");
        turn = scanner.StartCoroutine(RunTurn(groqKey, settings.GetAzureSpeechKey()));
    }

    internal void End() => released = true;

    internal void Cancel()
    {
        if (turn == null) return;
        scanner.StopCoroutine(turn);
        if (analysisPending) scanner.CancelPendingAnalysis();
        Complete(null);
    }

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
            Status("Limite di 20 secondi. Rilascia A per inviare.");
            while (!released) yield return null;
        }
        FossilAR.UI.MuseumUIAudio.PlayMicStop();
        var wav = FossilSpeechClient.EncodeQuestion(recording, frames);
        DestroyClip(ref recording);
        if (wav == null)
        {
            Complete("Non ho sentito la domanda. Tieni premuto A mentre parli.");
            yield break;
        }

        Status("Trascrivo la domanda…");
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

        Status("Gemma sta preparando la risposta…");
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
        if (!succeeded) { Complete(answer ?? "Gemma non è riuscita a rispondere. Riprova."); yield break; }

        BlocksQuestions = false;
        scanner.resultUI.RestoreDialogue();
        if (!FossilAR.UI.Settings.MuseumSettingsStore.VoiceSpeechEnabled)
        {
            Complete("Risposta in chat (voce guida disattivata nelle impostazioni).");
            yield break;
        }
        if (string.IsNullOrWhiteSpace(azureKey))
        {
            Complete("Risposta in chat. Per ascoltarla, configura la chiave Azure Speech.");
            yield break;
        }

        Status("Preparo la voce di Gemma…");
        try { request = FossilSpeechClient.Synthesize(answer, azureKey); }
        catch (ArgumentException)
        {
            Complete("Impossibile leggere questa risposta. Puoi trovarla nella chat.");
            yield break;
        }
        yield return request.SendWebRequest();
        if (request.result != UnityWebRequest.Result.Success)
        {
            Complete(RequestError("Voce di Gemma", request.responseCode));
            yield break;
        }
        speech = DownloadHandlerAudioClip.GetContent(request);
        DisposeRequest();
        if (!speech) { Complete("Audio non disponibile. La risposta è nella chat."); yield break; }

        if (!speaker)
        {
            speaker = scanner.gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.spatialBlend = 0;
        }
        speaker.clip = speech;
        speaker.Play();
        Status("Gemma sta parlando…");
        while (speaker.isPlaying) yield return null;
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

    void Complete(string message)
    {
        turn = null;
        analysisPending = false;
        BlocksQuestions = false;
        StopMicrophone();
        DisposeRequest();
        if (speaker) { speaker.Stop(); speaker.clip = null; }
        DestroyClip(ref recording);
        DestroyClip(ref speech);
        Status(message);
    }

    void Status(string message)
    {
        if (scanner && scanner.resultUI && scanner.resultUI.IsVisible)
            scanner.resultUI.SetVoiceStatus(message, BlocksQuestions);
    }
}
