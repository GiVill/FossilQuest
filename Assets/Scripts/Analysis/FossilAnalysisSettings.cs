using TMPro;
using UnityEngine;

namespace FossilAR.Analysis
{
    /// <summary>Impostazioni condivise per l'ologramma, il suggerimento e l'anteprima del reperto.</summary>
    [CreateAssetMenu(menuName = "FossilAR/Analysis presentation", fileName = "FossilAnalysisSettings")]
    public sealed class FossilAnalysisSettings : ScriptableObject
    {
        [Header("Fossili non analizzati")]
        [Tooltip("Materiale sovrapposto alle ossa. Aprilo per cambiare colore, linee, bordo e interferenze.")]
        public Material hologramMaterial;
        [Header("Anteprima del modello")]
        [Tooltip("Risoluzione della texture che mostra il modello 3D nel pannello.")]
        [Range(256, 1024)] public int previewResolution = 768;
        [Header("Suggerimento vicino alla mano")]
        public TMP_FontAsset hintFont;
        public string analyseHint = "Analizza reperto";
        public string reviewedHint = "Rivedi analisi";
        [Tooltip("Offset in metri rispetto al controller, orientato come la testa.")]
        public Vector3 hintOffset = new Vector3(0, .13f, .06f);
        public Vector2 hintSize = new Vector2(.27f, .056f);
        [Range(14, 36)] public float hintFontSize = 24;
        public Color hintTextColor = new Color(.961f, .925f, .878f, 1);
        public Color hintBackground = new Color(.114f, .086f, .071f, .95f);
        [Header("Trasferimento nel pannello")]
        [Min(.1f)] public float transferDuration = .75f;
        [Tooltip("Altezza dell'arco in metri. Il modello si muove, la camera resta ferma.")]
        [Range(0, .4f)] public float transferArc = .10f;
        public AnimationCurve transferEase = AnimationCurve.EaseInOut(0, 0, 1, 1);
    }
}
