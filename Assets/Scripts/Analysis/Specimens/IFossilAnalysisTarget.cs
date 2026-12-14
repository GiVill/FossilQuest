using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.Analysis
{
    /// <summary>
    /// Contratto comune per qualsiasi oggetto analizzabile (reperti generici e pezzi del Triceratopo):
    /// espone la presa XR, i dati descrittivi per la guida IA e lo storico della chat di quell'esemplare.
    /// </summary>
    public interface IFossilAnalysisTarget
    {
        XRGrabInteractable Grab { get; }              // Componente XR con cui il giocatore impugna il reperto.
        bool IsAvailableForAnalysis { get; }          // True solo se il reperto è attivo, pulito e non già montato.
        string AnalysisPrompt { get; }                // Testo descrittivo inviato a Groq come contesto del reperto.
        FossilAnalysisProfile AnalysisProfile { get; } // Asset con prompt e orientamento/zoom per l'anteprima 3D.
        FossilDialogueHistory Dialogue { get; }       // Cronologia chat dedicata a questo specifico reperto.
    }
}
