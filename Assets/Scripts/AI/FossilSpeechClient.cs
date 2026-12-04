using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

internal static class FossilSpeechClient
{
    const string TranscriptionUrl = "https://api.groq.com/openai/v1/audio/transcriptions";
    const string SynthesisUrl = "https://francecentral.tts.speech.microsoft.com/cognitiveservices/v1";
    const string Voice = "it-IT-IsabellaNeural";
    const string SsmlNamespace = "http://www.w3.org/2001/10/synthesis";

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
        request.timeout = 20;
        return request;
    }

    internal static string ReadTranscript(string json)
    {
        try
        {
            var text = JObject.Parse(json)["text"];
            return text?.Type == JTokenType.String ? text.Value<string>().Trim() : "";
        }
        catch (JsonException) { return ""; }
    }

    internal static UnityWebRequest Synthesize(string answer, string key)
    {
        var ssml = new StringBuilder();
        using (var writer = XmlWriter.Create(ssml, new XmlWriterSettings { OmitXmlDeclaration = true }))
        {
            writer.WriteStartElement("speak", SsmlNamespace);
            writer.WriteAttributeString("version", "1.0");
            writer.WriteAttributeString("xml", "lang", null, "it-IT");
            writer.WriteStartElement("voice", SsmlNamespace);
            writer.WriteAttributeString("name", Voice);
            writer.WriteString(answer);
            writer.WriteEndElement();
            writer.WriteEndElement();
        }
        var request = new UnityWebRequest(SynthesisUrl, UnityWebRequest.kHttpVerbPOST,
            new DownloadHandlerAudioClip(SynthesisUrl, AudioType.WAV),
            new UploadHandlerRaw(Encoding.UTF8.GetBytes(ssml.ToString())));
        request.SetRequestHeader("Content-Type", "application/ssml+xml");
        request.SetRequestHeader("Ocp-Apim-Subscription-Key", key);
        request.SetRequestHeader("X-Microsoft-OutputFormat", "riff-24khz-16bit-mono-pcm");
        request.timeout = 20;
        return request;
    }

    internal static byte[] EncodeQuestion(AudioClip clip, int frames)
    {
        if (frames < clip.frequency / 4 || frames > clip.samples) return null;
        var samples = new float[frames * clip.channels];
        if (!clip.GetData(samples, 0)) return null;

        int dataSize = frames * sizeof(short);
        using var stream = new MemoryStream(44 + dataSize);
        using var writer = new BinaryWriter(stream);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataSize);
        writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(clip.frequency);
        writer.Write(clip.frequency * sizeof(short));
        writer.Write((short)sizeof(short));
        writer.Write((short)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataSize);

        float energy = 0;
        for (int i = 0; i < samples.Length; i += clip.channels)
        {
            float mono = 0;
            for (int channel = 0; channel < clip.channels; channel++) mono += samples[i + channel];
            mono = Mathf.Clamp(mono / clip.channels, -1, 1);
            energy += mono * mono;
            writer.Write((short)Mathf.RoundToInt(mono * short.MaxValue));
        }
        return energy / frames < .000001f ? null : stream.ToArray();
    }
}
