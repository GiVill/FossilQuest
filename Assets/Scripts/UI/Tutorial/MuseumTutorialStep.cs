namespace FossilAR.UI.Tutorial
{
    public enum TutorialStepId
    {
        Move = 0,
        Excavate = 1,
        Analyze = 2,
        Exhibit = 3
    }

    /// <summary>
    /// Immutable display data for a single guided tutorial step, styled to match
    /// Docs/Gameplay/UIStyleGuide.md and the FossilMuseum main analysis panel.
    /// </summary>
    public readonly struct TutorialStepData
    {
        public readonly TutorialStepId Id;
        public readonly string StepBadge;
        public readonly string Subtitle;
        public readonly string Title;
        public readonly string Description;
        public readonly string ActionVerb;
        public readonly string KeyCap;
        public readonly string FooterHint;

        public TutorialStepData(
            TutorialStepId id,
            string stepBadge,
            string subtitle,
            string title,
            string description,
            string actionVerb,
            string keyCap,
            string footerHint)
        {
            Id = id;
            StepBadge = stepBadge;
            Subtitle = subtitle;
            Title = title;
            Description = description;
            ActionVerb = actionVerb;
            KeyCap = keyCap;
            FooterHint = footerHint;
        }
    }

    /// <summary>
    /// Central definition and order-free progression logic for the 4-step Fossil Quest tutorial.
    /// </summary>
    public static class MuseumTutorialCatalog
    {
        public const int StepCount = 4;
        public const string BrandTitle = "FOSSIL QUEST";

        public static readonly TutorialStepData[] Steps =
        {
            new TutorialStepData(
                TutorialStepId.Move,
                "1",
                "Guida rapida  ·  Passo 1 di 4",
                "Muoviti verso l'area scavo",
                "Usa lo stick sinistro per camminare e quello destro per girarti verso la grotta.",
                "Muovi",
                "STICK",
                "Stick SX: cammina  ·  Stick DX: gira 45°  ·  Avvicinati alla grotta"),
            new TutorialStepData(
                TutorialStepId.Excavate,
                "2",
                "Guida rapida  ·  Passo 2 di 4",
                "Scava con Pala e Piccone",
                "Usa la pala sugli strati di terra e il piccone sulle rocce per scoprire i reperti.",
                "Clic",
                "GRIP",
                "Grip (1 clic): impugna o posa lo strumento  ·  Pala: terra  ·  Piccone: rocce"),
            new TutorialStepData(
                TutorialStepId.Analyze,
                "3",
                "Guida rapida  ·  Passo 3 di 4",
                "Analizza il tuo primo fossile",
                "Afferra un reperto ciano con Grip e apri la guida paleontologica IA.",
                "Premi",
                "A",
                "A: apri analisi  ·  Tieni A: domanda vocale  ·  B: chiudi  ·  X: centra"),
            new TutorialStepData(
                TutorialStepId.Exhibit,
                "4",
                "Guida rapida  ·  Passo 4 di 4",
                "Esponi o monta il reperto",
                "Porta un fossile analizzato in una teca a parete o sulla sagoma del Triceratopo.",
                "Rilascia",
                "GRIP",
                "Teche: abbina la targhetta giusta  ·  Triceratopo: 8 pezzi in ordine libero")
        };

        public static readonly TutorialStepData CompletedBanner = new TutorialStepData(
            TutorialStepId.Exhibit,
            "OK",
            "Guida completata  ·  4 di 4",
            "Ottimo! Buona esplorazione",
            "Trova tutti i reperti nello scavo, completa le teche e ricostruisci il Triceratopo.",
            "Pronto",
            "OK",
            "Stick: muovi  ·  Grip: strumenti e fossili  ·  A: analizza  ·  B: chiudi");

        public static TutorialStepData GetStep(int index)
        {
            if (index < 0 || index >= Steps.Length)
                return CompletedBanner;
            return Steps[index];
        }

        /// <summary>
        /// Returns the first incomplete step index, or -1 if all steps are complete.
        /// </summary>
        public static int FindFirstIncomplete(bool[] completed)
        {
            if (completed == null) return 0;
            int count = completed.Length < StepCount ? completed.Length : StepCount;
            for (int i = 0; i < count; i++)
            {
                if (!completed[i])
                    return i;
            }
            return -1;
        }
    }
}
