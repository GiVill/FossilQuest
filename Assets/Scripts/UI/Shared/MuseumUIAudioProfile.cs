using UnityEngine;
using UnityEngine.Audio;

namespace FossilAR.UI.Shared
{
    /// <summary>
    /// Centralized UI sound profile shared across StartMenu, Welcome, Analysis, and Museum Settings.
    /// Lives at Assets/Resources/MuseumUIAudioProfile.asset so any screen can trigger consistent UI SFX.
    /// </summary>
    [CreateAssetMenu(menuName = "FossilAR/Audio/Museum UI Audio Profile", fileName = "MuseumUIAudioProfile")]
    public sealed class MuseumUIAudioProfile : ScriptableObject
    {
        [Header("Routing Mixer")]
        public AudioMixerGroup uiMixerGroup;

        [Header("Interazioni base")]
        public AudioClip hoverClip;
        [Range(0f, 1f)] public float hoverVolume = 0.14f;
        [Range(0.5f, 1.8f)] public float hoverPitch = 1.12f;

        public AudioClip[] clickClips = System.Array.Empty<AudioClip>();
        [Range(0f, 1f)] public float clickVolume = 0.36f;

        public AudioClip toggleClip;
        [Range(0f, 1f)] public float toggleVolume = 0.34f;

        [Header("Pannelli")]
        public AudioClip panelOpenClip;
        [Range(0f, 1f)] public float panelOpenVolume = 0.34f;

        public AudioClip panelCloseClip;
        [Range(0f, 1f)] public float panelCloseVolume = 0.30f;

        [Header("Microfono e Voce")]
        public AudioClip micStartClip;
        [Range(0f, 1f)] public float micStartVolume = 0.42f;

        public AudioClip micStopClip;
        [Range(0f, 1f)] public float micStopVolume = 0.30f;

        [Header("Feedback semantico")]
        public AudioClip confirmClip;
        [Range(0f, 1f)] public float confirmVolume = 0.38f;

        public AudioClip errorClip;
        [Range(0f, 1f)] public float errorVolume = 0.32f;
    }
}
