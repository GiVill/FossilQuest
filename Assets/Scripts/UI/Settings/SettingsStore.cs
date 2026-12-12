using System;
using UnityEngine;

namespace FossilAR.UI.Settings
{
    /// <summary>Salva in PlayerPrefs le preferenze di audio, microfono e rotazione.</summary>
    public static class SettingsStore
    {
        private const string MasterVolumeKey = "FossilQuest.MasterVolume";
        private const string AmbientMutedKey = "FossilQuest.AmbientMuted";
        private const string VoiceSpeechKey = "FossilQuest.VoiceSpeechEnabled";
        private const string SnapAngleKey = "FossilQuest.SnapTurnAngle";
        private const string SelectedMicrophoneKey = "FossilQuest.SelectedMicrophone";

        public static float MasterVolume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumeKey, 1f));
            set
            {
                float clamped = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(MasterVolumeKey, clamped);
                PlayerPrefs.Save();
                AudioListener.volume = clamped;
            }
        }

        // Applica il volume anche nelle scene prive della bacheca delle impostazioni.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplySavedVolume() => AudioListener.volume = MasterVolume;

        public static bool AmbientMuted
        {
            get => PlayerPrefs.GetInt(AmbientMutedKey, 0) != 0;
            set
            {
                PlayerPrefs.SetInt(AmbientMutedKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        public static bool VoiceSpeechEnabled
        {
            get => PlayerPrefs.GetInt(VoiceSpeechKey, 1) != 0;
            set
            {
                PlayerPrefs.SetInt(VoiceSpeechKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        public static float SnapTurnAngle
        {
            get => NormalizeSnapTurnAngle(PlayerPrefs.GetFloat(SnapAngleKey, 45f));
            set
            {
                PlayerPrefs.SetFloat(SnapAngleKey, NormalizeSnapTurnAngle(value));
                PlayerPrefs.Save();
            }
        }

        // Applica la stessa regola anche a valori salvati da versioni precedenti.
        private static float NormalizeSnapTurnAngle(float angle) =>
            angle < 37.5f ? 30f : (angle > 52.5f ? 60f : 45f);

        /// <summary>Una stringa vuota seleziona il primo microfono disponibile.</summary>
        public static string SelectedMicrophone
        {
            get => PlayerPrefs.GetString(SelectedMicrophoneKey, string.Empty);
            set
            {
                PlayerPrefs.SetString(SelectedMicrophoneKey, string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim());
                PlayerPrefs.Save();
            }
        }

        /// <summary>Usa il microfono scelto se è collegato. Altrimenti usa il primo disponibile.</summary>
        public static string ResolveMicrophone(out string[] devices)
        {
            devices = Microphone.devices ?? Array.Empty<string>();
            if (devices.Length == 0) return null;

            string saved = SelectedMicrophone;
            if (!string.IsNullOrEmpty(saved))
            {
                for (int i = 0; i < devices.Length; i++)
                {
                    if (string.Equals(devices[i], saved, StringComparison.Ordinal))
                        return devices[i];
                }
            }

            return devices[0];
        }
    }
}
