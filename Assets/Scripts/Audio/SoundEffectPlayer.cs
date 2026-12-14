using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace FossilAR.Audio
{
    /// <summary>
    /// Pool di AudioSource 3D/2D riutilizzabili per riprodurre SoundCue one-shot in scena,
    /// limitando il numero massimo di voci attive per mantenere alte prestazioni su Meta Quest.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoundEffectPlayer : MonoBehaviour
    {
        [Tooltip("Gruppo AudioMixer usato quando un SoundCue non ne specifica uno proprio (es. Interazioni).")]
        [SerializeField] private AudioMixerGroup defaultOutputGroup;
        [SerializeField, Range(1, 16)] private int initialVoices = 6;
        [SerializeField, Range(1, 24)] private int maxVoices = 12;

        private struct VoiceSlot
        {
            public AudioSource Source;
            public float StartedAt;
        }

        private struct CueState
        {
            public int LastClipIndex;
            public float LastPlayedAt;
        }

        private static SoundEffectPlayer activeInstance;

        private readonly List<VoiceSlot> voices = new();
        private readonly Dictionary<SoundCue, CueState> cueStates = new();

        public AudioMixerGroup DefaultOutputGroup => defaultOutputGroup;
        public int VoiceCount => voices.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState() => activeInstance = null;

        private void Awake()
        {
            if (maxVoices < initialVoices)
                maxVoices = initialVoices;

            EnsureInitialVoices();
        }

        private void OnEnable()
        {
            if (!activeInstance)
                activeInstance = this;
        }

        private void OnDisable()
        {
            if (activeInstance == this)
                activeInstance = null;
        }

        private void OnDestroy()
        {
            if (activeInstance == this)
                activeInstance = null;
        }

        public static bool PlayAt(
            SoundCue cue,
            Vector3 worldPosition,
            SoundEffectPlayer explicitPlayer = null,
            float volumeScale = 1f)
        {
            if (!cue || !cue.HasClip || volumeScale <= 0f)
                return false;

            var player = Resolve(explicitPlayer);
            return player && player.Play(cue, worldPosition, volumeScale);
        }

        public static SoundEffectPlayer Resolve(SoundEffectPlayer explicitPlayer)
        {
            if (explicitPlayer && explicitPlayer.isActiveAndEnabled)
                return explicitPlayer;

            if (activeInstance && activeInstance.isActiveAndEnabled)
                return activeInstance;

            var found = FindFirstObjectByType<SoundEffectPlayer>();
            if (found && found.isActiveAndEnabled)
            {
                activeInstance = found;
                return found;
            }

            // Fallback so prefabs also work in isolated test scenes without manual setup.
            var host = new GameObject("AudioSystem (Runtime)");
            activeInstance = host.AddComponent<SoundEffectPlayer>();
            return activeInstance;
        }

        public bool Play(SoundCue cue, Vector3 worldPosition, float volumeScale = 1f)
        {
            if (!isActiveAndEnabled || !cue || !cue.HasClip || volumeScale <= 0f)
                return false;

            float now = Time.unscaledTime;
            if (!cueStates.TryGetValue(cue, out var state))
            {
                state = new CueState
                {
                    LastClipIndex = -1,
                    LastPlayedAt = float.NegativeInfinity
                };
            }

            if (!SoundPlaybackRules.CanPlay(now, state.LastPlayedAt, cue.Cooldown))
                return false;

            if (!SoundPlaybackRules.TrySelectClip(
                    cue.Clips,
                    state.LastClipIndex,
                    count => Random.Range(0, count),
                    out var clip,
                    out int clipIndex))
            {
                return false;
            }

            if (clip.loadState == AudioDataLoadState.Unloaded)
                clip.LoadAudioData();

            int slotIndex = AcquireVoiceSlot();
            var slot = voices[slotIndex];
            var source = slot.Source;

            source.transform.position = worldPosition;
            source.clip = clip;
            source.outputAudioMixerGroup = cue.OutputGroup ? cue.OutputGroup : defaultOutputGroup;
            source.volume = SoundPlaybackRules.ComputeVariation(
                cue.Volume, cue.VolumeVariance, 0f, 1f, Random.Range(-1f, 1f)) * Mathf.Clamp01(volumeScale);
            source.pitch = SoundPlaybackRules.ComputeVariation(
                cue.Pitch, cue.PitchVariance, 0.5f, 2f, Random.Range(-1f, 1f));
            source.spatialBlend = cue.SpatialBlend;
            source.spatialize = SoundPlaybackRules.ShouldSpatialize(
                cue.Spatialize, cue.SpatialBlend, AudioSettings.GetSpatializerPluginName());
            source.minDistance = cue.MinDistance;
            source.maxDistance = cue.MaxDistance;
            source.rolloffMode = cue.RolloffMode;
            source.dopplerLevel = cue.DopplerLevel;
            source.priority = cue.Priority;
            source.Play();

            slot.StartedAt = now;
            voices[slotIndex] = slot;

            state.LastClipIndex = clipIndex;
            state.LastPlayedAt = now;
            cueStates[cue] = state;
            return true;
        }

        private void EnsureInitialVoices()
        {
            while (voices.Count < initialVoices)
                CreateVoice();
        }

        private int AcquireVoiceSlot()
        {
            for (int i = 0; i < voices.Count; i++)
            {
                if (!voices[i].Source.isPlaying)
                    return i;
            }

            if (voices.Count < maxVoices)
                return CreateVoice();

            int oldestIndex = 0;
            float oldestTime = voices[0].StartedAt;
            for (int i = 1; i < voices.Count; i++)
            {
                if (voices[i].StartedAt < oldestTime)
                {
                    oldestTime = voices[i].StartedAt;
                    oldestIndex = i;
                }
            }

            voices[oldestIndex].Source.Stop();
            return oldestIndex;
        }

        private int CreateVoice()
        {
            var voiceObject = new GameObject($"SFX_Voice_{voices.Count + 1:00}");
            voiceObject.transform.SetParent(transform, false);

            var source = voiceObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.dopplerLevel = 0f;

            voices.Add(new VoiceSlot
            {
                Source = source,
                StartedAt = float.NegativeInfinity
            });

            return voices.Count - 1;
        }
    }
}
