using System.Collections.Generic;
using FossilAR.Audio;
using UnityEngine;

namespace FossilAR.Triceratops
{
    // Dopo il ruggito anima respiro, testa e coda a partire dalla posa in piedi.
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

        private struct BoneRest
        {
            public Transform Transform;
            public Quaternion LocalRotation;
        }

        private TriceratopsReward reward;
        private BoneRest neckBone;
        private BoneRest headTopBone;
        private BoneRest headBotBone;
        private readonly List<BoneRest> tailBones = new(5);

        private Transform modelRoot;
        private Vector3 restRightLocal;
        private float idleStartedAt;
        private float nextSoundAt;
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

        // Salva la posa finale del ruggito e avvia l'ingresso graduale nei movimenti a riposo.
        private void HandleRewardFinished()
        {
            if (!reward || !reward.AnimatedModel)
                return;

            CaptureStandingPose(reward.AnimatedModel.transform);
            idleStartedAt = Time.time;
            ScheduleNextIdleSound(initial: true);
            idleActive = neckBone.Transform || headTopBone.Transform || tailBones.Count > 0;
        }

        // Applica alle ossa le rotazioni calcolate da TriceratopsIdleMotion.
        private void LateUpdate()
        {
            if (!idleActive || !modelRoot || !modelRoot.gameObject.activeInHierarchy)
                return;

            float elapsed = Time.time - idleStartedAt;
            var pose = TriceratopsIdleMotion.Evaluate(
                elapsed,
                blendInDuration,
                breathFrequencyHz,
                lookFrequencyHz,
                tailFrequencyHz,
                breathAmplitudeDegrees,
                lookAmplitudeDegrees);

            Vector3 up = modelRoot.up;
            Vector3 right = modelRoot.TransformDirection(restRightLocal).normalized;

            ApplyBoneDelta(neckBone, up, right, pose.NeckYaw, pose.NeckPitch);
            ApplyBoneDelta(headTopBone, up, right, pose.HeadYaw, pose.HeadPitch);
            ApplyBoneDelta(headBotBone, up, right, pose.HeadYaw, pose.HeadPitch + pose.JawPitch);

            for (int i = 0; i < tailBones.Count; i++)
            {
                float yaw = TriceratopsIdleMotion.EvaluateTailSegmentYaw(
                    pose.TailPhaseRadians, i, tailSegmentAmplitudeDegrees, pose.BlendWeight);
                ApplyBoneDelta(tailBones[i], up, right, yaw, 0f);
            }

            if (idleSoundCue && idleSoundCue.HasClip && Time.time >= nextSoundAt)
            {
                PlayIdleSound();
                ScheduleNextIdleSound(initial: false);
            }
        }

        // Trova le ossa per nome e usa la direzione dalla coda alla testa come riferimento.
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

        // Parte dalla rotazione salvata per evitare che i movimenti si accumulino fra i frame.
        private static void ApplyBoneDelta(BoneRest bone, Vector3 worldUp, Vector3 worldRight, float yawDeg, float pitchDeg)
        {
            if (!bone.Transform || !bone.Transform.parent)
                return;

            Quaternion baseWorld = bone.Transform.parent.rotation * bone.LocalRotation;
            Quaternion delta = Quaternion.AngleAxis(yawDeg, worldUp) * Quaternion.AngleAxis(pitchDeg, worldRight);
            bone.Transform.rotation = delta * baseWorld;
        }

        // Riproduce il suono 3D dalla testa, con il collo come riferimento di riserva.
        private void PlayIdleSound()
        {
            Vector3 pos = headTopBone.Transform ? headTopBone.Transform.position :
                          neckBone.Transform ? neckBone.Transform.position : transform.position;
            var player = SoundEffectPlayer.Resolve(soundPlayer);
            if (player)
                player.Play(idleSoundCue, pos);
        }

        // Il primo suono arriva prima. I successivi sono distanziati nell'intervallo dell'Inspector.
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
            {
                if (bone.name == targetName)
                    return bone;
            }

            return null;
        }
    }
}
