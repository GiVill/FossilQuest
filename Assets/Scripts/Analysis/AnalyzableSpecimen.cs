using FossilAR.Excavation;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.Analysis
{
    // Contratto condiviso da reperti generici e ossa da assemblare.
    public interface IFossilAnalysisTarget
    {
        XRGrabInteractable Grab { get; }
        bool IsAvailableForAnalysis { get; }
        string AnalysisPrompt { get; }
        FossilAnalysisProfile AnalysisProfile { get; }
        FossilDialogueHistory Dialogue { get; }
    }

    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody), typeof(XRGrabInteractable))]
    public sealed class AnalyzableSpecimen : MonoBehaviour, IFossilAnalysisTarget
    {
        [Tooltip("Nome in chiaro della targhetta, come si legge nella teca.")]
        [SerializeField] private string displayName = "Reperto";
        [SerializeField] private FossilAnalysisProfile analysisProfile;

        private XRGrabInteractable grab;
        private FossilDialogueHistory dialogue;

        public XRGrabInteractable Grab => grab;
        public bool IsAvailableForAnalysis => this && isActiveAndEnabled && grab && grab.isActiveAndEnabled;
        public FossilAnalysisProfile AnalysisProfile => analysisProfile;
        public FossilDialogueHistory Dialogue => dialogue ??= new FossilDialogueHistory();

        // Passa alla guida il nome del reperto e i fatti del profilo.
        public string AnalysisPrompt
        {
            get
            {
                string specimenName = string.IsNullOrWhiteSpace(displayName) ? "Reperto" : displayName.Trim();
                if (!analysisProfile)
                    return $"Nome del reperto: {specimenName}. Descrivi cosa conosciamo in generale di questo tipo di reperto.";

                string context = analysisProfile.prompt;
                return string.IsNullOrWhiteSpace(context) ? context : $"Nome del reperto: {specimenName}\n{context}";
            }
        }

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            FossilGrabCenterAttach.Configure(grab, analysisProfile);
        }
    }
}
