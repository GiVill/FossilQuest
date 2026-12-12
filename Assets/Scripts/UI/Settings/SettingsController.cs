using FossilAR.AI;
using FossilAR.Audio;
using FossilAR.UI.Shared;
using FossilAR.UI.Tutorial;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

namespace FossilAR.UI.Settings
{
    /// <summary>Collega i comandi della bacheca alle preferenze e alle azioni della visita.</summary>
    [DisallowMultipleComponent]
    public sealed partial class SettingsController : MonoBehaviour
    {
        private const string DefaultFooterMessage =
            "Punta un controllo per leggerne la descrizione e premi il grilletto per interagire.";

        [Header("Riferimenti UI")]
        [SerializeField] private SettingsView view;

        [Header("Riferimenti scena (risolti automaticamente se vuoti)")]
        [SerializeField] private XROrigin xrOrigin;
        [SerializeField] private AmbientAudioPlayer ambientAudio;
        [SerializeField] private LLMManager llmManager;
        [SerializeField] private TutorialController tutorialController;
        [SerializeField] private string startMenuSceneName = "StartMenu";

        private SnapTurnProvider snapTurnProvider;
        private MuseumContextualFooter footer;
        private VisitActionConfirmation visitConfirmation;

        private void Awake()
        {
            if (!view) view = GetComponentInChildren<SettingsView>(true);
            if (view) footer = view.CreateFooter(DefaultFooterMessage);
            visitConfirmation = new VisitActionConfirmation(SetVisitConfirmVisual, footer);
            ResolveSceneDependencies();
            CaptureFallbackToolPoses();
        }

        private void OnEnable()
        {
            BindButtons();
            if (view) footer?.Bind(view.transform);
        }

        private void OnDisable()
        {
            StopMicTest(resetUi: micTestRoutine != null);
            CloseMicDropdown();
            footer?.Unbind();
            visitConfirmation?.Clear();
            UnbindButtons();
            StopConnectionTestMonitor();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) StopMicTest(resetUi: true);
        }

        private void Start()
        {
            ResolveSceneDependencies();
            ApplySavedSettingsToScene();
            RefreshPreferenceControls();
            RefreshAIServiceStatus();
            RefreshMicrophones(announce: false);
            view?.SetMicTestVisual(false, 0f, "Pronto · premi Test e parla", "--");
            footer?.Reset(DefaultFooterMessage);
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            footer?.Update(now);
            visitConfirmation.Update(now);
        }

        private void ResolveSceneDependencies()
        {
            if (!xrOrigin) xrOrigin = FindFirstObjectByType<XROrigin>();
            if (!ambientAudio) ambientAudio = FindFirstObjectByType<AmbientAudioPlayer>();
            if (!llmManager) llmManager = FindFirstObjectByType<LLMManager>();
            if (!tutorialController) tutorialController = FindFirstObjectByType<TutorialController>(FindObjectsInactive.Include);

            if (xrOrigin)
            {
                if (view && view.canvas && xrOrigin.Camera)
                    view.canvas.worldCamera = xrOrigin.Camera;

                snapTurnProvider = xrOrigin.GetComponentInChildren<SnapTurnProvider>(true);
            }
        }

