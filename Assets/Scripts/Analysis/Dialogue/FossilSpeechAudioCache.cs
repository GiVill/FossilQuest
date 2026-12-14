using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FossilAR.Analysis
{
    /// <summary>
    /// Cache statica in memoria degli AudioClip già sintetizzati da Azure Speech durante la visita:
    /// evita di rifare richieste HTTP se il giocatore riascolta una risposta, e distrugge le clip al cambio scena.
    /// </summary>
    internal static class FossilSpeechAudioCache
    {
        // Dizionario testo risposta -> AudioClip generato da Azure TTS.
        static readonly Dictionary<string, AudioClip> clips = new(StringComparer.Ordinal);
        static bool hooksRegistered;

        // Evento invocato prima di distruggere le clip così gli AudioSource possono fermarsi in sicurezza.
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

        // Cerca una clip già sintetizzata per lo stesso testo di risposta.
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

        // Salva in cache l'AudioClip generato per una risposta (sostituendo e distruggendo un'eventuale copia precedente).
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

        // Notifica gli ascoltatori e distrugge tutte le clip audio per evitare memory leak al cambio scena.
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
