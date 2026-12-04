using FossilAR.Excavation;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public interface IFossilAnalysisTarget
{
    XRGrabInteractable Grab { get; }
    bool IsAvailableForAnalysis { get; }
    string AnalysisDisplayName { get; }
    FossilAnalysisProfile AnalysisProfile { get; }
    FossilDialogueSession Dialogue { get; }
}

[DisallowMultipleComponent, RequireComponent(typeof(Rigidbody), typeof(XRGrabInteractable))]
public sealed class FossilAnalyzable : MonoBehaviour, IFossilAnalysisTarget
{
    [SerializeField] private string displayName = "Reperto";
    [SerializeField] private FossilAnalysisProfile analysisProfile;

    private XRGrabInteractable grab;
    private FossilDialogueSession dialogue;

    public XRGrabInteractable Grab => grab;
    public bool IsAvailableForAnalysis => this && isActiveAndEnabled && grab && grab.isActiveAndEnabled;
    public string AnalysisDisplayName => string.IsNullOrWhiteSpace(displayName) ? "Reperto" : displayName;
    public FossilAnalysisProfile AnalysisProfile => analysisProfile;
    internal string AnalysisPrompt => analysisProfile ? analysisProfile.prompt :
        $"Il reperto è {AnalysisDisplayName}. Descrivilo in italiano per una visita museale. " +
        "Spiega cosa sappiamo di questo tipo di reperto e segnala le informazioni incerte. " +
        "Non attribuire al singolo esemplare dati che non hai.";
    public FossilDialogueSession Dialogue => dialogue ??= new FossilDialogueSession(useGeneralQuestions: true);

    private void Awake() => grab = GetComponent<XRGrabInteractable>();
}
