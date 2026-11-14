using System;
using System.Text;

public sealed class GroqClient : ChatCompletionClient
{
    protected override AIProvider Provider => AIProvider.GroqFast;
    public override string Model => Settings?.GetModel(Provider) ?? "";
    protected override string ApiUrl => "https://api.groq.com/openai/v1/chat/completions";
    protected override string ProviderName => "Groq";

    protected override void AppendModelOptions(StringBuilder json, string model)
    {
        if (model.StartsWith("qwen/qwen3.8-", StringComparison.Ordinal))
            json.Append(",\"reasoning_effort\":\"none\",\"reasoning_format\":\"hidden\"");
    }
}
