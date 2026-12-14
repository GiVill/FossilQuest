using System.Collections.Generic;
using FossilAR.Audio;
using UnityEngine;

namespace FossilAR.Triceratops
{
    /// <summary>
    /// Animazione procedurale a riposo del Triceratopo: si attiva al termine di TriceratopsReward
    /// e applica oscillazioni sinusoidali a respiro, collo/testa e segmenti della coda con ingresso graduale.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(TriceratopsReward))]
    public sealed class TriceratopsIdle : MonoBehaviour
    {
        private static readonly string[] TailBoneNames =
        {
            "Tail", "Tail.018", "Tail.001", "Tail.011", "Tail.010"
        };

        [Header("Movimento Idle in piedi")]
        [SerializeField, Min(0.1f)] private float blendInDuration = 1.25f;
        [SerializeField, Min(0.05f)] private float breathFrequencyHz = 0.20f;
        [SerializeField, Range(0f, 6f)] private float breathAmplitudeDegrees = 1.8f;
        [SerializeField, Min(0.02f)] private float lookFrequencyHz = 0.085f;
        [SerializeField, Range(0f, 18f)] private float lookAmplitudeDegrees = 10f;
        [SerializeField, Min(0.05f)] private float tailFrequencyHz = 0.24f;
        [SerializeField, Range(0f, 8f)] private float tailSegmentAmplitudeDegrees = 2.6f;

        [Header("Suoni leggeri in Idle")]
        [Tooltip("Suoni discreti riprodotti dalla testa ogni tot secondi (es. lieve assestamento osseo o sbuffo nasale).")]
        [SerializeField] private SoundCue idleSoundCue;
        [Tooltip("Opzionale: lascia vuoto per usare automaticamente il SoundEffectPlayer in scena.")]
        [SerializeField] private SoundEffectPlayer soundPlayer;
        [SerializeField, Min(2f)] private float minSoundInterval = 10f;
        [SerializeField, Min(3f)] private float maxSoundInterval = 18f;

        // Posa di riposo di un singolo osso catturata alla fine dell'animazione di ruggito.
        private struct BoneRest
        {
            public Transform Transform;
            public Quaternion LocalRotation;
        }

        private TriceratopsReward reward;
        private BoneRest neckBone;                      // Osso del collo (oscilla con respiro e sguardo).
        private BoneRest headTopBone;                   // Parte superiore del cranio.
        private BoneRest headBotBone;                   // Mandibola (si apre leggermente col respiro).
        private readonly List<BoneRest> tailBones = new(5); // Segmenti della coda in ordine dalla base alla punta.

        private Transform modelRoot;                    // Root del modello animato su cui calcolare gli assi su/destra.
        private Vector3 restRightLocal;                 // Asse "destra" locale ricavato dalla direzione coda -> testa.
        private float idleStartedAt;                    // Istante di avvio dell'idle (per il blend-in graduale).
        private float nextSoundAt;                      // Istante del prossimo suono leggero in idle.
        private bool idleActive;

        private void OnEnable()
        {
            reward = GetComponent<TriceratopsReward>();
            if (reward)
                reward.RewardFinished += HandleRewardFinished;
        }

        private void OnDisable()
        {
            if (reward)
                reward.RewardFinished -= HandleRewardFinished;
            idleActive = false;
        }

        // Cattura la posa finale del ruggito come posa di riposo e avvia l'animazione idle.
        private void HandleRewardFinished()
        {
            if (!reward || !reward.AnimatedModel)
                return;

            CaptureStandingPose(reward.AnimatedModel.transform);
            idleStartedAt = Time.time;
            ScheduleNextIdleSound(initial: true);
            idleActive = neckBone.Transform || headTopBone.Transform || tailBones.Count > 0;
        }

