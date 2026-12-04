using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;

namespace FossilAR.UI.StartMenu
{
    /// <summary>
    /// Controls the First Encounters-style Passthrough start screen:
    /// enables Meta OpenXR Passthrough and handles the INIZIA transition into the Museum scene.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StartMenuController : MonoBehaviour
    {
        [Header("Scene Transition")]
        [SerializeField] private string targetSceneName = "Museum";
        [SerializeField, Min(0.15f)] private float transitionFadeDuration = 0.45f;

        [Header("XR & Passthrough")]
        [SerializeField] private Camera xrCamera;
        [SerializeField] private ARCameraManager arCameraManager;
        [SerializeField] private Renderer transitionFadeSphere;

        [Header("UI References")]
        [SerializeField] private CanvasGroup stageCanvasGroup;
        [SerializeField] private Button startButton;
        [SerializeField] private TMP_Text statusLabel;

        [Header("Hero Visuals")]
        [SerializeField] private Transform heroRoot;

        private bool isTransitioning;
        private Material fadeMaterialInstance;
        private InputAction quickStartAction;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public void WireReferences(
            Camera cam,
            ARCameraManager cameraManager,
            Renderer fadeSphere,
            CanvasGroup canvasGroup,
            Button startBtn,
            TMP_Text statusText,
            Transform hero)
        {
            xrCamera = cam;
            arCameraManager = cameraManager;
            transitionFadeSphere = fadeSphere;
            stageCanvasGroup = canvasGroup;
            startButton = startBtn;
            statusLabel = statusText;
            heroRoot = hero;
        }

        private void Awake()
        {
            if (!xrCamera) xrCamera = Camera.main;
            if (!arCameraManager && xrCamera) arCameraManager = xrCamera.GetComponent<ARCameraManager>();

            if (transitionFadeSphere)
            {
                fadeMaterialInstance = new Material(transitionFadeSphere.sharedMaterial);
                transitionFadeSphere.sharedMaterial = fadeMaterialInstance;
                SetFadeAlpha(0f);
                transitionFadeSphere.gameObject.SetActive(false);
            }

            quickStartAction = new InputAction("StartMenuQuickStart", InputActionType.Button);
            quickStartAction.AddBinding("<Keyboard>/enter");
            quickStartAction.AddBinding("<Keyboard>/space");
        }

        private void OnEnable()
        {
            if (startButton) startButton.onClick.AddListener(OnStartClicked);
            quickStartAction?.Enable();
        }

        private void OnDisable()
        {
            if (startButton) startButton.onClick.RemoveListener(OnStartClicked);
            quickStartAction?.Disable();
        }

        private void OnDestroy()
        {
            quickStartAction?.Dispose();
            if (fadeMaterialInstance) Destroy(fadeMaterialInstance);
        }

        private void Start()
        {
            AudioListener.volume = StartMenuSettingsStore.MasterVolume;
            ConfigurePassthrough(true);
            SetStatus(string.Empty);
        }

        private void Update()
        {
            if (isTransitioning) return;

            if (quickStartAction != null && quickStartAction.WasPressedThisFrame())
                OnStartClicked();
        }

        public void OnStartClicked()
        {
            if (isTransitioning) return;
            StartCoroutine(TransitionToMuseumRoutine());
        }

        private void ConfigurePassthrough(bool enabled)
        {
            if (xrCamera)
            {
                xrCamera.clearFlags = CameraClearFlags.SolidColor;
                xrCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                // Disable HDR on the Passthrough camera so alpha=0 is preserved even on PC_RPAsset (Quest Link Play Mode).
                xrCamera.allowHDR = false;

                var urpData = xrCamera.GetUniversalAdditionalCameraData();
                if (urpData)
                    urpData.renderPostProcessing = false;
            }

            if (arCameraManager)
                arCameraManager.enabled = enabled;
        }

        private IEnumerator TransitionToMuseumRoutine()
        {
            isTransitioning = true;

            if (startButton) startButton.interactable = false;
            SetStatus("Caricamento del museo...");

            if (transitionFadeSphere)
            {
                transitionFadeSphere.gameObject.SetActive(true);
                SetFadeAlpha(0f);
            }

            Vector3 initialHeroScale = heroRoot ? heroRoot.localScale : Vector3.one;
            float elapsed = 0f;
            float duration = Mathf.Max(0.15f, transitionFadeDuration);

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / duration);
                float smooth = u * u * (3f - 2f * u);

                if (stageCanvasGroup)
                    stageCanvasGroup.alpha = 1f - smooth;

                if (heroRoot)
                    heroRoot.localScale = Vector3.Lerp(initialHeroScale, initialHeroScale * 1.08f, smooth);

                SetFadeAlpha(smooth);
                yield return null;
            }

            if (stageCanvasGroup) stageCanvasGroup.alpha = 0f;
            SetFadeAlpha(1f);

            // Disable Passthrough cleanly before entering the full-VR Museum scene.
            if (arCameraManager)
                arCameraManager.enabled = false;

            if (!Application.CanStreamedLevelBeLoaded(targetSceneName))
            {
                Debug.LogError($"StartMenuController: la scena '{targetSceneName}' non è presente nei Build Settings.", this);
                SetStatus($"Scena '{targetSceneName}' non trovata in Build Settings.");
                if (stageCanvasGroup) stageCanvasGroup.alpha = 1f;
                if (heroRoot) heroRoot.localScale = initialHeroScale;
                SetFadeAlpha(0f);
                if (transitionFadeSphere) transitionFadeSphere.gameObject.SetActive(false);
                if (startButton) startButton.interactable = true;
                ConfigurePassthrough(true);
                isTransitioning = false;
                yield break;
            }

            AsyncOperation loadOp = SceneManager.LoadSceneAsync(targetSceneName, LoadSceneMode.Single);
            while (loadOp != null && !loadOp.isDone)
                yield return null;
        }

        private void SetFadeAlpha(float alpha)
        {
            if (!fadeMaterialInstance) return;
            var color = new Color(0.11f, 0.07f, 0.05f, Mathf.Clamp01(alpha));
            if (fadeMaterialInstance.HasProperty(BaseColorId))
                fadeMaterialInstance.SetColor(BaseColorId, color);
            else if (fadeMaterialInstance.HasProperty(ColorId))
                fadeMaterialInstance.SetColor(ColorId, color);
        }

        private void SetStatus(string message)
        {
            if (!statusLabel) return;
            statusLabel.text = message;
            statusLabel.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }
    }
}
