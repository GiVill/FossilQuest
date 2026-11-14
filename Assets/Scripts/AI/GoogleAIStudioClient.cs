using System;
using System.Text;
using UnityEngine;

public sealed class GoogleAIStudioClient : ChatCompletionClient
{
    public enum ThinkingMode { Minimal, High }
    protected override AIProvider Provider => AIProvider.GoogleAIStudio;
    public override string Model => Settings?.GetModel(Provider) ?? "";
    protected override string ApiUrl => "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions";
    protected override string ProviderName => "Google AI Studio";
    protected override int MaxTokens => Math.Max(64, Settings.maxOutputTokens);

    // Preserve saved component references while converting OpenRouter model IDs.
    public static string NormalizeModel(string value)
    {
        string id = value?.Trim() ?? "";
        if (id.StartsWith("google/", StringComparison.Ordinal)) id = id.Substring(7);
        if (id.EndsWith(":free", StringComparison.Ordinal)) id = id.Substring(0, id.Length - 5);
        return id;
    }
    protected override void AppendModelOptions(StringBuilder json, string model)
    {
        if (!model.StartsWith("gemma-4-", StringComparison.Ordinal) &&
            !model.StartsWith("gemini-3.1-flash-lite", StringComparison.Ordinal) &&
            !model.StartsWith("gemini-3-flash", StringComparison.Ordinal)) return;
        json.Append(",\"extra_body\":{\"google\":{\"thinking_config\":{\"thinking_level\":\"");
        json.Append(Settings.thinkingMode == ThinkingMode.High ? "high" : "minimal");
        json.Append("\",\"include_thoughts\":false}}}");
    }
}
