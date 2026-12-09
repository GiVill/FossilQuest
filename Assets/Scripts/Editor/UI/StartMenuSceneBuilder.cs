using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FossilAR.UI.StartMenu;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace FossilAR.Editor.UI
{
    /// <summary>
    /// Builds the First Encounters-style Passthrough StartMenu scene, carved stone button sprites,
    /// stone/bone materials, 3D hero assembly, and build settings registration.
    /// </summary>
    [InitializeOnLoad]
    public static class StartMenuSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/StartMenu.unity";
        public const string MuseumScenePath = "Assets/Scenes/Museum.unity";
        private const string AutoCreateSessionKey = "FossilAR.StartMenu.AutoCreateAttempted";

        private const string LogoFbxPath = "Assets/Models/UI/FossilQuestLogo3D.fbx";
        private const string SkullPrefabPath = "Assets/Prefabs/Reperti/Triceratopo/Fossil_Head.prefab";
        private const string AmmonitePrefabPath = "Assets/Prefabs/Reperti/Fossili/B01_Roccia_01_Perisphinctes_Unity.prefab";
        private const string XROriginPrefabPath = "Assets/ThirdParty/XRInteractionToolkit/Prefabs/XR Origin (XR Rig).prefab";
        private const string FontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
        private const string ClickClipPath = "Assets/Audio/UI/UI_Confirm.ogg";
        private const string HoverClipPath = "Assets/Audio/UI/UI_Hover.ogg";

        private const string UiDir = "Assets/UI/StartMenu";
        private const string MatDir = "Assets/Materials/StartMenu";

        private const string PillPrimaryPath = UiDir + "/StartMenu_PillPrimary.png";
        private const string PillGlowPath = UiDir + "/StartMenu_PillPrimaryGlow.png";
        private const string SubtitleSpritePath = UiDir + "/StartMenu_Subtitle.png";
        private const string IconPlayPath = UiDir + "/StartMenu_IconPlay.png";
        private const string DustSpritePath = UiDir + "/StartMenu_DustMote.png";
        private const string BoneTexPath = MatDir + "/StartMenu_BoneStone.png";
        private const string TerraTexPath = MatDir + "/StartMenu_TerracottaStone.png";

        private const string BoneMatPath = MatDir + "/MAT_StartMenu_FossilBone.mat";
        private const string TerraMatPath = MatDir + "/MAT_StartMenu_QuestTerracotta.mat";
        private const string DustMatPath = MatDir + "/MAT_StartMenu_DustMote.mat";
        private const string FadeMatPath = MatDir + "/MAT_StartMenu_TransitionFade.mat";

        // Brand palette sampled from the user's Fossil Quest Canva identity
        private static readonly Color BrandSand = new Color(0.880f, 0.746f, 0.595f, 1f);  // #E0BE97
        private static readonly Color BrandCream = new Color(0.960f, 0.910f, 0.825f, 1f); // #F5E8D2

        static StartMenuSceneBuilder()
        {
            if (Application.isBatchMode || File.Exists(ScenePath) || SessionState.GetBool(AutoCreateSessionKey, false))
                return;

            SessionState.SetBool(AutoCreateSessionKey, true);
            EditorApplication.delayCall += TryAutoCreateOnce;
        }

        private static void TryAutoCreateOnce()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode || File.Exists(ScenePath))
                return;

            try
            {
                BuildAllAdditive(registerInBuildSettings: true, openAfterBuild: false);
                var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
                if (sceneAsset) EditorGUIUtility.PingObject(sceneAsset);
                Debug.Log("STARTMENU_READY: Scena iniziale Assets/Scenes/StartMenu.unity creata automaticamente e aggiunta ai Build Settings (indice 0).");
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        [MenuItem("Tools/FossilAR/Crea o aggiorna scena StartMenu")]
        public static void BuildStartMenuInteractive()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("Esci da Play Mode prima di generare la scena StartMenu.");
                return;
            }

            BuildAllAdditive(registerInBuildSettings: true, openAfterBuild: true);
            Debug.Log("STARTMENU_READY: Scena Assets/Scenes/StartMenu.unity generata e registrata in Build Settings (indice 0).");
        }

        public static void BuildAllAdditive(bool registerInBuildSettings, bool openAfterBuild)
        {
            Directory.CreateDirectory(UiDir);
            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory("Assets/Scenes");

            if (File.Exists(LogoFbxPath) && !AssetDatabase.LoadAssetAtPath<GameObject>(LogoFbxPath))
                AssetDatabase.ImportAsset(LogoFbxPath, ImportAssetOptions.ForceSynchronousImport);

            GenerateTexturesAndSprites();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ConfigureTextureImporters();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var boneMat = CreateOrUpdateStoneMaterial(BoneMatPath, BoneTexPath, new Color(0.96f, 0.90f, 0.81f), 0.30f);
            var terraMat = CreateOrUpdateStoneMaterial(TerraMatPath, TerraTexPath, new Color(0.92f, 0.65f, 0.49f), 0.24f);
            var dustMat = CreateOrUpdateDustMaterial(DustMatPath, DustSpritePath);
            var fadeMat = CreateOrUpdateFadeMaterial(FadeMatPath, new Color(0.11f, 0.07f, 0.05f, 0f));

            var previousScene = SceneManager.GetActiveScene();
            bool alreadyOnStartMenu = previousScene.IsValid() &&
                                      string.Equals(previousScene.path, ScenePath, StringComparison.OrdinalIgnoreCase);

            Scene targetScene = alreadyOnStartMenu
                ? EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);

            try
            {
                SceneManager.SetActiveScene(targetScene);
                ConfigureRenderSettings();

                var xrSetup = CreateXRAndPassthroughRig(targetScene, fadeMat);
                CreateLighting(targetScene);
                var stage = CreateStage(targetScene, xrSetup.Camera, boneMat, terraMat, dustMat);
                WireController(xrSetup, stage);

                EditorSceneManager.SaveScene(targetScene, ScenePath);
            }
            finally
            {
                if (!alreadyOnStartMenu)
                {
                    if (previousScene.IsValid() && previousScene.isLoaded)
                        SceneManager.SetActiveScene(previousScene);
                    if (targetScene.IsValid() && targetScene.isLoaded)
                        EditorSceneManager.CloseScene(targetScene, true);
                }
            }

            if (registerInBuildSettings)
                EnsureBuildSettingsOrder();

            AssetDatabase.SaveAssets();

            if (openAfterBuild && !alreadyOnStartMenu)
            {
                if (Application.isBatchMode || EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
        }

        private static void ConfigureRenderSettings()
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.84f, 0.78f, 0.70f);
            RenderSettings.ambientEquatorColor = new Color(0.64f, 0.54f, 0.46f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.26f, 0.20f);
            RenderSettings.fog = false;
        }

        private sealed class XRSetupResult
        {
            public Camera Camera;
            public ARCameraManager CameraManager;
            public Renderer FadeSphere;
        }

        private static XRSetupResult CreateXRAndPassthroughRig(Scene scene, Material fadeMat)
        {
            // Su OpenXR l'XRInputSubsystem è già avviato e gestito da OpenXRLoader per tutta l'app:
            // non aggiungere ARInputManager qui, altrimenti OnDisable() lo ferma al cambio scena verso Museum.
            var arSessionGo = new GameObject("AR Session", typeof(ARSession));
            SceneManager.MoveGameObjectToScene(arSessionGo, scene);

            var interactionMgrGo = new GameObject("XR Interaction Manager", typeof(XRInteractionManager));
            SceneManager.MoveGameObjectToScene(interactionMgrGo, scene);

            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(XROriginPrefabPath);
            if (!rigPrefab)
                throw new InvalidOperationException("Prefab XR Origin non trovato: " + XROriginPrefabPath);

            var rigInstance = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab, scene);
            rigInstance.name = "XR Origin (StartMenu)";
            rigInstance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            foreach (var provider in rigInstance.GetComponentsInChildren<LocomotionProvider>(true))
                provider.enabled = false;

            var origin = rigInstance.GetComponentInChildren<XROrigin>(true);
            if (origin)
            {
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                origin.CameraYOffset = 1.58f;
                if (origin.CameraFloorOffsetObject)
                    origin.CameraFloorOffsetObject.transform.localPosition = Vector3.zero;
            }
            var cam = origin && origin.Camera ? origin.Camera : rigInstance.GetComponentInChildren<Camera>(true);
            if (!cam)
                throw new InvalidOperationException("Main Camera non trovata nel rig XR.");

            // Configure camera for Meta OpenXR Passthrough (Solid Color + Alpha 0 + HDR OFF + PostProcessing OFF)
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.allowHDR = false;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 40f;

            var urpData = cam.GetUniversalAdditionalCameraData();
            if (urpData)
            {
                urpData.renderPostProcessing = false;
                urpData.antialiasing = AntialiasingMode.None;
            }

            var arCamMgr = cam.GetComponent<ARCameraManager>() ?? cam.gameObject.AddComponent<ARCameraManager>();
            arCamMgr.enabled = true;

            var fadeSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            fadeSphere.name = "TransitionFadeSphere";
            UnityEngine.Object.DestroyImmediate(fadeSphere.GetComponent<Collider>());
            fadeSphere.transform.SetParent(cam.transform, false);
            fadeSphere.transform.localPosition = Vector3.zero;
            fadeSphere.transform.localScale = Vector3.one * 0.45f;
            var fadeRenderer = fadeSphere.GetComponent<MeshRenderer>();
            fadeRenderer.sharedMaterial = fadeMat;
            fadeRenderer.shadowCastingMode = ShadowCastingMode.Off;
            fadeRenderer.receiveShadows = false;
            fadeSphere.SetActive(false);

            var eventGo = new GameObject("XR UI EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
            SceneManager.MoveGameObjectToScene(eventGo, scene);
            var uiModule = eventGo.GetComponent<XRUIInputModule>();
            uiModule.enableXRInput = true;
            uiModule.enableMouseInput = true;
            uiModule.enableTouchInput = false;
            uiModule.enableGamepadInput = false;
            uiModule.enableJoystickInput = false;

            return new XRSetupResult
            {
                Camera = cam,
                CameraManager = arCamMgr,
                FadeSphere = fadeRenderer
            };
        }

        private static void CreateLighting(Scene scene)
        {
            var lightsRoot = new GameObject("StartMenuLighting");
            SceneManager.MoveGameObjectToScene(lightsRoot, scene);

            var keyGo = new GameObject("KeyLight_Warm", typeof(Light));
            keyGo.transform.SetParent(lightsRoot.transform, false);
            keyGo.transform.rotation = Quaternion.Euler(26f, -24f, 0f);
            var key = keyGo.GetComponent<Light>();
            key.type = LightType.Directional;
            key.color = new Color(1.0f, 0.95f, 0.87f);
            key.intensity = 1.45f;
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.42f;

            var rimGo = new GameObject("RimLight_WarmSand", typeof(Light));
            rimGo.transform.SetParent(lightsRoot.transform, false);
            rimGo.transform.rotation = Quaternion.Euler(14f, 148f, 0f);
            var rim = rimGo.GetComponent<Light>();
            rim.type = LightType.Directional;
            rim.color = new Color(1.0f, 0.88f, 0.72f);
            rim.intensity = 0.65f;
            rim.shadows = LightShadows.None;

            var fillGo = new GameObject("FillLight_Front", typeof(Light));
            fillGo.transform.SetParent(lightsRoot.transform, false);
            fillGo.transform.rotation = Quaternion.Euler(-10f, 18f, 0f);
            var fill = fillGo.GetComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.99f, 0.94f, 0.86f);
            fill.intensity = 0.42f;
            fill.shadows = LightShadows.None;
        }

        private sealed class StageResult
        {
            public GameObject StageRoot;
            public Transform HeroRoot;
            public CanvasGroup CanvasGroup;
            public Button StartButton;
            public TMP_Text StatusLabel;
        }

        private static StageResult CreateStage(Scene scene, Camera cam, Material boneMat, Material terraMat, Material dustMat)
        {
            var stageRoot = new GameObject("StartMenuStage");
            SceneManager.MoveGameObjectToScene(stageRoot, scene);
            stageRoot.transform.SetPositionAndRotation(new Vector3(0f, 1.46f, 1.85f), Quaternion.identity);

            var anchor = stageRoot.AddComponent<StartMenuHeadAnchor>();
            anchor.Configure(cam.transform, 1.85f, 0.04f);

            var uiAudio = stageRoot.AddComponent<AudioSource>();
            uiAudio.playOnAwake = false;
            uiAudio.spatialBlend = 0f;
            var clickClip = AssetDatabase.LoadAssetAtPath<AudioClip>(ClickClipPath);
            var hoverClip = AssetDatabase.LoadAssetAtPath<AudioClip>(HoverClipPath);

            // 1. Hero 3D Assembly (Logo + Skull + Ammonite + Dust), lifted cleanly above the subtitle
            var heroRoot = new GameObject("Hero3D");
            heroRoot.transform.SetParent(stageRoot.transform, false);
            heroRoot.transform.localPosition = new Vector3(0f, 0.28f, 0f);

            BuildLogo3D(heroRoot.transform, boneMat, terraMat);
            BuildDecorativeSkull(heroRoot.transform);
            BuildDecorativeAmmonite(heroRoot.transform);
            BuildDustParticles(heroRoot.transform, dustMat);

            // 2. Spatial UI Canvas (Subtitle + single carved stone INIZIA button)
            var canvasGo = new GameObject(
                "StartMenuCanvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(CanvasGroup),
                typeof(TrackedDeviceGraphicRaycaster));
            canvasGo.layer = 5;
            canvasGo.transform.SetParent(stageRoot.transform, false);
            canvasGo.transform.localPosition = new Vector3(0f, -0.25f, -0.05f);
            canvasGo.transform.localRotation = Quaternion.identity;
            canvasGo.transform.localScale = Vector3.one * 0.001f;

            var canvasRt = canvasGo.GetComponent<RectTransform>();
            canvasRt.sizeDelta = new Vector2(1100f, 440f);

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            canvas.sortingOrder = 10;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 10f;

            var raycaster = canvasGo.GetComponent<TrackedDeviceGraphicRaycaster>();
            raycaster.ignoreReversedGraphics = true;
            raycaster.checkFor2DOcclusion = false;
            raycaster.checkFor3DOcclusion = false;

            var canvasGroup = canvasGo.GetComponent<CanvasGroup>();

            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (!font)
                throw new InvalidOperationException("Font TMP mancante: " + FontPath);

            var pillPrimary = AssetDatabase.LoadAssetAtPath<Sprite>(PillPrimaryPath);
            var pillGlow = AssetDatabase.LoadAssetAtPath<Sprite>(PillGlowPath);
            var subtitleSprite = AssetDatabase.LoadAssetAtPath<Sprite>(SubtitleSpritePath);
            var iconPlay = AssetDatabase.LoadAssetAtPath<Sprite>(IconPlayPath);

            // Subtitle: exact Canva "Scava Identifica Esponi" sprite (with TMP fallback)
            if (subtitleSprite)
            {
                var subRt = CreateContainer("Subtitle", canvasRt, new Vector2(0f, 152f), new Vector2(730f, 84f));
                var subImg = subRt.gameObject.AddComponent<Image>();
                subImg.sprite = subtitleSprite;
                subImg.preserveAspect = true;
                subImg.color = Color.white;
                subImg.raycastTarget = false;
            }
            else
            {
                var subtitle = CreateCenteredText(
                    "Subtitle",
                    canvasRt,
                    font,
                    "Scava  \u00B7  Identifica  \u00B7  Esponi",
                    new Vector2(0f, 152f),
                    new Vector2(960f, 68f),
                    44f,
                    FontStyles.Bold,
                    BrandSand);
                AddSubtleDropShadow(subtitle.gameObject, new Vector2(0f, -3f), new Color(0.24f, 0.15f, 0.11f, 0.85f));
            }

            // Primary carved terracotta stone tablet: INIZIA
            var startButton = CreateStoneButton(
                "Btn_Inizia",
                canvasRt,
                font,
                "INIZIA",
                new Vector2(0f, 6f),
                new Vector2(510f, 132f),
                pillPrimary,
                pillGlow,
                iconPlay,
                42f,
                44f,
                FontStyles.Bold,
                BrandCream,
                Color.white,
                new Color(1.08f, 1.04f, 0.98f, 1f),
                new Color(0.86f, 0.78f, 0.72f, 1f),
                0.68f,
                1.0f,
                uiAudio,
                hoverClip,
                clickClip);

            var statusLabel = CreateCenteredText(
                "StatusLabel",
                canvasRt,
                font,
                string.Empty,
                new Vector2(0f, -110f),
                new Vector2(760f, 44f),
                24f,
                FontStyles.Bold,
                BrandCream);
            AddSubtleDropShadow(statusLabel.gameObject, new Vector2(0f, -2f), new Color(0.24f, 0.15f, 0.11f, 0.85f));
            statusLabel.gameObject.SetActive(false);

            return new StageResult
            {
                StageRoot = stageRoot,
                HeroRoot = heroRoot.transform,
                CanvasGroup = canvasGroup,
                StartButton = startButton,
                StatusLabel = statusLabel
            };
        }

        private static void BuildLogo3D(Transform parent, Material boneMat, Material terraMat)
        {
            var logoPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LogoFbxPath);
            if (!logoPrefab)
                throw new InvalidOperationException("Modello 3D logo non trovato: " + LogoFbxPath);

            var logoInstance = (GameObject)PrefabUtility.InstantiatePrefab(logoPrefab);
            logoInstance.name = "FossilQuestLogo3D";
            logoInstance.transform.SetParent(parent, false);
            logoInstance.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            logoInstance.transform.localRotation = Quaternion.identity;
            logoInstance.transform.localScale = Vector3.one * 1.02f;

            foreach (var mr in logoInstance.GetComponentsInChildren<MeshRenderer>(true))
            {
                bool isFossil = mr.name.IndexOf("FOSSIL", StringComparison.OrdinalIgnoreCase) >= 0;
                mr.sharedMaterial = isFossil ? boneMat : terraMat;
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
            }

            var motion = logoInstance.AddComponent<StartMenuFloatingMotion>();
            motion.Configure(0.007f, 0.35f, new Vector3(0.6f, 1.4f, 0.3f), 0.25f, 0f);
        }

        private static void BuildDecorativeSkull(Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SkullPrefabPath);
            if (!prefab)
            {
                Debug.LogWarning("Prefab teschio non trovato: " + SkullPrefabPath);
                return;
            }

            var mfSrc = prefab.GetComponentInChildren<MeshFilter>(true);
            var mrSrc = prefab.GetComponentInChildren<MeshRenderer>(true);
            if (!mfSrc || !mfSrc.sharedMesh || !mrSrc)
                return;

            var pivot = new GameObject("Hero_TriceratopsSkull");
            pivot.transform.SetParent(parent, false);
            // Left of QUEST, facing 3/4 right-forward toward viewer with frill on the left
            pivot.transform.localPosition = new Vector3(-0.61f, -0.09f, -0.06f);
            pivot.transform.localRotation = Quaternion.Euler(5f, -145f, 4f);

            var meshGo = CreateNormalizedVisualChild(
                "SkullMesh",
                pivot.transform,
                mfSrc.sharedMesh,
                mrSrc.sharedMaterials,
                mfSrc.transform.localRotation,
                targetMaxExtent: 0.29f);

            if (meshGo)
            {
                var motion = pivot.AddComponent<StartMenuFloatingMotion>();
                motion.Configure(0.015f, 0.55f, new Vector3(3.0f, 7.0f, 2.5f), 0.36f, 0.6f);
            }
        }

        private static void BuildDecorativeAmmonite(Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AmmonitePrefabPath);
            if (!prefab)
            {
                Debug.LogWarning("Prefab ammonite non trovato: " + AmmonitePrefabPath);
                return;
            }

            var mfSrc = prefab.GetComponentInChildren<MeshFilter>(true);
            var mrSrc = prefab.GetComponentInChildren<MeshRenderer>(true);
            if (!mfSrc || !mfSrc.sharedMesh || !mrSrc)
                return;

            var pivot = new GameObject("Hero_Ammonite");
            pivot.transform.SetParent(parent, false);
            // Top-right corner framing the L of FOSSIL cleanly without covering the letter
            pivot.transform.localPosition = new Vector3(0.56f, 0.28f, -0.065f);
            pivot.transform.localRotation = Quaternion.Euler(82f, -18f, 14f);

            var meshGo = CreateNormalizedVisualChild(
                "AmmoniteMesh",
                pivot.transform,
                mfSrc.sharedMesh,
                mrSrc.sharedMaterials,
                Quaternion.identity,
                targetMaxExtent: 0.26f);

            if (meshGo)
            {
                var motion = pivot.AddComponent<StartMenuFloatingMotion>();
                motion.Configure(0.014f, 0.48f, new Vector3(3.5f, 6.0f, 4.0f), 0.32f, 2.1f);
            }
        }

        private static GameObject CreateNormalizedVisualChild(
            string name,
            Transform parent,
            Mesh mesh,
            Material[] materials,
            Quaternion meshLocalRotation,
            float targetMaxExtent)
        {
            var child = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            child.transform.SetParent(parent, false);

            var mf = child.GetComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = child.GetComponent<MeshRenderer>();
            mr.sharedMaterials = materials;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;

            Bounds b = mesh.bounds;
            float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            float scale = maxDim > 0.0001f ? targetMaxExtent / maxDim : 1f;

            child.transform.localRotation = meshLocalRotation;
            child.transform.localScale = Vector3.one * scale;
            child.transform.localPosition = -(meshLocalRotation * (b.center * scale));
            return child;
        }

        private static void BuildDustParticles(Transform parent, Material dustMat)
        {
            var go = new GameObject("FloatingDustParticles", typeof(ParticleSystem));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0.05f, 0.02f);

            var ps = go.GetComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 6f;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 8.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.006f, 0.022f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.0035f, 0.010f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.95f, 0.87f, 0.72f, 0.72f),
                new Color(0.76f, 0.56f, 0.38f, 0.58f));
            main.maxParticles = 55;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            var emission = ps.emission;
            emission.rateOverTime = 8f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.28f, 0.68f, 0.24f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.85f, 0.25f),
                    new GradientAlphaKey(0.75f, 0.75f),
                    new GradientAlphaKey(0f, 1f)
                });
            col.color = grad;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.018f;
            noise.frequency = 0.35f;
            noise.scrollSpeed = 0.12f;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = dustMat;
            psr.renderMode = ParticleSystemRenderMode.Billboard;
        }

        private static Button CreateStoneButton(
            string name,
            RectTransform parent,
            TMP_FontAsset font,
            string labelText,
            Vector2 anchoredPos,
            Vector2 size,
            Sprite backgroundSprite,
            Sprite glowSprite,
            Sprite iconSprite,
            float iconSize,
            float fontSize,
            FontStyles fontStyle,
            Color textColor,
            Color normalTint,
            Color hoverTint,
            Color pressTint,
            float idleGlow,
            float activeGlow,
            AudioSource uiAudio,
            AudioClip hoverClip,
            AudioClip clickClip)
        {
            var rt = CreateContainer(name, parent, anchoredPos, size);

            Image glowImg = null;
            if (glowSprite)
            {
                var glowRt = CreateContainer("GlowAura", rt, Vector2.zero, size + new Vector2(54f, 48f));
                glowImg = glowRt.gameObject.AddComponent<Image>();
                glowImg.sprite = glowSprite;
                glowImg.type = Image.Type.Simple;
                glowImg.color = new Color(0.95f, 0.78f, 0.52f, idleGlow);
                glowImg.raycastTarget = false;
            }

            var bgImg = rt.gameObject.AddComponent<Image>();
            bgImg.sprite = backgroundSprite;
            bgImg.type = Image.Type.Simple;
            bgImg.color = Color.white;
            bgImg.raycastTarget = true;

            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = bgImg;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var colors = button.colors;
            colors.normalColor = normalTint;
            colors.highlightedColor = hoverTint;
            colors.pressedColor = pressTint;
            colors.selectedColor = normalTint;
            colors.disabledColor = new Color(0.55f, 0.46f, 0.40f, 0.65f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            var row = CreateContainer("Content", rt, Vector2.zero, size);
            var hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 16f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            if (iconSprite)
            {
                var iconRt = CreateContainer("Icon", row, Vector2.zero, new Vector2(iconSize, iconSize));
                var iconImg = iconRt.gameObject.AddComponent<Image>();
                iconImg.sprite = iconSprite;
                iconImg.preserveAspect = true;
                iconImg.color = textColor;
                iconImg.raycastTarget = false;
                AddSubtleDropShadow(iconRt.gameObject, new Vector2(0f, -2f), new Color(0.20f, 0.11f, 0.07f, 0.72f));
            }

            var labelRt = CreateContainer("Label", row, Vector2.zero, new Vector2(size.x * 0.62f, size.y * 0.7f));
            var tmp = labelRt.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = font;
            tmp.text = labelText;
            tmp.fontSize = fontSize;
            tmp.fontStyle = fontStyle;
            tmp.color = textColor;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            tmp.characterSpacing = 5f;
            AddSubtleDropShadow(labelRt.gameObject, new Vector2(0f, -2.5f), new Color(0.20f, 0.11f, 0.07f, 0.78f));

            var fitter = labelRt.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var fx = rt.gameObject.AddComponent<StartMenuButtonFX>();
            fx.Configure(glowImg, idleGlow, activeGlow);
            fx.ConfigureAudio(uiAudio, hoverClip, clickClip);

            return button;
        }

        private static void WireController(XRSetupResult xr, StageResult stage)
        {
            var controller = stage.StageRoot.AddComponent<StartMenuController>();
            controller.WireReferences(
                xr.Camera,
                xr.CameraManager,
                xr.FadeSphere,
                stage.CanvasGroup,
                stage.StartButton,
                stage.StatusLabel,
                stage.HeroRoot);
        }

        private static void EnsureBuildSettingsOrder()
        {
            var existing = EditorBuildSettings.scenes.ToList();
            var filtered = existing
                .Where(s => !string.Equals(s.path, ScenePath, StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(s.path, MuseumScenePath, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var ordered = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(ScenePath, true),
                new EditorBuildSettingsScene(MuseumScenePath, true)
            };
            ordered.AddRange(filtered);
            EditorBuildSettings.scenes = ordered.ToArray();
        }

        #region Procedural UI Sprites & Stone Textures

        private static void GenerateTexturesAndSprites()
        {
            WritePng(PillPrimaryPath, BuildCarvedStoneTabletTexture(
                640, 176,
                topColor: new Color(0.84f, 0.55f, 0.39f, 1f),
                bottomColor: new Color(0.64f, 0.36f, 0.23f, 1f),
                outerBorderColor: new Color(0.28f, 0.16f, 0.11f, 1f),
                innerFrameColor: new Color(0.93f, 0.81f, 0.65f, 0.92f),
                chamfer: 34f,
                seed: 7.4f,
                includeDiamondAccents: true,
                fillAlpha: 0.98f));

            WritePng(PillGlowPath, BuildCarvedStoneGlowTexture(680, 216, chamfer: 34f));
            WritePng(IconPlayPath, BuildPlayIconTexture(128));
            WritePng(DustSpritePath, BuildSoftCircleTexture(64));

            WritePng(BoneTexPath, BuildStoneTexture(512, new Color(0.92f, 0.81f, 0.66f), new Color(0.78f, 0.64f, 0.48f), 11.3f));
            WritePng(TerraTexPath, BuildStoneTexture(512, new Color(0.84f, 0.56f, 0.41f), new Color(0.64f, 0.36f, 0.24f), 27.9f));
        }

        private static void ConfigureTextureImporters()
        {
            ConfigureSpriteImporter(PillPrimaryPath);
            ConfigureSpriteImporter(PillGlowPath);
            if (File.Exists(SubtitleSpritePath))
                ConfigureSpriteImporter(SubtitleSpritePath);
            ConfigureSpriteImporter(IconPlayPath);
            ConfigureSpriteImporter(DustSpritePath);

            ConfigureSurfaceTextureImporter(BoneTexPath);
            ConfigureSurfaceTextureImporter(TerraTexPath);
        }

        private static void ConfigureSpriteImporter(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spriteBorder = Vector4.zero;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        private static void ConfigureSurfaceTextureImporter(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) return;
            importer.textureType = TextureImporterType.Default;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }

        private static float ChiseledTabletSdf(float px, float py, float halfW, float halfH, float chamfer, float seed)
        {
            float rockWave =
                Mathf.Sin(px * 0.019f + seed) * 1.35f +
                Mathf.Cos(px * 0.047f - seed * 1.3f) * 0.75f +
                Mathf.Sin(py * 0.042f + seed * 0.8f) * 0.95f;

            float ax = Mathf.Abs(px);
            float ay = Mathf.Abs(py);
            float dx = ax - halfW;
            float dy = ay - halfH;
            float dDiag = ((ax - (halfW - chamfer)) + (ay - (halfH - chamfer))) * 0.70710678f - chamfer * 0.70710678f;
            float dBox = Mathf.Max(dx, dy);
            return Mathf.Max(dBox, dDiag) + rockWave;
        }

        private static Texture2D BuildCarvedStoneTabletTexture(
            int w,
            int h,
            Color topColor,
            Color bottomColor,
            Color outerBorderColor,
            Color innerFrameColor,
            float chamfer,
            float seed,
            bool includeDiamondAccents,
            float fillAlpha)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            float cx = w * 0.5f;
            float cy = h * 0.5f;
            float halfW = cx - 12f;
            float halfH = cy - 14f;

            for (int y = 0; y < h; y++)
            {
                float ny = (y + 0.5f) / h;
                for (int x = 0; x < w; x++)
                {
                    float px = (x + 0.5f) - cx;
                    float py = (y + 0.5f) - cy;
                    float dist = ChiseledTabletSdf(px, py, halfW, halfH, chamfer, seed);

                    float shadowDist = ChiseledTabletSdf(px, py + 5.5f, halfW, halfH, chamfer, seed);
                    float shadowAlpha = shadowDist > 0f
                        ? Mathf.Exp(-(shadowDist * shadowDist) / (2f * 4.2f * 4.2f)) * 0.45f
                        : 0.45f;

                    float bodyAlpha = Mathf.Clamp01(0.5f - dist * 0.9f);
                    if (bodyAlpha <= 0.001f)
                    {
                        tex.SetPixel(x, y, shadowAlpha > 0.003f ? new Color(0.14f, 0.08f, 0.06f, shadowAlpha) : Color.clear);
                        continue;
                    }

                    float u = (x + 0.5f) / w;
                    float v = (y + 0.5f) / h;
                    float strata = Mathf.PerlinNoise(u * 4.5f + seed, v * 17f + seed * 0.7f);
                    float fine = Mathf.PerlinNoise(u * 26f + seed * 2.1f, v * 26f + seed * 1.4f);
                    float grain = (strata * 0.65f + fine * 0.35f) - 0.5f;

                    Color col = Color.Lerp(bottomColor, topColor, Mathf.SmoothStep(0.08f, 0.92f, ny));
                    col += new Color(grain * 0.09f, grain * 0.075f, grain * 0.055f, 0f);

                    float bevelZone = Mathf.Clamp01(1f - Mathf.Abs(dist + 6.5f) / 7.5f);
                    float topLit = Mathf.Clamp01((ny - 0.45f) * 2.1f);
                    float botShade = Mathf.Clamp01((0.55f - ny) * 2.1f);
                    col = Color.Lerp(col, new Color(1.0f, 0.92f, 0.78f, 1f), bevelZone * topLit * 0.28f);
                    col = Color.Lerp(col, outerBorderColor, bevelZone * botShade * 0.38f);

                    float innerDist = Mathf.Abs(dist + 12.5f);
                    float innerLine = Mathf.Clamp01(1f - innerDist / 2.2f);
                    col = Color.Lerp(col, innerFrameColor, innerLine * 0.72f);

                    if (includeDiamondAccents)
                    {
                        float flankX = halfW - chamfer - 18f;
                        float dDiamond = Mathf.Abs(Mathf.Abs(px) - flankX) + Mathf.Abs(py);
                        float diamondMask = Mathf.Clamp01((8.5f - dDiamond) * 0.85f);
                        float diamondRim = Mathf.Clamp01(1f - Mathf.Abs(dDiamond - 8.5f) / 2.0f);
                        col = Color.Lerp(col, innerFrameColor, diamondMask * 0.68f);
                        col = Color.Lerp(col, outerBorderColor, diamondRim * 0.42f);
                    }

                    float outerOutline = Mathf.Clamp01(1f - Mathf.Abs(dist + 2.0f) / 2.6f);
                    col = Color.Lerp(col, outerBorderColor, outerOutline * 0.88f);

                    col.a = bodyAlpha * fillAlpha;
                    if (bodyAlpha < 0.999f && shadowAlpha > 0.001f)
                    {
                        float outA = col.a + shadowAlpha * (1f - col.a);
                        Color shCol = new Color(0.14f, 0.08f, 0.06f, 1f);
                        col.r = (col.r * col.a + shCol.r * shadowAlpha * (1f - col.a)) / Mathf.Max(outA, 0.0001f);
                        col.g = (col.g * col.a + shCol.g * shadowAlpha * (1f - col.a)) / Mathf.Max(outA, 0.0001f);
                        col.b = (col.b * col.a + shCol.b * shadowAlpha * (1f - col.a)) / Mathf.Max(outA, 0.0001f);
                        col.a = outA;
                    }
                    tex.SetPixel(x, y, col);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildCarvedStoneGlowTexture(int w, int h, float chamfer)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            float cx = w * 0.5f;
            float cy = h * 0.5f;
            float halfW = cx - 32f;
            float halfH = cy - 32f;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float px = (x + 0.5f) - cx;
                    float py = (y + 0.5f) - cy;
                    float dist = ChiseledTabletSdf(px, py, halfW, halfH, chamfer, 7.4f);

                    float glow = dist <= 0f
                        ? 0.42f
                        : Mathf.Exp(-(dist * dist) / (2f * 12.0f * 12.0f)) * 0.56f;

                    tex.SetPixel(x, y, new Color(0.95f, 0.77f, 0.50f, glow));
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildPlayIconTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Vector2 a = new Vector2(size * 0.26f, size * 0.19f);
            Vector2 b = new Vector2(size * 0.26f, size * 0.81f);
            Vector2 c = new Vector2(size * 0.82f, size * 0.50f);
            float cornerRound = size * 0.055f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float dEdge = Mathf.Min(DistToSegment(p, a, b), Mathf.Min(DistToSegment(p, b, c), DistToSegment(p, c, a)));
                    bool inside = PointInTriangle(p, a, b, c);
                    float signedDist = inside ? -dEdge : dEdge;
                    float alpha = Mathf.Clamp01((cornerRound - signedDist) * 0.9f + 0.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            return tex;
        }

        private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float s1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float s2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float s3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool hasNeg = (s1 < 0f) || (s2 < 0f) || (s3 < 0f);
            bool hasPos = (s1 > 0f) || (s2 > 0f) || (s3 > 0f);
            return !(hasNeg && hasPos);
        }

        private static Texture2D BuildSoftCircleTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float c = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = ((x + 0.5f) - c) / c;
                    float dy = ((y + 0.5f) - c) / c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - Mathf.SmoothStep(0.35f, 1.0f, d));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildStoneTexture(int size, Color lightTone, Color darkTone, float seed)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float n1 = Mathf.PerlinNoise(u * 5f + seed, v * 5f + seed);
                    float n2 = Mathf.PerlinNoise(u * 14f + seed * 2.1f, v * 14f + seed * 1.7f);
                    float n3 = Mathf.PerlinNoise(u * 34f + seed * 3.3f, v * 34f + seed * 2.9f);
                    float strata = Mathf.PerlinNoise(u * 3f + seed, v * 18f + seed * 0.6f);
                    float blend = Mathf.Clamp01(n1 * 0.45f + n2 * 0.28f + n3 * 0.14f + strata * 0.13f);
                    Color c = Color.Lerp(darkTone, lightTone, blend);
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = Vector2.Dot(ab, ab);
            if (lenSq < 0.0001f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            return Vector2.Distance(p, a + t * ab);
        }

        private static void WritePng(string path, Texture2D tex)
        {
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        #endregion

        #region Materials & UI Helpers

        private static Material CreateOrUpdateStoneMaterial(string matPath, string texPath, Color tint, float smoothness)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = shader;
            }

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", tint);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateDustMaterial(string matPath, string spritePath)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = shader;
            }

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(spritePath);
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateFadeMaterial(string matPath, Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = shader;
            }

            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Cull", (float)CullMode.Front);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Overlay;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static RectTransform CreateContainer(string name, Transform parent, Vector2 anchoredPos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            return rt;
        }

        private static TMP_Text CreateCenteredText(
            string name,
            RectTransform parent,
            TMP_FontAsset font,
            string text,
            Vector2 anchoredPos,
            Vector2 size,
            float fontSize,
            FontStyles style,
            Color color)
        {
            var rt = CreateContainer(name, parent, anchoredPos, size);
            var label = rt.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.text = text;
            label.fontSize = fontSize;
            label.fontStyle = style;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;
            return label;
        }

        private static void AddSubtleDropShadow(GameObject go, Vector2 distance, Color color)
        {
            var shadow = go.AddComponent<Shadow>();
            shadow.effectDistance = distance;
            shadow.effectColor = color;
        }

        #endregion
    }
}
