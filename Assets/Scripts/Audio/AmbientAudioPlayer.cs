using UnityEngine;
using UnityEngine.Audio;

namespace FossilAR.Audio
{
    /// <summary>
    /// Plays stereo looping ambient beds and crossfades smoothly between zones as the VR listener moves.
    /// Keeps at most 2 AudioSources active during transitions and stops silent voices to save Quest CPU.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AmbientAudioPlayer : MonoBehaviour
    {
        [Tooltip("Ambiente predefinito quando il giocatore si trova fuori dalle zone delimitate (es. Cortile).")]
        [SerializeField] private AmbientTrack defaultTrack;
        [Tooltip("Gruppo AudioMixer usato quando un AmbientTrack non ne specifica uno proprio (es. Ambienti).")]
        [SerializeField] private AudioMixerGroup defaultOutputGroup;
        [Tooltip("Opzionale: lascia vuoto per seguire automaticamente l'AudioListener della camera XR.")]
        [SerializeField] private Transform listenerTarget;
        [SerializeField, Min(0.05f)] private float startupFadeDuration = 0.8f;
        [SerializeField, Min(0.05f)] private float fallbackFadeDuration = 1.8f;
        [Header("Attenuazione (es. schermata di analisi)")]
        [Tooltip("Moltiplicatore del volume ambientale quando il ducking è attivo (0.25 = -12 dB).")]
        [SerializeField, Range(0f, 1f)] private float duckedVolumeMultiplier = 0.25f;
        [SerializeField, Min(0.05f)] private float duckFadeDuration = 0.45f;

        private sealed class Voice
        {
            public AudioSource Source;
            public AmbientTrack Track;
            public float NormalizedLevel;
        }

        private readonly Voice[] voices = new Voice[2];
        private int activeVoiceIndex = -1;
        private AmbientTrack currentTrack;
        private float currentFadeDuration;
        private Transform resolvedListener;
        private float nextListenerLookupAt;
        private bool isDucked;
        private bool isMuted;
        private float currentDuckMultiplier = 1f;

        public AmbientTrack CurrentTrack => currentTrack;
        public bool IsDucked => isDucked;
        public bool Muted
        {
            get => isMuted;
            set => isMuted = value;
        }

        public void SetDucking(bool ducked)
        {
            isDucked = ducked;
        }

        private void Awake()
        {
            for (int i = 0; i < voices.Length; i++)
            {
                var go = new GameObject($"Ambient_Voice_{(char)('A' + i)}");
                go.transform.SetParent(transform, false);

                var source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = true;
                source.spatialBlend = 0f;
                source.dopplerLevel = 0f;
                source.bypassReverbZones = true;
                source.priority = 64;
                source.volume = 0f;

                voices[i] = new Voice { Source = source };
            }
        }

        private void Start()
        {
            var initial = EvaluateTargetTrack();
            if (initial && initial.HasClip)
                SwitchToTrack(initial, startupFadeDuration);
        }

        private void Update()
        {
            var desired = EvaluateTargetTrack();
            if (desired != currentTrack)
            {
                float fade = desired ? desired.FadeDuration :
                             currentTrack ? currentTrack.FadeDuration : fallbackFadeDuration;
                SwitchToTrack(desired, fade > 0f ? fade : fallbackFadeDuration);
            }

            UpdateFades(Time.unscaledDeltaTime);
        }

        private void OnDisable()
        {
            for (int i = 0; i < voices.Length; i++)
            {
                var voice = voices[i];
                if (voice != null && voice.Source)
                {
                    voice.Source.Stop();
                    voice.Source.volume = 0f;
                    voice.NormalizedLevel = 0f;
                    voice.Track = null;
                }
            }

            activeVoiceIndex = -1;
            currentTrack = null;
        }

        private AmbientTrack EvaluateTargetTrack()
        {
            Transform listener = ResolveListener();
            if (!listener)
                return defaultTrack;

            Vector3 pos = listener.position;
            var zones = AmbientZone.ActiveZones;
            AmbientTrack best = null;
            int bestPriority = int.MinValue;

            for (int i = 0; i < zones.Count; i++)
            {
                var zone = zones[i];
                if (!zone || !zone.Track || !zone.Track.HasClip || !zone.ContainsPoint(pos))
                    continue;

                if (best == null || zone.Priority > bestPriority)
                {
                    best = zone.Track;
                    bestPriority = zone.Priority;
                }
            }

            return best != null ? best : defaultTrack;
        }

        private void SwitchToTrack(AmbientTrack target, float fadeDuration)
        {
            currentTrack = target;
            currentFadeDuration = Mathf.Max(0.05f, fadeDuration);

            if (!target || !target.HasClip)
            {
                activeVoiceIndex = -1;
                return;
            }

            // If one of the two voices is already fading out this exact track (e.g. stepping back across a doorway), reuse it seamlessly.
            for (int i = 0; i < voices.Length; i++)
            {
                if (voices[i].Track == target && voices[i].Source.clip == target.Clip)
                {
                    activeVoiceIndex = i;
                    EnsurePlaying(voices[i]);
                    return;
                }
            }

            int nextIndex = activeVoiceIndex == 0 ? 1 : 0;
            var voice = voices[nextIndex];
            voice.Track = target;
            voice.NormalizedLevel = 0f;

            var source = voice.Source;
            source.Stop();
            source.clip = target.Clip;
            source.outputAudioMixerGroup = target.OutputGroup ? target.OutputGroup : defaultOutputGroup;
            source.volume = 0f;

            EnsurePlaying(voice);
            activeVoiceIndex = nextIndex;
        }

        private static void EnsurePlaying(Voice voice)
        {
            var source = voice.Source;
            if (!source || !source.clip)
                return;

            if (source.clip.loadState == AudioDataLoadState.Unloaded)
                source.clip.LoadAudioData();

            if (!source.isPlaying)
                source.Play();
        }

        private void UpdateFades(float deltaTime)
        {
            float targetDuck = isMuted ? 0f : (isDucked ? duckedVolumeMultiplier : 1f);
            currentDuckMultiplier = AmbientZoneRules.StepVolume(
                currentDuckMultiplier, targetDuck, duckFadeDuration, deltaTime);

            for (int i = 0; i < voices.Length; i++)
            {
                var voice = voices[i];
                if (!voice.Source || !voice.Track)
                    continue;

                float targetLevel = i == activeVoiceIndex ? 1f : 0f;
                voice.NormalizedLevel = AmbientZoneRules.StepVolume(
                    voice.NormalizedLevel, targetLevel, currentFadeDuration, deltaTime);

                voice.Source.volume = voice.NormalizedLevel * voice.Track.Volume * currentDuckMultiplier;

                if (targetLevel <= 0f && voice.NormalizedLevel <= 0.0001f)
                {
                    if (voice.Source.isPlaying)
                        voice.Source.Stop();
                    voice.Track = null;
                }
            }
        }

        private Transform ResolveListener()
        {
            if (listenerTarget)
                return listenerTarget;

            if (resolvedListener && resolvedListener.gameObject.activeInHierarchy)
                return resolvedListener;

            if (Time.unscaledTime < nextListenerLookupAt)
                return null;

            nextListenerLookupAt = Time.unscaledTime + 0.5f;

            var listener = FindFirstObjectByType<AudioListener>();
            if (listener && listener.isActiveAndEnabled)
            {
                resolvedListener = listener.transform;
                return resolvedListener;
            }

            var mainCam = Camera.main;
            if (mainCam)
                resolvedListener = mainCam.transform;

            return resolvedListener;
        }

        [ContextMenu("Test/Mostra stato ambiente corrente")]
        private void LogCurrentAmbient()
        {
            string trackName = currentTrack ? currentTrack.name : "(nessuno)";
            string listenerName = ResolveListener() ? ResolveListener().name : "(listener non trovato)";
            Debug.Log($"AmbientAudioPlayer: traccia attiva = {trackName}, listener = {listenerName}, zone registrate = {AmbientZone.ActiveZones.Count}.", this);
        }
    }
}
