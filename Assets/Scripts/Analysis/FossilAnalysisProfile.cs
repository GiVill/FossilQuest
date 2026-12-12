using UnityEngine;

namespace FossilAR.Analysis
{
    [CreateAssetMenu(fileName = "FossilProfile", menuName = "FossilAR/Fossil Analysis Profile")]
    public sealed class FossilAnalysisProfile : ScriptableObject
    {
        [Tooltip("Fatti e indizi sul ritrovamento che la guida usa per rispondere.")]
        [TextArea(5, 14)] public string prompt;

        [Header("Anteprima 3D nel pannello Analisi")]
        [Tooltip("Se attivo, usa la rotazione iniziale personalizzata (gradi Euler) invece dell'orientamento automatico.")]
        public bool useCustomPreviewRotation;

        [Tooltip("Rotazione iniziale del reperto nella finestra di anteprima 3D (gradi Euler).")]
        public Vector3 previewEulerRotation;

        [Tooltip("Moltiplicatore di zoom nell'anteprima 3D (1 = predefinito, >1 avvicina, <1 allontana).")]
        [Range(0.5f, 2.0f)] public float previewZoom = 1f;

        public float EffectivePreviewZoom => previewZoom <= 0.01f ? 1f : Mathf.Clamp(previewZoom, 0.5f, 2.0f);
    }
}
