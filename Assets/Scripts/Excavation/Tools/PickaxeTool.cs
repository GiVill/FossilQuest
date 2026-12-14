using System;
using UnityEngine;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Piccone da scavo: rileva un colpo verso il basso abbastanza veloce lungo la traiettoria
    /// della punta e colpisce la prima BreakableExcavationRock esposta, richiedendo di rialzare
    /// il piccone prima del colpo successivo.
    /// </summary>
    public sealed class PickaxeTool : ExcavationToolBase
    {
        // Evento ascoltato da PickaxeAudio e dagli aiuti UI (punto d'impatto + esito colpo/rottura).
        public event Action<Vector3, RockStrikeOutcome> Struck;

        // Piccolo margine oltre la traiettoria del frame per intercettare il contatto della punta.
        private const float TipReach = 0.032f;

        [Header("Riferimenti")]
        [SerializeField] private StratifiedDigSite stratifiedSite;
        [SerializeField] private Transform toolTip;

        [Header("Colpo")]
        [Tooltip("Velocità minima della punta verso il basso, in metri al secondo.")]
        [SerializeField, Min(0.01f)] private float minimumSpeed = 0.2f;
        [Tooltip("Di quanto rialzare la punta dopo un colpo, in metri.")]
        [SerializeField, Min(0.01f)] private float liftToRearm = 0.05f;

        [Header("Vibrazione")]
        [SerializeField] private bool enableHaptics = true;
        [SerializeField, Range(0f, 1f)] private float hitHapticAmplitude = 0.18f;
        [SerializeField, Min(0.01f)] private float hitHapticDuration = 0.035f;

        // Buffer preallocati per raycast e overlap senza allocazioni di memoria a ogni frame.
        private readonly RaycastHit[] probeHits = new RaycastHit[16];
        private readonly Collider[] overlapHits = new Collider[32];
        // Quota minima (Y) che la punta deve superare verso l'alto dopo un colpo per riarmare il piccone.
        private float? rearmHeight;

        protected override Transform ToolTip => toolTip;
        protected override float MaxSampleDeltaTime => 0.25f;

        private void Reset() => toolTip = transform.Find("ToolTip");

        protected override void OnToolAwake()
        {
            if (!stratifiedSite)
                stratifiedSite = FindFirstObjectByType<StratifiedDigSite>();
        }

        protected override void OnToolEquipped() => rearmHeight = null;
        protected override void OnToolStoppedHolding() => rearmHeight = null;
        protected override void OnToolNotReady() => rearmHeight = null;

        // Verifica la velocità verso il basso della punta e cerca una roccia lungo il tratto percorso.
        // Dopo ogni colpo il giocatore deve rialzare la punta di 'liftToRearm' per poter colpire ancora.
        protected override void OnToolTick(float deltaTime)
        {
            if (!stratifiedSite || !stratifiedSite.isActiveAndEnabled)
                return;

            if (!TrySampleTipMotion(out var from, out var to, out var delta, out float dt))
                return;

            if (rearmHeight.HasValue)
            {
                if (to.y >= rearmHeight.Value)
                    rearmHeight = null;
                return;
            }

            float downwardSpeed = -delta.y / dt;
            if (downwardSpeed < minimumSpeed || !TryFindRockOnStroke(from, to, out var rock, out var hitPoint))
                return;

            var outcome = rock.Strike(hitPoint);
            if (outcome == RockStrikeOutcome.None)
                return;

            rearmHeight = to.y + liftToRearm;
            if (enableHaptics)
                SendHaptic(hitHapticAmplitude, hitHapticDuration);
            Struck?.Invoke(hitPoint, outcome);
        }

        // Lancia un raycast lungo il movimento della punta; se è già dentro la roccia usa un controllo a sfera.
        // Conta solo il primo ostacolo valido, così terra o pareti davanti alla roccia bloccano il colpo.
        private bool TryFindRockOnStroke(Vector3 from, Vector3 to, out BreakableExcavationRock rock, out Vector3 hitPoint)
        {
            rock = null;
            hitPoint = to;
            var stroke = to - from;
            if (stroke.sqrMagnitude < 0.000001f)
                return false;

            int mask = stratifiedSite.RockRaycastMask;
            int hitCount = Physics.RaycastNonAlloc(
                from,
                stroke.normalized,
                probeHits,
                stroke.magnitude + TipReach,
                mask,
                QueryTriggerInteraction.Ignore);

            int closestIndex = -1;
            float smallestDistance = float.PositiveInfinity;
            for (int i = 0; i < hitCount; i++)
            {
                if (IsIgnoredToolCollider(probeHits[i].collider))
                    continue;

                if (probeHits[i].distance < smallestDistance)
                {
                    smallestDistance = probeHits[i].distance;
                    closestIndex = i;
                }
            }

            if (closestIndex >= 0)
            {
                var hit = probeHits[closestIndex];
                var candidate = hit.collider.GetComponentInParent<BreakableExcavationRock>();
                if (!candidate || !candidate.IsImpactSurface(hit.collider))
                    return false;

                rock = candidate;
                hitPoint = hit.point;
                return true;
            }

            // Fallback se il colpo inizia con la punta già a contatto con la roccia.
            int overlapCount = Physics.OverlapSphereNonAlloc(to, TipReach, overlapHits, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < overlapCount; i++)
            {
                var col = overlapHits[i];
                if (IsIgnoredToolCollider(col))
                    continue;

                var candidate = col.GetComponentInParent<BreakableExcavationRock>();
                if (!candidate || !candidate.IsImpactSurface(col))
                    continue;

                rock = candidate;
                hitPoint = col.ClosestPoint(to);
                return true;
            }

            return false;
        }

        // Ignora i collider del piccone stesso e degli altri attrezzi di scavo durante il raycast.
        private bool IsIgnoredToolCollider(Collider collider) =>
            !collider ||
            collider.transform == transform ||
            collider.transform.IsChildOf(transform) ||
            collider.GetComponentInParent<ExcavationToolBase>();

        private void OnDrawGizmosSelected()
        {
            if (!toolTip)
                return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(toolTip.position, 0.025f);
        }
    }
}
