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
    public static class AmbientAudioSetup
    {
        private const string AudioFolder = "Assets/Audio/Ambient";
        private const string SettingsFolder = "Assets/Settings/Audio/Ambient";

        private const string MuseumTrackPath = SettingsFolder + "/Track_Ambient_Museum.asset";
        private const string CourtyardTrackPath = SettingsFolder + "/Track_Ambient_Courtyard.asset";

        private const string MuseumClipPath = AudioFolder + "/Ambient_Museum_Loop.wav";
        private const string CourtyardClipPath = AudioFolder + "/Ambient_Courtyard_Loop.wav";

        // Matches the museum hall walls in Museum.unity (X: -10..+10.3, Y: -0.5..+5.5, Z: -6.1..+6.1).
        private static readonly Vector3 DefaultMuseumZoneCenter = new(0.15f, 2.5f, 0f);
        private static readonly Vector3 DefaultMuseumZoneSize = new(20.3f, 6.0f, 12.2f);

        [MenuItem("Tools/FossilAR/Prepara audio ambienti (museo e cortile)")]
        public static void PrepareAmbientAudio()
        {
            if (Application.isPlaying)
            {
                Debug.LogError("AmbientAudioSetup: esci da Play Mode prima di preparare gli asset audio.");
                return;
            }

            EnsureFolder(AudioFolder);
            EnsureFolder(SettingsFolder);
            AssetDatabase.Refresh();

            int clipsConfigured = ConfigureAmbientImporters(AudioFolder);
            var ambientGroup = FindAmbientMixerGroup();

            var museumTrack = LoadOrCreateTrack(MuseumTrackPath, MuseumClipPath, 0.16f, 1.8f, ambientGroup);
            var courtyardTrack = LoadOrCreateTrack(CourtyardTrackPath, CourtyardClipPath, 0.12f, 1.8f, ambientGroup);

            AssetDatabase.SaveAssets();

            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded)
            {
                Debug.LogWarning("AmbientAudioSetup: AmbientTrack pronti in " + SettingsFolder + ", ma nessuna scena è aperta.");
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Prepara audio ambienti");

            var audioSystem = FindOrCreateAudioSystem(scene);
            var player = audioSystem.GetComponent<AmbientAudioPlayer>();
            if (!player)
                player = Undo.AddComponent<AmbientAudioPlayer>(audioSystem);

            var serializedPlayer = new SerializedObject(player);
            AssignIfNull(serializedPlayer, "defaultTrack", courtyardTrack);
            AssignIfNull(serializedPlayer, "defaultOutputGroup", ambientGroup);
            serializedPlayer.ApplyModifiedProperties();
            EditorUtility.SetDirty(player);

            var ducker = audioSystem.GetComponent<AnalysisAmbientDucker>();
            if (!ducker)
                ducker = Undo.AddComponent<AnalysisAmbientDucker>(audioSystem);

            var previews = FindInScene<FossilMuseumPreview>(scene);
            if (previews.Count > 0)
            {
                var serializedDucker = new SerializedObject(ducker);
                AssignIfNull(serializedDucker, "analysisPreview", previews[0]);
                serializedDucker.ApplyModifiedProperties();
                EditorUtility.SetDirty(ducker);
            }

            bool zoneCreated = EnsureMuseumZone(scene, audioSystem.transform, museumTrack);

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);

            string mixerNote = ambientGroup
                ? $"Gruppo mixer collegato: {ambientGroup.name}."
                : "Nessun AudioMixer con gruppo 'Ambienti' trovato (puoi collegarlo in seguito).";
            string zoneNote = zoneCreated
                ? "Creata AmbientZone_Museo sulla sala del museo (selezionala in Scene View per verificare il volume azzurro)."
                : "AmbientZone_Museo già presente e verificata.";

            Debug.Log(
                $"AUDIO_AMBIENTI_PRONTO: 2 AmbientTrack in {SettingsFolder} ({clipsConfigured} importer Vorbis/Streaming aggiornati). " +
                $"Default esterno: Cortile. {zoneNote} {mixerNote} Prova in Play Mode e salva la scena (Ctrl+Z annulla).");
        }

        private static int ConfigureAmbientImporters(string folder)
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

                if (importer.forceToMono)
                {
                    importer.forceToMono = false;
                    changed = true;
                }

                if (settings.loadType != AudioClipLoadType.Streaming)
                {
                    settings.loadType = AudioClipLoadType.Streaming;
                    changed = true;
                }

                if (settings.compressionFormat != AudioCompressionFormat.Vorbis)
                {
                    settings.compressionFormat = AudioCompressionFormat.Vorbis;
                    changed = true;
                }

                if (Mathf.Abs(settings.quality - 0.7f) > 0.01f)
                {
                    settings.quality = 0.7f;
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

        private static AmbientTrack LoadOrCreateTrack(
            string assetPath,
            string clipPath,
            float volume,
            float fadeDuration,
            AudioMixerGroup ambientGroup)
        {
            var track = AssetDatabase.LoadAssetAtPath<AmbientTrack>(assetPath);
            bool created = false;
            if (!track)
            {
                track = ScriptableObject.CreateInstance<AmbientTrack>();
                AssetDatabase.CreateAsset(track, assetPath);
                created = true;
            }

            var serialized = new SerializedObject(track);
            bool changed = false;

            if (created)
            {
                serialized.FindProperty("volume").floatValue = volume;
                serialized.FindProperty("fadeDuration").floatValue = fadeDuration;
                changed = true;
            }

            var clipProp = serialized.FindProperty("clip");
            if (clipProp != null && clipProp.objectReferenceValue == null)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(clipPath);
                if (clip)
                {
                    clipProp.objectReferenceValue = clip;
                    changed = true;
                }
            }

            if (ambientGroup)
            {
                var groupProp = serialized.FindProperty("outputGroup");
                if (groupProp != null && groupProp.objectReferenceValue == null)
                {
                    groupProp.objectReferenceValue = ambientGroup;
                    changed = true;
                }
            }

            if (changed)
            {
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(track);
            }

            return track;
        }

        private static GameObject FindOrCreateAudioSystem(Scene scene)
        {
            var sfxPlayers = FindInScene<SoundEffectPlayer>(scene);
            if (sfxPlayers.Count > 0)
                return sfxPlayers[0].gameObject;

            var ambientPlayers = FindInScene<AmbientAudioPlayer>(scene);
            if (ambientPlayers.Count > 0)
                return ambientPlayers[0].gameObject;

            var host = new GameObject("AudioSystem");
            SceneManager.MoveGameObjectToScene(host, scene);
            Undo.RegisterCreatedObjectUndo(host, "Crea AudioSystem");
            return host;
        }

        private static bool EnsureMuseumZone(Scene scene, Transform parent, AmbientTrack museumTrack)
        {
            var zones = FindInScene<AmbientZone>(scene);
            for (int i = 0; i < zones.Count; i++)
            {
                if (zones[i].name == "AmbientZone_Museo" || zones[i].Track == museumTrack)
                {
                    var serializedExisting = new SerializedObject(zones[i]);
                    AssignIfNull(serializedExisting, "track", museumTrack);
                    serializedExisting.ApplyModifiedProperties();
                    EditorUtility.SetDirty(zones[i]);
                    return false;
                }
            }

            var zoneObj = new GameObject("AmbientZone_Museo");
            zoneObj.transform.SetPositionAndRotation(DefaultMuseumZoneCenter, Quaternion.identity);
            zoneObj.transform.SetParent(parent, true);
            Undo.RegisterCreatedObjectUndo(zoneObj, "Crea AmbientZone_Museo");

            var zone = Undo.AddComponent<AmbientZone>(zoneObj);
            var serialized = new SerializedObject(zone);
            serialized.FindProperty("track").objectReferenceValue = museumTrack;
            serialized.FindProperty("priority").intValue = 10;
            serialized.FindProperty("center").vector3Value = Vector3.zero;
            serialized.FindProperty("size").vector3Value = DefaultMuseumZoneSize;
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(zone);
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

        private static AudioMixerGroup FindAmbientMixerGroup()
        {
            var guids = AssetDatabase.FindAssets("t:AudioMixer", new[] { "Assets" });
            for (int i = 0; i < guids.Length; i++)
            {
                var path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(path);
                if (!mixer)
                    continue;

                var groups = mixer.FindMatchingGroups("Ambienti");
                if (groups != null && groups.Length > 0)
                    return groups[0];

                groups = mixer.FindMatchingGroups("Ambient");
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
