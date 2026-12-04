using System;
using System.IO;
using System.Linq;
using FossilAR.Audio;
using FossilAR.Excavation;
using FossilAR.Exhibition;
using FossilAR.UI;
using FossilAR.UI.Tutorial;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace FossilAR.Editor.UI
{
    /// <summary>
    /// Builds the editable MuseumTutorialCanvas World Space prefab styled after the FossilMuseum main analysis screen
    /// and Docs/Gameplay/UIStyleGuide.md, plus a 1-click Undo-safe command to wire it into the active scene.
    /// </summary>
    [InitializeOnLoad]
    public static class MuseumTutorialBuilder
    {
        public const string PrefabPath = "Assets/Prefabs/UI/MuseumTutorialCanvas.prefab";

        private const string AutoBuildSessionKey = "FossilAR.Tutorial.AutoBuildAttempted.v2";
        private const string SharedUiDir = "Assets/UI/Shared";
        private const string CardFillSpritePath = SharedUiDir + "/UI_CardFillRounded.png";
        private const string CardOutlineSpritePath = SharedUiDir + "/UI_CardOutlineRounded.png";
        private const string PillOutlineSpritePath = SharedUiDir + "/UI_PillOutlineRounded.png";
        private const string FontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        private const float CanvasWidth = 960f;
        private const float CanvasHeight = 308f;
        private const float CanonicalScale = 0.001f;

        static MuseumTutorialBuilder()
        {
            if (Application.isBatchMode || SessionState.GetBool(AutoBuildSessionKey, false))
                return;

            SessionState.SetBool(AutoBuildSessionKey, true);
            EditorApplication.delayCall += TryAutoCreateOrUpgradePrefabOnce;
        }

        private static void TryAutoCreateOrUpgradePrefabOnce()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            try
            {
                if (!NeedsPrefabBuild())
                    return;

                var prefab = EnsurePrefab(overwriteExisting: true);
                if (prefab) EditorGUIUtility.PingObject(prefab);
                Debug.Log("MUSEUM_TUTORIAL_READY: Prefab aggiornato (stile FossilMuseum) in " + PrefabPath);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        private static bool NeedsPrefabBuild()
        {
            if (!File.Exists(PrefabPath) || !File.Exists(CardOutlineSpritePath))
                return true;

            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (!existing)
                return true;

            var view = existing.GetComponent<MuseumTutorialView>();
            return !view || !view.brandVerticalAccent || !view.ctaCardBorder || !view.actionPillBorder || !view.footerHintLabel;
        }

        [MenuItem("Tools/FossilAR/Applica e collega Tutorial guidato")]
        public static void ApplyAndConnectInActiveScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("Esci da Play Mode prima di applicare e collegare il tutorial guidato.");
                return;
            }

            try
            {
                EnsurePrefab(overwriteExisting: true);

                var scene = SceneManager.GetActiveScene();
                var controllers = scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<MuseumTutorialController>(true))
                    .ToArray();

                if (controllers.Length > 1)
                    throw new InvalidOperationException("Ci sono più istanze di MuseumTutorialCanvas nella scena: lasciarne una sola.");

                MuseumTutorialController target = controllers.Length == 1 ? controllers[0] : null;
                Connect(scene, target);
                Debug.Log("MUSEUM_TUTORIAL_CONNECTED: Prefab aggiornato, tutorial guidato collegato e vecchio benvenuto disattivato. Salva la scena manualmente (Ctrl+S); Ctrl+Z annulla.");
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        [MenuItem("Tools/FossilAR/Rigenera solo prefab Tutorial")]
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
            Debug.Log("MUSEUM_TUTORIAL_REBUILT: " + PrefabPath);
        }

        public static void Connect(Scene scene, MuseumTutorialController controller)
        {
            var origins = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<XROrigin>(true)).ToArray();
            if (origins.Length != 1 || !origins[0].Camera)
                throw new InvalidOperationException("Serve un solo XR Origin con Camera nella scena aperta.");

            var origin = origins[0];
            var scanner = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<FossilModelScanner>(true)).FirstOrDefault();
            var progress = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MuseumProgress>(true)).FirstOrDefault();
            var stratifiedSite = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<StratifiedDigSite>(true)).FirstOrDefault();
            var museumZone = scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<AmbientZone>(true))
                .FirstOrDefault(z => z.name.IndexOf("Museo", StringComparison.OrdinalIgnoreCase) >= 0);
            var shovels = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ShovelDigTool>(true)).ToArray();
            var pickaxes = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<DigTool>(true)).ToArray();
            var legacyWelcomes = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MuseumWelcomeScreen>(true)).ToArray();

            var systems = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<EventSystem>(true)).ToArray();
            if (systems.Length > 1)
                throw new InvalidOperationException("EventSystem duplicati nella scena: conservarne uno solo prima del collegamento.");

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Applica e collega Tutorial guidato");

            if (controller)
            {
                var existingView = controller.GetComponentInChildren<MuseumTutorialView>(true);
                if (!existingView || !existingView.brandVerticalAccent || !existingView.ctaCardBorder)
                {
                    Undo.DestroyObjectImmediate(controller.gameObject);
                    controller = null;
                }
            }

            if (!controller)
            {
                var prefab = EnsurePrefab(overwriteExisting: false);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                Undo.RegisterCreatedObjectUndo(instance, "Istanzia MuseumTutorialCanvas");
                controller = instance.GetComponent<MuseumTutorialController>();
            }

            var view = controller.GetComponentInChildren<MuseumTutorialView>(true);
            if (!view || !view.canvas)
                throw new InvalidOperationException("MuseumTutorialCanvas non contiene MuseumTutorialView/Canvas validi.");

            Undo.RecordObjects(new UnityEngine.Object[] { controller.transform, controller, view, view.canvas }, "Collega Tutorial guidato");

            Transform refTransform = origin.Camera ? origin.Camera.transform : origin.transform;
            Vector3 flatForward = Vector3.ProjectOnPlane(refTransform.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 0.0001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            Vector3 previewPos = origin.transform.position + flatForward * 1.45f + Vector3.up * 1.25f;
            Quaternion previewRot = Quaternion.LookRotation(flatForward, Vector3.up);
            controller.transform.SetPositionAndRotation(previewPos, previewRot);
            controller.transform.localScale = Vector3.one * CanonicalScale;

            controller.WireReferences(view, origin, scanner, progress, stratifiedSite, museumZone, shovels, pickaxes);
            view.canvas.worldCamera = origin.Camera;

            var module = EnsureXRUiEventSystem(scene, systems.SingleOrDefault());

            foreach (var legacy in legacyWelcomes)
            {
                if (!legacy) continue;
                Undo.RecordObject(legacy, "Disattiva vecchio benvenuto");
                var serializedLegacy = new SerializedObject(legacy);
                var skipProp = serializedLegacy.FindProperty("skipWelcomeScreen");
                if (skipProp != null)
                {
                    skipProp.boolValue = true;
                    serializedLegacy.ApplyModifiedProperties();
                }

                legacy.enabled = false;
                if (legacy.gameObject.activeSelf)
                {
                    Undo.RecordObject(legacy.gameObject, "Disattiva oggetto vecchio benvenuto");
                    legacy.gameObject.SetActive(false);
                }
                EditorUtility.SetDirty(legacy);
            }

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

        public static GameObject EnsurePrefab(bool overwriteExisting)
        {
            if (!overwriteExisting)
            {
                var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                if (existing) return existing;
            }

            var theme = MuseumSettingsWallBuilder.EnsureSharedThemeAndSprites();
            if (!theme || !theme.font)
                throw new InvalidOperationException("Tema condiviso o font TMP mancante: " + FontPath);

            EnsureOutlineSprites(out var cardFillSprite, out var cardOutlineSprite, out var pillOutlineSprite);

            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));

            var root = new GameObject(
                "MuseumTutorialCanvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(CanvasGroup),
                typeof(TrackedDeviceGraphicRaycaster),
                typeof(MuseumTutorialView),
                typeof(MuseumTutorialController));

            try
            {
                root.layer = 5;
                var rt = root.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(CanvasWidth, CanvasHeight);
                rt.localScale = Vector3.one * CanonicalScale;

                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.sortingOrder = 25;
                canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;

                root.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;

                var raycaster = root.GetComponent<TrackedDeviceGraphicRaycaster>();
                raycaster.ignoreReversedGraphics = true;
                raycaster.checkFor2DOcclusion = false;
                raycaster.checkFor3DOcclusion = false;

                var view = root.GetComponent<MuseumTutorialView>();
                view.theme = theme;
                view.canvas = canvas;
                view.visibility = root.GetComponent<CanvasGroup>();

                var controller = root.GetComponent<MuseumTutorialController>();
                controller.WireReferences(view, null, null, null, null, null, null, null);

                // ================= OUTER PANEL (FossilMuseum .card) =================
                var panelFill = CreateSlicedImage("PanelFill", root.transform, cardFillSprite,
                    new Color(0.114f, 0.086f, 0.071f, 0.97f));
                StretchFull(panelFill.rectTransform);
                view.panelFill = panelFill;

                var panelBorder = CreateSlicedImage("PanelBorder", root.transform, cardOutlineSprite,
                    new Color(0.878f, 0.745f, 0.592f, 0.34f));
                StretchFull(panelBorder.rectTransform);
                view.panelBorder = panelBorder;

                // ================= HEADER (FossilMuseum .assistant-header) =================
                var header = CreateRect("Header", root.transform);
                header.anchorMin = new Vector2(0f, 1f);
                header.anchorMax = new Vector2(1f, 1f);
                header.pivot = new Vector2(0.5f, 1f);
                header.offsetMin = new Vector2(24f, -94f);
                header.offsetMax = new Vector2(-24f, -14f);

                // Vertical sand-gold accent bar on the left of brand title (.brand-accent)
                var brandAccent = CreateSlicedImage("BrandVerticalAccent", header, theme.pillBadgeSprite, theme.accentSand);
                var accentRt = brandAccent.rectTransform;
                accentRt.anchorMin = new Vector2(0f, 0.5f);
                accentRt.anchorMax = new Vector2(0f, 0.5f);
                accentRt.pivot = new Vector2(0f, 0.5f);
                accentRt.anchoredPosition = Vector2.zero;
                accentRt.sizeDelta = new Vector2(7f, 52f);
                view.brandVerticalAccent = brandAccent;

                // Brand title + subtitle stack (.brand-stack)
                var brandStack = CreateRect("BrandStack", header);
                brandStack.anchorMin = new Vector2(0f, 0f);
                brandStack.anchorMax = new Vector2(0f, 1f);
                brandStack.pivot = new Vector2(0f, 0.5f);
                brandStack.offsetMin = new Vector2(22f, 8f);
                brandStack.offsetMax = new Vector2(540f, -8f);

                var brandTitle = CreateText("BrandTitleLabel", brandStack, theme.font, 32f, FontStyles.Bold,
                    theme.inkPrimary, TextAlignmentOptions.TopLeft);
                var brandTitleRt = brandTitle.rectTransform;
                brandTitleRt.anchorMin = new Vector2(0f, 1f);
                brandTitleRt.anchorMax = new Vector2(1f, 1f);
                brandTitleRt.pivot = new Vector2(0.5f, 1f);
                brandTitleRt.offsetMin = new Vector2(0f, -38f);
                brandTitleRt.offsetMax = Vector2.zero;
                brandTitle.textWrappingMode = TextWrappingModes.NoWrap;
                view.brandTitleLabel = brandTitle;

                var subtitle = CreateText("SubtitleLabel", brandStack, theme.font, 20f, FontStyles.Normal,
                    theme.accentSand, TextAlignmentOptions.BottomLeft);
                var subtitleRt = subtitle.rectTransform;
                subtitleRt.anchorMin = new Vector2(0f, 0f);
                subtitleRt.anchorMax = new Vector2(1f, 0f);
                subtitleRt.pivot = new Vector2(0.5f, 0f);
                subtitleRt.offsetMin = Vector2.zero;
                subtitleRt.offsetMax = new Vector2(0f, 26f);
                subtitle.textWrappingMode = TextWrappingModes.NoWrap;
                view.subtitleLabel = subtitle;

                // Progress dots + connectors positioned cleanly left of outline Skip button
                var progressRt = CreateRect("ProgressIndicator", header);
                progressRt.anchorMin = new Vector2(1f, 0.5f);
                progressRt.anchorMax = new Vector2(1f, 0.5f);
                progressRt.pivot = new Vector2(1f, 0.5f);
                progressRt.anchoredPosition = new Vector2(-146f, 0f);
                progressRt.sizeDelta = new Vector2(154f, 28f);

                var dots = new Image[MuseumTutorialCatalog.StepCount];
                var connectors = new Image[MuseumTutorialCatalog.StepCount - 1];
                const float dotSize = 15f;
                const float dotStepX = 44f;
                const float startX = 10f;

                for (int i = 0; i < connectors.Length; i++)
                {
                    var line = CreateSolidImage($"Connector_{i + 1}", progressRt, theme.borderSubtle);
                    var lineRt = line.rectTransform;
                    lineRt.anchorMin = new Vector2(0f, 0.5f);
                    lineRt.anchorMax = new Vector2(0f, 0.5f);
                    lineRt.pivot = new Vector2(0f, 0.5f);
                    lineRt.anchoredPosition = new Vector2(startX + i * dotStepX + dotSize * 0.5f, 0f);
                    lineRt.sizeDelta = new Vector2(dotStepX, 3f);
                    connectors[i] = line;
                }

                for (int i = 0; i < dots.Length; i++)
                {
                    var dot = CreateImage($"StepDot_{i + 1}", progressRt, theme.circleHandleSprite, theme.accentSand);
                    var dotRt = dot.rectTransform;
                    dotRt.anchorMin = new Vector2(0f, 0.5f);
                    dotRt.anchorMax = new Vector2(0f, 0.5f);
                    dotRt.pivot = new Vector2(0.5f, 0.5f);
                    dotRt.anchoredPosition = new Vector2(startX + i * dotStepX + dotSize * 0.5f, 0f);
                    dotRt.sizeDelta = new Vector2(dotSize, dotSize);
                    dots[i] = dot;
                }

                view.stepDots = dots;
                view.stepConnectors = connectors;

                // Outline quiet Skip button matching Centra / Chiudi in FossilMuseum (>= 60px height per UIStyleGuide)
                var skipBtn = CreateOutlineQuietButton("SkipButton", header, theme, cardFillSprite, cardOutlineSprite,
                    "Salta", 24f, out var skipLabel);
                var skipRt = skipBtn.GetComponent<RectTransform>();
                skipRt.anchorMin = new Vector2(1f, 0.5f);
                skipRt.anchorMax = new Vector2(1f, 0.5f);
                skipRt.pivot = new Vector2(1f, 0.5f);
                skipRt.anchoredPosition = Vector2.zero;
                skipRt.sizeDelta = new Vector2(120f, 60f);
                view.skipButton = skipBtn;
                view.skipButtonLabel = skipLabel;

                // Delicate horizontal header divider across full width (FossilMuseum .assistant-header border-bottom)
                var divider = CreateSolidImage("HeaderDivider", root.transform,
                    new Color(0.878f, 0.745f, 0.592f, 0.18f));
                var divRt = divider.rectTransform;
                divRt.anchorMin = new Vector2(0f, 1f);
                divRt.anchorMax = new Vector2(1f, 1f);
                divRt.pivot = new Vector2(0.5f, 1f);
                divRt.offsetMin = new Vector2(2f, -97.5f);
                divRt.offsetMax = new Vector2(-2f, -96f);
                view.headerDivider = divider;

                // ================= INNER CTA CARD (FossilMuseum .voice-cta) =================
                var ctaRoot = CreateRect("StepCtaCard", root.transform);
                ctaRoot.anchorMin = Vector2.zero;
                ctaRoot.anchorMax = Vector2.one;
                ctaRoot.offsetMin = new Vector2(24f, 54f);
                ctaRoot.offsetMax = new Vector2(-24f, -112f);

                var ctaFill = CreateSlicedImage("CtaCardFill", ctaRoot, cardFillSprite,
                    new Color(0.176f, 0.129f, 0.106f, 1f));
                StretchFull(ctaFill.rectTransform);
                view.ctaCardFill = ctaFill;

                var ctaBorder = CreateSlicedImage("CtaCardBorder", ctaRoot, cardOutlineSprite,
                    new Color(0.792f, 0.518f, 0.380f, 0.58f));
                StretchFull(ctaBorder.rectTransform);
                view.ctaCardBorder = ctaBorder;

                // Circular terracotta step emblem on the left (.voice-mic-circle)
                var circleBg = CreateImage("StepCircle", ctaRoot, theme.circleHandleSprite, theme.accentTerracotta);
                var circleRt = circleBg.rectTransform;
                circleRt.anchorMin = new Vector2(0f, 0.5f);
                circleRt.anchorMax = new Vector2(0f, 0.5f);
                circleRt.pivot = new Vector2(0f, 0.5f);
                circleRt.anchoredPosition = new Vector2(20f, 0f);
                circleRt.sizeDelta = new Vector2(60f, 60f);
                view.stepCircleBackground = circleBg;

                var circleLabel = CreateText("StepCircleLabel", circleBg.transform, theme.font, 26f, FontStyles.Bold,
                    new Color(1f, 0.969f, 0.922f, 1f), TextAlignmentOptions.Center);
                StretchFull(circleLabel.rectTransform);
                view.stepCircleLabel = circleLabel;

                // Center text stack (title + 2-line readable description)
                var textColumn = CreateRect("TextColumn", ctaRoot);
                textColumn.anchorMin = Vector2.zero;
                textColumn.anchorMax = Vector2.one;
                textColumn.offsetMin = new Vector2(98f, 14f);
                textColumn.offsetMax = new Vector2(-236f, -14f);

                var title = CreateText("TitleLabel", textColumn, theme.font, 30f, FontStyles.Bold, theme.inkPrimary,
                    TextAlignmentOptions.TopLeft);
                var titleRt = title.rectTransform;
                titleRt.anchorMin = new Vector2(0f, 1f);
                titleRt.anchorMax = new Vector2(1f, 1f);
                titleRt.pivot = new Vector2(0.5f, 1f);
                titleRt.offsetMin = new Vector2(0f, -40f);
                titleRt.offsetMax = Vector2.zero;
                title.textWrappingMode = TextWrappingModes.NoWrap;
                title.overflowMode = TextOverflowModes.Ellipsis;
                view.titleLabel = title;

                var body = CreateText("BodyLabel", textColumn, theme.font, 26f, FontStyles.Normal, theme.inkMuted,
                    TextAlignmentOptions.TopLeft);
                var bodyRt = body.rectTransform;
                bodyRt.anchorMin = Vector2.zero;
                bodyRt.anchorMax = Vector2.one;
                bodyRt.offsetMin = Vector2.zero;
                bodyRt.offsetMax = new Vector2(0f, -42f);
                body.textWrappingMode = TextWrappingModes.Normal;
                body.lineSpacing = 2f;
                view.bodyLabel = body;

                // Right action pill matching "Tieni ( A )" (.voice-key-badge)
                var pillRoot = CreateRect("ActionKeyPill", ctaRoot);
                pillRoot.anchorMin = new Vector2(1f, 0.5f);
                pillRoot.anchorMax = new Vector2(1f, 0.5f);
                pillRoot.pivot = new Vector2(1f, 0.5f);
                pillRoot.anchoredPosition = new Vector2(-18f, 0f);
                pillRoot.sizeDelta = new Vector2(204f, 62f);

                var pillFill = CreateSlicedImage("ActionPillFill", pillRoot, theme.pillBadgeSprite,
                    new Color(0.090f, 0.071f, 0.063f, 1f));
                StretchFull(pillFill.rectTransform);
                view.actionPillFill = pillFill;

                var pillBorder = CreateSlicedImage("ActionPillBorder", pillRoot, pillOutlineSprite,
                    new Color(0.878f, 0.745f, 0.592f, 0.36f));
                StretchFull(pillBorder.rectTransform);
                view.actionPillBorder = pillBorder;

                var verbLabel = CreateText("ActionVerbLabel", pillRoot, theme.font, 21f, FontStyles.Bold,
                    theme.accentSand, TextAlignmentOptions.MidlineRight);
                var verbRt = verbLabel.rectTransform;
                verbRt.anchorMin = new Vector2(0f, 0f);
                verbRt.anchorMax = new Vector2(0f, 1f);
                verbRt.pivot = new Vector2(0f, 0.5f);
                verbRt.offsetMin = new Vector2(14f, 0f);
                verbRt.offsetMax = new Vector2(102f, 0f);
                verbLabel.textWrappingMode = TextWrappingModes.NoWrap;
                view.actionVerbLabel = verbLabel;

                var keyCapBg = CreateSlicedImage("KeyCapBackground", pillRoot, theme.pillBadgeSprite, theme.accentTerracotta);
                var keyCapRt = keyCapBg.rectTransform;
                keyCapRt.anchorMin = new Vector2(1f, 0.5f);
                keyCapRt.anchorMax = new Vector2(1f, 0.5f);
                keyCapRt.pivot = new Vector2(1f, 0.5f);
                keyCapRt.anchoredPosition = new Vector2(-9f, 0f);
                keyCapRt.sizeDelta = new Vector2(86f, 44f);
                view.keyCapBackground = keyCapBg;

                var keyCapLabel = CreateText("KeyCapLabel", keyCapBg.transform, theme.font, 21f, FontStyles.Bold,
                    new Color(1f, 0.969f, 0.922f, 1f), TextAlignmentOptions.Center);
                StretchFull(keyCapLabel.rectTransform);
                keyCapLabel.textWrappingMode = TextWrappingModes.NoWrap;
                view.keyCapLabel = keyCapLabel;

                // ================= FOOTER LEGEND (FossilMuseum .controller-hints) =================
                var footer = CreateText("FooterHintLabel", root.transform, theme.font, 20f, FontStyles.Normal,
                    theme.inkMuted, TextAlignmentOptions.Center);
                var footerRt = footer.rectTransform;
                footerRt.anchorMin = new Vector2(0f, 0f);
                footerRt.anchorMax = new Vector2(1f, 0f);
                footerRt.pivot = new Vector2(0.5f, 0f);
                footerRt.offsetMin = new Vector2(24f, 10f);
                footerRt.offsetMax = new Vector2(-24f, 46f);
                footer.textWrappingMode = TextWrappingModes.NoWrap;
                footer.overflowMode = TextOverflowModes.Ellipsis;
                view.footerHintLabel = footer;

                // Render Step 1 as default preview in Prefab / Edit Mode
                view.RenderStep(MuseumTutorialCatalog.Steps[0], new bool[MuseumTutorialCatalog.StepCount], 0,
                    allDone: false, celebratingStep: false);

                var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                if (!saved)
                    throw new InvalidOperationException("Impossibile salvare il prefab " + PrefabPath);

                AssetDatabase.SaveAssets();
                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void EnsureOutlineSprites(out Sprite cardFill, out Sprite cardOutline, out Sprite pillOutline)
        {
            Directory.CreateDirectory(SharedUiDir);

            WritePng(CardFillSpritePath, BuildRoundedFillTexture(128, 128, radius: 22f));
            WritePng(CardOutlineSpritePath, BuildRoundedOutlineTexture(128, 128, radius: 22f, thickness: 2.0f));
            WritePng(PillOutlineSpritePath, BuildRoundedOutlineTexture(128, 64, radius: 28f, thickness: 2.0f));

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            ConfigureSpriteImporter(CardFillSpritePath, new Vector4(28f, 28f, 28f, 28f));
            ConfigureSpriteImporter(CardOutlineSpritePath, new Vector4(28f, 28f, 28f, 28f));
            ConfigureSpriteImporter(PillOutlineSpritePath, new Vector4(32f, 28f, 32f, 28f));
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            cardFill = AssetDatabase.LoadAssetAtPath<Sprite>(CardFillSpritePath);
            cardOutline = AssetDatabase.LoadAssetAtPath<Sprite>(CardOutlineSpritePath);
            pillOutline = AssetDatabase.LoadAssetAtPath<Sprite>(PillOutlineSpritePath);
        }

        private static XRUIInputModule EnsureXRUiEventSystem(Scene scene, EventSystem existing)
        {
            if (!existing)
            {
                var go = new GameObject("EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
                SceneManager.MoveGameObjectToScene(go, scene);
                Undo.RegisterCreatedObjectUndo(go, "Crea EventSystem XR");
                existing = go.GetComponent<EventSystem>();
            }

            var module = existing.GetComponent<XRUIInputModule>();
            if (!module)
                module = Undo.AddComponent<XRUIInputModule>(existing.gameObject);

            Undo.RecordObject(module, "Configura XRUIInputModule");
            module.enableXRInput = true;
            module.enableMouseInput = true;

            foreach (var other in existing.GetComponents<BaseInputModule>())
            {
                if (other == module) continue;
                Undo.DestroyObjectImmediate(other);
            }

            return module;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static Image CreateSolidImage(string name, Transform parent, Color color)
        {
            var rt = CreateRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static Image CreateImage(string name, Transform parent, Sprite sprite, Color color)
        {
            var rt = CreateRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        private static Image CreateSlicedImage(string name, Transform parent, Sprite sprite, Color color)
        {
            var rt = CreateRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = sprite ? Image.Type.Sliced : Image.Type.Simple;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static TextMeshProUGUI CreateText(string name, Transform parent, TMP_FontAsset font, float size,
            FontStyles style, Color color, TextAlignmentOptions alignment)
        {
            var rt = CreateRect(name, parent);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = font;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.enableAutoSizing = false;
            tmp.extraPadding = true;
            tmp.richText = false;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static Button CreateOutlineQuietButton(string name, Transform parent, MuseumUITheme theme,
            Sprite fillSprite, Sprite outlineSprite, string labelText, float fontSize, out TextMeshProUGUI label)
        {
            var rt = CreateRect(name, parent);
            var bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = fillSprite;
            bg.type = fillSprite ? Image.Type.Sliced : Image.Type.Simple;
            bg.color = Color.white;
            bg.raycastTarget = true;

            var border = CreateSlicedImage("Border", rt, outlineSprite,
                new Color(0.878f, 0.745f, 0.592f, 0.34f));
            StretchFull(border.rectTransform);

            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.colors = new ColorBlock
            {
                normalColor = new Color(0.114f, 0.086f, 0.071f, 0.25f),
                highlightedColor = new Color(0.282f, 0.212f, 0.176f, 0.90f),
                pressedColor = theme.buttonPressed,
                selectedColor = new Color(0.114f, 0.086f, 0.071f, 0.25f),
                disabledColor = theme.buttonDisabled,
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };

            rt.gameObject.AddComponent<UIButtonFeedback>();

            label = CreateText("Label", rt, theme.font, fontSize, FontStyles.Bold, theme.inkPrimary,
                TextAlignmentOptions.Center);
            var lrt = label.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(12f, 4f);
            lrt.offsetMax = new Vector2(-12f, -4f);
            label.text = labelText;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            return btn;
        }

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

        private static Texture2D BuildRoundedFillTexture(int w, int h, float radius)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            float halfW = w * 0.5f;
            float halfH = h * 0.5f;
            float boxX = halfW - radius - 2f;
            float boxY = halfH - radius - 2f;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float qx = Mathf.Abs((x + 0.5f) - halfW) - boxX;
                    float qy = Mathf.Abs((y + 0.5f) - halfH) - boxY;
                    float dist = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f))
                                 + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                    float alpha = Mathf.Clamp01(0.5f - dist * 0.9f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildRoundedOutlineTexture(int w, int h, float radius, float thickness)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            float halfW = w * 0.5f;
            float halfH = h * 0.5f;
            float boxX = halfW - radius - 2f;
            float boxY = halfH - radius - 2f;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float qx = Mathf.Abs((x + 0.5f) - halfW) - boxX;
                    float qy = Mathf.Abs((y + 0.5f) - halfH) - boxY;
                    float dist = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f))
                                 + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;

                    float outerAlpha = Mathf.Clamp01(0.5f - dist * 0.9f);
                    float innerAlpha = Mathf.Clamp01(0.5f + (dist + thickness) * 0.9f);
                    float ringAlpha = outerAlpha * innerAlpha;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, ringAlpha));
                }
            }
            tex.Apply();
            return tex;
        }

        private static void WritePng(string path, Texture2D tex)
        {
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}
