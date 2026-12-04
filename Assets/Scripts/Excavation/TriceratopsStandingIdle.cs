using System.Collections.Generic;
using FossilAR.Audio;
using UnityEngine;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Adds a subtle, organic standing Idle (breathing, calm head look-around, gentle tail sway
    /// and occasional quiet bone-settle/breath sounds from the head) once Roar finishes.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(TriceratopsRewardSequence))]
    public sealed class TriceratopsStandingIdle : MonoBehaviour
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

        private TriceratopsRewardSequence reward;
        private BoneRest neckBone;
        private BoneRest headTopBone;
        private BoneRest headBotBone;
        private readonly List<BoneRest> tailBones = new(5);

        private Transform modelRoot;
        private Vector3 restRightLocal;
        private float idleStartedAt;
        private float nextSoundAt;

        public bool IsIdleActive { get; private set; }

        private void Awake()
        {
            reward = GetComponent<TriceratopsRewardSequence>();
        }

        private void OnEnable()
        {
            if (!reward)
                reward = GetComponent<TriceratopsRewardSequence>();

            if (reward)
                reward.RewardFinished += HandleRewardFinished;
        }

        private void OnDisable()
        {
            if (reward)
                reward.RewardFinished -= HandleRewardFinished;

            IsIdleActive = false;
        }

        private void HandleRewardFinished()
        {
            if (!reward || !reward.AnimatedModel)
                return;

            CaptureStandingPose(reward.AnimatedModel.transform);
            idleStartedAt = Time.time;
            ScheduleNextIdleSound(initial: true);
            IsIdleActive = neckBone.Transform || headTopBone.Transform || tailBones.Count > 0;
        }

        private void LateUpdate()
        {
            if (!IsIdleActive || !modelRoot || !modelRoot.gameObject.activeInHierarchy)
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

        private void CaptureStandingPose(Transform root)
        {
            modelRoot = root;
            tailBones.Clear();

            neckBone = CaptureBone(FindBoneByName(root, "neck"));
            headTopBone = CaptureBone(FindBoneByName(root, "headtop"));
            headBotBone = CaptureBone(FindBoneByName(root, "headbot"));

            for (int i = 0; i < TailBoneNames.Length; i++)
            {
                var bone = FindBoneByName(root, TailBoneNames[i]);
                if (bone)
                    tailBones.Add(CaptureBone(bone));
            }

            // Self-calibrate forward/right from head and tail positions so rotations are always anatomically right.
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

        private static void ApplyBoneDelta(BoneRest bone, Vector3 worldUp, Vector3 worldRight, float yawDeg, float pitchDeg)
        {
            if (!bone.Transform || !bone.Transform.parent)
                return;

            Quaternion baseWorld = bone.Transform.parent.rotation * bone.LocalRotation;
            Quaternion delta = Quaternion.AngleAxis(yawDeg, worldUp) * Quaternion.AngleAxis(pitchDeg, worldRight);
            bone.Transform.rotation = delta * baseWorld;
        }

        private void PlayIdleSound()
        {
            if (!idleSoundCue || !idleSoundCue.HasClip)
                return;

            Vector3 pos = headTopBone.Transform ? headTopBone.Transform.position :
                          neckBone.Transform ? neckBone.Transform.position : transform.position;
            var player = SoundEffectPlayer.Resolve(soundPlayer);
            if (player)
                player.Play(idleSoundCue, pos);
        }

        private void ScheduleNextIdleSound(bool initial)
        {
            float min = Mathf.Max(2f, minSoundInterval);
            float max = Mathf.Max(min + 0.5f, maxSoundInterval);
            float delay = initial ? Random.Range(min * 0.6f, min) : Random.Range(min, max);
            nextSoundAt = Time.time + delay;
        }

        private static Transform FindBoneByName(Transform root, string targetName)
        {
            if (!root || string.IsNullOrEmpty(targetName))
                return null;

            foreach (var child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == targetName)
                    return child;
            }

            return null;
        }

        [ContextMenu("Test/Riproduci suono Idle (Play Mode)")]
        private void TestIdleSound()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("TriceratopsStandingIdle: avvia Play Mode per provare il suono Idle.", this);
                return;
            }

            PlayIdleSound();
        }
    }
}
