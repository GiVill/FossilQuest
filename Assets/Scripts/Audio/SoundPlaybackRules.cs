using System;
using System.Collections.Generic;
using UnityEngine;

namespace FossilAR.Audio
{
    /// <summary>
    /// Pure playback selection and validation rules, testable without a Unity scene.
    /// </summary>
    public static class SoundPlaybackRules
    {
        public static bool CanPlay(float now, float lastPlayedAt, float cooldown)
        {
            if (cooldown <= 0f || float.IsNegativeInfinity(lastPlayedAt))
                return true;

            return now - lastPlayedAt >= cooldown;
        }

        public static bool TrySelectClip(
            IReadOnlyList<AudioClip> clips,
            int lastIndex,
            Func<int, int> randomIndex,
            out AudioClip selectedClip,
            out int selectedIndex)
        {
            selectedClip = null;
            selectedIndex = -1;

            if (clips == null || !TrySelectIndex(clips.Count, i => clips[i] != null, lastIndex, randomIndex, out selectedIndex))
                return false;

            selectedClip = clips[selectedIndex];
            return true;
        }

        public static bool TrySelectIndex(
            int count,
            Func<int, bool> isValid,
            int lastIndex,
            Func<int, int> randomIndex,
            out int selectedIndex)
        {
            selectedIndex = -1;

            if (count <= 0 || isValid == null || randomIndex == null)
                return false;

            int validCount = 0;
            int singleIndex = -1;
            for (int i = 0; i < count; i++)
            {
                if (isValid(i))
                {
                    validCount++;
                    singleIndex = i;
                }
            }

            if (validCount == 0)
                return false;

            if (validCount == 1)
            {
                selectedIndex = singleIndex;
                return true;
            }

            bool excludeLast = lastIndex >= 0 && lastIndex < count && isValid(lastIndex);
            int poolCount = excludeLast ? validCount - 1 : validCount;
            int pick = Mathf.Clamp(randomIndex(poolCount), 0, poolCount - 1);

            int seen = 0;
            for (int i = 0; i < count; i++)
            {
                if (!isValid(i))
                    continue;
                if (excludeLast && i == lastIndex)
                    continue;

                if (seen == pick)
                {
                    selectedIndex = i;
                    return true;
                }

                seen++;
            }

            return false;
        }

        public static float ComputeVariation(float baseValue, float variance, float min, float max, float signedUnitRandom)
        {
            float clampedUnit = Mathf.Clamp(signedUnitRandom, -1f, 1f);
            float offset = Mathf.Max(0f, variance) * clampedUnit;
            return Mathf.Clamp(baseValue + offset, min, max);
        }

        public static bool ShouldSpatialize(bool requestedSpatialize, float spatialBlend, string spatializerPluginName)
        {
            return requestedSpatialize && spatialBlend > 0f && !string.IsNullOrEmpty(spatializerPluginName);
        }
    }
}
