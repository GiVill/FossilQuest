namespace FossilAR.UI.Tutorial
{
    // L'ordine coincide con quello delle istruzioni nel catalogo.
    internal enum TutorialStepId
    {
        Move,
        Excavate,
        Analyze,
        Exhibit
    }

    /// <summary>Testi mostrati per un passo, un suggerimento o il messaggio finale.</summary>
    internal readonly struct TutorialStep
    {
        public readonly string Title;
        public readonly string Description;
        public readonly string ActionVerb;
        public readonly string KeyCap;
        public readonly string FooterHint;

        public TutorialStep(string title, string description, string actionVerb, string keyCap, string footerHint)
        {
            Title = title;
            Description = description;
            ActionVerb = actionVerb;
            KeyCap = keyCap;
            FooterHint = footerHint;
        }
    }

    internal static class TutorialCatalog
    {
        private static readonly TutorialStep[] Steps =
        {
            new TutorialStep(
                "Avvicinati allo scavo",
                "Cammina con Stick SX e gira con Stick DX fino alla grotta.",
                "Muovi",
                "STICK",
                "Stick SX: cammina  ·  Stick DX: gira"),
            new TutorialStep(
                "Scava e raccogli un reperto",
                "Pala su terra, Piccone su rocce, Pennello se c'è terra sul fossile.",
                "Clic",
                "GRIP",
                "Grip (1 clic): impugna/posa  ·  Raccogli un reperto pulito"),
            new TutorialStep(
                "Analizza con la guida IA",
                "Con un reperto pulito in mano, premi A per avviare l’analisi.",
                "Premi",
                "A",
                "Tieni A: domanda vocale  ·  B: chiudi  ·  X: centra"),
            new TutorialStep(
                "Esponi in teca o monta",
                "Appoggia il reperto in teca e scegli la targhetta, o montalo sul Triceratopo.",
                "Rilascia",
                "GRIP",
                "Teca: risolvi la targhetta  ·  Triceratopo: 8 pezzi liberi")
        };

        private static readonly TutorialStep BrushDirtyFossilPrompt = new TutorialStep(
            "Spazzola via la terra",
            "Usa il Pennello con l'altra mano finché il fossile è pulito.",
            "Usa",
            "GRIP",
            "Pulisci tutti i grumi di terra per poter analizzare o montare");

        private static readonly TutorialStep SolveLabelQuizPrompt = new TutorialStep(
            "Abbina la targhetta giusta",
            "Afferra la targhetta corretta tra le 3 opzioni e appoggiala davanti alla teca.",
            "Abbina",
            "GRIP",
            "Scegli la targhetta del reperto  ·  Oppure monta un pezzo del Triceratopo");

        public static readonly TutorialStep CompletedBanner = new TutorialStep(
            "Pronto per la visita!",
            "Scava tutti i reperti, completa le teche e ricostruisci il Triceratopo.",
            "Fatto",
            "OK",
            "Puoi rivedere questa guida dalla bacheca Impostazioni");

        public static int StepCount => Steps.Length;

        public static TutorialStep GetStep(TutorialStepId step, bool showContextPrompt)
        {
            // Le istruzioni contestuali occupano lo stesso posto del passo corrente.
            if (showContextPrompt)
            {
                if (step == TutorialStepId.Excavate) return BrushDirtyFossilPrompt;
                if (step == TutorialStepId.Exhibit) return SolveLabelQuizPrompt;
            }

            return Steps[(int)step];
        }
    }
}