        private void BindButtons()
        {
            if (!view) return;
            if (view.masterVolumeSlider) view.masterVolumeSlider.onValueChanged.AddListener(OnVolumeChanged);
            if (view.ambientToggleButton) view.ambientToggleButton.onClick.AddListener(OnToggleAmbient);
            if (view.voiceToggleButton) view.voiceToggleButton.onClick.AddListener(OnToggleVoice);
            if (view.micDropdownButton) view.micDropdownButton.onClick.AddListener(OnToggleMicDropdown);
            if (view.micDropdownBackdrop) view.micDropdownBackdrop.onClick.AddListener(CloseMicDropdown);
            if (view.micRefreshButton) view.micRefreshButton.onClick.AddListener(OnRefreshMicrophones);
            if (view.micTestButton) view.micTestButton.onClick.AddListener(OnMicTestClicked);
            if (view.snap30Button) view.snap30Button.onClick.AddListener(OnSetSnap30);
            if (view.snap45Button) view.snap45Button.onClick.AddListener(OnSetSnap45);
            if (view.snap60Button) view.snap60Button.onClick.AddListener(OnSetSnap60);
            if (view.testConnectionButton) view.testConnectionButton.onClick.AddListener(OnTestConnection);
            if (view.resetToolsButton) view.resetToolsButton.onClick.AddListener(OnResetTools);
            if (view.recoverSpecimensButton) view.recoverSpecimensButton.onClick.AddListener(OnRecoverSpecimens);
            if (view.replayTutorialButton) view.replayTutorialButton.onClick.AddListener(OnReplayTutorial);
            if (view.restartVisitButton) view.restartVisitButton.onClick.AddListener(OnRestartVisitClicked);
            if (view.backToTitleButton) view.backToTitleButton.onClick.AddListener(OnBackToTitleClicked);
        }

        private void UnbindButtons()
        {
            if (!view) return;
            // Rimuove solo i listener registrati da questo controller.
            if (view.masterVolumeSlider) view.masterVolumeSlider.onValueChanged.RemoveListener(OnVolumeChanged);
            if (view.ambientToggleButton) view.ambientToggleButton.onClick.RemoveListener(OnToggleAmbient);
            if (view.voiceToggleButton) view.voiceToggleButton.onClick.RemoveListener(OnToggleVoice);
            if (view.micDropdownButton) view.micDropdownButton.onClick.RemoveListener(OnToggleMicDropdown);
            if (view.micDropdownBackdrop) view.micDropdownBackdrop.onClick.RemoveListener(CloseMicDropdown);
            if (view.micRefreshButton) view.micRefreshButton.onClick.RemoveListener(OnRefreshMicrophones);
            if (view.micTestButton) view.micTestButton.onClick.RemoveListener(OnMicTestClicked);
            if (view.snap30Button) view.snap30Button.onClick.RemoveListener(OnSetSnap30);
            if (view.snap45Button) view.snap45Button.onClick.RemoveListener(OnSetSnap45);
            if (view.snap60Button) view.snap60Button.onClick.RemoveListener(OnSetSnap60);
            if (view.testConnectionButton) view.testConnectionButton.onClick.RemoveListener(OnTestConnection);
            if (view.resetToolsButton) view.resetToolsButton.onClick.RemoveListener(OnResetTools);
            if (view.recoverSpecimensButton) view.recoverSpecimensButton.onClick.RemoveListener(OnRecoverSpecimens);
            if (view.replayTutorialButton) view.replayTutorialButton.onClick.RemoveListener(OnReplayTutorial);
            if (view.restartVisitButton) view.restartVisitButton.onClick.RemoveListener(OnRestartVisitClicked);
            if (view.backToTitleButton) view.backToTitleButton.onClick.RemoveListener(OnBackToTitleClicked);
        }

        private void ShowActionFeedback(string message, bool isWarning = false,
            float duration = MuseumContextualFooter.DefaultFeedbackSeconds) =>
            footer?.ShowFeedback(message, isWarning, duration);

        private void ApplySavedSettingsToScene()
        {
            AudioListener.volume = SettingsStore.MasterVolume;

            if (ambientAudio)
                ambientAudio.Muted = SettingsStore.AmbientMuted;

            ApplySnapTurnAngle(SettingsStore.SnapTurnAngle);
        }

        private void RefreshPreferenceControls()
        {
            if (!view) return;

            view.SetVolumeDisplay(SettingsStore.MasterVolume);
            view.SetToggleVisual(view.ambientToggleButton, view.ambientToggleDot, view.ambientToggleLabel,
                !SettingsStore.AmbientMuted, "ATTIVI", "DISATTIVI");
            view.SetToggleVisual(view.voiceToggleButton, view.voiceToggleDot, view.voiceToggleLabel,
                SettingsStore.VoiceSpeechEnabled, "ATTIVA", "SOLO TESTO");

            float angle = SettingsStore.SnapTurnAngle;
            view.SetChoiceVisual(view.snap30Button, Mathf.Approximately(angle, 30f));
            view.SetChoiceVisual(view.snap45Button, Mathf.Approximately(angle, 45f));
            view.SetChoiceVisual(view.snap60Button, Mathf.Approximately(angle, 60f));
        }

