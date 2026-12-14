namespace FossilAR.AI
{
    /// <summary>
    /// Singolo messaggio della chat inviato a Groq (ruolo: "system", "user" o "assistant" + contenuto).
    /// </summary>
    public sealed class LLMMessage
    {
        public string Role { get; }     // Ruolo nel protocollo OpenAI/Groq ("system", "user", "assistant").
        public string Content { get; }  // Testo del messaggio.

        public LLMMessage(string role, string content)
        {
            Role = role;
            Content = content;
        }
    }
}
