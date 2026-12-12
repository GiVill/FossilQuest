using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FossilAR.Analysis
{
    /// <summary>Conserva in memoria l'audio già sintetizzato durante la visita.</summary>
    internal static class FossilSpeechAudioCache
    {
        static readonly Dictionary<string, AudioClip> clips = new(StringComparer.Ordinal);
        static bool hooksRegistered;

        internal static event Action Clearing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnSubsystemRegistration()
        {
            Clear();
            RegisterLifecycleHooks();
        }

        static void RegisterLifecycleHooks()
        {
            if (hooksRegistered) return;
            hooksRegistered = true;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            Application.quitting += Clear;
        }

        static void OnSceneUnloaded(Scene _) => Clear();

        static string NormalizeKey(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

        internal static bool TryGet(string text, out AudioClip clip)
        {
            RegisterLifecycleHooks();
            clip = null;
            string key = NormalizeKey(text);
            if (key == null) return false;
            if (!clips.TryGetValue(key, out var cached)) return false;
            if (!cached)
            {
                clips.Remove(key);
                return false;
            }
            clip = cached;
            return true;
        }

        internal static void Store(string text, AudioClip clip)
        {
            RegisterLifecycleHooks();
            string key = NormalizeKey(text);
            if (key == null || !clip) return;
            if (clips.TryGetValue(key, out var existing))
            {
                if (ReferenceEquals(existing, clip)) return;
                if (existing) UnityEngine.Object.Destroy(existing);
            }
            clips[key] = clip;
        }

        internal static void Clear()
        {
            Clearing?.Invoke();
            if (clips.Count == 0) return;
            foreach (var clip in clips.Values)
            {
                if (clip) UnityEngine.Object.Destroy(clip);
            }
            clips.Clear();
        }
    }
}
