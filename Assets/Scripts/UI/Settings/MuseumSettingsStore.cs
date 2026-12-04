using System;
using UnityEngine;

namespace FossilAR.UI.Settings
{
    /// <summary>
    /// Persists non-sensitive museum preferences in PlayerPrefs (never stores API keys).
    /// Shares MasterVolume with StartMenuSettingsStore so volume carries across scenes.
    /// </summary>
    public static class MuseumSettingsStore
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
            get
            {
                float raw = PlayerPrefs.GetFloat(SnapAngleKey, 45f);
                return raw < 37.5f ? 30f : (raw > 52.5f ? 60f : 45f);
            }
            set
            {
                float snapped = value < 37.5f ? 30f : (value > 52.5f ? 60f : 45f);
                PlayerPrefs.SetFloat(SnapAngleKey, snapped);
                PlayerPrefs.Save();
            }
        }

        /// <summary>
        /// Empty string means automatic system default (Microphone.devices[0]).
        /// </summary>
        public static string SelectedMicrophone
        {
            get => PlayerPrefs.GetString(SelectedMicrophoneKey, string.Empty);
            set
            {
                PlayerPrefs.SetString(SelectedMicrophoneKey, string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim());
                PlayerPrefs.Save();
            }
        }

        /// <summary>
        /// Returns the saved microphone if currently connected, otherwise falls back to the first available device.
        /// </summary>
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
