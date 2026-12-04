using System;
using System.Collections;
using System.Collections.Generic;
using FossilAR.Audio;
using FossilAR.Excavation;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace FossilAR.UI.Settings
{
    /// <summary>
    /// Runtime controller for the diegetic Museum Settings wall board:
    /// Audio, Microphone selector + live VU test, Snap Turn comfort, read-only Groq/Azure AI status,
    /// safe tool/specimen recovery, session actions, and hover-to-footer contextual descriptions.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MuseumSettingsWallController : MonoBehaviour
    {
        private const float ConfirmTimeoutSeconds = 4f;
        private const float FooterFeedbackLockSeconds = 2.6f;
        private const float MicTestDurationSeconds = 5f;
        private const int MicSampleRate = 16000;
        private const int MicSampleWindow = 512;
        private const float MicSignalDetectedThreshold = 0.12f;
        private const string DefaultFooterMessage =
            "Punta un controllo per leggerne la descrizione e premi il grilletto per interagire.";

        [Header("Riferimenti UI")]
        [SerializeField] private MuseumSettingsView view;

        [Header("Riferimenti scena (risolti automaticamente se vuoti)")]
        [SerializeField] private XROrigin xrOrigin;
        [SerializeField] private AmbientAudioPlayer ambientAudio;
        [SerializeField] private LLMManager llmManager;
        [SerializeField] private string startMenuSceneName = "StartMenu";

        private SnapTurnProvider snapTurnProvider;
        private readonly Dictionary<Transform, Pose> fallbackToolPoses = new();
        private readonly List<UIHoverHelp> hoverHelpers = new();
        private readonly List<GameObject> spawnedMicOptions = new();

        private UIHoverHelp activeHoverSource;
        private string activeHoverText;
        private float footerLockUntil;
        private bool footerLocked;

        private bool confirmingRestart;
        private float restartConfirmUntil;
        private bool confirmingTitle;
        private float titleConfirmUntil;
        private Coroutine connectionTestRoutine;

        private bool micDropdownOpen;
        private Coroutine micTestRoutine;
        private AudioClip micTestClip;
        private string micTestDevice;
#if UNITY_ANDROID && !UNITY_EDITOR
        private bool micPermissionPending;
#endif

        public void WireReferences(MuseumSettingsView settingsView, XROrigin origin, AmbientAudioPlayer ambient, LLMManager manager)
        {
            view = settingsView;
            xrOrigin = origin;
            ambientAudio = ambient;
            llmManager = manager;
        }

        private void Awake()
        {
            if (!view) view = GetComponentInChildren<MuseumSettingsView>(true);
            ResolveSceneDependencies();
            CaptureFallbackToolPoses();
        }

        private void OnEnable()
        {
            BindButtons();
            BindHoverHelpers();
        }

        private void OnDisable()
        {
            StopMicTest(resetUi: false);
            CloseMicDropdown();
            UnbindHoverHelpers();
            UnbindButtons();
            if (connectionTestRoutine != null)
            {
                StopCoroutine(connectionTestRoutine);
                connectionTestRoutine = null;
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) StopMicTest(resetUi: true);
        }

        private void Start()
        {
            ResolveSceneDependencies();
            ApplySavedSettingsToScene();
            RefreshAllVisuals();
            RefreshMicrophones(announce: false);
            view?.SetMicTestVisual(false, 0f, "Pronto · premi Test e parla", "--");
            view?.SetFooterState(FooterBarMode.Idle, DefaultFooterMessage);
        }

        private void Update()
        {
            float now = Time.unscaledTime;

            if (footerLocked && now >= footerLockUntil)
            {
                footerLocked = false;
                RenderContextualFooter();
            }

            if (confirmingRestart && now >= restartConfirmUntil)
            {
                confirmingRestart = false;
                view?.SetHeaderConfirmVisual(view.restartVisitButton, view.restartVisitLabel, false, "Ricomincia", "Conferma?");
            }

            if (confirmingTitle && now >= titleConfirmUntil)
            {
                confirmingTitle = false;
                view?.SetHeaderConfirmVisual(view.backToTitleButton, view.backToTitleLabel, false, "Titolo", "Conferma?");
            }
        }

        private void ResolveSceneDependencies()
        {
            if (!xrOrigin) xrOrigin = FindFirstObjectByType<XROrigin>();
            if (!ambientAudio) ambientAudio = FindFirstObjectByType<AmbientAudioPlayer>();
            if (!llmManager) llmManager = FindFirstObjectByType<LLMManager>();

            if (xrOrigin)
            {
                if (view && view.canvas && xrOrigin.Camera)
                    view.canvas.worldCamera = xrOrigin.Camera;

                snapTurnProvider = xrOrigin.GetComponentInChildren<SnapTurnProvider>(true);
            }
        }

        private void CaptureFallbackToolPoses()
        {
            fallbackToolPoses.Clear();
            foreach (var tool in FindObjectsByType<DigTool>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (tool) fallbackToolPoses[tool.transform] = new Pose(tool.transform.position, tool.transform.rotation);
            foreach (var shovel in FindObjectsByType<ShovelDigTool>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (shovel) fallbackToolPoses[shovel.transform] = new Pose(shovel.transform.position, shovel.transform.rotation);
        }

        private void BindButtons()
        {
            if (!view) return;
            if (view.masterVolumeSlider) view.masterVolumeSlider.onValueChanged.AddListener(OnVolumeChanged);
            if (view.ambientToggleButton) view.ambientToggleButton.onClick.AddListener(OnToggleAmbient);
            if (view.voiceToggleButton) view.voiceToggleButton.onClick.AddListener(OnToggleVoice);
            if (view.micDropdownButton) view.micDropdownButton.onClick.AddListener(OnToggleMicDropdown);
            if (view.micDropdownBackdrop) view.micDropdownBackdrop.onClick.AddListener(CloseMicDropdown);
            if (view.micRefreshButton) view.micRefreshButton.onClick.AddListener(() => RefreshMicrophones(announce: true));
            if (view.micTestButton) view.micTestButton.onClick.AddListener(OnMicTestClicked);
            if (view.snap30Button) view.snap30Button.onClick.AddListener(() => OnSetSnapAngle(30f));
            if (view.snap45Button) view.snap45Button.onClick.AddListener(() => OnSetSnapAngle(45f));
            if (view.snap60Button) view.snap60Button.onClick.AddListener(() => OnSetSnapAngle(60f));
            if (view.testConnectionButton) view.testConnectionButton.onClick.AddListener(OnTestConnection);
            if (view.resetToolsButton) view.resetToolsButton.onClick.AddListener(OnResetTools);
            if (view.recoverSpecimensButton) view.recoverSpecimensButton.onClick.AddListener(OnRecoverSpecimens);
            if (view.restartVisitButton) view.restartVisitButton.onClick.AddListener(OnRestartVisitClicked);
            if (view.backToTitleButton) view.backToTitleButton.onClick.AddListener(OnBackToTitleClicked);
        }

        private void UnbindButtons()
        {
            if (!view) return;
            if (view.masterVolumeSlider) view.masterVolumeSlider.onValueChanged.RemoveAllListeners();
            if (view.ambientToggleButton) view.ambientToggleButton.onClick.RemoveAllListeners();
            if (view.voiceToggleButton) view.voiceToggleButton.onClick.RemoveAllListeners();
            if (view.micDropdownButton) view.micDropdownButton.onClick.RemoveAllListeners();
            if (view.micDropdownBackdrop) view.micDropdownBackdrop.onClick.RemoveAllListeners();
            if (view.micRefreshButton) view.micRefreshButton.onClick.RemoveAllListeners();
            if (view.micTestButton) view.micTestButton.onClick.RemoveAllListeners();
            if (view.snap30Button) view.snap30Button.onClick.RemoveAllListeners();
            if (view.snap45Button) view.snap45Button.onClick.RemoveAllListeners();
            if (view.snap60Button) view.snap60Button.onClick.RemoveAllListeners();
            if (view.testConnectionButton) view.testConnectionButton.onClick.RemoveAllListeners();
            if (view.resetToolsButton) view.resetToolsButton.onClick.RemoveAllListeners();
            if (view.recoverSpecimensButton) view.recoverSpecimensButton.onClick.RemoveAllListeners();
            if (view.restartVisitButton) view.restartVisitButton.onClick.RemoveAllListeners();
            if (view.backToTitleButton) view.backToTitleButton.onClick.RemoveAllListeners();
        }

        #region Contextual Hover Footer

        private void BindHoverHelpers()
        {
            UnbindHoverHelpers();
            if (!view) return;

            var found = view.GetComponentsInChildren<UIHoverHelp>(true);
            for (int i = 0; i < found.Length; i++)
                RegisterHoverHelper(found[i]);
        }

        private void RegisterHoverHelper(UIHoverHelp helper)
        {
            if (!helper || hoverHelpers.Contains(helper)) return;
            helper.HoverEntered += OnControlHoverEntered;
            helper.HoverExited += OnControlHoverExited;
            hoverHelpers.Add(helper);
        }

        private void UnbindHoverHelpers()
        {
            for (int i = 0; i < hoverHelpers.Count; i++)
            {
                var helper = hoverHelpers[i];
                if (!helper) continue;
                helper.HoverEntered -= OnControlHoverEntered;
                helper.HoverExited -= OnControlHoverExited;
            }
            hoverHelpers.Clear();
            activeHoverSource = null;
            activeHoverText = null;
        }

        private void OnControlHoverEntered(UIHoverHelp source, string helpText)
        {
            activeHoverSource = source;
            activeHoverText = helpText;
            if (!footerLocked)
                RenderContextualFooter();
        }

        private void OnControlHoverExited(UIHoverHelp source)
        {
            if (activeHoverSource != source) return;
            activeHoverSource = null;
            activeHoverText = null;
            if (!footerLocked)
                RenderContextualFooter();
        }

        private void ShowActionFeedback(string message, bool isWarning = false, float duration = FooterFeedbackLockSeconds)
        {
            footerLocked = true;
            footerLockUntil = Time.unscaledTime + duration;
            view?.SetFooterState(isWarning ? FooterBarMode.Warning : FooterBarMode.Confirm, message);
        }

        private void RenderContextualFooter()
        {
            if (!view) return;
            if (!string.IsNullOrWhiteSpace(activeHoverText))
                view.SetFooterState(FooterBarMode.HoverHelp, activeHoverText);
            else
                view.SetFooterState(FooterBarMode.Idle, DefaultFooterMessage);
        }

        #endregion

        private void ApplySavedSettingsToScene()
        {
            AudioListener.volume = MuseumSettingsStore.MasterVolume;

            if (ambientAudio)
                ambientAudio.Muted = MuseumSettingsStore.AmbientMuted;

            ApplySnapTurnAngle(MuseumSettingsStore.SnapTurnAngle);

            if (llmManager && !llmManager.IsBusy)
                llmManager.Settings.provider = AIProvider.GroqFast;
        }

        private void RefreshAllVisuals()
        {
            if (!view) return;

            view.SetVolumeDisplay(MuseumSettingsStore.MasterVolume);
            view.SetToggleVisual(view.ambientToggleButton, view.ambientToggleDot, view.ambientToggleLabel,
                !MuseumSettingsStore.AmbientMuted, "ATTIVI", "DISATTIVI");
            view.SetToggleVisual(view.voiceToggleButton, view.voiceToggleDot, view.voiceToggleLabel,
                MuseumSettingsStore.VoiceSpeechEnabled, "ATTIVA", "SOLO TESTO");

            float angle = MuseumSettingsStore.SnapTurnAngle;
            view.SetChoiceVisual(view.snap30Button, Mathf.Approximately(angle, 30f));
            view.SetChoiceVisual(view.snap45Button, Mathf.Approximately(angle, 45f));
            view.SetChoiceVisual(view.snap60Button, Mathf.Approximately(angle, 60f));

            view.SetHeaderConfirmVisual(view.restartVisitButton, view.restartVisitLabel, confirmingRestart, "Ricomincia", "Conferma?");
            view.SetHeaderConfirmVisual(view.backToTitleButton, view.backToTitleLabel, confirmingTitle, "Titolo", "Conferma?");

            RefreshAIServiceStatus();
        }

        private void RefreshAIServiceStatus()
        {
            if (!view) return;

            if (!llmManager)
            {
                view.SetServiceBadge(view.groqBadgeBg, view.groqBadgeDot, view.groqBadgeLabel, ServiceBadgeState.Missing, "Assente");
                view.SetServiceBadge(view.azureBadgeBg, view.azureBadgeDot, view.azureBadgeLabel, ServiceBadgeState.Missing, "Assente");
                view.SetDiagnosticText("LLMManager non trovato nella scena.", isError: true);
                return;
            }

            var settings = llmManager.Settings;
            bool hasGroq = !string.IsNullOrWhiteSpace(settings.GetApiKey(AIProvider.GroqFast));
            bool hasAzure = !string.IsNullOrWhiteSpace(settings.GetAzureSpeechKey());

            view.SetServiceBadge(view.groqBadgeBg, view.groqBadgeDot, view.groqBadgeLabel,
                hasGroq ? ServiceBadgeState.Ready : ServiceBadgeState.Missing,
                hasGroq ? "Configurato" : "Chiave mancante");

            view.SetServiceBadge(view.azureBadgeBg, view.azureBadgeDot, view.azureBadgeLabel,
                hasAzure ? ServiceBadgeState.Ready : ServiceBadgeState.OptionalMissing,
                hasAzure ? "Configurato" : "Solo testo");

            if (connectionTestRoutine == null)
            {
                string model = string.IsNullOrWhiteSpace(settings.GetModel(AIProvider.GroqFast))
                    ? "modello predefinito"
                    : settings.GetModel(AIProvider.GroqFast);

                if (hasGroq)
                    view.SetDiagnosticText($"Pronto · Groq ({model})");
                else
                    view.SetDiagnosticText("Configura la chiave Groq in Unity prima della build.", isError: true);
            }
        }

        #region Microphone Selector & Live VU Test

        private void RefreshMicrophones(bool announce)
        {
            if (!view) return;

            string resolved = MuseumSettingsStore.ResolveMicrophone(out var devices);
            string saved = MuseumSettingsStore.SelectedMicrophone;
            bool savedConnected = !string.IsNullOrEmpty(saved) && Array.IndexOf(devices, saved) >= 0;

            if (view.micCountLabel)
            {
                view.micCountLabel.text = devices.Length switch
                {
                    0 => "Nessun microfono rilevato",
                    1 => "1 dispositivo rilevato",
                    _ => $"{devices.Length} dispositivi rilevati"
                };
            }

            if (view.micDropdownLabel)
            {
                if (devices.Length == 0)
                    view.micDropdownLabel.text = "Nessun microfono disponibile";
                else if (savedConnected)
                    view.micDropdownLabel.text = saved;
                else
                    view.micDropdownLabel.text = "Predefinito · " + resolved;
            }

            if (view.micDropdownButton) view.micDropdownButton.interactable = devices.Length > 0;
            if (view.micTestButton) view.micTestButton.interactable = devices.Length > 0;

            RebuildMicDropdownOptions(devices, savedConnected ? saved : string.Empty);

            if (announce)
            {
                if (devices.Length == 0)
                    ShowActionFeedback("Nessun microfono rilevato sul dispositivo.", isWarning: true);
                else
                    ShowActionFeedback($"Elenco microfoni aggiornato ({devices.Length} rilevati).");
            }
        }

        private void RebuildMicDropdownOptions(string[] devices, string activeSavedName)
        {
            for (int i = 0; i < spawnedMicOptions.Count; i++)
            {
                var old = spawnedMicOptions[i];
                if (!old) continue;
                if (old.TryGetComponent<UIHoverHelp>(out var oldHover))
                {
                    oldHover.HoverEntered -= OnControlHoverEntered;
                    oldHover.HoverExited -= OnControlHoverExited;
                    hoverHelpers.Remove(oldHover);
                }
                Destroy(old);
            }
            spawnedMicOptions.Clear();

            if (!view || !view.micDropdownListContent || !view.micOptionTemplate || devices.Length == 0)
                return;

            // Entry 0: System default
            string defaultCaption = "Predefinito · " + devices[0];
            AddMicOption(defaultCaption, string.Empty, string.IsNullOrEmpty(activeSavedName),
                "Usa automaticamente il microfono principale del visore o del sistema.");

            // Explicit device entries
            for (int i = 0; i < devices.Length; i++)
            {
                string device = devices[i];
                bool isSelected = !string.IsNullOrEmpty(activeSavedName) &&
                                  string.Equals(device, activeSavedName, StringComparison.Ordinal);
                AddMicOption(device, device, isSelected, $"Seleziona il microfono \"{device}\" per la guida IA.");
            }
        }

        private void AddMicOption(string caption, string storedDeviceName, bool selected, string hoverHelp)
        {
            var optionBtn = Instantiate(view.micOptionTemplate, view.micDropdownListContent);
            optionBtn.name = "MicOption_" + spawnedMicOptions.Count;
            optionBtn.gameObject.SetActive(true);
            spawnedMicOptions.Add(optionBtn.gameObject);

            if (view.theme)
                optionBtn.colors = selected ? view.theme.CreateActiveToggleColors() : view.theme.CreateSecondaryColors();

            var labels = optionBtn.GetComponentsInChildren<TMP_Text>(true);
            if (labels.Length > 0)
            {
                labels[0].text = caption;
                if (view.theme)
                    labels[0].color = selected ? view.theme.statusOkText : view.theme.inkPrimary;
                labels[0].fontStyle = selected ? FontStyles.Bold : FontStyles.Normal;
            }
            if (labels.Length > 1)
            {
                labels[1].text = selected ? "ATTIVO" : string.Empty;
                if (view.theme)
                    labels[1].color = view.theme.statusOkText;
            }

            if (optionBtn.TryGetComponent<UIHoverHelp>(out var helper))
            {
                helper.HelpText = hoverHelp;
                RegisterHoverHelper(helper);
            }

            optionBtn.onClick.RemoveAllListeners();
            optionBtn.onClick.AddListener(() => OnSelectMicrophone(storedDeviceName, caption));
        }

        private void OnToggleMicDropdown()
        {
            if (micDropdownOpen)
            {
                CloseMicDropdown();
                return;
            }

            RefreshMicrophones(announce: false);
            if (spawnedMicOptions.Count == 0)
            {
                ShowActionFeedback("Nessun microfono disponibile da selezionare.", isWarning: true);
                return;
            }

            micDropdownOpen = true;
            view?.SetMicDropdownOpen(true);
        }

        private void CloseMicDropdown()
        {
            micDropdownOpen = false;
            view?.SetMicDropdownOpen(false);
        }

        private void OnSelectMicrophone(string storedDeviceName, string displayCaption)
        {
            StopMicTest(resetUi: true);
            MuseumSettingsStore.SelectedMicrophone = storedDeviceName;
            CloseMicDropdown();
            RefreshMicrophones(announce: false);
            ShowActionFeedback($"Microfono selezionato: {displayCaption}.");
        }

        private void OnMicTestClicked()
        {
            CloseMicDropdown();
            if (micTestRoutine != null)
            {
                StopMicTest(resetUi: false);
                view?.SetMicTestVisual(false, 0f, "Test interrotto · pronto", "--");
                ShowActionFeedback("Test microfono interrotto.");
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Microphone))
            {
                view?.SetMicTestVisual(false, 0f, "Consenti il microfono nel visore", "--", isError: true);
                ShowActionFeedback("Consenti l'accesso al microfono e premi di nuovo Test.", isWarning: true);
                if (micPermissionPending) return;
                micPermissionPending = true;
                var callbacks = new PermissionCallbacks();
                callbacks.PermissionGranted += _ =>
                {
                    micPermissionPending = false;
                    RefreshMicrophones(announce: false);
                    view?.SetMicTestVisual(false, 0f, "Permesso concesso · premi Test", "--", isOk: true);
                };
                callbacks.PermissionDenied += _ =>
                {
                    micPermissionPending = false;
                    view?.SetMicTestVisual(false, 0f, "Microfono bloccato nel visore", "--", isError: true);
                };
                callbacks.PermissionRequestDismissed += _ => { micPermissionPending = false; };
                Permission.RequestUserPermission(Permission.Microphone, callbacks);
                return;
            }
#endif

            string device = MuseumSettingsStore.ResolveMicrophone(out var devices);
            if (string.IsNullOrEmpty(device))
            {
                RefreshMicrophones(announce: false);
                view?.SetMicTestVisual(false, 0f, "Nessun microfono rilevato", "--", isError: true);
                ShowActionFeedback("Nessun microfono disponibile per il test.", isWarning: true);
                return;
            }

            micTestRoutine = StartCoroutine(RunMicTestRoutine(device));
        }

        private IEnumerator RunMicTestRoutine(string device)
        {
            micTestDevice = device;
            try
            {
                Microphone.GetDeviceCaps(device, out int minRate, out int maxRate);
                int rate = Mathf.Clamp(MicSampleRate, minRate > 0 ? minRate : MicSampleRate, maxRate > 0 ? maxRate : MicSampleRate);
                micTestClip = Microphone.Start(device, true, 6, rate);
            }
            catch (Exception)
            {
                micTestClip = null;
            }

            if (!micTestClip)
            {
                micTestDevice = null;
                micTestRoutine = null;
                MuseumUIAudio.PlayError();
                view?.SetMicTestVisual(false, 0f, "Impossibile avviare il microfono", "--", isError: true);
                ShowActionFeedback("Errore nell'avvio del microfono selezionato.", isWarning: true);
                yield break;
            }

            MuseumUIAudio.PlayMicStart();
            ShowActionFeedback($"Test microfono attivo su \"{device}\" (5 s)…", duration: MicTestDurationSeconds);
            view?.SetMicTestVisual(true, 0f, "In ascolto… parla ora", "0%");

            float[] buffer = new float[MicSampleWindow];
            float startedAt = Time.unscaledTime;
            float smoothedLevel = 0f;
            float peakLevel = 0f;
            bool detected = false;

            while (Time.unscaledTime - startedAt < MicTestDurationSeconds)
            {
                int pos = Microphone.GetPosition(device);
                float instant = 0f;

                if (pos >= MicSampleWindow && micTestClip)
                {
                    int startSample = pos - MicSampleWindow;
                    if (micTestClip.GetData(buffer, startSample))
                    {
                        float sumSq = 0f;
                        for (int i = 0; i < buffer.Length; i++)
                            sumSq += buffer[i] * buffer[i];
                        float rms = Mathf.Sqrt(sumSq / buffer.Length);
                        instant = Mathf.Clamp01(rms * 10f);
                    }
                }

                float dt = Time.unscaledDeltaTime;
                float speed = instant > smoothedLevel ? 22f : 9f;
                smoothedLevel = Mathf.Lerp(smoothedLevel, instant, 1f - Mathf.Exp(-speed * dt));
                peakLevel = Mathf.Max(peakLevel, smoothedLevel);
                if (smoothedLevel >= MicSignalDetectedThreshold)
                    detected = true;

                int pct = Mathf.RoundToInt(smoothedLevel * 100f);
                string status = detected ? "Segnale rilevato · microfono attivo" : "In ascolto… parla ora";
                view?.SetMicTestVisual(true, smoothedLevel, status, pct + "%", isOk: detected);
                yield return null;
            }

            CleanupMicRecording();
            micTestRoutine = null;

            if (detected)
            {
                MuseumUIAudio.PlayConfirm();
                view?.SetMicTestVisual(false, Mathf.Clamp(peakLevel, 0.35f, 0.85f),
                    "Microfono OK · voce rilevata", "OK", isOk: true);
                ShowActionFeedback("Test completato: il microfono riceve correttamente la tua voce.");
            }
            else
            {
                MuseumUIAudio.PlayError();
                view?.SetMicTestVisual(false, 0.04f,
                    "Nessun segnale rilevato · riprova", "0%", isError: true);
                ShowActionFeedback("Nessuna voce rilevata: controlla il microfono scelto o parla più vicino.", isWarning: true);
            }
        }

        private void StopMicTest(bool resetUi)
        {
            if (micTestRoutine != null)
            {
                StopCoroutine(micTestRoutine);
                micTestRoutine = null;
            }
            CleanupMicRecording();
            if (resetUi)
                view?.SetMicTestVisual(false, 0f, "Pronto · premi Test e parla", "--");
        }

        private void CleanupMicRecording()
        {
            if (!string.IsNullOrEmpty(micTestDevice))
            {
                if (Microphone.IsRecording(micTestDevice))
                    Microphone.End(micTestDevice);
                micTestDevice = null;
            }

            if (micTestClip)
            {
                Destroy(micTestClip);
                micTestClip = null;
            }
        }

        #endregion

        #region Audio & Comfort Handlers

        private void OnVolumeChanged(float value)
        {
            MuseumSettingsStore.MasterVolume = value;
            view?.SetVolumeDisplay(value);
            ShowActionFeedback($"Volume generale impostato al {Mathf.RoundToInt(Mathf.Clamp01(value) * 100f)}%.", duration: 1.5f);
        }

        private void OnToggleAmbient()
        {
            bool nextMuted = !MuseumSettingsStore.AmbientMuted;
            MuseumSettingsStore.AmbientMuted = nextMuted;
            if (ambientAudio) ambientAudio.Muted = nextMuted;
            RefreshAllVisuals();
            ShowActionFeedback(nextMuted ? "Suoni ambientali disattivati." : "Suoni ambientali riattivati.");
        }

        private void OnToggleVoice()
        {
            bool nextEnabled = !MuseumSettingsStore.VoiceSpeechEnabled;
            MuseumSettingsStore.VoiceSpeechEnabled = nextEnabled;
            RefreshAllVisuals();
            ShowActionFeedback(nextEnabled ? "Lettura vocale della guida attivata." : "Guida in modalità solo testo.");
        }

        private void OnSetSnapAngle(float angle)
        {
            MuseumSettingsStore.SnapTurnAngle = angle;
            ApplySnapTurnAngle(angle);
            RefreshAllVisuals();
            ShowActionFeedback($"Rotazione a scatti impostata a {Mathf.RoundToInt(angle)}°.");
        }

        private void ApplySnapTurnAngle(float angle)
        {
            if (snapTurnProvider)
                snapTurnProvider.turnAmount = angle;
        }

        #endregion

        #region AI Connection Test

        private void OnTestConnection()
        {
            if (!llmManager)
            {
                view?.SetDiagnosticText("LLMManager non trovato nella scena.", isError: true);
                return;
            }
            if (llmManager.IsBusy || connectionTestRoutine != null)
            {
                ShowActionFeedback("Verifica o richiesta IA già in corso.", isWarning: true);
                return;
            }

            llmManager.Settings.provider = AIProvider.GroqFast;

            if (!llmManager.HasApiKey)
            {
                RefreshAIServiceStatus();
                view?.SetDiagnosticText("Chiave Groq mancante (impostala da Unity).", isError: true);
                ShowActionFeedback("Impossibile verificare: chiave Groq mancante.", isWarning: true);
                return;
            }

            connectionTestRoutine = StartCoroutine(RunConnectionTestRoutine());
        }

        private IEnumerator RunConnectionTestRoutine()
        {
            if (view && view.testConnectionButton) view.testConnectionButton.interactable = false;
            if (view && view.testConnectionLabel) view.testConnectionLabel.text = "Verifica in corso…";

            view?.SetDiagnosticText("Contatto Groq…");
            float startedAt = Time.unscaledTime;

            llmManager.TestTextOnly();

            while (llmManager && llmManager.IsBusy)
                yield return null;

            float elapsed = Time.unscaledTime - startedAt;
            bool ok = llmManager && llmManager.LastAnalysisSucceeded;

            if (ok)
            {
                MuseumUIAudio.PlayConfirm();
                view?.SetDiagnosticText($"Groq attivo · OK ({elapsed:0.0} s)", isSuccess: true);
                ShowActionFeedback("Connessione Groq verificata con successo.");
            }
            else
            {
                MuseumUIAudio.PlayError();
                string diag = llmManager ? llmManager.LastDiagnostic : "Nessuna risposta.";
                view?.SetDiagnosticText(diag, isError: true);
                ShowActionFeedback("Verifica connessione non riuscita.", isWarning: true);
            }

            if (view && view.testConnectionButton) view.testConnectionButton.interactable = true;
            if (view && view.testConnectionLabel) view.testConnectionLabel.text = "Verifica connessione";
            connectionTestRoutine = null;
        }

        #endregion

        #region Tool & Specimen Recovery + Session Actions

        private void OnResetTools()
        {
            int recovered = 0;

            foreach (var tool in FindObjectsByType<DigTool>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (RecoverToolObject(tool ? tool.gameObject : null))
                    recovered++;
            }

            foreach (var shovel in FindObjectsByType<ShovelDigTool>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (RecoverToolObject(shovel ? shovel.gameObject : null))
                    recovered++;
            }

            if (recovered > 0)
                ShowActionFeedback($"Strumenti ripristinati nella postazione di scavo ({recovered}).");
            else
                ShowActionFeedback("Nessuno strumento di scavo trovato nella scena.", isWarning: true);
        }

        private bool RecoverToolObject(GameObject toolGo)
        {
            if (!toolGo || !toolGo.activeInHierarchy) return false;

            if (toolGo.TryGetComponent<ExcavationDropRecovery>(out var recovery))
                return recovery.TryReturnHome(forceReleaseIfHeld: true);

            if (!fallbackToolPoses.TryGetValue(toolGo.transform, out var pose))
                return false;

            if (toolGo.TryGetComponent<XRGrabInteractable>(out var grab) && grab.isSelected && grab.interactionManager)
                grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab);

            if (toolGo.TryGetComponent<Rigidbody>(out var rb) && !rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            toolGo.transform.SetPositionAndRotation(pose.position, pose.rotation);
            return true;
        }

        private void OnRecoverSpecimens()
        {
            int recovered = 0;
            int skippedHeld = 0;

            var recoveries = FindObjectsByType<ExcavationDropRecovery>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var recovery in recoveries)
            {
                if (!recovery) continue;
                var go = recovery.gameObject;

                if (go.GetComponent<DigTool>() || go.GetComponent<ShovelDigTool>())
                    continue;

                bool isSpecimen = false;
                if (go.TryGetComponent<FossilAssemblyPiece>(out var piece))
                {
                    if (piece.IsPlaced) continue;
                    isSpecimen = true;
                }
                else if (go.TryGetComponent<FossilAnalyzable>(out var analyzable))
                {
                    if (!analyzable.IsAvailableForAnalysis) continue;
                    isSpecimen = true;
                }
                else if (go.TryGetComponent<BreakableExcavationRock>(out var rock))
                {
                    if (rock.IsBroken) continue;
                    isSpecimen = true;
                }

                if (!isSpecimen) continue;

                if (recovery.IsHeld || recovery.IsInAnalysisCustody)
                {
                    skippedHeld++;
                    continue;
                }

                if (recovery.TryReturnHome(forceReleaseIfHeld: false))
                    recovered++;
            }

            if (recovered > 0)
                ShowActionFeedback($"Recuperati {recovered} reperti estratti (progressi e chat conservati).");
            else if (skippedHeld > 0)
                ShowActionFeedback("I reperti estratti sono già in mano o in analisi.", isWarning: true);
            else
                ShowActionFeedback("Nessun reperto estratto da recuperare: scava per trovarne di nuovi.");
        }

        private void OnRestartVisitClicked()
        {
            if (!confirmingRestart)
            {
                confirmingRestart = true;
                restartConfirmUntil = Time.unscaledTime + ConfirmTimeoutSeconds;
                MuseumUIAudio.PlayError();
                view?.SetHeaderConfirmVisual(view.restartVisitButton, view.restartVisitLabel, true, "Ricomincia", "Conferma?");
                ShowActionFeedback("Premi di nuovo per ricominciare la visita da zero.", isWarning: true, duration: ConfirmTimeoutSeconds);
                return;
            }

            confirmingRestart = false;
            Scene active = SceneManager.GetActiveScene();
            SceneManager.LoadScene(active.buildIndex >= 0 ? active.buildIndex : 0, LoadSceneMode.Single);
        }

        private void OnBackToTitleClicked()
        {
            if (!confirmingTitle)
            {
                confirmingTitle = true;
                titleConfirmUntil = Time.unscaledTime + ConfirmTimeoutSeconds;
                MuseumUIAudio.PlayError();
                view?.SetHeaderConfirmVisual(view.backToTitleButton, view.backToTitleLabel, true, "Titolo", "Conferma?");
                ShowActionFeedback("Premi di nuovo per tornare alla schermata iniziale.", isWarning: true, duration: ConfirmTimeoutSeconds);
                return;
            }

            confirmingTitle = false;
            if (Application.CanStreamedLevelBeLoaded(startMenuSceneName))
                SceneManager.LoadScene(startMenuSceneName, LoadSceneMode.Single);
            else
                ShowActionFeedback($"Scena '{startMenuSceneName}' non trovata nei Build Settings.", isWarning: true);
        }

        #endregion
    }
}
