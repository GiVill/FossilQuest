using System;
using FossilAR.Audio;
using UnityEngine;
using UnityEngine.Events;

namespace FossilAR.Excavation
{
    [DisallowMultipleComponent]
    public sealed class TriceratopsRewardSequence : MonoBehaviour
    {
        [SerializeField] GameObject animatedModel;
        [SerializeField] Animator animator;
        [Tooltip("Opzionale: bone della testa/bocca da seguire in 3D. Se vuoto cerca automaticamente 'headtop'.")]
        [SerializeField] Transform mouthAnchor;
        [Tooltip("Facoltativo: scricchiolio delle ossa riprodotto quando il Triceratopo si alza (stato RiseUp).")]
        [SerializeField] AudioClip riseUpSound;
        [SerializeField, Range(0f, 1f)] float riseUpVolume = 0.85f;
        [Tooltip("Facoltativo: l'animazione non include una registrazione audio del ruggito.")]
        [SerializeField] AudioClip roarSound;
        [SerializeField, Range(0f, 1f)] float roarVolume = 1f;
        [Tooltip("Ritardo in secondi dall'ingresso nello stato Roar (la bocca in Triceratops_Animated inizia ad aprirsi attorno a 1,05 s dopo il raccordo).")]
        [SerializeField, Min(0f)] float roarDelay = 1.05f;
        [Tooltip("Distanza 3D minima a pieno volume (6 m copre bene tutta la zona davanti alla pedana).")]
        [SerializeField, Min(0.5f)] float fullVolumeDistance = 6f;
        [SerializeField, Min(2f)] float maxAudibleDistance = 30f;
        [SerializeField] AudioSource audioSource;
        [SerializeField] UnityEvent onRoarStarted = new UnityEvent();
        [SerializeField] UnityEvent onRewardFinished = new UnityEvent();

        static readonly int Rise = Animator.StringToHash("Base Layer.RiseUp");
        static readonly int Roar = Animator.StringToHash("Base Layer.Roar");

        bool began, roarStarted, roarSoundPlayed, finished, invalidReported;
        float roarEnteredAt;
        Transform resolvedMouth;
        AudioSource mouthVoice;

        public event Action RiseUpStarted;
        public event Action RewardFinished;
        public GameObject AnimatedModel => animatedModel;
        public Animator Animator => animator;
        public Transform MouthAnchor => ResolveMouthAnchor();
        public bool HasStarted => began;

        public void Prepare()
        {
            if (!began && animatedModel != null)
                animatedModel.SetActive(false);
        }

        public bool Begin()
        {
            if (began)
                return true;
            if (animatedModel == null || animator == null || animator.runtimeAnimatorController == null)
            {
                if (!invalidReported)
                {
                    Debug.LogError("Triceratops: manca il modello animato o il controller del premio.", this);
                    invalidReported = true;
                }
                return false;
            }

            began = true;
            animatedModel.SetActive(true);
            animator.enabled = true;
            animator.applyRootMotion = false;
            animator.speed = 1f;
            animator.Rebind();
            animator.Play(Rise, 0, 0f);
            animator.Update(0f);

            SyncVoiceToMouth();
            PlayClip(riseUpSound, riseUpVolume);
            RiseUpStarted?.Invoke();
            Debug.Log("Triceratops: premio RiseUp → Roar.", this);
            return true;
        }

        void Update() => EvaluateSequence();

        void LateUpdate()
        {
            if (began && mouthVoice && mouthVoice.isPlaying)
                SyncVoiceToMouth();
        }

        public void EvaluateSequence()
        {
            if (!began || finished || animator == null || !animator.isActiveAndEnabled)
                return;

            var state = animator.GetCurrentAnimatorStateInfo(0);
            if (state.fullPathHash != Roar)
                return;

            if (!roarStarted)
            {
                roarStarted = true;
                roarEnteredAt = Time.time;
                onRoarStarted.Invoke();
            }

            if (!roarSoundPlayed && Time.time - roarEnteredAt >= roarDelay)
            {
                roarSoundPlayed = true;
                SyncVoiceToMouth();
                PlayClip(roarSound, roarVolume, "Roar");
            }

            if (state.normalizedTime < 1f)
                return;

            if (!roarSoundPlayed)
            {
                roarSoundPlayed = true;
                SyncVoiceToMouth();
                PlayClip(roarSound, roarVolume, "Roar");
            }

            // Hold the final standing pose even if the original imported clip loops.
            animator.Play(Roar, 0, .99999f);
            animator.Update(0f);
            animator.speed = 0f;
            finished = true;
            RewardFinished?.Invoke();
            onRewardFinished.Invoke();
        }

