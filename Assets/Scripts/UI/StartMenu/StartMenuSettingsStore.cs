using UnityEngine;

namespace FossilAR.UI.StartMenu
{
    /// <summary>
    /// Persists lightweight user preferences chosen in the StartMenu and applies master audio volume at startup.
    /// </summary>
    public static class StartMenuSettingsStore
    {
        private const string MasterVolumeKey = "FossilQuest.MasterVolume";
        private const string PassthroughKey = "FossilQuest.PassthroughEnabled";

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

        public static bool PassthroughEnabled
        {
            get => PlayerPrefs.GetInt(PassthroughKey, 1) != 0;
            set
            {
                PlayerPrefs.SetInt(PassthroughKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplySavedVolume()
        {
            AudioListener.volume = MasterVolume;
        }
    }
}
