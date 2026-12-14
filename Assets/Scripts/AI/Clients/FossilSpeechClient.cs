using System.Collections.Generic;
using System.Text;
using System.Xml;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace FossilAR.AI
{
    /// <summary>
    /// Client HTTP per la parte vocale: invia l'audio registrato a Groq Whisper (Speech-to-Text)
    /// e richiede ad Azure Speech la sintesi vocale in formato WAV (Text-to-Speech via SSML).
    /// </summary>
    internal static class FossilSpeechClient
    {
        // Endpoint dei servizi vocali: Groq Whisper per STT e Azure Speech (France Central) per TTS.
        private const string TranscriptionUrl = "https://api.groq.com/openai/v1/audio/transcriptions";
        private const string SynthesisUrl = "https://francecentral.tts.speech.microsoft.com/cognitiveservices/v1";
        private const string Voice = "it-IT-IsabellaNeural";
        private const string SsmlNamespace = "http://www.w3.org/2001/10/synthesis";
        private const int RequestTimeoutSeconds = 20;

        // Invia il WAV registrato a Groq Whisper e chiede una trascrizione in italiano.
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

        // Estrae il testo trascritto dal JSON restituito da Whisper.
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

        // Richiede ad Azure Speech la sintesi vocale della risposta in italiano come AudioClip WAV.
        internal static UnityWebRequest Synthesize(string answer, string key)
        {
            byte[] markup = Encoding.UTF8.GetBytes(BuildSsml(answer, Voice));
            var request = new UnityWebRequest(SynthesisUrl, UnityWebRequest.kHttpVerbPOST,
                new DownloadHandlerAudioClip(SynthesisUrl, AudioType.WAV),
                new UploadHandlerRaw(markup));
            request.SetRequestHeader("Content-Type", "application/ssml+xml");
            request.SetRequestHeader("Ocp-Apim-Subscription-Key", key);
            request.SetRequestHeader("X-Microsoft-OutputFormat", "riff-24khz-16bit-mono-pcm");
            request.timeout = RequestTimeoutSeconds;
            return request;
        }

        // Incapsula il testo in un documento SSML valido (XmlWriter fa automaticamente l'escape dei caratteri speciali).
        private static string BuildSsml(string text, string voice)
        {
            var ssml = new StringBuilder();
            using (var writer = XmlWriter.Create(ssml, new XmlWriterSettings { OmitXmlDeclaration = true }))
            {
                writer.WriteStartElement("speak", SsmlNamespace);
                writer.WriteAttributeString("version", "1.0");
                writer.WriteAttributeString("xml", "lang", null, "it-IT");
                writer.WriteStartElement("voice", SsmlNamespace);
                writer.WriteAttributeString("name", voice);
                writer.WriteString(text);
                writer.WriteEndElement();
                writer.WriteEndElement();
            }
            return ssml.ToString();
        }
    }
}
