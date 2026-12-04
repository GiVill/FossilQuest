using System;
using System.IO;
using System.Linq;
using FossilAR.Audio;
using FossilAR.UI;
using FossilAR.UI.Settings;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace FossilAR.Editor.UI
{
    /// <summary>
    /// Builds the shared warm UI theme/sprites and the editable MuseumSettingsWallCanvas prefab
    /// following Docs/Gameplay/UIStyleGuide.md, plus a 1-click Wall_05 placement & wiring command.
    /// </summary>
    [InitializeOnLoad]
    public static class MuseumSettingsWallBuilder
    {
        public const string PrefabPath = "Assets/Prefabs/UI/MuseumSettingsWallCanvas.prefab";
        public const string ThemeAssetPath = "Assets/Settings/UI/MuseumUITheme.asset";

        private const string AutoBuildSessionKey = "FossilAR.SettingsWall.AutoBuildAttempted";
        private const string SharedUiDir = "Assets/UI/Shared";
        private const string PanelCardSpritePath = SharedUiDir + "/UI_PanelCard.png";
        private const string ButtonSpritePath = SharedUiDir + "/UI_Button.png";
        private const string PillBadgeSpritePath = SharedUiDir + "/UI_PillBadge.png";
        private const string SliderBarSpritePath = SharedUiDir + "/UI_SliderBar.png";
        private const string CircleHandleSpritePath = SharedUiDir + "/UI_CircleHandle.png";
        private const string ChevronSpritePath = SharedUiDir + "/UI_Chevron.png";
        private const string MicIconTexturePath = "Assets/UI/FossilMuseum/Icon_Microphone.png";
        private const string FontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
        private const string ClickClipPath = "Assets/Audio/UI/UI_Click_01.ogg";
        private const string AudioMixerPath = "Assets/Audio/FossilQuestAudioMixer.mixer";

        private const string TargetWallName = "Wall_05";
        private const float WallCanvasScale = 0.00145f; // 1520x1000 -> 2.20 x 1.45 m on the 4.00 x 2.65 m white wall
        private const float WallSurfaceOffset = 0.015f; // 1.5 cm proud of the wall to prevent z-fighting
        private const float EyeHeightAboveFloor = 1.48f;

        static MuseumSettingsWallBuilder()
        {
            if (Application.isBatchMode || File.Exists(PrefabPath) || SessionState.GetBool(AutoBuildSessionKey, false))
                return;

            SessionState.SetBool(AutoBuildSessionKey, true);
            EditorApplication.delayCall += TryAutoCreatePrefabOnce;
        }

        private static void TryAutoCreatePrefabOnce()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode || File.Exists(PrefabPath))
                return;

            try
            {
                var prefab = EnsurePrefab(overwriteExisting: false);
                if (prefab) EditorGUIUtility.PingObject(prefab);
                Debug.Log("MUSEUM_SETTINGS_WALL_READY: Creato prefab " + PrefabPath);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        [MenuItem("Tools/FossilAR/Aggiorna e collega Impostazioni parete")]
        [MenuItem("Tools/FossilAR/Collega pannello Impostazioni in scena")]
        public static void UpdateAndConnectInActiveScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("Esci da Play Mode prima di aggiornare e collegare il pannello.");
                return;
            }

            try
            {
                EnsurePrefab(overwriteExisting: true);

                var scene = SceneManager.GetActiveScene();
                var controllers = scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<MuseumSettingsWallController>(true))
                    .ToArray();

                if (controllers.Length > 1)
                    throw new InvalidOperationException("Ci sono più istanze di MuseumSettingsWallCanvas nella scena: lasciarne una sola.");

                MuseumSettingsWallController target = controllers.Length == 1 ? controllers[0] : null;
                Connect(scene, target);
                Debug.Log("MUSEUM_SETTINGS_CONNECTED: Prefab aggiornato e bacheca Impostazioni posizionata/collegata sulla parete bianca (Wall_05). Salva la scena manualmente; Ctrl+Z annulla.");
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        [MenuItem("Tools/FossilAR/Rigenera solo prefab Impostazioni parete")]
        public static void RebuildPrefabOnly()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("Esci da Play Mode prima di rigenerare il prefab.");
                return;
            }

            var prefab = EnsurePrefab(overwriteExisting: true);
            Selection.activeObject = prefab;
            EditorGUIUtility.PingObject(prefab);
            Debug.Log("MUSEUM_SETTINGS_WALL_REBUILT: " + PrefabPath);
        }

        public static void Connect(Scene scene, MuseumSettingsWallController controller)
        {
            var origins = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<XROrigin>(true)).ToArray();
            if (origins.Length != 1 || !origins[0].Camera)
                throw new InvalidOperationException("Serve un solo XR Origin con Camera nella scena aperta.");

            var origin = origins[0];
            var ambient = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<AmbientAudioPlayer>(true)).FirstOrDefault();
            var llm = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<LLMManager>(true)).FirstOrDefault();

            var systems = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<EventSystem>(true)).ToArray();
            if (systems.Length > 1)
                throw new InvalidOperationException("EventSystem duplicati nella scena: conservarne uno solo prima del collegamento.");

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Aggiorna e collega pannello Impostazioni parete");

            if (!controller)
            {
                var prefab = EnsurePrefab(overwriteExisting: false);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                Undo.RegisterCreatedObjectUndo(instance, "Istanzia bacheca Impostazioni");
                controller = instance.GetComponent<MuseumSettingsWallController>();
            }

            var view = controller.GetComponentInChildren<MuseumSettingsView>(true);
            if (!view || !view.canvas)
                throw new InvalidOperationException("Il pannello Impostazioni non contiene MuseumSettingsView/Canvas validi.");

            Undo.RecordObjects(new UnityEngine.Object[] { controller.transform, controller, view, view.canvas }, "Posiziona e collega Impostazioni");
            PositionAndScaleOnWhiteWall(scene, controller.transform, origin);

            controller.WireReferences(view, origin, ambient, llm);
            view.canvas.worldCamera = origin.Camera;

            var module = EnsureXRUiEventSystem(scene, systems.SingleOrDefault());

            foreach (var obj in new UnityEngine.Object[] { controller.transform, controller, view, view.canvas, module })
            {
                if (!obj) continue;
                EditorUtility.SetDirty(obj);
                PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
            }

            Selection.activeGameObject = controller.gameObject;
            EditorSceneManager.MarkSceneDirty(scene);
            Undo.CollapseUndoOperations(group);
        }

        private static void PositionAndScaleOnWhiteWall(Scene scene, Transform panelTransform, XROrigin origin)
        {
            var wall = scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => string.Equals(t.name, TargetWallName, StringComparison.Ordinal));

            float floorY = origin ? origin.transform.position.y : 0f;
            float targetY = floorY + EyeHeightAboveFloor;

            if (wall)
            {
                Bounds bounds;
                if (wall.TryGetComponent<Renderer>(out var wallRenderer))
                    bounds = wallRenderer.bounds;
                else if (wall.TryGetComponent<Collider>(out var wallCollider))
                    bounds = wallCollider.bounds;
                else
                    bounds = new Bounds(wall.position, new Vector3(0.30f, 3.0f, 4.0f));

                Vector3 pos = new Vector3(bounds.max.x + WallSurfaceOffset, targetY, bounds.center.z);
                Quaternion rot = Quaternion.LookRotation(Vector3.left, Vector3.up);

                float maxSafeWidth = Mathf.Max(1.2f, bounds.size.z - 0.8f);
                float desiredWidth = 1520f * WallCanvasScale;
                float scale = desiredWidth > maxSafeWidth ? maxSafeWidth / 1520f : WallCanvasScale;

                panelTransform.SetPositionAndRotation(pos, rot);
                panelTransform.localScale = Vector3.one * scale;
            }
            else
            {
                panelTransform.SetPositionAndRotation(
                    new Vector3(5.989f + WallSurfaceOffset, targetY, 0.002f),
                    Quaternion.LookRotation(Vector3.left, Vector3.up));
                panelTransform.localScale = Vector3.one * WallCanvasScale;
            }
        }

        public static MuseumUITheme EnsureSharedThemeAndSprites()
        {
            Directory.CreateDirectory(SharedUiDir);
            Directory.CreateDirectory(Path.GetDirectoryName(ThemeAssetPath));

            WritePng(PanelCardSpritePath, BuildRoundedRectTexture(128, 128, radius: 18f, borderThickness: 1.6f,
                borderAlpha: 0.24f, topHighlight: 0.04f));
            WritePng(ButtonSpritePath, BuildRoundedRectTexture(128, 128, radius: 12f, borderThickness: 1.6f,
                borderAlpha: 0.30f, topHighlight: 0.07f));
            WritePng(PillBadgeSpritePath, BuildRoundedRectTexture(96, 48, radius: 16f, borderThickness: 1.5f,
                borderAlpha: 0.30f, topHighlight: 0.05f));
            WritePng(SliderBarSpritePath, BuildRoundedRectTexture(64, 24, radius: 8f, borderThickness: 0f,
                borderAlpha: 0f, topHighlight: 0f));
            WritePng(CircleHandleSpritePath, BuildCircleTexture(64));
            WritePng(ChevronSpritePath, BuildChevronDownTexture(48));

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            ConfigureSpriteImporter(PanelCardSpritePath, new Vector4(24f, 24f, 24f, 24f));
            ConfigureSpriteImporter(ButtonSpritePath, new Vector4(18f, 18f, 18f, 18f));
            ConfigureSpriteImporter(PillBadgeSpritePath, new Vector4(20f, 16f, 20f, 16f));
            ConfigureSpriteImporter(SliderBarSpritePath, new Vector4(10f, 0f, 10f, 0f));
            ConfigureSpriteImporter(CircleHandleSpritePath, Vector4.zero);
            ConfigureSpriteImporter(ChevronSpritePath, Vector4.zero);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var theme = AssetDatabase.LoadAssetAtPath<MuseumUITheme>(ThemeAssetPath);
            if (!theme)
            {
                theme = ScriptableObject.CreateInstance<MuseumUITheme>();
                AssetDatabase.CreateAsset(theme, ThemeAssetPath);
            }

            theme.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            theme.panelCardSprite = AssetDatabase.LoadAssetAtPath<Sprite>(PanelCardSpritePath);
            theme.buttonSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ButtonSpritePath);
            theme.pillBadgeSprite = AssetDatabase.LoadAssetAtPath<Sprite>(PillBadgeSpritePath);
            theme.sliderBarSprite = AssetDatabase.LoadAssetAtPath<Sprite>(SliderBarSpritePath);
            theme.circleHandleSprite = AssetDatabase.LoadAssetAtPath<Sprite>(CircleHandleSpritePath);
            EditorUtility.SetDirty(theme);
            AssetDatabase.SaveAssets();
            return theme;
        }

        public static GameObject EnsurePrefab(bool overwriteExisting)
        {
            if (!overwriteExisting)
            {
                var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                if (existing) return existing;
            }

            var theme = EnsureSharedThemeAndSprites();
            if (!theme.font)
                throw new InvalidOperationException("Font TMP mancante: " + FontPath);

            var chevronSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ChevronSpritePath);
            var micIconTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(MicIconTexturePath);

            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));

            var root = new GameObject(
                "MuseumSettingsWallCanvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(CanvasGroup),
                typeof(TrackedDeviceGraphicRaycaster),
                typeof(MuseumSettingsView),
                typeof(MuseumSettingsWallController));

            try
            {
                root.layer = 5;
                var rt = root.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(1520f, 1000f);
                rt.localScale = Vector3.one * 0.001f;

                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.sortingOrder = 5;
                canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;

                root.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;

                var raycaster = root.GetComponent<TrackedDeviceGraphicRaycaster>();
                raycaster.ignoreReversedGraphics = true;
                raycaster.checkFor2DOcclusion = false;
                raycaster.checkFor3DOcclusion = false;

                var uiAudio = root.AddComponent<AudioSource>();
                uiAudio.playOnAwake = false;
                uiAudio.spatialBlend = 1f;
                uiAudio.maxDistance = 6f;
                var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AudioMixerPath);
                if (mixer)
                {
                    var uiGroups = mixer.FindMatchingGroups("UI");
                    if (uiGroups != null && uiGroups.Length > 0)
                        uiAudio.outputAudioMixerGroup = uiGroups[0];
                }
                var clickClip = AssetDatabase.LoadAssetAtPath<AudioClip>(ClickClipPath);

                var view = root.GetComponent<MuseumSettingsView>();
                view.theme = theme;
                view.canvas = canvas;
                view.visibility = root.GetComponent<CanvasGroup>();

                var controller = root.GetComponent<MuseumSettingsWallController>();
                controller.WireReferences(view, null, null, null);

                // ================= BACKGROUND & HEADER =================
                SlicedPanel("Background", rt, 0, 0, 1520, 1000, theme.panelCardSprite, theme.background);
                SlicedPanel("HeaderAccent", rt, 32, 34, 7, 78, theme.sliderBarSprite, theme.accentSand);

                var eyebrow = Text("Eyebrow", rt, theme, "FOSSIL QUEST  \u00B7  IMPOSTAZIONI", 54, 30, 860, 30, 21, FontStyles.Bold, theme.accentSand);
                eyebrow.characterSpacing = 4.5f;

                var heading = Text("Title", rt, theme, "Controlli del museo", 54, 64, 860, 50, 40, FontStyles.Bold, theme.inkPrimary);
                heading.characterSpacing = 0.8f;

                // Quiet header buttons matching Analysis screen (Centra / Chiudi)
                view.restartVisitButton = Button("Btn_Ricomincia", rt, theme, "Ricomincia", 1134, 42, 188, 60, 23,
                    FontStyles.Bold, TextAlignmentOptions.Center, uiAudio, clickClip, out view.restartVisitLabel);
                view.restartVisitButton.colors = theme.CreateQuietHeaderColors();
                AttachHoverHelp(view.restartVisitButton.gameObject,
                    "Riavvia la visita del museo dall'inizio (richiede una seconda conferma).");

                view.backToTitleButton = Button("Btn_Titolo", rt, theme, "Titolo", 1336, 42, 152, 60, 23,
                    FontStyles.Bold, TextAlignmentOptions.Center, uiAudio, clickClip, out view.backToTitleLabel);
                view.backToTitleButton.colors = theme.CreateQuietHeaderColors();
                AttachHoverHelp(view.backToTitleButton.gameObject,
                    "Torna alla schermata iniziale di Fossil Quest.");

                FlatStrip("HeaderDivider", rt, 32, 134, 1456, 2, theme.borderSubtle);

                // ================= TOP LEFT: AUDIO E MICROFONO (32, 156, 716, 456) =================
                var audioCard = SlicedPanel("Card_Audio", rt, 32, 156, 716, 456, theme.panelCardSprite, theme.surfaceCard);
                Text("Title", audioCard, theme, "Audio e microfono", 28, 20, 660, 38, 29, FontStyles.Bold, theme.inkPrimary);

                // Master Volume
                Text("LblVolume", audioCard, theme, "Volume generale", 28, 78, 224, 40, 23, FontStyles.Normal, theme.inkPrimary);
                view.masterVolumeSlider = CreateSlider("Slider_Volume", audioCard, theme, 260, 78, 334, 40);
                AttachHoverHelp(view.masterVolumeSlider.gameObject,
                    "Regola il volume complessivo di musica, effetti sonori e voce guida.");
                view.masterVolumeValue = Text("ValVolume", audioCard, theme, "100%", 602, 78, 86, 40, 24, FontStyles.Bold, theme.accentSand);
                view.masterVolumeValue.alignment = TextAlignmentOptions.MidlineRight;

                // Ambient Audio Toggle
                Text("LblAmbient", audioCard, theme, "Suoni ambientali", 28, 134, 400, 50, 23, FontStyles.Normal, theme.inkPrimary);
                view.ambientToggleButton = TogglePill("Btn_Ambienti", audioCard, theme, "ATTIVI", 450, 134, 238, 50,
                    uiAudio, clickClip, out view.ambientToggleDot, out view.ambientToggleLabel);
                AttachHoverHelp(view.ambientToggleButton.gameObject,
                    "Attiva o disattiva il sottofondo ambientale della sala del museo.");

                // Voice TTS Toggle (Gemma)
                Text("LblVoice", audioCard, theme, "Voce guida IA (Gemma)", 28, 196, 400, 50, 23, FontStyles.Normal, theme.inkPrimary);
                view.voiceToggleButton = TogglePill("Btn_Voce", audioCard, theme, "ATTIVA", 450, 196, 238, 50,
                    uiAudio, clickClip, out view.voiceToggleDot, out view.voiceToggleLabel);
                AttachHoverHelp(view.voiceToggleButton.gameObject,
                    "Disattivando la voce, le risposte della guida restano comunque leggibili in chat.");

                FlatStrip("MicDivider", audioCard, 28, 260, 660, 1.5f, theme.borderSubtle);

                // Microphone Section Header
                float micTitleX = 28f;
                if (micIconTexture)
                {
                    var iconRt = Rect("MicIcon", audioCard, 28, 275, 22, 22);
                    var raw = iconRt.gameObject.AddComponent<RawImage>();
                    raw.texture = micIconTexture;
                    raw.color = theme.accentSand;
                    raw.raycastTarget = false;
                    micTitleX = 58f;
                }
                Text("LblMic", audioCard, theme, "Microfono di input", micTitleX, 270, 340, 32, 21, FontStyles.Bold, theme.accentSand);
                view.micCountLabel = Text("MicCount", audioCard, theme, "Rilevamento…", 420, 272, 268, 28, 18, FontStyles.Normal, theme.inkMuted);
                view.micCountLabel.alignment = TextAlignmentOptions.MidlineRight;

                // Dropdown Trigger + Refresh Button
                var ddRt = SlicedPanel("Btn_MicDropdown", audioCard, 28, 310, 536, 54, theme.buttonSprite, Color.white);
                var ddImg = ddRt.GetComponent<Image>();
                ddImg.raycastTarget = true;
                view.micDropdownButton = ddRt.gameObject.AddComponent<Button>();
                view.micDropdownButton.targetGraphic = ddImg;
                view.micDropdownButton.navigation = new Navigation { mode = Navigation.Mode.None };
                view.micDropdownButton.colors = new ColorBlock
                {
                    normalColor = theme.surfaceInset,
                    highlightedColor = theme.buttonNormal,
                    pressedColor = theme.buttonHover,
                    selectedColor = theme.surfaceInset,
                    disabledColor = theme.buttonDisabled,
                    colorMultiplier = 1f,
                    fadeDuration = 0.08f
                };
                var ddFx = ddRt.gameObject.AddComponent<UIButtonFeedback>();
                ddFx.ConfigureAudio(uiAudio, clickClip, isToggle: true);
                AttachHoverHelp(ddRt.gameObject,
                    "Seleziona il microfono da usare per fare domande vocali alla guida paleontologica.");

                view.micDropdownLabel = Text("SelectedMic", ddRt, theme, "Predefinito", 18, 4, 466, 46, 21, FontStyles.Normal, theme.inkPrimary);
                var chevRt = Rect("Chevron", ddRt, 536 - 38, (54 - 22) * 0.5f, 22, 22);
                chevRt.pivot = new Vector2(0.5f, 0.5f);
                chevRt.anchoredPosition = new Vector2(536 - 27, -27);
                var chevImg = chevRt.gameObject.AddComponent<Image>();
                chevImg.sprite = chevronSprite;
                chevImg.color = theme.accentSand;
                chevImg.raycastTarget = false;
                view.micDropdownChevron = chevRt;

                view.micRefreshButton = Button("Btn_RefreshMic", audioCard, theme, "Aggiorna", 576, 310, 112, 54, 19,
                    FontStyles.Bold, TextAlignmentOptions.Center, uiAudio, clickClip, out _);
                AttachHoverHelp(view.micRefreshButton.gameObject,
                    "Aggiorna l'elenco dei microfoni attualmente collegati al visore o al PC.");

                // Mic Test Button + Live VU Meter Box
                var testRt = SlicedPanel("Btn_TestMic", audioCard, 28, 378, 224, 54, theme.buttonSprite, Color.white);
                var testImg = testRt.GetComponent<Image>();
                testImg.raycastTarget = true;
                view.micTestButton = testRt.gameObject.AddComponent<Button>();
                view.micTestButton.targetGraphic = testImg;
                view.micTestButton.navigation = new Navigation { mode = Navigation.Mode.None };
                view.micTestButton.colors = theme.CreateSecondaryColors();
                var testFx = testRt.gameObject.AddComponent<UIButtonFeedback>();
                testFx.ConfigureAudio(uiAudio, clickClip);
                AttachHoverHelp(testRt.gameObject,
                    "Avvia un test live di 5 secondi sul microfono selezionato per verificare il livello voce.");

                var testDotRt = Rect("Dot", testRt, 20, (54 - 13) * 0.5f, 13, 13);
                view.micTestDot = testDotRt.gameObject.AddComponent<Image>();
                view.micTestDot.sprite = theme.circleHandleSprite;
                view.micTestDot.color = theme.accentTerracotta;
                view.micTestDot.raycastTarget = false;

                view.micTestLabel = Text("Label", testRt, theme, "Test microfono", 42, 4, 168, 46, 20, FontStyles.Bold, theme.inkPrimary);
                view.micTestLabel.alignment = TextAlignmentOptions.MidlineLeft;

                var vuBox = SlicedPanel("VuBox", audioCard, 266, 378, 422, 54, theme.buttonSprite, theme.surfaceInset);
                vuBox.GetComponent<Image>().raycastTarget = true;
                AttachHoverHelp(vuBox.gameObject,
                    "Indicatore del volume rilevato dal microfono selezionato durante il test.");

                view.micVuStatusLabel = Text("VuStatus", vuBox, theme, "Pronto \u00B7 premi Test e parla", 16, 6, 326, 22, 16, FontStyles.Bold, theme.inkMuted);
                view.micVuDbLabel = Text("VuDb", vuBox, theme, "--", 346, 6, 60, 22, 15, FontStyles.Bold, theme.accentSand);
                view.micVuDbLabel.alignment = TextAlignmentOptions.MidlineRight;

                var vuTrack = SlicedPanel("VuTrack", vuBox, 16, 33, 390, 12, theme.sliderBarSprite, theme.surfaceCard);
                var vuFillGo = new GameObject("VuFill", typeof(RectTransform), typeof(Image));
                vuFillGo.layer = 5;
                vuFillGo.transform.SetParent(vuTrack, false);
                var vuFillRt = vuFillGo.GetComponent<RectTransform>();
                vuFillRt.anchorMin = Vector2.zero;
                vuFillRt.anchorMax = new Vector2(0f, 1f);
                vuFillRt.offsetMin = Vector2.zero;
                vuFillRt.offsetMax = Vector2.zero;
                view.micVuFill = vuFillGo.GetComponent<Image>();
                view.micVuFill.sprite = theme.sliderBarSprite;
                view.micVuFill.type = Image.Type.Sliced;
                view.micVuFill.color = theme.statusOk;
                view.micVuFill.raycastTarget = false;

                // ================= TOP RIGHT: GUIDA IA (772, 156, 716, 456) =================
                var aiCard = SlicedPanel("Card_IA", rt, 772, 156, 716, 456, theme.panelCardSprite, theme.surfaceCard);
                Text("Title", aiCard, theme, "Guida IA \u00B7 stato servizi", 28, 20, 660, 38, 29, FontStyles.Bold, theme.inkPrimary);

                var groqRow = ServiceRow("Row_Groq", aiCard, theme, "Groq  (Chat + Voce STT)", 28, 88, 660, 70,
                    out view.groqBadgeBg, out view.groqBadgeDot, out view.groqBadgeLabel);
                AttachHoverHelp(groqRow.gameObject,
                    "Groq gestisce le risposte della guida IA e la trascrizione vocale (chiave configurata da Unity).");

                var azureRow = ServiceRow("Row_Azure", aiCard, theme, "Azure Speech  (Voce guida)", 28, 176, 660, 70,
                    out view.azureBadgeBg, out view.azureBadgeDot, out view.azureBadgeLabel);
                AttachHoverHelp(azureRow.gameObject,
                    "Azure Speech genera la voce italiana della guida IA (opzionale; configurata da Unity).");

                FlatStrip("AiDivider", aiCard, 28, 274, 660, 1.5f, theme.borderSubtle);
                var diagEyebrow = Text("DiagEyebrow", aiCard, theme, "DIAGNOSTICA RETE", 28, 296, 400, 28, 18, FontStyles.Bold, theme.accentSand);
                diagEyebrow.characterSpacing = 2.5f;

                view.testConnectionButton = Button("Btn_TestIA", aiCard, theme, "Verifica connessione", 28, 340, 292, 74, 23,
                    FontStyles.Bold, TextAlignmentOptions.Center, uiAudio, clickClip, out view.testConnectionLabel);
                view.testConnectionButton.colors = theme.CreatePrimaryColors();
                AttachHoverHelp(view.testConnectionButton.gameObject,
                    "Verifica in tempo reale la connessione di rete e la validità della chiave Groq.");

                var diagBox = SlicedPanel("DiagBox", aiCard, 336, 340, 352, 74, theme.buttonSprite, theme.surfaceInset);
                diagBox.GetComponent<Image>().raycastTarget = true;
                AttachHoverHelp(diagBox.gameObject,
                    "Mostra l'esito e il tempo di risposta dell'ultima verifica di connessione.");
                view.aiDiagnosticLabel = Text("DiagText", diagBox, theme, "Pronto per la verifica.", 18, 6, 316, 62, 21, FontStyles.Normal, theme.inkMuted);
                view.aiDiagnosticLabel.alignment = TextAlignmentOptions.MidlineLeft;
                view.aiDiagnosticLabel.textWrappingMode = TextWrappingModes.Normal;

                // ================= BOTTOM LEFT: ROTAZIONE E COMANDI (32, 632, 716, 264) =================
                var moveCard = SlicedPanel("Card_Movimento", rt, 32, 632, 716, 264, theme.panelCardSprite, theme.surfaceCard);
                Text("Title", moveCard, theme, "Rotazione e comandi", 28, 20, 660, 38, 29, FontStyles.Bold, theme.inkPrimary);

                var snapLbl = Text("LblSnap", moveCard, theme, "Rotazione a scatti\n(stick destro)", 28, 70, 236, 56, 21, FontStyles.Normal, theme.inkMuted);
                snapLbl.textWrappingMode = TextWrappingModes.Normal;

                view.snap30Button = Button("Btn_Snap30", moveCard, theme, "30°", 278, 70, 128, 56, 24,
                    FontStyles.Bold, TextAlignmentOptions.Center, uiAudio, clickClip, out _);
                AttachHoverHelp(view.snap30Button.gameObject,
                    "Ruota la visuale a scatti morbidi di 30° con lo stick destro.");

                view.snap45Button = Button("Btn_Snap45", moveCard, theme, "45°", 419, 70, 128, 56, 24,
                    FontStyles.Bold, TextAlignmentOptions.Center, uiAudio, clickClip, out _);
                AttachHoverHelp(view.snap45Button.gameObject,
                    "Ruota la visuale a scatti bilanciati di 45° con lo stick destro (consigliato).");

                view.snap60Button = Button("Btn_Snap60", moveCard, theme, "60°", 560, 70, 128, 56, 24,
                    FontStyles.Bold, TextAlignmentOptions.Center, uiAudio, clickClip, out _);
                AttachHoverHelp(view.snap60Button.gameObject,
                    "Ruota la visuale a scatti rapidi di 60° con lo stick destro.");

                var controlsBox = SlicedPanel("ComandiBox", moveCard, 28, 144, 660, 98, theme.buttonSprite, theme.surfaceInset);
                Text("CmdTitle", controlsBox, theme, "COMANDI RAPIDI", 20, 10, 300, 22, 16, FontStyles.Bold, theme.accentSand)
                    .characterSpacing = 3f;
                Text("CmdRow1L", controlsBox, theme, "Stick SX  \u00B7  Cammina", 20, 38, 280, 26, 19, FontStyles.Normal, theme.inkPrimary);
                Text("CmdRow1R", controlsBox, theme, "Grip  \u00B7  Impugna / Scava", 316, 38, 326, 26, 19, FontStyles.Normal, theme.inkPrimary);
                Text("CmdRow2L", controlsBox, theme, "Stick DX  \u00B7  Ruota a scatti", 20, 66, 280, 26, 19, FontStyles.Normal, theme.inkPrimary);
                Text("CmdRow2R", controlsBox, theme, "A \u00B7 Analizza / Parla  \u00B7  B \u00B7 Chiudi", 316, 66, 326, 26, 19, FontStyles.Normal, theme.inkPrimary);

                // ================= BOTTOM RIGHT: ASSISTENZA E RECUPERO (772, 632, 716, 264) =================
                var assistCard = SlicedPanel("Card_Assistenza", rt, 772, 632, 716, 264, theme.panelCardSprite, theme.surfaceCard);
                Text("Title", assistCard, theme, "Assistenza e recupero", 28, 20, 660, 38, 29, FontStyles.Bold, theme.inkPrimary);

                view.resetToolsButton = TwoLineButton("Btn_ResetStrumenti", assistCard, theme,
                    "Reset strumenti", "Pala e Piccone", 28, 104, 320, 106, uiAudio, clickClip);
                AttachHoverHelp(view.resetToolsButton.gameObject,
                    "Riporta Pala e Piccone alla postazione di scavo se incastrati o caduti lontano.");

                view.recoverSpecimensButton = TwoLineButton("Btn_RecuperaReperti", assistCard, theme,
                    "Recupera reperti", "Solo estratti liberi", 368, 104, 320, 106, uiAudio, clickClip);
                AttachHoverHelp(view.recoverSpecimensButton.gameObject,
                    "Riporta solo i reperti estratti e liberi in zona visibile (conserva montaggi e chat IA).");

                // ================= SMART CONTEXTUAL FOOTER (32, 916, 1456, 60) =================
                var footer = SlicedPanel("Footer", rt, 32, 916, 1456, 60, theme.buttonSprite, theme.surfaceInset);
                view.footerBackground = footer.GetComponent<Image>();

                var pillRt = SlicedPanel("FooterPill", footer, 18, 14, 114, 32, theme.pillBadgeSprite, new Color(0.18f, 0.14f, 0.11f, 1f));
                view.footerPillBg = pillRt.GetComponent<Image>();
                view.footerPillLabel = Text("PillText", pillRt, theme, "PRONTO", 6, 2, 102, 28, 15, FontStyles.Bold, theme.accentSand);
                view.footerPillLabel.alignment = TextAlignmentOptions.Center;
                view.footerPillLabel.characterSpacing = 1.8f;

                view.footerFeedbackLabel = Text("Feedback", footer, theme,
                    "Punta un controllo per leggerne la descrizione e premi il grilletto per interagire.",
                    148, 6, 1288, 48, 21, FontStyles.Normal, theme.accentSand);
                view.footerFeedbackLabel.alignment = TextAlignmentOptions.MidlineLeft;

                // ================= IN-CANVAS VR MICROPHONE DROPDOWN OVERLAY (LAST = ALWAYS ON TOP) =================
                BuildMicDropdownOverlay(rt, theme, view, uiAudio, clickClip);

                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void BuildMicDropdownOverlay(RectTransform canvasRoot, MuseumUITheme theme,
            MuseumSettingsView view, AudioSource uiAudio, AudioClip clickClip)
        {
            var overlayRt = Rect("MicDropdownOverlay", canvasRoot, 0, 0, 1520, 1000);
            view.micDropdownOverlay = overlayRt.gameObject;

            // Full-canvas transparent backdrop so clicking outside closes the menu cleanly
            var backdropImg = overlayRt.gameObject.AddComponent<Image>();
            backdropImg.color = new Color(0f, 0f, 0f, 0.01f);
            backdropImg.raycastTarget = true;
            var backdropBtn = overlayRt.gameObject.AddComponent<Button>();
            backdropBtn.targetGraphic = backdropImg;
            backdropBtn.transition = Selectable.Transition.None;
            backdropBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            view.micDropdownBackdrop = backdropBtn;

            // Dropdown panel directly below Btn_MicDropdown (card x=32+28=60, y=156+310+54+8=528)
            var panelRt = SlicedPanel("DropdownPanel", overlayRt, 60, 528, 536, 276,
                theme.panelCardSprite, new Color(0.114f, 0.086f, 0.071f, 0.99f));
            panelRt.GetComponent<Image>().raycastTarget = true;

            var scroll = panelRt.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36f;

            var viewportRt = Rect("Viewport", panelRt, 10, 10, 516, 256);
            viewportRt.gameObject.AddComponent<RectMask2D>();
            var vpImg = viewportRt.gameObject.AddComponent<Image>();
            vpImg.color = Color.clear;
            vpImg.raycastTarget = true;
            scroll.viewport = viewportRt;

            var contentRt = Rect("Content", viewportRt, 0, 0, 516, 0);
            var layout = contentRt.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(0, 0, 2, 2);
            layout.spacing = 6f;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = contentRt.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.content = contentRt;
            view.micDropdownListContent = contentRt;

            // Reusable option template (inactive at edit time, instantiated at runtime per device)
            var tplRt = SlicedPanel("MicOptionTemplate", contentRt, 0, 0, 516, 54, theme.buttonSprite, Color.white);
            var tplImg = tplRt.GetComponent<Image>();
            tplImg.raycastTarget = true;
            var tplLayout = tplRt.gameObject.AddComponent<LayoutElement>();
            tplLayout.minHeight = 54f;
            tplLayout.preferredHeight = 54f;

            var tplBtn = tplRt.gameObject.AddComponent<Button>();
            tplBtn.targetGraphic = tplImg;
            tplBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            tplBtn.colors = theme.CreateSecondaryColors();
            var tplFx = tplRt.gameObject.AddComponent<UIButtonFeedback>();
            tplFx.ConfigureAudio(uiAudio, clickClip);
            AttachHoverHelp(tplRt.gameObject, "Seleziona questo microfono per le domande vocali.");

            var nameLbl = Text("DeviceName", tplRt, theme, "Dispositivo", 16, 4, 392, 46, 20, FontStyles.Normal, theme.inkPrimary);
            nameLbl.alignment = TextAlignmentOptions.MidlineLeft;
            var activeLbl = Text("ActiveTag", tplRt, theme, "", 414, 4, 86, 46, 15, FontStyles.Bold, theme.statusOkText);
            activeLbl.alignment = TextAlignmentOptions.MidlineRight;

            tplRt.gameObject.SetActive(false);
            view.micOptionTemplate = tplBtn;

            overlayRt.gameObject.SetActive(false);
        }

        private static XRUIInputModule EnsureXRUiEventSystem(Scene scene, EventSystem system)
        {
            if (!system)
            {
                var eventGo = new GameObject("XR UI EventSystem", typeof(EventSystem));
                SceneManager.MoveGameObjectToScene(eventGo, scene);
                Undo.RegisterCreatedObjectUndo(eventGo, "Crea EventSystem XR");
                system = eventGo.GetComponent<EventSystem>();
            }

            var module = system.GetComponent<XRUIInputModule>() ?? Undo.AddComponent<XRUIInputModule>(system.gameObject);
            Undo.RecordObject(module, "Configura input Canvas XR");
            foreach (var other in system.GetComponents<BaseInputModule>())
            {
                if (other == module || !other.enabled) continue;
                Undo.RecordObject(other, "Disabilita input UI duplicato");
                other.enabled = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(other);
            }

            module.enabled = true;
            module.enableXRInput = true;
            module.enableMouseInput = true;
            module.enableTouchInput = module.enableGamepadInput = module.enableJoystickInput = false;
            return module;
        }

        #region UI Construction Helpers

        private static void AttachHoverHelp(GameObject target, string helpText)
        {
            var helper = target.GetComponent<UIHoverHelp>() ?? target.AddComponent<UIHoverHelp>();
            helper.HelpText = helpText;
        }

        private static RectTransform Rect(string name, Transform parent, float x, float y, float width, float height)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        private static RectTransform SlicedPanel(string name, Transform parent, float x, float y, float w, float h, Sprite sprite, Color color)
        {
            var rt = Rect(name, parent, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = sprite ? Image.Type.Sliced : Image.Type.Simple;
            img.color = color;
            img.raycastTarget = false;
            return rt;
        }

        private static RectTransform FlatStrip(string name, Transform parent, float x, float y, float w, float h, Color color)
        {
            var rt = Rect(name, parent, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return rt;
        }

        private static TMP_Text Text(string name, Transform parent, MuseumUITheme theme, string content,
            float x, float y, float w, float h, float size, FontStyles style, Color color)
        {
            var rt = Rect(name, parent, x, y, w, h);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = theme.font;
            tmp.text = content;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.enableAutoSizing = false;
            tmp.richText = false;
            tmp.extraPadding = true;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static Button Button(string name, Transform parent, MuseumUITheme theme, string caption,
            float x, float y, float w, float h, float fontSize, FontStyles style, TextAlignmentOptions align,
            AudioSource audioSource, AudioClip clickClip, out TMP_Text labelOut)
        {
            var rt = SlicedPanel(name, parent, x, y, w, h, theme.buttonSprite, Color.white);
            var img = rt.GetComponent<Image>();
            img.raycastTarget = true;

            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.colors = theme.CreateSecondaryColors();

            var fx = rt.gameObject.AddComponent<UIButtonFeedback>();
            fx.ConfigureAudio(audioSource, clickClip);

            float pad = w < 140f ? 8f : 14f;
            labelOut = Text("Label", rt, theme, caption, pad, 4, w - 2f * pad, h - 8, fontSize, style, theme.inkPrimary);
            labelOut.alignment = align;
            return btn;
        }

        private static Button TwoLineButton(string name, Transform parent, MuseumUITheme theme,
            string title, string subtitle, float x, float y, float w, float h,
            AudioSource audioSource, AudioClip clickClip)
        {
            var rt = SlicedPanel(name, parent, x, y, w, h, theme.buttonSprite, Color.white);
            var img = rt.GetComponent<Image>();
            img.raycastTarget = true;

            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.colors = theme.CreateSecondaryColors();

            var fx = rt.gameObject.AddComponent<UIButtonFeedback>();
            fx.ConfigureAudio(audioSource, clickClip);

            var mainLbl = Text("Title", rt, theme, title, 16, 20, w - 32, 36, 26, FontStyles.Bold, theme.inkPrimary);
            mainLbl.alignment = TextAlignmentOptions.Center;

            var subLbl = Text("Subtitle", rt, theme, subtitle, 16, 60, w - 32, 26, 17, FontStyles.Normal, theme.accentSand);
            subLbl.alignment = TextAlignmentOptions.Center;
            return btn;
        }

        private static Button TogglePill(string name, Transform parent, MuseumUITheme theme, string initialText,
            float x, float y, float w, float h, AudioSource audioSource, AudioClip clickClip,
            out Image dotOut, out TMP_Text labelOut)
        {
            var rt = SlicedPanel(name, parent, x, y, w, h, theme.pillBadgeSprite, Color.white);
            var img = rt.GetComponent<Image>();
            img.raycastTarget = true;

            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.colors = theme.CreateActiveToggleColors();

            var fx = rt.gameObject.AddComponent<UIButtonFeedback>();
            fx.ConfigureAudio(audioSource, clickClip, isToggle: true);

            var dotRt = Rect("Dot", rt, 22, (h - 14f) * 0.5f, 14, 14);
            dotOut = dotRt.gameObject.AddComponent<Image>();
            dotOut.sprite = theme.circleHandleSprite;
            dotOut.color = theme.statusOk;
            dotOut.raycastTarget = false;

            labelOut = Text("Label", rt, theme, initialText, 46, 4, w - 60, h - 8, 21, FontStyles.Bold, theme.statusOkText);
            labelOut.alignment = TextAlignmentOptions.MidlineLeft;
            return btn;
        }

        private static RectTransform ServiceRow(string name, Transform parent, MuseumUITheme theme, string serviceTitle,
            float x, float y, float w, float h, out Image badgeBg, out Image badgeDot, out TMP_Text badgeLabel)
        {
            var row = SlicedPanel(name, parent, x, y, w, h, theme.buttonSprite, theme.surfaceInset);
            row.GetComponent<Image>().raycastTarget = true;
            Text("Name", row, theme, serviceTitle, 22, 4, 384, h - 8, 23, FontStyles.Normal, theme.inkPrimary);

            float badgeW = 228f;
            float badgeH = 42f;
            var badgeRt = SlicedPanel("Badge", row, w - badgeW - 14f, (h - badgeH) * 0.5f, badgeW, badgeH,
                theme.pillBadgeSprite, theme.statusOkBg);
            badgeBg = badgeRt.GetComponent<Image>();

            var dotRt = Rect("Dot", badgeRt, 16, (badgeH - 13f) * 0.5f, 13, 13);
            badgeDot = dotRt.gameObject.AddComponent<Image>();
            badgeDot.sprite = theme.circleHandleSprite;
            badgeDot.color = theme.statusOk;
            badgeDot.raycastTarget = false;

            badgeLabel = Text("State", badgeRt, theme, "Configurato", 38, 2, badgeW - 48, badgeH - 4, 20, FontStyles.Bold, theme.statusOkText);
            badgeLabel.alignment = TextAlignmentOptions.MidlineLeft;
            return row;
        }

        private static Slider CreateSlider(string name, Transform parent, MuseumUITheme theme, float x, float y, float w, float h)
        {
            var rt = Rect(name, parent, x, y, w, h);
            // Transparent hit catcher on slider root so XR hover triggers UIHoverHelp cleanly across the whole track
            var hitCatcher = rt.gameObject.AddComponent<Image>();
            hitCatcher.color = new Color(0f, 0f, 0f, 0.001f);
            hitCatcher.raycastTarget = true;

            var slider = rt.gameObject.AddComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 1f;
            slider.navigation = new Navigation { mode = Navigation.Mode.None };

            float trackInsetY = (h - 14f) * 0.5f;
            var bg = Stretch("Background", rt, new Vector2(0f, trackInsetY), new Vector2(0f, -trackInsetY));
            var bgImg = bg.gameObject.AddComponent<Image>();
            bgImg.sprite = theme.sliderBarSprite;
            bgImg.type = Image.Type.Sliced;
            bgImg.color = theme.surfaceInset;

            var fillArea = Stretch("Fill Area", rt, new Vector2(4f, trackInsetY), new Vector2(-4f, -trackInsetY));
            var fill = Stretch("Fill", fillArea, Vector2.zero, Vector2.zero);
            var fillImg = fill.gameObject.AddComponent<Image>();
            fillImg.sprite = theme.sliderBarSprite;
            fillImg.type = Image.Type.Sliced;
            fillImg.color = theme.accentTerracotta;

            const float handleSize = 34f;
            float handleInsetY = (h - handleSize) * 0.5f;
            var handleArea = Stretch("Handle Slide Area", rt, new Vector2(handleSize * 0.5f, handleInsetY), new Vector2(-handleSize * 0.5f, -handleInsetY));
            var handle = new GameObject("Handle", typeof(RectTransform)).GetComponent<RectTransform>();
            handle.gameObject.layer = 5;
            handle.SetParent(handleArea, false);
            handle.anchorMin = new Vector2(0.5f, 0f);
            handle.anchorMax = new Vector2(0.5f, 1f);
            handle.sizeDelta = new Vector2(handleSize, 0f);
            var handleImg = handle.gameObject.AddComponent<Image>();
            handleImg.sprite = theme.circleHandleSprite;
            handleImg.color = theme.accentSand;

            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImg;
            return slider;
        }

        private static RectTransform Stretch(string name, Transform parent, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            return rt;
        }

        #endregion

        #region Shared Procedural 9-Sliced Sprites

        private static void ConfigureSpriteImporter(string path, Vector4 border)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spriteBorder = border;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        private static Texture2D BuildRoundedRectTexture(int w, int h, float radius, float borderThickness, float borderAlpha, float topHighlight)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            float halfW = w * 0.5f;
            float halfH = h * 0.5f;
            float boxX = halfW - radius - 2f;
            float boxY = halfH - radius - 2f;

            for (int y = 0; y < h; y++)
            {
                float ny = (y + 0.5f) / h;
                for (int x = 0; x < w; x++)
                {
                    float qx = Mathf.Abs((x + 0.5f) - halfW) - boxX;
                    float qy = Mathf.Abs((y + 0.5f) - halfH) - boxY;
                    float dist = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f))
                                 + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;

                    float alpha = Mathf.Clamp01(0.5f - dist * 0.9f);
                    if (alpha <= 0.001f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    float shade = 1f - (1f - ny) * topHighlight;
                    Color col = new Color(shade, shade, shade, 1f);

                    if (borderThickness > 0.01f && borderAlpha > 0.001f)
                    {
                        float rim = Mathf.Clamp01(1f - Mathf.Abs(dist + borderThickness) / (borderThickness + 0.6f));
                        col = Color.Lerp(col, Color.white, rim * borderAlpha);
                    }
                    col.a = alpha;
                    tex.SetPixel(x, y, col);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildCircleTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float c = size * 0.5f;
            float r = c - 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt(Mathf.Pow((x + 0.5f) - c, 2f) + Mathf.Pow((y + 0.5f) - c, 2f)) - r;
                    float a = Mathf.Clamp01(0.5f - d * 0.9f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildChevronDownTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Vector2 a = new Vector2(size * 0.20f, size * 0.64f);
            Vector2 b = new Vector2(size * 0.50f, size * 0.34f);
            Vector2 c = new Vector2(size * 0.80f, size * 0.64f);
            float halfThickness = size * 0.085f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Mathf.Min(DistanceToSegment(p, a, b), DistanceToSegment(p, b, c)) - halfThickness;
                    float alpha = Mathf.Clamp01(0.5f - d * 0.9f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            return tex;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq <= 0.0001f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            return Vector2.Distance(p, a + ab * t);
        }

        private static void WritePng(string path, Texture2D tex)
        {
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        #endregion
    }
}
