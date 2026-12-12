using UnityEngine;

namespace FossilAR.Triceratops
{
    // Calcola le rotazioni a riposo a partire dal tempo trascorso.
    internal static class TriceratopsIdleMotion
    {
        public readonly struct PoseAngles
        {
            public readonly float NeckPitch;
            public readonly float HeadPitch;
            public readonly float JawPitch;
            public readonly float NeckYaw;
            public readonly float HeadYaw;
            public readonly float TailPhaseRadians;
            public readonly float BlendWeight;

            public PoseAngles(
                float neckPitch,
                float headPitch,
                float jawPitch,
                float neckYaw,
                float headYaw,
                float tailPhaseRadians,
                float blendWeight)
            {
                NeckPitch = neckPitch;
                HeadPitch = headPitch;
                JawPitch = jawPitch;
                NeckYaw = neckYaw;
                HeadYaw = headYaw;
                TailPhaseRadians = tailPhaseRadians;
                BlendWeight = blendWeight;
            }
        }

        // Porta gradualmente l'ampiezza dei movimenti da zero al valore impostato.
        private static float ComputeBlendWeight(float elapsed, float blendDuration)
        {
            if (elapsed <= 0f)
                return 0f;
            if (blendDuration <= 0f)
                return 1f;

            float t = Mathf.Clamp01(elapsed / blendDuration);
            return t * t * (3f - 2f * t);
        }

        // Calcola il respiro, il movimento della testa e la fase comune della coda.
        internal static PoseAngles Evaluate(
            float elapsed,
            float blendDuration,
            float breathFrequencyHz,
            float lookFrequencyHz,
            float tailFrequencyHz,
            float breathAmplitudeDegrees,
            float lookAmplitudeDegrees)
        {
            float weight = ComputeBlendWeight(elapsed, blendDuration);
            if (weight <= 0f)
                return default;

            float twoPi = Mathf.PI * 2f;
            float breathWave = Mathf.Sin(twoPi * breathFrequencyHz * elapsed);
            // Due frequenze sovrapposte rendono meno regolare il movimento della testa.
            float lookWave = 0.65f * Mathf.Sin(twoPi * lookFrequencyHz * elapsed)
                           + 0.35f * Mathf.Sin(twoPi * lookFrequencyHz * 0.43f * elapsed + 1.1f);

            float neckPitch = breathWave * breathAmplitudeDegrees * weight;
            float headPitch = -breathWave * (breathAmplitudeDegrees * 0.55f) * weight;
            // La mandibola si apre leggermente durante il respiro.
            float jawPitch = (0.5f + 0.5f * breathWave) * (breathAmplitudeDegrees * 1.1f) * weight;

            float neckYaw = lookWave * (lookAmplitudeDegrees * 0.48f) * weight;
            float headYaw = lookWave * (lookAmplitudeDegrees * 0.52f) * weight;
            float tailPhase = twoPi * tailFrequencyHz * elapsed;

            return new PoseAngles(neckPitch, headPitch, jawPitch, neckYaw, headYaw, tailPhase, weight);
        }

        // Sfasa ogni osso rispetto al precedente per far propagare il movimento lungo la coda.
        internal static float EvaluateTailSegmentYaw(
            float basePhaseRadians,
            int segmentIndex,
            float maxDegrees,
            float blendWeight)
        {
            if (blendWeight <= 0f || maxDegrees <= 0f)
                return 0f;

            float lag = Mathf.Max(0, segmentIndex) * 0.55f;
            return Mathf.Sin(basePhaseRadians - lag) * maxDegrees * blendWeight;
        }
    }
}
