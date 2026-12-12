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
    /// Gestisce il passaggio dal menu in passthrough alla scena del museo in VR.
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

        // Risolve i riferimenti alla camera e prepara la dissolvenza e il comando da tastiera.
        private void Awake()
        {
            if (!xrCamera) xrCamera = Camera.main;
            if (!arCameraManager && xrCamera) arCameraManager = xrCamera.GetComponent<ARCameraManager>();

            if (transitionFadeSphere)
            {
                // Modifica l'opacità su una copia locale del materiale della sfera.
                fadeMaterialInstance = new Material(transitionFadeSphere.sharedMaterial);
                transitionFadeSphere.sharedMaterial = fadeMaterialInstance;
                SetFadeAlpha(0f);
                transitionFadeSphere.gameObject.SetActive(false);
            }

            // Pulsante XR e tastiera usano la stessa procedura di avvio.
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
            EnablePassthrough();
            SetStatus(string.Empty);
        }

        private void Update()
        {
            if (isTransitioning) return;

            if (quickStartAction != null && quickStartAction.WasPressedThisFrame())
                OnStartClicked();
        }

        // Punto di ingresso comune al pulsante Inizia e al comando da tastiera.
        private void OnStartClicked()
        {
            if (isTransitioning) return;

            // Controlla la scena mentre il menu è ancora visibile e utilizzabile.
            if (!Application.CanStreamedLevelBeLoaded(targetSceneName))
            {
                string message = $"Scena '{targetSceneName}' non trovata nei Build Settings.";
                Debug.LogError(message, this);
                SetStatus(message);
                return;
            }

            StartCoroutine(TransitionToMuseumRoutine());
        }

        // Prepara la camera XR per mostrare l'ambiente reale dietro al menu.
        private void EnablePassthrough()
        {
            if (xrCamera)
            {
                xrCamera.clearFlags = CameraClearFlags.SolidColor;
                xrCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                // Il fondo trasparente conserva il passthrough anche durante l'avvio con Quest Link.
                xrCamera.allowHDR = false;

                var urpData = xrCamera.GetUniversalAdditionalCameraData();
                if (urpData)
                    urpData.renderPostProcessing = false;
            }

            if (arCameraManager)
                arCameraManager.enabled = true;
        }

        // Sfuma il menu, copre la visuale e carica il museo in modo asincrono.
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

            // Passa alla VR con la visuale già coperta dalla dissolvenza.
            if (arCameraManager)
                arCameraManager.enabled = false;

            yield return SceneManager.LoadSceneAsync(targetSceneName, LoadSceneMode.Single);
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
