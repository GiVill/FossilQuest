using System;

// Same text-only message type as The Guest.
[Serializable]
public class OllamaMessage
{
    public string role;
    public string content;

    public OllamaMessage(string _role, string _content)
    {
        role = _role;
        content = _content;
    }
}
