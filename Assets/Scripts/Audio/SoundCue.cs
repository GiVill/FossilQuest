using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace FossilAR.Audio
{
    /// <summary>
    /// Reusable configuration asset for a single sound effect (1 or more clip variations).
    /// Runtime playback state is kept on SoundEffectPlayer, never mutated on the asset.
    /// </summary>
    [CreateAssetMenu(fileName = "Cue_NewSound", menuName = "FossilAR/Audio/Sound Cue")]
    public sealed class SoundCue : ScriptableObject
    {
        [Header("Clip e routing")]
        [Tooltip("Clip mono consigliate per effetti 3D (pala, piccone, rocce, incastri).")]
        [SerializeField] private AudioClip[] clips = System.Array.Empty<AudioClip>();
        [Tooltip("Opzionale: gruppo del mixer (es. Interazioni). Se vuoto usa il default del SoundEffectPlayer.")]
        [SerializeField] private AudioMixerGroup outputGroup;

        [Header("Livello e variazione")]
        [SerializeField, Range(0f, 1f)] private float volume = 0.85f;
        [SerializeField, Range(0f, 0.25f)] private float volumeVariance = 0.04f;
        [SerializeField, Range(0.5f, 2f)] private float pitch = 1f;
        [SerializeField, Range(0f, 0.25f)] private float pitchVariance = 0.05f;
        [SerializeField, Min(0f)] private float cooldown = 0.06f;

        [Header("Spazializzazione 3D (Quest)")]
        [SerializeField, Range(0f, 1f)] private float spatialBlend = 1f;
        [Tooltip("Si attiva automaticamente quando in Project Settings > Audio è selezionato uno Spatializer Plugin (es. Meta XR Audio).")]
        [SerializeField] private bool spatialize = true;
        [SerializeField, Min(0.05f)] private float minDistance = 0.4f;
        [SerializeField, Min(0.1f)] private float maxDistance = 12f;
        [SerializeField] private AudioRolloffMode rolloffMode = AudioRolloffMode.Logarithmic;
        [SerializeField, Range(0f, 5f)] private float dopplerLevel;
        [SerializeField, Range(0, 256)] private int priority = 128;

        public IReadOnlyList<AudioClip> Clips => clips;
        public AudioMixerGroup OutputGroup => outputGroup;
        public float Volume => volume;
        public float VolumeVariance => volumeVariance;
        public float Pitch => pitch;
        public float PitchVariance => pitchVariance;
        public float Cooldown => cooldown;
        public float SpatialBlend => spatialBlend;
        public bool Spatialize => spatialize;
        public float MinDistance => minDistance;
        public float MaxDistance => maxDistance;
        public AudioRolloffMode RolloffMode => rolloffMode;
        public float DopplerLevel => dopplerLevel;
        public int Priority => priority;

        public bool HasClip
        {
            get
            {
                if (clips == null)
                    return false;

                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i] != null)
                        return true;
                }

                return false;
            }
        }

        private void OnValidate()
        {
            minDistance = Mathf.Max(0.05f, minDistance);
            maxDistance = Mathf.Max(minDistance + 0.05f, maxDistance);
            cooldown = Mathf.Max(0f, cooldown);
        }
    }
}
