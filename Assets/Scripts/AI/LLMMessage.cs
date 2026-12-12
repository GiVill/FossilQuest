namespace FossilAR.AI
{
    // Una riga della conversazione. Il ruolo distingue le istruzioni, la domanda e la risposta.
    public sealed class LLMMessage
    {
        public string Role { get; }
        public string Content { get; }

        public LLMMessage(string role, string content)
        {
            Role = role;
            Content = content;
        }
    }
}
