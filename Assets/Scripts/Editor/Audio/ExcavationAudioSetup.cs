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
    public static class ExcavationAudioSetup
    {
        private const string AudioClipFolder = "Assets/Audio/Excavation";
        private const string CueFolder = "Assets/Settings/Audio/Excavation";

        private const string ShovelScoopCuePath = CueFolder + "/Cue_Shovel_Scoop.asset";
        private const string ShovelDumpCuePath = CueFolder + "/Cue_Shovel_Dump.asset";
        private const string PickaxeImpactCuePath = CueFolder + "/Cue_Pickaxe_Impact.asset";
        private const string RockBreakCuePath = CueFolder + "/Cue_Rock_Break.asset";

        [MenuItem("Tools/FossilAR/Prepara audio scavo (pala e piccone)")]
        public static void PrepareExcavationAudio()
        {
            if (Application.isPlaying)
            {
                Debug.LogError("ExcavationAudioSetup: esci da Play Mode prima di preparare gli asset audio.");
                return;
            }

            EnsureFolder(AudioClipFolder);
            EnsureFolder(CueFolder);
            AssetDatabase.Refresh();

            int clipsConfigured = ConfigureClipImporters(AudioClipFolder);
            var interactionsGroup = FindInteractionsMixerGroup();

            var scoopCue = LoadOrCreateCue(
                ShovelScoopCuePath, "Shovel_Scoop",
                0.85f, 0.04f, 1f, 0.05f, 0.08f, 0.4f, 10f, interactionsGroup);
            var dumpCue = LoadOrCreateCue(
                ShovelDumpCuePath, "Shovel_Dump",
                0.80f, 0.04f, 1f, 0.05f, 0.08f, 0.4f, 10f, interactionsGroup);
            var impactCue = LoadOrCreateCue(
                PickaxeImpactCuePath, "Pickaxe_Impact",
                0.90f, 0.04f, 1f, 0.06f, 0.08f, 0.4f, 14f, interactionsGroup);
            var rockBreakCue = LoadOrCreateCue(
                RockBreakCuePath, "Rock_Break",
                0.95f, 0.03f, 1f, 0.04f, 0.12f, 0.5f, 16f, interactionsGroup);

            AssetDatabase.SaveAssets();

            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded)
            {
                Debug.LogWarning("ExcavationAudioSetup: asset SoundCue pronti in " + CueFolder + ", ma nessuna scena è aperta.");
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Prepara audio scavo");

            var player = FindOrCreatePlayer(scene, interactionsGroup);
            int shovelsWired = WireShovels(scene, scoopCue, dumpCue, player);
            int pickaxesWired = WirePickaxes(scene, impactCue, rockBreakCue, player);

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);

            string mixerNote = interactionsGroup
                ? $"Gruppo mixer collegato: {interactionsGroup.name}."
                : "Nessun AudioMixer con gruppo 'Interazioni' trovato (puoi aggiungerlo in seguito).";

            int totalClips = CountAssignedClips(scoopCue) + CountAssignedClips(dumpCue) +
                             CountAssignedClips(impactCue) + CountAssignedClips(rockBreakCue);

            Debug.Log(
                $"AUDIO_SCAVO_PRONTO: 4 SoundCue in {CueFolder} ({totalClips} clip collegate, {clipsConfigured} importer aggiornati), " +
                $"collegati {shovelsWired} pala e {pickaxesWired} piccone in '{scene.name}'. " +
                $"{mixerNote} Verifica in Play Mode e salva la scena (Ctrl+Z annulla le modifiche di scena).");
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
            float pitch,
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
                serialized.FindProperty("pitch").floatValue = pitch;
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
                var outputGroupProp = serialized.FindProperty("outputGroup");
                if (outputGroupProp.objectReferenceValue == null)
                {
                    outputGroupProp.objectReferenceValue = interactionsGroup;
                    changed = true;
                }
            }

            var clipsProp = serialized.FindProperty("clips");
            if (clipsProp != null && !HasAnyClipReference(clipsProp))
            {
                var matchingClips = FindClipsByPrefix(AudioClipFolder, clipPrefix);
                if (matchingClips.Count > 0)
                {
                    clipsProp.arraySize = matchingClips.Count;
                    for (int i = 0; i < matchingClips.Count; i++)
                        clipsProp.GetArrayElementAtIndex(i).objectReferenceValue = matchingClips[i];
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

        private static int CountAssignedClips(SoundCue cue)
        {
            if (!cue || cue.Clips == null)
                return 0;

            int count = 0;
            for (int i = 0; i < cue.Clips.Count; i++)
                if (cue.Clips[i] != null)
                    count++;
            return count;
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

        private static SoundEffectPlayer FindOrCreatePlayer(Scene scene, AudioMixerGroup interactionsGroup)
        {
            var existing = FindInScene<SoundEffectPlayer>(scene);
            SoundEffectPlayer player = existing.Count > 0 ? existing[0] : null;
            if (!player)
            {
                var host = new GameObject("AudioSystem");
                SceneManager.MoveGameObjectToScene(host, scene);
                Undo.RegisterCreatedObjectUndo(host, "Crea AudioSystem");
                player = Undo.AddComponent<SoundEffectPlayer>(host);
            }

            if (interactionsGroup)
            {
                var serialized = new SerializedObject(player);
                var defaultGroupProp = serialized.FindProperty("defaultOutputGroup");
                if (defaultGroupProp.objectReferenceValue == null)
                {
                    defaultGroupProp.objectReferenceValue = interactionsGroup;
                    serialized.ApplyModifiedProperties();
                    EditorUtility.SetDirty(player);
                }
            }

            return player;
        }

        private static int WireShovels(Scene scene, SoundCue scoopCue, SoundCue dumpCue, SoundEffectPlayer player)
        {
            var shovels = FindInScene<ShovelDigTool>(scene);
            for (int i = 0; i < shovels.Count; i++)
            {
                var shovel = shovels[i];
                var audio = shovel.GetComponent<ShovelAudio>();
                if (!audio)
                    audio = Undo.AddComponent<ShovelAudio>(shovel.gameObject);

                var serialized = new SerializedObject(audio);
                AssignIfNull(serialized, "scoopCue", scoopCue);
                AssignIfNull(serialized, "dumpCue", dumpCue);
                AssignIfNull(serialized, "soundPlayer", player);
                serialized.ApplyModifiedProperties();
                EditorUtility.SetDirty(audio);
            }

            return shovels.Count;
        }

        private static int WirePickaxes(Scene scene, SoundCue impactCue, SoundCue rockBreakCue, SoundEffectPlayer player)
        {
            var pickaxes = FindInScene<DigTool>(scene);
            for (int i = 0; i < pickaxes.Count; i++)
            {
                var tool = pickaxes[i];
                var audio = tool.GetComponent<PickaxeAudio>();
                if (!audio)
                    audio = Undo.AddComponent<PickaxeAudio>(tool.gameObject);

                var serialized = new SerializedObject(audio);
                AssignIfNull(serialized, "impactCue", impactCue);
                AssignIfNull(serialized, "rockBreakCue", rockBreakCue);
                AssignIfNull(serialized, "soundPlayer", player);
                serialized.ApplyModifiedProperties();
                EditorUtility.SetDirty(audio);
            }

            return pickaxes.Count;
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
