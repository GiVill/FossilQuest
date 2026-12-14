using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace FossilAR.AI.Utilities
{
    /// <summary>
    /// Serializzazione e deserializzazione JSON per l'API Chat Completions di Groq.
    /// </summary>
    internal static class GroqJson
    {
        // Limite massimo di token generati per mantenere le risposte brevi e rapide da sintetizzare.
        const int MaxTokens = 512;

        // Scrive il modello, i messaggi e le opzioni da inviare nella richiesta.
        internal static byte[] BuildPayload(string model, List<LLMMessage> messages)
        {
            var chat = new JArray();
            foreach (var message in messages)
                chat.Add(new JObject
                {
                    ["role"] = message.Role ?? "",
                    ["content"] = message.Content ?? ""
                });

            var payload = new JObject
            {
                ["model"] = model,
                ["messages"] = chat,
                ["stream"] = false,
                ["temperature"] = 0.6,
                ["max_completion_tokens"] = MaxTokens
            };

            // Per Qwen 3.8 disabilita il ragionamento esplicito così restituisce subito la risposta in italiano.
            if (model.StartsWith("qwen/qwen3.8-", StringComparison.Ordinal))
            {
                payload["temperature"] = 0.7;
                payload["top_p"] = 0.8;
                payload["reasoning_effort"] = "none";
                payload["reasoning_format"] = "hidden";
            }

            return Encoding.UTF8.GetBytes(payload.ToString(Formatting.None));
        }

        // Un corpo vuoto o non leggibile viene gestito dal client come errore di risposta.
        internal static JObject Parse(string json)
        {
            if (string.IsNullOrEmpty(json))
                return null;

            try
            {
                return JObject.Parse(json);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        // Estrae il testo della prima risposta e i token usati. Il valore -1 indica un conteggio assente.
        internal static string ReadAnswer(JObject response, out int inputTokens, out int outputTokens)
        {
            inputTokens = outputTokens = -1;
            if (response == null || (response["error"] is JToken error && error.Type != JTokenType.Null))
                return "";

            if (response["usage"] is JObject usage)
            {
                if (usage["prompt_tokens"]?.Type == JTokenType.Integer)
                    inputTokens = usage["prompt_tokens"].Value<int>();
                if (usage["completion_tokens"]?.Type == JTokenType.Integer)
                    outputTokens = usage["completion_tokens"].Value<int>();
            }

            if (response["choices"] is JArray choices && choices.Count > 0 &&
                choices[0] is JObject choice && choice["message"] is JObject message &&
                message["content"]?.Type == JTokenType.String)
                return message["content"].Value<string>()?.Trim();

            return "";
        }

        // Legge l'eventuale dettaglio tecnico che Groq restituisce insieme al codice HTTP.
        internal static string ReadErrorDetail(JObject response)
        {
            if (response?["error"] is not JObject error || error["message"]?.Type != JTokenType.String)
                return "";

            return error["message"].Value<string>() ?? "";
        }
    }
}
