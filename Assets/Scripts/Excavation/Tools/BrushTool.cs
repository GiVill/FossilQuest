using System;
using UnityEngine;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Pennello da archeologo: quando la punta si muove sopra un DirtClump di un fossile esposto,
    /// scava una sfera dal suo DirtVolume ed emette polvere e vibrazione aptica.
    /// </summary>
    public sealed class BrushTool : ExcavationToolBase
    {
        // Evento invocato quando una passata rimuove terra o completa la pulizia di un grumo.
        public event Action<Vector3, BrushHitOutcome> Brushed;

        private static readonly Color BrushDustColor = new Color(0.38f, 0.25f, 0.16f, 1f);
        private const float MinimumBrushSpeed = 0.06f;  // Velocità minima della punta (m/s) per contare una passata.

        [Header("Riferimenti")]
        [SerializeField] private Transform tip;

        [Header("Pulizia")]
        [Tooltip("Raggio in metri della sfera di terra scavata attorno alla punta.")]
        [SerializeField, Min(0.02f)] private float brushRadius = 0.115f;
        [Tooltip("Percentuale di terra da rimuovere prima che spariscano i residui.")]
        [SerializeField, Range(1, 100)] private int autoCleanPercent = 90;

        [Header("Feedback")]
        [SerializeField] private bool enableHaptics = true;

        private DigSoilParticles dustParticles;  // Emettitore riutilizzabile per gli sbuffi di polvere.
        private float nextParticleAt;            // Cooldown tra due sbuffi di particelle consecutivi.
        private float nextHapticAt;              // Cooldown tra due micro-vibrazioni aptiche consecutive.

        protected override Transform ToolTip => tip;
        protected override float EquipSettleTime => 0.18f;
        protected override float MaxFrameTravel => 0.35f;

        private void Reset() => tip = FindBrushTip();

        protected override void OnToolAwake()
        {
            if (!tip)
                tip = FindBrushTip();
        }

        private void OnDestroy() => dustParticles?.Dispose();

        // Se la punta si sta muovendo abbastanza veloce, applica la passata a tutti i blocchi di terra attivi.
        protected override void OnToolTick(float deltaTime)
        {
            if (!TrySampleTipMotion(out _, out var brushTip, out var delta, out float dt))
                return;

            if (delta.magnitude / dt < MinimumBrushSpeed)
                return;

            var outcome = ApplyStroke(brushTip);
            if (outcome != BrushHitOutcome.None)
                PlayStrokeFeedback(outcome, brushTip);
        }

        // Applica la sfera di scavo a tutti i DirtClump attivi nella scena vicini alla punta.
        private BrushHitOutcome ApplyStroke(Vector3 brushTip)
        {
            var clumps = DirtClump.ActiveClumps;
            float cleanFraction = autoCleanPercent / 100f;
            var result = BrushHitOutcome.None;

            // Scorre al contrario perché un blocco completamente pulito si rimuove subito dalla lista.
            for (int i = clumps.Count - 1; i >= 0; i--)
            {
                if (i >= clumps.Count)
                    continue;

                var clump = clumps[i];
                if (!clump)
                    continue;

                var outcome = clump.ApplyBrushStroke(brushTip, brushRadius, cleanFraction);
                if (outcome == BrushHitOutcome.Cleared || result == BrushHitOutcome.None)
                    result = outcome;
            }

            return result;
        }

        // Emette sbuffi di polvere e vibrazione aptica (più forti quando un grumo viene eliminato del tutto).
        private void PlayStrokeFeedback(BrushHitOutcome outcome, Vector3 brushTip)
        {
            var towardHandle = transform.position - brushTip;
            var normal = towardHandle.sqrMagnitude > 0.00001f ? towardHandle.normalized : Vector3.up;
            float now = Time.time;
            bool cleared = outcome == BrushHitOutcome.Cleared;

            if (cleared || now >= nextParticleAt)
            {
                dustParticles ??= DigSoilParticles.Create(transform);
                dustParticles?.EmitBurst(brushTip, normal, BrushDustColor, cleared ? 14 : 4, cleared ? 0.72f : 0.45f);
                nextParticleAt = now + (cleared ? 0.08f : 0.06f);
            }

            if (cleared || now >= nextHapticAt)
            {
                if (enableHaptics)
                    SendHaptic(cleared ? 0.2f : 0.065f, cleared ? 0.045f : 0.022f);
                nextHapticAt = now + (cleared ? 0.08f : 0.055f);
            }

            Brushed?.Invoke(brushTip, outcome);
        }

        private Transform FindBrushTip()
        {
            var direct = transform.Find("Brush_Tip");
            if (direct)
                return direct;

            foreach (var child in GetComponentsInChildren<Transform>(true))
                if (child.name == "Brush_Tip")
                    return child;

            return null;
        }

        private void OnDrawGizmosSelected()
        {
            if (!tip)
                tip = FindBrushTip();
            if (!tip)
                return;

            Gizmos.color = new Color(0.95f, 0.78f, 0.35f, 0.85f);
            Gizmos.DrawWireSphere(tip.position, brushRadius);
        }
    }
}
