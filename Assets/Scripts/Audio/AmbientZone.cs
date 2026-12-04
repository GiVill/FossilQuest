using System.Collections.Generic;
using UnityEngine;

namespace FossilAR.Audio
{
    /// <summary>
    /// Marks a box-shaped spatial region that activates an AmbientTrack when the VR listener is inside.
    /// Uses pure Transform math (no physics collider or Rigidbody needed).
    /// </summary>
    public sealed class AmbientZone : MonoBehaviour
    {
        private static readonly List<AmbientZone> activeZones = new();

        [SerializeField] private AmbientTrack track;
        [Tooltip("Opzionale: suono dei passi usato quando il giocatore cammina dentro questa zona (es. piastrelle nel museo).")]
        [SerializeField] private SoundCue footstepCue;
        [Tooltip("In caso di zone sovrapposte vince la priorità più alta.")]
        [SerializeField] private int priority = 10;
        [SerializeField] private Vector3 center = Vector3.zero;
        [SerializeField] private Vector3 size = new(10f, 5f, 10f);
        [SerializeField] private Color gizmoColor = new(0.2f, 0.78f, 0.85f, 0.16f);

        public static IReadOnlyList<AmbientZone> ActiveZones => activeZones;
        public AmbientTrack Track => track;
        public SoundCue FootstepCue => footstepCue;
        public int Priority => priority;
        public Vector3 Center => center;
        public Vector3 Size => size;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => activeZones.Clear();

        private void OnEnable()
        {
            if (!activeZones.Contains(this))
                activeZones.Add(this);
        }

        private void OnDisable()
        {
            activeZones.Remove(this);
        }

        private void OnDestroy()
        {
            activeZones.Remove(this);
        }

        public bool ContainsPoint(Vector3 worldPoint)
        {
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            return AmbientZoneRules.ContainsLocalPoint(local, center, size);
        }

        private void OnValidate()
        {
            size.x = Mathf.Max(0.1f, size.x);
            size.y = Mathf.Max(0.1f, size.y);
            size.z = Mathf.Max(0.1f, size.z);
        }

        private void OnDrawGizmos()
        {
            DrawZoneGizmo(selected: false);
        }

        private void OnDrawGizmosSelected()
        {
            DrawZoneGizmo(selected: true);
        }

        private void DrawZoneGizmo(bool selected)
        {
            Matrix4x4 previous = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;

            if (selected)
            {
                Gizmos.color = gizmoColor;
                Gizmos.DrawCube(center, size);
            }

            Color wire = gizmoColor;
            wire.a = selected ? 0.9f : 0.35f;
            Gizmos.color = wire;
            Gizmos.DrawWireCube(center, size);

            Gizmos.matrix = previous;
        }
    }
}
