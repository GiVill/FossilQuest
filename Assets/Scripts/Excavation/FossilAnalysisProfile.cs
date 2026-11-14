using UnityEngine;

namespace FossilAR.Excavation
{
    [CreateAssetMenu(fileName = "FossilProfile", menuName = "FossilAR/Fossil Analysis Profile")]
    public sealed class FossilAnalysisProfile : ScriptableObject
    {
        [Tooltip("Contesto e istruzioni interne che guidano l'IA per questo fossile. Non viene mostrato nella chat.")]
        [TextArea(5, 14)] public string prompt;
    }
}
