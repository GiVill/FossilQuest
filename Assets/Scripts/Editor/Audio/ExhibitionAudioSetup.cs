using System;
using System.Collections.Generic;
using FossilAR.Audio;
using FossilAR.Exhibition;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace FossilAR.Editor
{
    public static class ExhibitionAudioSetup
    {
        private const string AudioFolder = "Assets/Audio/Exhibition";
        private const string CueFolder = "Assets/Settings/Audio/Exhibition";

        private const string PlaceCuePath = CueFolder + "/Cue_Exhibit_Place.asset";
        private const string LabelCorrectCuePath = CueFolder + "/Cue_Exhibit_Label_Correct.asset";
        private const string LabelWrongCuePath = CueFolder + "/Cue_Exhibit_Label_Wrong.asset";

        [MenuItem("Tools/FossilAR/Prepara audio esposizione (reperti e targhette)")]
        public static void PrepareExhibitionAudio()
        {
            if (Application.isPlaying)
            {
                Debug.LogError("ExhibitionAudioSetup: esci da Play Mode prima di preparare l'audio esposizione.");
                return;
            }

            EnsureFolder(AudioFolder);
            EnsureFolder(CueFolder);
            AssetDatabase.Refresh();

            int clipsConfigured = ConfigureClipImporters(AudioFolder);
            var interactionsGroup = FindInteractionsMixerGroup();

            var placeCue = LoadOrCreateCue(PlaceCuePath, "Exhibit_Place", 0.72f, 0.04f, 0.05f, 0.08f, 0.5f, 10f, interactionsGroup);
            var correctCue = LoadOrCreateCue(LabelCorrectCuePath, "Exhibit_Label_Correct", 0.55f, 0.02f, 0.02f, 0.10f, 0.6f, 10f, interactionsGroup);
            var wrongCue = LoadOrCreateCue(LabelWrongCuePath, "Exhibit_Label_Wrong", 0.50f, 0.02f, 0.02f, 0.12f, 0.6f, 10f, interactionsGroup);

            AssetDatabase.SaveAssets();

            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded)
            {
                Debug.LogWarning("ExhibitionAudioSetup: 3 SoundCue creati in " + CueFolder + ", ma nessuna scena è aperta.");
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Prepara audio esposizione");

            var audioSystem = FindOrCreateAudioSystem(scene, out var sfxPlayer);
            var exhibitionAudio = audioSystem.GetComponent<MuseumExhibitionAudio>();
            if (!exhibitionAudio)
                exhibitionAudio = Undo.AddComponent<MuseumExhibitionAudio>(audioSystem);

            var serialized = new SerializedObject(exhibitionAudio);
            AssignIfNull(serialized, "specimenPlacedCue", placeCue);
            AssignIfNull(serialized, "labelCorrectCue", correctCue);
            AssignIfNull(serialized, "labelWrongCue", wrongCue);
            AssignIfNull(serialized, "soundPlayer", sfxPlayer);
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(exhibitionAudio);

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);

            int quizCount = FindInScene<MuseumLabelQuiz>(scene).Count;
            string mixerNote = interactionsGroup
                ? $"Gruppo mixer collegato: {interactionsGroup.name}."
                : "Nessun gruppo mixer 'Interazioni' trovato.";

            Debug.Log(
                $"AUDIO_ESPOSIZIONE_PRONTO: 3 SoundCue in {CueFolder} ({clipsConfigured} importer aggiornati), " +
                $"MuseumExhibitionAudio collegato su AudioSystem (copre tutte le {quizCount} postazioni della scena). " +
                $"{mixerNote} Prova in Play Mode e salva la scena (Ctrl+Z annulla).");
        }

        private static int ConfigureClipImporters(string folder)
        {
            var guids = AssetDatabase.FindAssets("t:AudioClip", new[] { folder });
            int updated = 0;

            for (int i = 0; i < guids.Length; i++)
            {
                var path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (!importer)
                    continue;

                var settings = importer.defaultSampleSettings;
                bool changed = false;

                if (!importer.forceToMono)
                {
                    importer.forceToMono = true;
                    changed = true;
                }

                if (settings.loadType != AudioClipLoadType.DecompressOnLoad)
                {
                    settings.loadType = AudioClipLoadType.DecompressOnLoad;
                    changed = true;
                }

                if (settings.compressionFormat != AudioCompressionFormat.PCM)
                {
                    settings.compressionFormat = AudioCompressionFormat.PCM;
                    changed = true;
                }

                if (!settings.preloadAudioData)
                {
                    settings.preloadAudioData = true;
                    changed = true;
                }

                if (changed)
                {
                    importer.defaultSampleSettings = settings;
                    importer.SaveAndReimport();
                    updated++;
                }
            }

            return updated;
        }

        private static SoundCue LoadOrCreateCue(
            string assetPath,
            string clipPrefix,
            float volume,
            float volumeVariance,
            float pitchVariance,
            float cooldown,
            float minDistance,
            float maxDistance,
            AudioMixerGroup interactionsGroup)
        {
            var cue = AssetDatabase.LoadAssetAtPath<SoundCue>(assetPath);
            bool created = false;
            if (!cue)
            {
                cue = ScriptableObject.CreateInstance<SoundCue>();
                AssetDatabase.CreateAsset(cue, assetPath);
                created = true;
            }

            var serialized = new SerializedObject(cue);
            bool changed = false;

            if (created)
            {
                serialized.FindProperty("volume").floatValue = volume;
                serialized.FindProperty("volumeVariance").floatValue = volumeVariance;
                serialized.FindProperty("pitch").floatValue = 1f;
                serialized.FindProperty("pitchVariance").floatValue = pitchVariance;
                serialized.FindProperty("cooldown").floatValue = cooldown;
                serialized.FindProperty("spatialBlend").floatValue = 1f;
                serialized.FindProperty("spatialize").boolValue = true;
                serialized.FindProperty("minDistance").floatValue = minDistance;
                serialized.FindProperty("maxDistance").floatValue = maxDistance;
                serialized.FindProperty("dopplerLevel").floatValue = 0f;
                changed = true;
            }

            if (interactionsGroup)
            {
                var groupProp = serialized.FindProperty("outputGroup");
                if (groupProp != null && groupProp.objectReferenceValue == null)
                {
                    groupProp.objectReferenceValue = interactionsGroup;
                    changed = true;
                }
            }

            var clipsProp = serialized.FindProperty("clips");
            if (clipsProp != null && !HasAnyClipReference(clipsProp))
            {
                var clips = FindClipsByPrefix(AudioFolder, clipPrefix);
                if (clips.Count > 0)
                {
                    clipsProp.arraySize = clips.Count;
                    for (int i = 0; i < clips.Count; i++)
                        clipsProp.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
                    changed = true;
                }
            }

            if (changed)
            {
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(cue);
            }

            return cue;
        }

        private static bool HasAnyClipReference(SerializedProperty clipsProp)
        {
            for (int i = 0; i < clipsProp.arraySize; i++)
            {
                if (clipsProp.GetArrayElementAtIndex(i).objectReferenceValue != null)
                    return true;
            }

            return false;
        }

        private static List<AudioClip> FindClipsByPrefix(string folder, string prefix)
        {
            var matches = new List<AudioClip>();
            var guids = AssetDatabase.FindAssets("t:AudioClip", new[] { folder });
            for (int i = 0; i < guids.Length; i++)
            {
                var path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip && clip.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    matches.Add(clip);
            }

            matches.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
            return matches;
        }

        private static GameObject FindOrCreateAudioSystem(Scene scene, out SoundEffectPlayer sfxPlayer)
        {
            var sfxPlayers = FindInScene<SoundEffectPlayer>(scene);
            if (sfxPlayers.Count > 0)
            {
                sfxPlayer = sfxPlayers[0];
                return sfxPlayer.gameObject;
            }

            var ambientPlayers = FindInScene<AmbientAudioPlayer>(scene);
            if (ambientPlayers.Count > 0)
            {
                sfxPlayer = Undo.AddComponent<SoundEffectPlayer>(ambientPlayers[0].gameObject);
                return ambientPlayers[0].gameObject;
            }

            var host = new GameObject("AudioSystem");
            SceneManager.MoveGameObjectToScene(host, scene);
            Undo.RegisterCreatedObjectUndo(host, "Crea AudioSystem");
            sfxPlayer = Undo.AddComponent<SoundEffectPlayer>(host);
            return host;
        }

        private static void AssignIfNull(SerializedObject serialized, string propertyName, Object value)
        {
            var prop = serialized.FindProperty(propertyName);
            if (prop != null && prop.objectReferenceValue == null && value != null)
                prop.objectReferenceValue = value;
        }

        private static List<T> FindInScene<T>(Scene scene) where T : Component
        {
            var results = new List<T>();
            var roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
                results.AddRange(roots[i].GetComponentsInChildren<T>(true));
            return results;
        }

        private static AudioMixerGroup FindInteractionsMixerGroup()
        {
            var guids = AssetDatabase.FindAssets("t:AudioMixer", new[] { "Assets" });
            for (int i = 0; i < guids.Length; i++)
            {
                var path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(path);
                if (!mixer)
                    continue;

                var groups = mixer.FindMatchingGroups("Interazioni");
                if (groups != null && groups.Length > 0)
                    return groups[0];

                groups = mixer.FindMatchingGroups("Interactions");
                if (groups != null && groups.Length > 0)
                    return groups[0];
            }

            return null;
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath))
                return;

            var parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