        void PlayClip(AudioClip clip, float volume, string label = null)
        {
            var voice = ResolveVoice();
            if (voice == null)
            {
                Debug.LogWarning($"TriceratopsRewardSequence: manca l'AudioSource per riprodurre {label ?? "audio"}.", this);
                return;
            }
            if (clip == null)
            {
                Debug.LogWarning($"TriceratopsRewardSequence: clip audio non assegnata per {label ?? "audio"}.", this);
                return;
            }
            if (volume <= 0f)
                return;

            if (clip.loadState == AudioDataLoadState.Unloaded)
                clip.LoadAudioData();

            SyncVoiceToMouth();
            voice.minDistance = Mathf.Max(0.5f, fullVolumeDistance);
            voice.maxDistance = Mathf.Max(voice.minDistance + 1f, maxAudibleDistance);
            voice.spatialize = SoundPlaybackRules.ShouldSpatialize(
                true, voice.spatialBlend, AudioSettings.GetSpatializerPluginName());
            voice.PlayOneShot(clip, Mathf.Clamp01(volume));

            if (!string.IsNullOrEmpty(label))
                Debug.Log($"Triceratops: {label} riprodotto ({clip.name}, pos={voice.transform.position:F2}, minDist={voice.minDistance:F1}m).", this);
        }

        AudioSource ResolveVoice()
        {
            if (mouthVoice)
                return mouthVoice;

            if (!audioSource)
                return null;

            // Keep AssemblyGameplay stationary by using a dedicated child AudioSource that follows the head bone.
            if (audioSource.gameObject == gameObject)
            {
                var emitter = new GameObject("Triceratops_MouthVoice");
                emitter.transform.SetParent(transform, false);
                mouthVoice = emitter.AddComponent<AudioSource>();
                mouthVoice.playOnAwake = false;
                mouthVoice.loop = false;
                mouthVoice.outputAudioMixerGroup = audioSource.outputAudioMixerGroup;
                mouthVoice.spatialBlend = audioSource.spatialBlend;
                mouthVoice.minDistance = audioSource.minDistance;
                mouthVoice.maxDistance = audioSource.maxDistance;
                mouthVoice.rolloffMode = audioSource.rolloffMode;
                mouthVoice.dopplerLevel = audioSource.dopplerLevel;
                mouthVoice.priority = audioSource.priority;
                return mouthVoice;
            }

            mouthVoice = audioSource;
            return mouthVoice;
        }

        Transform ResolveMouthAnchor()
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

        void SyncVoiceToMouth()
        {
            var mouth = ResolveMouthAnchor();
            if (mouth && mouthVoice)
                mouthVoice.transform.position = mouth.position;
        }

        [ContextMenu("Test/Riproduci RiseUp ossa (Play Mode)")]
        void TestRiseUpAudio()
        {
            if (!Application.isPlaying) { Debug.Log("Avvia Play Mode per provare RiseUp.", this); return; }
            PlayClip(riseUpSound, riseUpVolume, "RiseUp (test)");
        }

        [ContextMenu("Test/Riproduci Roar (Play Mode)")]
        void TestRoarAudio()
        {
            if (!Application.isPlaying) { Debug.Log("Avvia Play Mode per provare Roar.", this); return; }
            PlayClip(roarSound, roarVolume, "Roar (test)");
        }

        [ContextMenu("Test/Avvia sequenza premio completa (Play Mode)")]
        void TestFullReward()
        {
            if (!Application.isPlaying) { Debug.Log("Avvia Play Mode per avviare RiseUp → Roar → Idle.", this); return; }
            began = roarStarted = roarSoundPlayed = finished = false;
            Begin();
        }
    }
}
