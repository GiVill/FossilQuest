using FossilAR.UI.Analysis;
using UnityEngine;

namespace FossilAR.Audio
{
    /// <summary>
    /// Attenuates the ambient audio bed while the fossil analysis screen is open.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(AmbientAudioPlayer))]
    public sealed class AnalysisAmbientDucker : MonoBehaviour
    {
        [Tooltip("Opzionale: lascia vuoto per trovare automaticamente AnalysisPanel nella scena.")]
        [SerializeField] private AnalysisPanel analysisPreview;

        private AmbientAudioPlayer ambientPlayer;
        private AnalysisPanel subscribedPreview;

        private void Awake()
        {
            ambientPlayer = GetComponent<AmbientAudioPlayer>();
        }

        private void OnEnable()
        {
            if (!ambientPlayer)
                ambientPlayer = GetComponent<AmbientAudioPlayer>();

            subscribedPreview = analysisPreview ? analysisPreview : FindFirstObjectByType<AnalysisPanel>();
            if (subscribedPreview)
            {
                subscribedPreview.VisibilityChanged += HandleVisibilityChanged;
                ambientPlayer.SetDucking(subscribedPreview.IsVisible);
            }
            else
            {
                ambientPlayer.SetDucking(false);
            }
        }

        private void OnDisable()
        {
            if (subscribedPreview)
            {
                subscribedPreview.VisibilityChanged -= HandleVisibilityChanged;
                subscribedPreview = null;
            }

            if (ambientPlayer)
                ambientPlayer.SetDucking(false);
        }

        private void HandleVisibilityChanged(bool visible)
        {
            if (ambientPlayer)
                ambientPlayer.SetDucking(visible);
        }
    }
}
