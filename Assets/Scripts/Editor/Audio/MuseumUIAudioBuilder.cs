using System;
using System.IO;
using FossilAR.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace FossilAR.Editor.Audio
{
    /// <summary>
    /// Automatically ensures Assets/Resources/MuseumUIAudioProfile.asset exists and references
    /// the curated UI clips in Assets/Audio/UI/ plus the UI group in FossilQuestAudioMixer.mixer.
    /// </summary>
    [InitializeOnLoad]
    public static class MuseumUIAudioBuilder
    {
        public const string ProfileAssetPath = "Assets/Resources/MuseumUIAudioProfile.asset";
        private const string AudioMixerPath = "Assets/Audio/FossilQuestAudioMixer.mixer";
        private const string UiAudioDir = "Assets/Audio/UI";
        private const string AutoSyncSessionKey = "FossilAR.UIAudioProfile.AutoSyncV2";

        static MuseumUIAudioBuilder()
        {
            if (Application.isBatchMode || SessionState.GetBool(AutoSyncSessionKey, false))
                return;

            SessionState.SetBool(AutoSyncSessionKey, true);
            EditorApplication.delayCall += TryEnsureProfileSilently;
        }

        private static void TryEnsureProfileSilently()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            var existing = AssetDatabase.LoadAssetAtPath<MuseumUIAudioProfile>(ProfileAssetPath);
            if (existing && existing.hoverClip && existing.micStartClip && existing.panelOpenClip && existing.panelCloseClip &&
                existing.clickClips != null && existing.clickClips.Length > 0)
                return;

            try
            {
                BuildOrUpdateProfile(log: true);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        [MenuItem("Tools/FossilAR/Aggiorna profilo audio UI")]
        public static void MenuBuildOrUpdateProfile()
        {
            var profile = BuildOrUpdateProfile(log: true);
            if (profile)
            {
                Selection.activeObject = profile;
                EditorGUIUtility.PingObject(profile);
            }
        }

        public static MuseumUIAudioProfile BuildOrUpdateProfile(bool log)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ProfileAssetPath));

            var profile = AssetDatabase.LoadAssetAtPath<MuseumUIAudioProfile>(ProfileAssetPath);
            if (!profile)
            {
                profile = ScriptableObject.CreateInstance<MuseumUIAudioProfile>();
                AssetDatabase.CreateAsset(profile, ProfileAssetPath);
            }

            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AudioMixerPath);
            if (mixer)
            {
                var groups = mixer.FindMatchingGroups("UI");
                if (groups != null && groups.Length > 0)
                    profile.uiMixerGroup = groups[0];
            }

            profile.hoverClip = LoadClip("UI_Hover.ogg");
            var click1 = LoadClip("UI_Click_01.ogg");
            var click2 = LoadClip("UI_Click_02.ogg");
            profile.clickClips = (click1 && click2)
                ? new[] { click1, click2 }
                : (click1 ? new[] { click1 } : Array.Empty<AudioClip>());
            profile.toggleClip = LoadClip("UI_Toggle.ogg");
            profile.panelOpenClip = LoadClip("UI_Panel_Open.mp3");
            profile.panelCloseClip = LoadClip("UI_Panel_Close.mp3");
            profile.micStartClip = LoadClip("UI_Mic_Start.mp3");
            profile.micStopClip = LoadClip("UI_Mic_Stop.ogg");
            profile.confirmClip = LoadClip("UI_Confirm.ogg");
            profile.errorClip = LoadClip("UI_Error.ogg");

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            if (log)
                Debug.Log("MUSEUM_UI_AUDIO_READY: Profilo audio UI aggiornato in " + ProfileAssetPath);

            return profile;
        }

        private static AudioClip LoadClip(string fileName) =>
            AssetDatabase.LoadAssetAtPath<AudioClip>(UiAudioDir + "/" + fileName);
    }
}
