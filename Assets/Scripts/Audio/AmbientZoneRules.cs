using System.Collections.Generic;
using UnityEngine;

namespace FossilAR.Audio
{
    /// <summary>
    /// Pure ambient zone selection, box-containment and fade math, testable without a Unity scene.
    /// </summary>
    public static class AmbientZoneRules
    {
        public readonly struct ZoneCandidate<TTrack> where TTrack : class
        {
            public readonly TTrack Track;
            public readonly int Priority;
            public readonly bool ContainsListener;

            public ZoneCandidate(TTrack track, int priority, bool containsListener)
            {
                Track = track;
                Priority = priority;
                ContainsListener = containsListener;
            }
        }

        public static bool ContainsLocalPoint(Vector3 localPoint, Vector3 center, Vector3 size)
        {
            if (size.x <= 0f || size.y <= 0f || size.z <= 0f)
                return false;

            Vector3 delta = localPoint - center;
            return Mathf.Abs(delta.x) <= size.x * 0.5f &&
                   Mathf.Abs(delta.y) <= size.y * 0.5f &&
                   Mathf.Abs(delta.z) <= size.z * 0.5f;
        }

        public static TTrack SelectActiveTrack<TTrack>(
            TTrack defaultTrack,
            IReadOnlyList<ZoneCandidate<TTrack>> candidates)
            where TTrack : class
        {
            TTrack best = null;
            int bestPriority = int.MinValue;

            if (candidates != null)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    var candidate = candidates[i];
                    if (!candidate.ContainsListener || candidate.Track == null)
                        continue;

                    if (best == null || candidate.Priority > bestPriority)
                    {
                        best = candidate.Track;
                        bestPriority = candidate.Priority;
                    }
                }
            }

            return best ?? defaultTrack;
        }

        public static float StepVolume(float current, float target, float fadeDuration, float deltaTime)
        {
            float clampedTarget = Mathf.Clamp01(target);
            if (fadeDuration <= 0f || deltaTime <= 0f)
                return fadeDuration <= 0f ? clampedTarget : Mathf.Clamp01(current);

            float maxDelta = deltaTime / fadeDuration;
            return Mathf.MoveTowards(Mathf.Clamp01(current), clampedTarget, maxDelta);
        }
    }
}
