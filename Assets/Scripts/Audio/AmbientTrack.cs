using UnityEngine;
using UnityEngine.Audio;

namespace FossilAR.Audio
{
    /// <summary>
    /// Reusable configuration asset for a stereo looping ambient background bed (e.g. Museum, Courtyard, Cave).
    /// </summary>
    [CreateAssetMenu(fileName = "Track_NewAmbient", menuName = "FossilAR/Audio/Ambient Track")]
    public sealed class AmbientTrack : ScriptableObject
    {
        [Tooltip("Loop stereo (consigliato Vorbis + Streaming su Quest).")]
        [SerializeField] private AudioClip clip;
        [Tooltip("Opzionale: gruppo del mixer (es. Ambienti). Se vuoto usa il default di AmbientAudioPlayer.")]
        [SerializeField] private AudioMixerGroup outputGroup;
        [SerializeField, Range(0f, 1f)] private float volume = 0.28f;
        [Tooltip("Durata in secondi della dissolvenza quando si entra in questa zona.")]
        [SerializeField, Min(0f)] private float fadeDuration = 1.8f;

        public AudioClip Clip => clip;
        public AudioMixerGroup OutputGroup => outputGroup;
        public float Volume => volume;
        public float FadeDuration => fadeDuration;
        public bool HasClip => clip != null;

        private void OnValidate()
        {
            volume = Mathf.Clamp01(volume);
            fadeDuration = Mathf.Max(0f, fadeDuration);
        }
    }
}
