using System.Collections.Generic;
using FossilAR.AI;

namespace FossilAR.Analysis
{
    // Ogni reperto conserva la propria conversazione in memoria fino alla fine della visita.
    public sealed class FossilDialogueHistory
    {
        public sealed class Exchange
        {
            public string Question { get; }
            public string Answer { get; }

            internal Exchange(string question, string answer)
            {
                Question = question;
                Answer = answer;
            }
        }

        readonly List<Exchange> exchanges = new List<Exchange>();
        readonly IReadOnlyList<Exchange> readOnlyExchanges;
        public IReadOnlyList<Exchange> Exchanges => readOnlyExchanges;
        public bool HasIntroduction => exchanges.Count > 0;
        internal const string IntroductionPrompt =
            "Che cos'è questo ritrovamento? Che cosa ci racconta la sua forma?";

        public FossilDialogueHistory()
        {
            readOnlyExchanges = exchanges.AsReadOnly();
        }

        // Registra la prima spiegazione, dopo la quale diventano disponibili le domande vocali.
        internal bool TryCompleteIntroduction(string answer)
        {
            if (HasIntroduction || string.IsNullOrWhiteSpace(answer)) return false;
            exchanges.Add(new Exchange(IntroductionPrompt, answer));
            return true;
        }

        // Aggiunge allo storico una domanda trascritta solo quando ha ricevuto una risposta.
        internal bool TryCompleteSpoken(string question, string answer)
        {
            if (!HasIntroduction || string.IsNullOrWhiteSpace(question) || string.IsNullOrWhiteSpace(answer)) return false;
            exchanges.Add(new Exchange(question, answer));
            return true;
        }

        // Converte la conversazione nei messaggi da inviare a Groq insieme alla prossima domanda.
        public List<LLMMessage> CreateHistory()
        {
            var history = new List<LLMMessage>(exchanges.Count * 2);
            foreach (var exchange in exchanges)
            {
                history.Add(new LLMMessage("user", exchange.Question));
                history.Add(new LLMMessage("assistant", exchange.Answer));
            }
            return history;
        }
    }
}