        // Calcola le onde di respiro, sguardo e coda e le applica sopra la posa di riposo delle ossa.
        private void LateUpdate()
        {
            if (!idleActive || !modelRoot || !modelRoot.gameObject.activeInHierarchy)
                return;

            float elapsed = Time.time - idleStartedAt;
            float weight = ComputeBlendWeight(elapsed);
            if (weight > 0f)
            {
                float twoPi = Mathf.PI * 2f;
                float breathWave = Mathf.Sin(twoPi * breathFrequencyHz * elapsed);
                // Due frequenze sovrapposte rendono il movimento della testa meno meccanico.
                float lookWave = 0.65f * Mathf.Sin(twoPi * lookFrequencyHz * elapsed)
                               + 0.35f * Mathf.Sin(twoPi * lookFrequencyHz * 0.43f * elapsed + 1.1f);

                float neckPitch = breathWave * breathAmplitudeDegrees * weight;
                float headPitch = -breathWave * (breathAmplitudeDegrees * 0.55f) * weight;
                float jawPitch = (0.5f + 0.5f * breathWave) * (breathAmplitudeDegrees * 1.1f) * weight;
                float neckYaw = lookWave * (lookAmplitudeDegrees * 0.48f) * weight;
                float headYaw = lookWave * (lookAmplitudeDegrees * 0.52f) * weight;

                Vector3 up = modelRoot.up;
                Vector3 right = modelRoot.TransformDirection(restRightLocal).normalized;

                ApplyBoneDelta(neckBone, up, right, neckYaw, neckPitch);
                ApplyBoneDelta(headTopBone, up, right, headYaw, headPitch);
                ApplyBoneDelta(headBotBone, up, right, headYaw, headPitch + jawPitch);

                // Ogni segmento della coda è sfasato rispetto al precedente per propagare l'onda.
                float tailPhase = twoPi * tailFrequencyHz * elapsed;
                for (int i = 0; i < tailBones.Count; i++)
                {
                    float yaw = Mathf.Sin(tailPhase - i * 0.55f) * tailSegmentAmplitudeDegrees * weight;
                    ApplyBoneDelta(tailBones[i], up, right, yaw, 0f);
                }
            }

            if (idleSoundCue && idleSoundCue.HasClip && Time.time >= nextSoundAt)
            {
                PlayIdleSound();
                ScheduleNextIdleSound(initial: false);
            }
        }

        // Curva smoothstep (0 -> 1) per far entrare gradualmente il movimento idle senza scatti.
        private float ComputeBlendWeight(float elapsed)
        {
            if (elapsed <= 0f)
                return 0f;
            if (blendInDuration <= 0f)
                return 1f;

            float t = Mathf.Clamp01(elapsed / blendInDuration);
            return t * t * (3f - 2f * t);
        }

        // Individua le ossa dello scheletro per nome e ricava l'asse laterale (destra) dalla linea coda -> testa.
        private void CaptureStandingPose(Transform root)
        {
            modelRoot = root;
            tailBones.Clear();

            var bones = root.GetComponentsInChildren<Transform>(true);
            neckBone = CaptureBone(FindBoneByName(bones, "neck"));
            headTopBone = CaptureBone(FindBoneByName(bones, "headtop"));
            headBotBone = CaptureBone(FindBoneByName(bones, "headbot"));

            for (int i = 0; i < TailBoneNames.Length; i++)
            {
                var bone = FindBoneByName(bones, TailBoneNames[i]);
                if (bone)
                    tailBones.Add(CaptureBone(bone));
            }

            Vector3 worldForward = root.forward;
            if (headTopBone.Transform && tailBones.Count > 0 && tailBones[0].Transform)
            {
                Vector3 span = Vector3.ProjectOnPlane(
                    headTopBone.Transform.position - tailBones[0].Transform.position, root.up);
                if (span.sqrMagnitude > 0.01f)
                    worldForward = span.normalized;
            }

            Vector3 worldRight = Vector3.Cross(root.up, worldForward).normalized;
            if (worldRight.sqrMagnitude < 0.01f)
                worldRight = root.right;

            restRightLocal = root.InverseTransformDirection(worldRight).normalized;
        }

        private static BoneRest CaptureBone(Transform bone) =>
            new()
            {
                Transform = bone,
                LocalRotation = bone ? bone.localRotation : Quaternion.identity
            };

        // Applica la rotazione a partire dalla posa salvata per non accumulare errori tra frame.
        private static void ApplyBoneDelta(BoneRest bone, Vector3 worldUp, Vector3 worldRight, float yawDeg, float pitchDeg)
        {
            if (!bone.Transform || !bone.Transform.parent)
                return;

            Quaternion baseWorld = bone.Transform.parent.rotation * bone.LocalRotation;
            Quaternion delta = Quaternion.AngleAxis(yawDeg, worldUp) * Quaternion.AngleAxis(pitchDeg, worldRight);
            bone.Transform.rotation = delta * baseWorld;
        }

        // Riproduce il suono leggero in 3D dalla testa del Triceratopo (o dal collo come fallback).
        private void PlayIdleSound()
        {
            Vector3 pos = headTopBone.Transform ? headTopBone.Transform.position :
                          neckBone.Transform ? neckBone.Transform.position : transform.position;
            SoundEffectPlayer.PlayAt(idleSoundCue, pos, soundPlayer);
        }

        // Pianifica il prossimo suono in idle a un intervallo casuale (il primo arriva leggermente prima).
        private void ScheduleNextIdleSound(bool initial)
        {
            float min = Mathf.Max(2f, minSoundInterval);
            float max = Mathf.Max(min + 0.5f, maxSoundInterval);
            float delay = initial ? Random.Range(min * 0.6f, min) : Random.Range(min, max);
            nextSoundAt = Time.time + delay;
        }

        private static Transform FindBoneByName(Transform[] bones, string targetName)
        {
            foreach (var bone in bones)
                if (bone.name == targetName)
                    return bone;
            return null;
        }
    }
}
