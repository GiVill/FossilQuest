using System.Collections.Generic;
using System.Text;
using FossilAR.AI.Utilities;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace FossilAR.AI
{
    internal static class FossilSpeechClient
    {
        const string TranscriptionUrl = "https://api.groq.com/openai/v1/audio/transcriptions";
        const string SynthesisUrl = "https://francecentral.tts.speech.microsoft.com/cognitiveservices/v1";
        const string Voice = "it-IT-IsabellaNeural";
        const int RequestTimeoutSeconds = 20;

        // Invia il WAV registrato a Groq e chiede una trascrizione in italiano.
        internal static UnityWebRequest Transcribe(byte[] wav, string key)
        {
            var form = new List<IMultipartFormSection>
            {
                new MultipartFormFileSection("file", wav, "domanda.wav", "audio/wav"),
                new MultipartFormDataSection("model", "whisper-large-v3-turbo"),
                new MultipartFormDataSection("language", "it"),
                new MultipartFormDataSection("response_format", "json")
            };
            var request = UnityWebRequest.Post(TranscriptionUrl, form);
            request.SetRequestHeader("Authorization", "Bearer " + key);
            request.timeout = RequestTimeoutSeconds;
            return request;
        }

        // Estrae il testo trascritto che lo scanner userà come domanda.
        internal static string ReadTranscript(string json)
        {
            try
            {
                var text = JObject.Parse(json)["text"];
                return text?.Type == JTokenType.String ? text.Value<string>().Trim() : "";
            }
            catch (JsonException)
            {
                return "";
            }
        }

        // Chiede ad Azure di leggere la risposta con la voce impostata e di restituire un WAV.
        internal static UnityWebRequest Synthesize(string answer, string key)
        {
            byte[] markup = Encoding.UTF8.GetBytes(SpeechMarkup.Build(answer, Voice));
            var request = new UnityWebRequest(SynthesisUrl, UnityWebRequest.kHttpVerbPOST,
                new DownloadHandlerAudioClip(SynthesisUrl, AudioType.WAV),
                new UploadHandlerRaw(markup));
            request.SetRequestHeader("Content-Type", "application/ssml+xml");
            request.SetRequestHeader("Ocp-Apim-Subscription-Key", key);
            request.SetRequestHeader("X-Microsoft-OutputFormat", "riff-24khz-16bit-mono-pcm");
            request.timeout = RequestTimeoutSeconds;
            return request;
        }
    }
}
