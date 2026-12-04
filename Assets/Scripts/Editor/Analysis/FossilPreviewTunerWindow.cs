using System;
using System.Collections.Generic;
using System.Linq;
using FossilAR.Excavation;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FossilAR.Editor.Analysis
{
    /// <summary>
    /// Interactive Editor window using the exact runtime FossilModelPreview camera/lighting
    /// to orient and zoom each fossil's 3D preview and save it directly onto its FossilAnalysisProfile.
    /// </summary>
    public sealed class FossilPreviewTunerWindow : EditorWindow
    {
        private sealed class Entry
        {
            public string DisplayName;
            public string SourceLabel;
            public GameObject SourceObject;
            public FossilAnalysisProfile Profile;
        }

        private readonly List<Entry> entries = new();
        private int selectedIndex = -1;
        private Vector2 listScroll;

        private FossilModelPreview preview;
        private string previewError;
        private Quaternion editRotation = Quaternion.identity;
        private Vector3 editEuler;
        private float editZoom = 1f;
        private bool dirtyEdits;

        [MenuItem("Tools/FossilAR/Orienta anteprime 3D reperti")]
        public static void Open()
        {
            var window = GetWindow<FossilPreviewTunerWindow>("Anteprime 3D Reperti");
            window.minSize = new Vector2(820f, 560f);
            window.Show();
        }

        private void OnEnable()
        {
            EditorApplication.playModeStateChanged += HandlePlayModeChanged;
            RefreshEntries();
        }

        private void OnDisable()
        {
            EditorApplication.playModeStateChanged -= HandlePlayModeChanged;
            DisposePreview();
        }

        private void OnDestroy()
        {
            DisposePreview();
        }

        private void HandlePlayModeChanged(PlayModeStateChange state)
        {
            DisposePreview();
            if (state == PlayModeStateChange.EnteredEditMode)
                RebuildSelectedPreview();
        }

        private void RefreshEntries()
        {
            var previouslySelectedProfile = selectedIndex >= 0 && selectedIndex < entries.Count
                ? entries[selectedIndex].Profile
                : null;

            entries.Clear();
            var seenProfiles = new HashSet<FossilAnalysisProfile>();

            // 1. Scan prefabs under Assets/Prefabs
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" });
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!prefab) continue;

                var target = prefab.GetComponentInChildren<IFossilAnalysisTarget>(true);
                if (target == null || !target.AnalysisProfile || !seenProfiles.Add(target.AnalysisProfile))
                    continue;

                var go = (target as Component)?.gameObject ?? prefab;
                entries.Add(new Entry
                {
                    DisplayName = ResolveEntryName(target, go),
                    SourceLabel = "Prefab: " + prefab.name,
                    SourceObject = go,
                    Profile = target.AnalysisProfile
                });
            }

            // 2. Also scan active scene for any specimen not yet in Assets/Prefabs
            var scene = SceneManager.GetActiveScene();
            if (scene.IsValid() && scene.isLoaded)
            {
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var target in root.GetComponentsInChildren<IFossilAnalysisTarget>(true))
                    {
                        if (target == null || !target.AnalysisProfile || !seenProfiles.Add(target.AnalysisProfile))
                            continue;

                        var go = (target as Component)?.gameObject;
                        if (!go) continue;

                        entries.Add(new Entry
                        {
                            DisplayName = ResolveEntryName(target, go),
                            SourceLabel = "Scena: " + go.name,
                            SourceObject = go,
                            Profile = target.AnalysisProfile
                        });
                    }
                }
            }

            entries.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase));

            int nextIndex = previouslySelectedProfile
                ? entries.FindIndex(e => e.Profile == previouslySelectedProfile)
                : (entries.Count > 0 ? 0 : -1);
            if (nextIndex < 0 && entries.Count > 0)
                nextIndex = 0;

            SelectEntry(nextIndex);
        }

        private static string ResolveEntryName(IFossilAnalysisTarget target, GameObject go)
        {
            if (target is FossilAssemblyPiece piece)
                return "Triceratopo · " + piece.AnalysisDisplayName;

            string profileName = target.AnalysisProfile ? target.AnalysisProfile.name : go.name;
            if (profileName.StartsWith("Reperto_", StringComparison.OrdinalIgnoreCase))
                profileName = profileName.Substring("Reperto_".Length).Replace('_', ' ');
            return profileName;
        }

        private void SelectEntry(int index)
        {
            if (index < 0 || index >= entries.Count)
            {
                selectedIndex = -1;
                DisposePreview();
                return;
            }

            selectedIndex = index;
            dirtyEdits = false;
            RebuildSelectedPreview();
        }

        private void RebuildSelectedPreview()
        {
            DisposePreview();
            previewError = null;

            if (selectedIndex < 0 || selectedIndex >= entries.Count)
                return;

            var entry = entries[selectedIndex];
            if (!entry.SourceObject || !entry.Profile)
            {
                previewError = "Reperto o profilo non valido.";
                return;
            }

            try
            {
                preview = new FossilModelPreview(entry.SourceObject, 512, entry.Profile);
                editRotation = preview.InitialRotation;
                editEuler = NormalizeEuler(editRotation.eulerAngles);
                editZoom = entry.Profile.EffectivePreviewZoom;
                preview.SetRotation(editRotation);
                preview.SetZoom(editZoom);
                preview.RenderImmediate();
            }
            catch (Exception ex)
            {
                previewError = ex.Message;
                DisposePreview();
            }

            Repaint();
        }

        private void DisposePreview()
        {
            preview?.Dispose();
            preview = null;
        }

        private void OnGUI()
        {
            DrawTopToolbar();

            if (entries.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "Nessun reperto con FossilAnalysisProfile trovato in Assets/Prefabs o nella scena aperta.",
                    MessageType.Info);
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                DrawSidebar();
                DrawPreviewPane();
            }
        }

        private void DrawTopToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Aggiorna elenco", EditorStyles.toolbarButton, GUILayout.Width(115f)))
                    RefreshEntries();

                GUILayout.Space(8f);
                int customCount = entries.Count(e => e.Profile && e.Profile.useCustomPreviewRotation);
                GUILayout.Label($"Reperti trovati: {entries.Count}  |  Personalizzati: {customCount}", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();

                using (new EditorGUI.DisabledScope(entries.Count <= 1))
                {
                    if (GUILayout.Button("← Precedente", EditorStyles.toolbarButton, GUILayout.Width(100f)))
                        SelectEntry((selectedIndex - 1 + entries.Count) % entries.Count);
                    if (GUILayout.Button("Successivo →", EditorStyles.toolbarButton, GUILayout.Width(100f)))
                        SelectEntry((selectedIndex + 1) % entries.Count);
                }
            }
        }

        private void DrawSidebar()
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(250f)))
            {
                GUILayout.Space(6f);
                EditorGUILayout.LabelField("Reperti", EditorStyles.boldLabel);

                listScroll = EditorGUILayout.BeginScrollView(listScroll);
                for (int i = 0; i < entries.Count; i++)
                {
                    var entry = entries[i];
                    bool isSelected = i == selectedIndex;
                    bool isCustom = entry.Profile && entry.Profile.useCustomPreviewRotation;

                    var prevBg = GUI.backgroundColor;
                    if (isSelected)
                        GUI.backgroundColor = new Color(0.79f, 0.52f, 0.38f, 1f);
                    else if (isCustom)
                        GUI.backgroundColor = new Color(0.65f, 0.72f, 0.45f, 0.85f);

                    string prefix = isCustom ? "✓ " : "• ";
                    if (GUILayout.Button(prefix + entry.DisplayName, LeftAlignedButtonStyle(), GUILayout.Height(26f)))
                        SelectEntry(i);

                    GUI.backgroundColor = prevBg;
                }
                EditorGUILayout.EndScrollView();
            }
        }

        private void DrawPreviewPane()
        {
            var entry = entries[selectedIndex];

            using (new EditorGUILayout.VerticalScope())
            {
                GUILayout.Space(6f);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(entry.DisplayName, EditorStyles.largeLabel);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("Seleziona profilo", GUILayout.Width(125f)))
                    {
                        Selection.activeObject = entry.Profile;
                        EditorGUIUtility.PingObject(entry.Profile);
                    }
                }

                EditorGUILayout.LabelField(
                    $"{entry.SourceLabel}  ·  Profilo: {entry.Profile.name}" +
                    (entry.Profile.useCustomPreviewRotation ? "  [Personalizzato]" : "  [Auto]"),
                    EditorStyles.miniLabel);

                GUILayout.Space(6f);

                if (!string.IsNullOrEmpty(previewError))
                {
                    EditorGUILayout.HelpBox(previewError, MessageType.Error);
                    return;
                }

                if (preview == null || !preview.Texture)
                {
                    EditorGUILayout.HelpBox("Anteprima non disponibile.", MessageType.Warning);
                    return;
                }

                // Square interactive 3D viewport
                float availableW = Mathf.Max(260f, position.width - 285f);
                float availableH = Mathf.Max(220f, position.height - 255f);
                float side = Mathf.Clamp(Mathf.Min(availableW, availableH), 220f, 440f);

                Rect previewRect = GUILayoutUtility.GetRect(side, side, GUILayout.ExpandWidth(false));
                previewRect.x += Mathf.Max(0f, (availableW - side) * 0.5f);

                GUI.DrawTexture(previewRect, preview.Texture, ScaleMode.ScaleToFit, false);
                Handles.DrawSolidRectangleWithOutline(previewRect, Color.clear, new Color(0.88f, 0.75f, 0.59f, 0.45f));

                HandlePreviewInput(previewRect);

                EditorGUILayout.LabelField(
                    "Trascina col tasto sinistro per ruotare  ·  Rotella per zoom  ·  Vista identica al pannello Quest",
                    EditorStyles.centeredGreyMiniLabel);

                GUILayout.Space(6f);

                // Quick orientation presets
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Fronte")) ApplyRotation(Quaternion.identity);
                    if (GUILayout.Button("Retro 180°")) ApplyRotation(Quaternion.Euler(0f, 180f, 0f));
                    if (GUILayout.Button("Alto (-90° X)")) ApplyRotation(Quaternion.Euler(-90f, 0f, 0f));
                    if (GUILayout.Button("Basso (+90° X)")) ApplyRotation(Quaternion.Euler(90f, 0f, 0f));
                    if (GUILayout.Button("Sinistra")) ApplyRotation(Quaternion.Euler(0f, 90f, 0f));
                    if (GUILayout.Button("Destra")) ApplyRotation(Quaternion.Euler(0f, -90f, 0f));
                    if (GUILayout.Button("+90° Z")) ApplyRotation(Quaternion.AngleAxis(90f, Vector3.forward) * editRotation);
                    if (GUILayout.Button("Auto")) ApplyRotation(preview.AutoRotation);
                }

                GUILayout.Space(6f);

                // Exact numeric Euler + Zoom controls
                EditorGUI.BeginChangeCheck();
                Vector3 nextEuler = EditorGUILayout.Vector3Field("Rotazione iniziale (Euler)", editEuler);
                float nextZoom = EditorGUILayout.Slider("Zoom anteprima", editZoom, 0.5f, 2.0f);
                if (EditorGUI.EndChangeCheck())
                {
                    editEuler = nextEuler;
                    editRotation = Quaternion.Euler(editEuler);
                    editZoom = nextZoom;
                    dirtyEdits = true;
                    preview.SetRotation(editRotation);
                    preview.SetZoom(editZoom);
                    preview.RenderImmediate();
                    Repaint();
                }

                GUILayout.Space(8f);

                // Save / Reset action bar
                using (new EditorGUILayout.HorizontalScope())
                {
                    var prevColor = GUI.backgroundColor;
                    GUI.backgroundColor = dirtyEdits
                        ? new Color(0.56f, 0.65f, 0.30f, 1f)
                        : new Color(0.79f, 0.52f, 0.38f, 1f);

                    string saveLabel = dirtyEdits
                        ? "Salva orientamento su profilo *"
                        : "Salva orientamento su profilo";
                    if (GUILayout.Button(saveLabel, GUILayout.Height(34f)))
                        SaveToProfile(entry.Profile);

                    GUI.backgroundColor = prevColor;

                    if (GUILayout.Button("Ripristina Auto", GUILayout.Height(34f), GUILayout.Width(135f)))
                        ResetProfileToAuto(entry.Profile);
                }
            }
        }

        private void HandlePreviewInput(Rect rect)
        {
            var e = Event.current;
            if (!rect.Contains(e.mousePosition))
                return;

            if (e.type == EventType.MouseDrag && e.button == 0)
            {
                preview.Rotate(new Vector2(-e.delta.x * 0.45f, -e.delta.y * 0.45f));
                editRotation = preview.CurrentRotation;
                editEuler = NormalizeEuler(editRotation.eulerAngles);
                dirtyEdits = true;
                preview.RenderImmediate();
                e.Use();
                Repaint();
            }
            else if (e.type == EventType.ScrollWheel)
            {
                editZoom = Mathf.Clamp(editZoom - e.delta.y * 0.04f, 0.5f, 2.0f);
                dirtyEdits = true;
                preview.SetZoom(editZoom);
                preview.RenderImmediate();
                e.Use();
                Repaint();
            }
        }

        private void ApplyRotation(Quaternion rot)
        {
            if (preview == null) return;
            editRotation = rot;
            editEuler = NormalizeEuler(rot.eulerAngles);
            dirtyEdits = true;
            preview.SetRotation(editRotation);
            preview.RenderImmediate();
            Repaint();
        }

        private void SaveToProfile(FossilAnalysisProfile profile)
        {
            if (!profile) return;
            Undo.RecordObject(profile, "Salva orientamento anteprima 3D");
            profile.useCustomPreviewRotation = true;
            profile.previewEulerRotation = RoundEuler(editEuler);
            profile.previewZoom = Mathf.Round(editZoom * 100f) / 100f;
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            dirtyEdits = false;
            Debug.Log($"PREVIEW_SAVED: {profile.name} → rotazione {profile.previewEulerRotation}, zoom {profile.previewZoom:0.00}", profile);
            Repaint();
        }

        private void ResetProfileToAuto(FossilAnalysisProfile profile)
        {
            if (!profile || preview == null) return;
            Undo.RecordObject(profile, "Ripristina orientamento Auto anteprima 3D");
            profile.useCustomPreviewRotation = false;
            profile.previewEulerRotation = Vector3.zero;
            profile.previewZoom = 1f;
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            editRotation = preview.AutoRotation;
            editEuler = NormalizeEuler(editRotation.eulerAngles);
            editZoom = 1f;
            dirtyEdits = false;
            preview.SetRotation(editRotation);
            preview.SetZoom(editZoom);
            preview.RenderImmediate();
            Repaint();
        }

        private static Vector3 NormalizeEuler(Vector3 euler) => new Vector3(
            NormalizeAngle(euler.x),
            NormalizeAngle(euler.y),
            NormalizeAngle(euler.z));

        private static float NormalizeAngle(float angle)
        {
            angle %= 360f;
            if (angle > 180f) angle -= 360f;
            if (angle < -180f) angle += 360f;
            return Mathf.Round(angle * 10f) / 10f;
        }

        private static Vector3 RoundEuler(Vector3 euler) => new Vector3(
            Mathf.Round(euler.x * 10f) / 10f,
            Mathf.Round(euler.y * 10f) / 10f,
            Mathf.Round(euler.z * 10f) / 10f);

        private static GUIStyle LeftAlignedButtonStyle()
        {
            var style = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(8, 8, 2, 2)
            };
            return style;
        }
    }
}
