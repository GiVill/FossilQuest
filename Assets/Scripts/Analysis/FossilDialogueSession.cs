using System;
using System.Collections.Generic;

// Owned by one fossil instance for the current game only. No Unity serialization
// or file storage: closing the panel never clears this conversation.
public sealed class FossilDialogueSession
{
    public const int IntroductionId = -1;
    internal const int SpokenQuestionId = -2;
    public const int QuestionCount = 3;
    public const string IntroductionPrompt = "Descrivi questa parte dello scheletro e la sua funzione.";

    public sealed class Exchange
    {
        public int QuestionId { get; }
        public string Question { get; }
        public string Answer { get; }
        internal Exchange(int questionId, string question, string answer)
        { QuestionId = questionId; Question = question; Answer = answer; }
    }

    readonly List<Exchange> exchanges = new List<Exchange>();
    readonly IReadOnlyList<Exchange> readOnlyExchanges;
    readonly bool[] answered = new bool[QuestionCount];
    readonly bool useGeneralQuestions;
    public IReadOnlyList<Exchange> Exchanges => readOnlyExchanges;
    public bool HasIntroduction => exchanges.Count > 0;
    public string Introduction => HasIntroduction ? exchanges[0].Answer : null;
    public int AnsweredCount { get; private set; }

    public FossilDialogueSession() : this(false) { }

    internal FossilDialogueSession(bool useGeneralQuestions)
    {
        this.useGeneralQuestions = useGeneralQuestions;
        readOnlyExchanges = exchanges.AsReadOnly();
    }

    // One source for button labels and model instructions; each request also
    // receives the selected fossil's profile and the complete successful chat.
    public static string GetLabel(int id) => id switch
    {
        IntroductionId => "Analizza modello",
        0 => "Com'era da vivo?",
        1 => "Come lo sappiamo?",
        2 => "Raccontami una curiosità",
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    public static string GetPrompt(int id) => id switch
    {
        IntroductionId => IntroductionPrompt,
        0 => "Com'era da vivo? Collega questa parte dello scheletro al corpo e alla vita dell'animale. " +
             "Distingui le strutture ossee dai tessuti molli non conservati, senza inventare dettagli del reperto. " +
             "Approfondisci un aspetto concreto senza ripetere la descrizione iniziale.",
        1 => "Come lo sappiamo? Spiega con un esempio pertinente a questa parte quali indizi fossili e confronti " +
             "anatomici usano i paleontologi per ricostruirne la funzione o l'aspetto in vita. " +
             "Distingui le evidenze dalle ipotesi senza inventare studi o ritrovamenti specifici.",
        2 => "Raccontami una curiosità scientificamente fondata, collegata a questa parte o alla specie del reperto. " +
             "Scegli un fatto diverso dagli argomenti già spiegati nella conversazione, con un tono coinvolgente " +
             "e senza inventare aneddoti sul ritrovamento.",
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    internal string LabelFor(int id) => useGeneralQuestions && id == 0 ? "Che cosa ci racconta?" : GetLabel(id);

    internal string PromptFor(int id)
    {
        if (!useGeneralQuestions) return GetPrompt(id);
        return id switch
        {
            IntroductionId => "Presenta questo reperto usando la sua scheda. Spiega che cosa possiamo imparare dalla sua forma o dal suo contesto.",
            0 => "Che cosa ci racconta? Approfondisci un aspetto del suo uso, della sua natura o del contesto storico o naturale, secondo la scheda.",
            1 => "Come lo sappiamo? Spiega quali indizi e confronti possono sostenere l'interpretazione di questo reperto. Distingui evidenze e ipotesi.",
            2 => "Raccontami una curiosità documentata legata al reperto o al suo contesto, senza ripetere la chat.",
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };
    }

    internal string ContextFor(string profile) => useGeneralQuestions
        ? "Adatta la visita al tipo di reperto nella scheda. Usa esempi anatomici e riferimenti allo scheletro solo se pertinenti.\n" + profile
        : profile;

    public bool CanAsk(int id)
    {
        if (id == IntroductionId) return !HasIntroduction;
        return id >= 0 && id < QuestionCount && HasIntroduction && !answered[id];
    }

    // Call only after a successful, still-current request. Errors and cancelled
    // requests do not append a turn or consume a question.
    public bool TryComplete(int id, string answer)
    {
        if (!CanAsk(id) || string.IsNullOrWhiteSpace(answer)) return false;
        exchanges.Add(new Exchange(id, LabelFor(id), answer));
        if (id >= 0)
        {
            answered[id] = true;
            AnsweredCount++;
        }
        return true;
    }

    internal bool TryCompleteSpoken(string question, string answer)
    {
        if (!HasIntroduction || string.IsNullOrWhiteSpace(question) || string.IsNullOrWhiteSpace(answer)) return false;
        exchanges.Add(new Exchange(SpokenQuestionId, question, answer));
        return true;
    }

    public List<OllamaMessage> CreateHistory()
    {
        var history = new List<OllamaMessage>(exchanges.Count * 2);
        foreach (var exchange in exchanges)
        {
            history.Add(new OllamaMessage("user", exchange.QuestionId == SpokenQuestionId
                ? exchange.Question : PromptFor(exchange.QuestionId)));
            history.Add(new OllamaMessage("assistant", exchange.Answer));
        }
        return history;
    }
}
