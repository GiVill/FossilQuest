using Unity.XR.CoreUtils;
using UnityEngine;

namespace FossilAR.Audio
{
    /// <summary>
    /// Plays 3D footstep SoundCues beneath the VR player's feet based on horizontal walking distance.
    /// Automatically switches surface cue when entering an AmbientZone that specifies a FootstepCue.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerFootstepAudio : MonoBehaviour
    {
        [Header("Suoni superfici")]
        [Tooltip("Suono dei passi predefinito fuori dalle zone interne (es. ghiaia/terreno nel cortile).")]
        [SerializeField] private SoundCue defaultFootstepCue;
        [Tooltip("Opzionale: lascia vuoto per usare automaticamente il SoundEffectPlayer in scena.")]
        [SerializeField] private SoundEffectPlayer soundPlayer;

        [Header("Riferimenti rig XR (facoltativi)")]
        [Tooltip("Testa/camera XR da tracciare. Se vuoto viene risolta automaticamente dall'XROrigin o dall'AudioListener.")]
        [SerializeField] private Transform headTransform;
        [Tooltip("Transform di base a livello pavimento (XROrigin). Se vuoto stima il pavimento sotto la testa.")]
        [SerializeField] private Transform floorReference;

        [Header("Cadenza e filtri VR")]
        [Tooltip("Distanza orizzontale tra un passo e il successivo (metri).")]
        [SerializeField, Min(0.2f)] private float strideDistance = 0.88f;
        [Tooltip("Velocità minima orizzontale (m/s) per contare una camminata, ignorando oscillazioni sul posto.")]
        [SerializeField, Min(0.05f)] private float minimumWalkSpeed = 0.40f;
        [Tooltip("Scarta salti in un singolo frame (es. teletrasporto).")]
        [SerializeField, Min(0.1f)] private float maxFrameDisplacement = 0.45f;
        [SerializeField, Min(0.05f)] private float idleResetDelay = 0.20f;
        [Tooltip("Leggero scostamento alternato sinistro/destro sotto i piedi per realismo 3D.")]
        [SerializeField, Range(0f, 0.25f)] private float footLateralOffset = 0.12f;

        private readonly FootstepStrideTracker tracker = new();
        private Transform resolvedHead;
        private Transform resolvedFloor;
        private float nextLookupAt;

        private void OnEnable()
        {
            tracker.Reset();
        }

        private void OnDisable()
        {
            tracker.Reset();
        }

        private void LateUpdate()
        {
            Transform head = ResolveHead();
            if (!head)
            {
                tracker.Reset();
                return;
            }

            tracker.StrideDistance = strideDistance;
            tracker.MinimumWalkSpeed = minimumWalkSpeed;
            tracker.MaxFrameDisplacement = maxFrameDisplacement;
            tracker.IdleResetDelay = idleResetDelay;

            if (!tracker.Sample(head.position, Time.deltaTime, isActiveAndEnabled, out int side))
                return;

            Vector3 footPosition = ComputeFootPosition(head, side);
            SoundCue cue = ResolveSurfaceCue(head.position);
            PlayStep(cue, footPosition);
        }

        private Vector3 ComputeFootPosition(Transform head, int side)
        {
            Transform floor = ResolveFloor();
            float floorY = floor ? floor.position.y + 0.05f : head.position.y - 1.55f;

            Vector3 lateral = Vector3.ProjectOnPlane(head.right, Vector3.up);
            if (lateral.sqrMagnitude > 0.001f)
                lateral = lateral.normalized * (side * footLateralOffset);
            else
                lateral = Vector3.zero;

            return new Vector3(head.position.x + lateral.x, floorY, head.position.z + lateral.z);
        }

        private SoundCue ResolveSurfaceCue(Vector3 worldPosition)
        {
            var zones = AmbientZone.ActiveZones;
            SoundCue best = null;
            int bestPriority = int.MinValue;

            for (int i = 0; i < zones.Count; i++)
            {
                var zone = zones[i];
                if (!zone || !zone.FootstepCue || !zone.FootstepCue.HasClip || !zone.ContainsPoint(worldPosition))
                    continue;

                if (best == null || zone.Priority > bestPriority)
                {
                    best = zone.FootstepCue;
                    bestPriority = zone.Priority;
                }
            }

            return best != null ? best : defaultFootstepCue;
        }

        private void PlayStep(SoundCue cue, Vector3 position)
        {
            if (!cue || !cue.HasClip)
                return;

            var player = SoundEffectPlayer.Resolve(soundPlayer);
            if (player)
                player.Play(cue, position);
        }

        private Transform ResolveHead()
        {
            if (headTransform)
                return headTransform;

            if (resolvedHead && resolvedHead.gameObject.activeInHierarchy)
                return resolvedHead;

            TryResolveRig();
            return resolvedHead;
        }

        private Transform ResolveFloor()
        {
            if (floorReference)
                return floorReference;

            if (resolvedFloor && resolvedFloor.gameObject.activeInHierarchy)
                return resolvedFloor;

            TryResolveRig();
            return resolvedFloor;
        }

        private void TryResolveRig()
        {
            if (Time.unscaledTime < nextLookupAt)
                return;

            nextLookupAt = Time.unscaledTime + 0.5f;

            var origin = FindFirstObjectByType<XROrigin>();
            if (origin)
            {
                resolvedFloor = origin.transform;
                if (origin.Camera)
                    resolvedHead = origin.Camera.transform;
            }

            if (!resolvedHead)
            {
                var listener = FindFirstObjectByType<AudioListener>();
                if (listener && listener.isActiveAndEnabled)
                    resolvedHead = listener.transform;
                else if (Camera.main)
                    resolvedHead = Camera.main.transform;
            }
        }

        [ContextMenu("Test/Riproduci passo sulla superficie attuale (Play Mode)")]
        private void TestStep()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("PlayerFootstepAudio: avvia Play Mode per provare i passi.", this);
                return;
            }

            Transform head = ResolveHead();
            Vector3 probe = head ? head.position : transform.position;
            Vector3 footPos = head ? ComputeFootPosition(head, 1) : transform.position;
            SoundCue cue = ResolveSurfaceCue(probe);
            PlayStep(cue, footPos);
            Debug.Log($"PlayerFootstepAudio: riprodotto {(cue ? cue.name : "(nessun cue)")}.", this);
        }
    }
}
