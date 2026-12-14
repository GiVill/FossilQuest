using System;
using FossilAR.Audio;
using UnityEngine;

namespace FossilAR.Triceratops
{
    /// <summary>
    /// Ricompensa finale al completamento dello scheletro: attiva il modello animato del Triceratopo,
    /// riproduce in sequenza RiseUp e Roar con audio 3D posizionato sulla bocca e avvisa TriceratopsIdle al termine.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TriceratopsReward : MonoBehaviour
    {
        [SerializeField] private GameObject animatedModel;
        [SerializeField] private Animator animator;
        [Tooltip("Osso seguito dall'audio 3D. Se il campo è vuoto cerca headtop.")]
        [SerializeField] private Transform mouthAnchor;
        [Tooltip("Facoltativo: scricchiolio delle ossa riprodotto quando il Triceratopo si alza (stato RiseUp).")]
        [SerializeField] private AudioClip riseUpSound;
        [SerializeField, Range(0f, 1f)] private float riseUpVolume = 0.85f;
        [Tooltip("Facoltativo: l'animazione non include una registrazione audio del ruggito.")]
        [SerializeField] private AudioClip roarSound;
        [SerializeField, Range(0f, 1f)] private float roarVolume = 1f;
        [Tooltip("Ritardo in secondi dall'ingresso nello stato Roar (la bocca in Triceratops_Animated inizia ad aprirsi attorno a 1,05 s dopo il raccordo).")]
        [SerializeField, Min(0f)] private float roarDelay = 1.05f;
        [Tooltip("Distanza 3D minima a pieno volume (6 m copre bene tutta la zona davanti alla pedana).")]
        [SerializeField, Min(0.5f)] private float fullVolumeDistance = 6f;
        [SerializeField, Min(2f)] private float maxAudibleDistance = 30f;
        [SerializeField] private AudioSource audioSource;

        // Hash degli stati dell'Animator del modello animato (alzata + ruggito finale).
        private static readonly int Rise = Animator.StringToHash("Base Layer.RiseUp");
        private static readonly int Roar = Animator.StringToHash("Base Layer.Roar");

        private float? roarStartedAt;      // Istante di ingresso nello stato Roar (per applicare roarDelay).
        private Transform resolvedMouth;   // Osso "headtop" trovato automaticamente se mouthAnchor non è assegnato.
        private AudioSource mouthVoice;    // Sorgente 3D che segue la bocca durante i suoni di RiseUp e Roar.
        private bool started;              // True dopo l'avvio della sequenza finale.
        private bool roarSoundPlayed;      // Assicura che il ruggito venga riprodotto una sola volta.
        private bool invalidReported;

        // Evento ascoltato da TriceratopsIdle per avviare il movimento a riposo al termine del ruggito.
        public event Action RewardFinished;
        public GameObject AnimatedModel => animatedModel;
        public bool CanPlay => animatedModel && animator && animator.runtimeAnimatorController;
        public bool HasFinished { get; private set; }

        // Il modello animato compare soltanto quando il montaggio è completo.
        internal void Prepare()
        {
            if (!started && animatedModel)
                animatedModel.SetActive(false);
        }

        // Attiva il modello, avvia RiseUp e riproduce il suono delle ossa.
        internal bool Begin()
        {
            if (started)
                return true;
            if (!CanPlay)
            {
                if (!invalidReported)
                {
                    Debug.LogError("Triceratops: manca il modello animato o il controller del premio.", this);
                    invalidReported = true;
                }
                return false;
            }

            started = true;
            animatedModel.SetActive(true);
            animator.enabled = true;
            animator.applyRootMotion = false;
            animator.speed = 1f;
            animator.Rebind();
            animator.Play(Rise, 0, 0f);
            animator.Update(0f);

            PlayClip(riseUpSound, riseUpVolume, "RiseUp");
            return true;
        }

        // Mantiene la sorgente audio allineata alla bocca mentre il Triceratopo si muove.
        private void LateUpdate()
        {
            if (mouthVoice && mouthVoice.isPlaying)
                SyncVoiceToMouth();
        }

        // Sincronizza il ruggito con la bocca e lascia il modello in piedi alla fine della clip.
        private void Update()
        {
            if (!started || HasFinished || !animator || !animator.isActiveAndEnabled)
                return;

            var state = animator.GetCurrentAnimatorStateInfo(0);
            if (state.fullPathHash != Roar)
                return;

            roarStartedAt ??= Time.time;
            bool animationEnded = state.normalizedTime >= 1f;

            // Se la clip finisce prima del ritardo, riproduce comunque il suono una sola volta.
            if (!roarSoundPlayed && (animationEnded || Time.time - roarStartedAt.Value >= roarDelay))
            {
                roarSoundPlayed = true;
                PlayClip(roarSound, roarVolume, "Roar");
            }

            if (!animationEnded)
                return;

            // Fissa la posa finale anche se l'animazione importata è ciclica.
            animator.Play(Roar, 0, .99999f);
            animator.Update(0f);
            animator.speed = 0f;
            HasFinished = true;
            RewardFinished?.Invoke();
        }

        // Riproduce il suono dalla bocca con le distanze 3D configurate nell'Inspector.
        private void PlayClip(AudioClip clip, float volume, string label)
        {
            if (!clip || volume <= 0f)
                return;

            var voice = ResolveVoice();
            if (!voice)
            {
                Debug.LogWarning($"TriceratopsReward: manca l'AudioSource per riprodurre {label}.", this);
                return;
            }

            if (clip.loadState == AudioDataLoadState.Unloaded)
                clip.LoadAudioData();

            SyncVoiceToMouth();
            voice.minDistance = Mathf.Max(0.5f, fullVolumeDistance);
            voice.maxDistance = Mathf.Max(voice.minDistance + 1f, maxAudibleDistance);
            voice.spatialize = SoundPlaybackRules.ShouldSpatialize(
                true, voice.spatialBlend, AudioSettings.GetSpatializerPluginName());
            voice.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        // Se la sorgente è sulla pedana, crea un figlio mobile per seguire la bocca.
        private AudioSource ResolveVoice()
        {
            if (mouthVoice)
                return mouthVoice;

            if (!audioSource)
                return null;

            if (audioSource.gameObject != gameObject)
            {
                mouthVoice = audioSource;
                return mouthVoice;
            }

            var emitter = new GameObject("Triceratops_MouthVoice");
            emitter.transform.SetParent(transform, false);
            mouthVoice = emitter.AddComponent<AudioSource>();
            mouthVoice.playOnAwake = false;
            mouthVoice.loop = false;
            mouthVoice.outputAudioMixerGroup = audioSource.outputAudioMixerGroup;
            mouthVoice.spatialBlend = audioSource.spatialBlend;
            mouthVoice.rolloffMode = audioSource.rolloffMode;
            mouthVoice.dopplerLevel = audioSource.dopplerLevel;
            mouthVoice.priority = audioSource.priority;
            return mouthVoice;
        }

        // Trova l'osso della bocca (o usa mouthAnchor se assegnato) per posizionare l'audio 3D.
        private Transform ResolveMouthAnchor()
        {
            if (mouthAnchor)
                return mouthAnchor;
            if (resolvedMouth)
                return resolvedMouth;
            if (!animatedModel)
                return null;

            foreach (var child in animatedModel.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == "headtop")
                {
                    resolvedMouth = child;
                    break;
                }
            }

            return resolvedMouth;
        }

        private void SyncVoiceToMouth()
        {
            var mouth = ResolveMouthAnchor();
            if (mouth && mouthVoice)
                mouthVoice.transform.position = mouth.position;
        }
    }
}
