using System;
using System.Collections.Generic;
using FossilAR.Audio;
using FossilAR.Excavation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace FossilAR.Editor
{
    public static class TriceratopsAudioSetup
    {
        private const string AudioFolder = "Assets/Audio/Triceratops";
        private const string CueFolder = "Assets/Settings/Audio/Triceratops";

        private const string SnapCuePath = CueFolder + "/Cue_Triceratops_Snap.asset";
        private const string IdleCuePath = CueFolder + "/Cue_Triceratops_Idle.asset";
        private const string RiseUpClipPath = AudioFolder + "/Triceratops_RiseUp.wav";
        private const string RoarClipPath = AudioFolder + "/Triceratops_Roar.wav";

        [MenuItem("Tools/FossilAR/Prepara audio Triceratopo (incastro, RiseUp, Roar e Idle)")]
        public static void PrepareTriceratopsAudio()
        {
            if (Application.isPlaying)
            {
                Debug.LogError("TriceratopsAudioSetup: esci da Play Mode prima di preparare l'audio del Triceratopo.");
                return;
            }

            EnsureFolder(AudioFolder);
            EnsureFolder(CueFolder);
            AssetDatabase.Refresh();

            int clipsConfigured = ConfigureClipImporters(AudioFolder);
            var interactionsGroup = FindInteractionsMixerGroup();

            var snapCue = LoadOrCreateCue(SnapCuePath, "Triceratops_Snap", 0.85f, 0.04f, 0.05f, 0.08f, 0.6f, 14f, interactionsGroup);
            var idleCue = LoadOrCreateCue(IdleCuePath, "Triceratops_Idle", 0.42f, 0.05f, 0.06f, 1.0f, 1.2f, 12f, interactionsGroup);
            var riseUpClip = AssetDatabase.LoadAssetAtPath<AudioClip>(RiseUpClipPath);
            var roarClip = AssetDatabase.LoadAssetAtPath<AudioClip>(RoarClipPath);

            AssetDatabase.SaveAssets();

            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded)
            {
                Debug.LogWarning("TriceratopsAudioSetup: SoundCue creati in " + CueFolder + ", ma nessuna scena è aperta.");
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Prepara audio Triceratopo");

            var sfxPlayer = FindOrCreateSoundPlayer(scene, interactionsGroup);
            int stationsWired = WireStations(scene, snapCue, sfxPlayer);
            int rewardsWired = WireRewards(scene, riseUpClip, roarClip, idleCue, sfxPlayer, interactionsGroup);

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);

            string mixerNote = interactionsGroup
                ? $"Gruppo mixer collegato: {interactionsGroup.name}."
                : "Nessun gruppo mixer 'Interazioni' trovato.";

            Debug.Log(
                $"AUDIO_TRICERATOPO_PRONTO: Cue_Triceratops_Snap + Cue_Triceratops_Idle in {CueFolder} ({clipsConfigured} importer aggiornati), " +
                $"collegate {stationsWired} stazioni montaggio e {rewardsWired} sequenze premio (RiseUp → Roar → Standing Idle) in '{scene.name}'. " +
                $"{mixerNote} Prova in Play Mode ('Test > Avvia sequenza premio completa' su TriceratopsRewardSequence) e salva la scena (Ctrl+Z annulla).");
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

        private static SoundEffectPlayer FindOrCreateSoundPlayer(Scene scene, AudioMixerGroup interactionsGroup)
        {
            var existing = FindInScene<SoundEffectPlayer>(scene);
            if (existing.Count > 0)
                return existing[0];

            var host = new GameObject("AudioSystem");
            SceneManager.MoveGameObjectToScene(host, scene);
            Undo.RegisterCreatedObjectUndo(host, "Crea AudioSystem");
            var player = Undo.AddComponent<SoundEffectPlayer>(host);

            if (interactionsGroup)
            {
                var serialized = new SerializedObject(player);
                AssignIfNull(serialized, "defaultOutputGroup", interactionsGroup);
                serialized.ApplyModifiedProperties();
                EditorUtility.SetDirty(player);
            }

            return player;
        }

        private static int WireStations(Scene scene, SoundCue snapCue, SoundEffectPlayer player)
        {
            var stations = FindInScene<TriceratopsAssemblyStation>(scene);
            for (int i = 0; i < stations.Count; i++)
            {
                var station = stations[i];
                var audio = station.GetComponent<TriceratopsAssemblyAudio>();
                if (!audio)
                    audio = Undo.AddComponent<TriceratopsAssemblyAudio>(station.gameObject);

                var serialized = new SerializedObject(audio);
                AssignIfNull(serialized, "pieceSnapCue", snapCue);
                AssignIfNull(serialized, "soundPlayer", player);
                serialized.ApplyModifiedProperties();
                EditorUtility.SetDirty(audio);
            }

            return stations.Count;
        }

        private static int WireRewards(
            Scene scene,
            AudioClip riseUpClip,
            AudioClip roarClip,
            SoundCue idleCue,
            SoundEffectPlayer sfxPlayer,
            AudioMixerGroup interactionsGroup)
        {
            var rewards = FindInScene<TriceratopsRewardSequence>(scene);
            for (int i = 0; i < rewards.Count; i++)
            {
                var reward = rewards[i];
                var serialized = new SerializedObject(reward);
                AssignIfNull(serialized, "riseUpSound", riseUpClip);
                AssignIfNull(serialized, "roarSound", roarClip);

                var roarDelayProp = serialized.FindProperty("roarDelay");
                if (roarDelayProp != null && Mathf.Abs(roarDelayProp.floatValue - 0.2f) < 0.01f)
                    roarDelayProp.floatValue = 1.15f;

                var sourceProp = serialized.FindProperty("audioSource");
                var source = sourceProp != null ? sourceProp.objectReferenceValue as AudioSource : null;
                if (!source)
                {
                    source = reward.GetComponent<AudioSource>();
                    if (!source)
                        source = Undo.AddComponent<AudioSource>(reward.gameObject);
                    if (sourceProp != null)
                        sourceProp.objectReferenceValue = source;
                }

                serialized.ApplyModifiedProperties();
                EditorUtility.SetDirty(reward);

                if (source)
                {
                    Undo.RecordObject(source, "Configura sorgente audio Triceratopo");
                    source.playOnAwake = false;
                    source.loop = false;
                    source.spatialBlend = 1f;
                    source.dopplerLevel = 0f;
                    source.minDistance = 6f;
                    source.maxDistance = 30f;
                    if (!source.outputAudioMixerGroup && interactionsGroup)
                        source.outputAudioMixerGroup = interactionsGroup;
                    EditorUtility.SetDirty(source);
                }

                var idle = reward.GetComponent<TriceratopsStandingIdle>();
                if (!idle)
                    idle = Undo.AddComponent<TriceratopsStandingIdle>(reward.gameObject);

                var serializedIdle = new SerializedObject(idle);
                AssignIfNull(serializedIdle, "idleSoundCue", idleCue);
                AssignIfNull(serializedIdle, "soundPlayer", sfxPlayer);
                serializedIdle.ApplyModifiedProperties();
                EditorUtility.SetDirty(idle);
            }

            return rewards.Count;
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
