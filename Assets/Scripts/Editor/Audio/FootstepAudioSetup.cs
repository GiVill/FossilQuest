using System;
using System.Collections.Generic;
using FossilAR.Audio;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace FossilAR.Editor
{
    public static class FootstepAudioSetup
    {
        private const string MuseumClipsFolder = "Assets/Footsteps - Essentials/Footsteps_Tile/Footsteps_Tile_Walk";
        private const string CourtyardClipsFolder = "Assets/Footsteps - Essentials/Footsteps_Gravel/Footsteps_Gravel_Walk";
        private const string CueFolder = "Assets/Settings/Audio/Footsteps";

        private const string MuseumCuePath = CueFolder + "/Cue_Footsteps_Museum.asset";
        private const string CourtyardCuePath = CueFolder + "/Cue_Footsteps_Courtyard.asset";

        [MenuItem("Tools/FossilAR/Prepara audio passi (museo e cortile)")]
        public static void PrepareFootstepAudio()
        {
            if (Application.isPlaying)
            {
                Debug.LogError("FootstepAudioSetup: esci da Play Mode prima di preparare i passi.");
                return;
            }

            EnsureFolder(CueFolder);

            var museumClips = LoadAndConfigureClips(MuseumClipsFolder, out int museumUpdated);
            var courtyardClips = LoadAndConfigureClips(CourtyardClipsFolder, out int courtyardUpdated);
            var interactionsGroup = FindInteractionsMixerGroup();

            var museumCue = LoadOrCreateCue(MuseumCuePath, museumClips, 0.28f, interactionsGroup);
            var courtyardCue = LoadOrCreateCue(CourtyardCuePath, courtyardClips, 0.24f, interactionsGroup);

            AssetDatabase.SaveAssets();

            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded)
            {
                Debug.LogWarning("FootstepAudioSetup: SoundCue dei passi creati in " + CueFolder + ", ma nessuna scena è aperta.");
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Prepara audio passi");

            var audioSystem = FindOrCreateAudioSystem(scene, out var sfxPlayer);
            var footstepAudio = audioSystem.GetComponent<PlayerFootstepAudio>();
            if (!footstepAudio)
                footstepAudio = Undo.AddComponent<PlayerFootstepAudio>(audioSystem);

            var serializedFootsteps = new SerializedObject(footstepAudio);
            AssignIfNull(serializedFootsteps, "defaultFootstepCue", courtyardCue);
            AssignIfNull(serializedFootsteps, "soundPlayer", sfxPlayer);
            serializedFootsteps.ApplyModifiedProperties();
            EditorUtility.SetDirty(footstepAudio);

            bool linkedMuseumZone = WireMuseumZone(scene, museumCue);

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);

            string zoneNote = linkedMuseumZone
                ? "AmbientZone_Museo collegata ai passi su piastrelle."
                : "Nessuna AmbientZone trovata: esegui prima 'Prepara audio ambienti (museo e cortile)' per differenziare interno ed esterno.";
            string mixerNote = interactionsGroup
                ? $"Gruppo mixer collegato: {interactionsGroup.name}."
                : "Nessun gruppo mixer 'Interazioni' trovato.";

            Debug.Log(
                $"AUDIO_PASSI_PRONTO: Museo ({museumClips.Count} clip piastrelle), Cortile ({courtyardClips.Count} clip ghiaia), " +
                $"{museumUpdated + courtyardUpdated} importer aggiornati (Mono, DecompressOnLoad, ADPCM, Preload). " +
                $"{zoneNote} {mixerNote} Prova in Play Mode e salva la scena (Ctrl+Z annulla).");
        }

        private static List<AudioClip> LoadAndConfigureClips(string folder, out int updatedCount)
        {
            updatedCount = 0;
            var clips = new List<AudioClip>();
            if (!AssetDatabase.IsValidFolder(folder))
            {
                Debug.LogWarning("FootstepAudioSetup: cartella clip non trovata: " + folder);
                return clips;
            }

            var guids = AssetDatabase.FindAssets("t:AudioClip", new[] { folder });
            for (int i = 0; i < guids.Length; i++)
            {
                var path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer)
                {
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

                    if (settings.compressionFormat != AudioCompressionFormat.ADPCM)
                    {
                        settings.compressionFormat = AudioCompressionFormat.ADPCM;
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
                        updatedCount++;
                    }
                }

                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip)
                    clips.Add(clip);
            }

            clips.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
            return clips;
        }

        private static SoundCue LoadOrCreateCue(
            string assetPath,
            List<AudioClip> clips,
            float volume,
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
                serialized.FindProperty("volumeVariance").floatValue = 0.04f;
                serialized.FindProperty("pitch").floatValue = 1f;
                serialized.FindProperty("pitchVariance").floatValue = 0.06f;
                serialized.FindProperty("cooldown").floatValue = 0.18f;
                serialized.FindProperty("spatialBlend").floatValue = 1f;
                serialized.FindProperty("spatialize").boolValue = true;
                // Keep minDistance above head-to-floor height (~1.6m) so own footsteps don't over-attenuate.
                serialized.FindProperty("minDistance").floatValue = 1.8f;
                serialized.FindProperty("maxDistance").floatValue = 8f;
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
            if (clipsProp != null && !HasAnyClipReference(clipsProp) && clips.Count > 0)
            {
                clipsProp.arraySize = clips.Count;
                for (int i = 0; i < clips.Count; i++)
                    clipsProp.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
                changed = true;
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

        private static bool WireMuseumZone(Scene scene, SoundCue museumCue)
        {
            var zones = FindInScene<AmbientZone>(scene);
            AmbientZone target = null;
            for (int i = 0; i < zones.Count; i++)
            {
                if (zones[i].name == "AmbientZone_Museo")
                {
                    target = zones[i];
                    break;
                }
            }

            if (!target && zones.Count > 0)
                target = zones[0];

            if (!target)
                return false;

            var serialized = new SerializedObject(target);
            AssignIfNull(serialized, "footstepCue", museumCue);
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(target);
            return true;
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