        #region Audio e comfort

        private void OnVolumeChanged(float value)
        {
            SettingsStore.MasterVolume = value;
            view?.SetVolumeDisplay(value);
            ShowActionFeedback($"Volume generale impostato al {Mathf.RoundToInt(Mathf.Clamp01(value) * 100f)}%.", duration: 1.5f);
        }

        private void OnToggleAmbient()
        {
            bool nextMuted = !SettingsStore.AmbientMuted;
            SettingsStore.AmbientMuted = nextMuted;
            if (ambientAudio) ambientAudio.Muted = nextMuted;
            RefreshPreferenceControls();
            ShowActionFeedback(nextMuted ? "Suoni ambientali disattivati." : "Suoni ambientali riattivati.");
        }

        private void OnToggleVoice()
        {
            bool nextEnabled = !SettingsStore.VoiceSpeechEnabled;
            SettingsStore.VoiceSpeechEnabled = nextEnabled;
            RefreshPreferenceControls();
            ShowActionFeedback(nextEnabled ? "Lettura vocale della guida attivata." : "Guida in modalità solo testo.");
        }

        private void OnSetSnapAngle(float angle)
        {
            SettingsStore.SnapTurnAngle = angle;
            ApplySnapTurnAngle(angle);
            RefreshPreferenceControls();
            ShowActionFeedback($"Rotazione a scatti impostata a {Mathf.RoundToInt(angle)}°.");
        }

        private void OnSetSnap30() => OnSetSnapAngle(30f);
        private void OnSetSnap45() => OnSetSnapAngle(45f);
        private void OnSetSnap60() => OnSetSnapAngle(60f);

        private void ApplySnapTurnAngle(float angle)
        {
            if (snapTurnProvider)
                snapTurnProvider.turnAmount = angle;
        }

        #endregion

        #region Comandi della visita

        private void OnReplayTutorial()
        {
            if (!tutorialController)
                tutorialController = FindFirstObjectByType<TutorialController>(FindObjectsInactive.Include);

            if (!tutorialController)
            {
                ShowActionFeedback("Guida rapida non trovata nella scena.", isWarning: true);
                return;
            }

            tutorialController.RestartTutorial();
            ShowActionFeedback("Guida rapida riavviata davanti a te.");
        }

        private void OnRestartVisitClicked()
        {
            if (!visitConfirmation.TryConfirm(VisitAction.Restart))
                return;

            Scene active = SceneManager.GetActiveScene();
            SceneManager.LoadScene(active.buildIndex >= 0 ? active.buildIndex : 0, LoadSceneMode.Single);
        }

        private void OnBackToTitleClicked()
        {
            if (!visitConfirmation.TryConfirm(VisitAction.ReturnToTitle))
                return;

            if (Application.CanStreamedLevelBeLoaded(startMenuSceneName))
                SceneManager.LoadScene(startMenuSceneName, LoadSceneMode.Single);
            else
                ShowActionFeedback($"Scena '{startMenuSceneName}' non trovata nei Build Settings.", isWarning: true);
        }

        private void SetVisitConfirmVisual(VisitAction action, bool confirming)
        {
            if (!view) return;
            if (action == VisitAction.Restart)
                view.SetHeaderConfirmVisual(view.restartVisitButton, view.restartVisitLabel, confirming, "Ricomincia", "Conferma?");
            else
                view.SetHeaderConfirmVisual(view.backToTitleButton, view.backToTitleLabel, confirming, "Titolo", "Conferma?");
        }

        #endregion
    }
}
