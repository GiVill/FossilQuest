using FossilAR.Analysis;
using FossilAR.Excavation;
using FossilAR.Exhibition;
using FossilAR.Triceratops;
using FossilAR.UI.Shared;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace FossilAR.UI.Completion
{
    /// <summary>Apre il pannello finale dopo il completamento della visita e della celebrazione in corso.</summary>
    [DisallowMultipleComponent]
    public sealed class CompletionController : MonoBehaviour
    {
        private enum RevealState
        {
            Monitoring,
            WaitingForReward,
            Countdown,
            Showing,
            Shown
        }

        private const float FallbackEyeHeight = 1.45f;
        private const string RestartNormalLabel = "Ricomincia visita";
        private const string RestartConfirmLabel = "Conferma ricomincia?";
        private const string TitleNormalLabel = "Torna al titolo";
        private const string TitleConfirmLabel = "Conferma titolo?";
        private const string DefaultFooterMessage =
            "Punta un'azione con il controller e premi il grilletto per scegliere.";
        private const string CreditsFooterMessage =
            "Scorri l'elenco con il grilletto o premi Indietro per tornare alle azioni.";
        private const string OpenCreditsHoverText =
            "Visualizza i crediti essenziali degli asset e degli strumenti utilizzati.";
        private const string CloseCreditsHoverText =
            "Torna alla schermata di completamento con le azioni principali.";

        [Header("Riferimenti UI")]
        [SerializeField] private CompletionView view;
        [Tooltip("File di testo (Assets/Settings/UI/Credits.txt) letto automaticamente per la vista Crediti.")]
        [SerializeField] private TextAsset creditsFile;

        [Header("Timing anti-spoiler")]
        [Tooltip("Attesa dopo la fine del ruggito del Triceratopo (RiseUp -> Roar) prima di aprire il pannello.")]
        [SerializeField, Range(0.5f, 4f)] private float postTriceratopsDelaySeconds = 1.8f;
        [Tooltip("Attesa dopo il flash verde dell'ultima targhetta prima di aprire il pannello.")]
        [SerializeField, Range(0.3f, 3f)] private float postExhibitDelaySeconds = 1.1f;
        [Tooltip("Breve pausa aggiuntiva se il pannello di analisi IA si chiude durante il conto alla rovescia.")]
        [SerializeField, Range(0.1f, 1.5f)] private float analysisCloseGraceSeconds = 0.35f;

        [Header("Posizionamento ed entrata VR")]
        [SerializeField, Range(0.95f, 2.2f)] private float distanceMeters = 1.45f;
        [SerializeField, Range(-0.35f, 0.25f)] private float heightOffsetMeters = -0.02f;
        [SerializeField, Range(0.1f, 0.8f)] private float fadeInDuration = 0.28f;
        [SerializeField, Range(0.85f, 1f)] private float initialScaleFactor = 0.94f;

        [Header("Audio celebrativo (opzionale)")]
        [Tooltip("Se lasciato vuoto usa il profilo audio UI condiviso (Confirm + PanelOpen).")]
        [SerializeField] private AudioClip celebrationClip;
        [SerializeField, Range(0f, 1f)] private float celebrationVolume = 0.65f;
        [SerializeField] private AudioMixerGroup uiMixerGroup;

        [Header("Riferimenti scena (risolti automaticamente se vuoti)")]
        [SerializeField] private XROrigin xrOrigin;
        [SerializeField] private MuseumProgress progress;
        [SerializeField] private TriceratopsReward triceratopsReward;
        [SerializeField] private FossilAnalysisController scanner;
        [SerializeField] private string startMenuSceneName = "StartMenu";

        private RevealState state = RevealState.Monitoring;
        private float revealAt;
        private float revealStartedAt;
        private bool subscribedToProgress;
        private bool subscribedToReward;
        private bool toolsParkedByCompletion;
        private bool isLoadingScene;

        private MuseumContextualFooter footer;
        private VisitActionConfirmation visitConfirmation;
        private bool showingCredits;
        private bool creditsBuilt;
        private UIHoverHelp creditsHoverHelp;

        private AudioSource localAudioSource;

        public bool IsVisible => state == RevealState.Showing || state == RevealState.Shown;

        private void Awake()
        {
            if (!view)
                view = GetComponentInChildren<CompletionView>(true);

            if (view) footer = view.CreateFooter(DefaultFooterMessage);
            visitConfirmation = new VisitActionConfirmation(SetVisitConfirmVisual, footer);
            HideImmediate();
        }

        private void OnEnable()
        {
            if (!view)
            {
                Debug.LogWarning("CompletionController richiede una CompletionView valida.", this);
                enabled = false;
                return;
            }

            BindButtons();
            footer.Bind(view.transform);
            ResolveSceneDependencies();
            SubscribeGameplayEvents();
        }

        private void Start()
        {
            ResolveSceneDependencies();
            SubscribeGameplayEvents();
            EvaluateCompletionState();
        }

        private void OnDisable()
        {
            UnsubscribeGameplayEvents();
            footer?.Unbind();
            visitConfirmation?.Clear();
            UnbindButtons();
            RestoreParkedToolsIfNeeded();
        }

        private void Update()
        {
            float now = Time.unscaledTime;

            switch (state)
            {
                case RevealState.WaitingForReward:
                    if (!triceratopsReward || !triceratopsReward.CanPlay || triceratopsReward.HasFinished)
                        ScheduleReveal(postTriceratopsDelaySeconds);
                    break;

                case RevealState.Countdown:
                    // Rinvia l'apertura finché l'analisi occupa il pannello davanti al giocatore.
                    if (IsAnalysisPanelOpen())
                    {
                        revealAt = Mathf.Max(revealAt, now + analysisCloseGraceSeconds);
                    }
                    else if (now >= revealAt)
                    {
                        BeginReveal();
                    }
                    break;

                case RevealState.Showing:
                    UpdateRevealAnimation(now);
                    break;
            }

            if (IsVisible && !isLoadingScene)
            {
                footer?.Update(now);
                visitConfirmation.Update(now);
            }
        }

        public void RecenterInFrontOfCamera()
        {
            Transform head = ResolveHeadTransform();
            if (!head)
                return;

            Vector3 headPos = head.position;
            if (headPos.y < 0.35f)
                headPos.y = FallbackEyeHeight;

            Vector3 flatForward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 0.0001f)
            {
                flatForward = Vector3.ProjectOnPlane(head.up, Vector3.up);
            }
            flatForward = flatForward.sqrMagnitude > 0.0001f ? flatForward.normalized : Vector3.forward;

            Vector3 targetPos = headPos + flatForward * distanceMeters + Vector3.up * heightOffsetMeters;
            Quaternion targetRot = Quaternion.LookRotation(flatForward, Vector3.up);
            transform.SetPositionAndRotation(targetPos, targetRot);
        }

        private void HideImmediate()
        {
            state = RevealState.Monitoring;
            isLoadingScene = false;
            showingCredits = false;
            visitConfirmation.Clear();
            RestoreParkedToolsIfNeeded();

            if (view)
            {
                view.SetCreditsVisible(false);
                UpdateCreditsHoverText();
                view.SetActionsInteractable(true);
                view.SetRevealState(0f, initialScaleFactor, allowInteraction: false);
                view.SetPanelVisible(false);
            }
        }

        // MuseumProgress riunisce i risultati delle targhette e dell'assemblaggio.
        private void EvaluateCompletionState()
        {
            if (state != RevealState.Monitoring)
                return;

            if (!progress || !progress.IsExperienceCompleted)
                return;

            if (!triceratopsReward && progress.Triceratops)
            {
                triceratopsReward = progress.Triceratops.Reward;
                SubscribeGameplayEvents();
            }

            if (triceratopsReward && triceratopsReward.CanPlay && !triceratopsReward.HasFinished)
            {
                state = RevealState.WaitingForReward;
                return;
            }

            ScheduleReveal(postExhibitDelaySeconds);
        }

        private void ScheduleReveal(float delaySeconds)
        {
            if (state == RevealState.Showing || state == RevealState.Shown)
                return;

            state = RevealState.Countdown;
            revealAt = Time.unscaledTime + Mathf.Max(0f, delaySeconds);
        }

        private void BeginReveal()
        {
            if (!view)
                return;

            // A visita conclusa libera le clip vocali accumulate durante l'analisi.
            FossilSpeechAudioCache.Clear();

            ResolveSceneDependencies();
            state = RevealState.Showing;
            revealStartedAt = Time.unscaledTime;
            isLoadingScene = false;
            showingCredits = false;

            view.SetCreditsVisible(false);
            UpdateCreditsHoverText();
            visitConfirmation.Clear();
            view.SetActionsInteractable(true);
            footer.Reset(DefaultFooterMessage);

            if (scanner && scanner.hands != null && scanner.hands.Length > 0 && !toolsParkedByCompletion)
            {
                ToolEquipToggleSession.ParkHeldToolsForUI(scanner.hands);
                toolsParkedByCompletion = true;
            }

            RecenterInFrontOfCamera();
            view.SetPanelVisible(true);
            view.SetRevealState(0f, initialScaleFactor, allowInteraction: false);
            PlayCelebrationAudio();
        }

        private void UpdateRevealAnimation(float now)
        {
            if (!view)
                return;

            float duration = Mathf.Max(0.05f, fadeInDuration);
            float u = Mathf.Clamp01((now - revealStartedAt) / duration);
            float smooth = u * u * (3f - 2f * u);
            float scale = Mathf.Lerp(initialScaleFactor, 1f, smooth);

            if (u >= 1f)
            {
                view.SetRevealState(1f, 1f, allowInteraction: true);
                state = RevealState.Shown;
            }
            else
            {
                view.SetRevealState(smooth, scale, allowInteraction: smooth >= 0.85f);
            }
        }

        private void PlayCelebrationAudio()
        {
            if (celebrationClip && celebrationVolume > 0.001f)
            {
                if (!localAudioSource)
                {
                    localAudioSource = gameObject.AddComponent<AudioSource>();
                    localAudioSource.playOnAwake = false;
                    localAudioSource.loop = false;
                    localAudioSource.spatialBlend = 0f;
                    localAudioSource.ignoreListenerPause = true;
                    localAudioSource.priority = 64;
                }

                if (uiMixerGroup)
                    localAudioSource.outputAudioMixerGroup = uiMixerGroup;

                localAudioSource.PlayOneShot(celebrationClip, Mathf.Clamp01(celebrationVolume));
                return;
            }

            MuseumUIAudio.PlayConfirm();
            MuseumUIAudio.PlayPanelOpen();
        }

        #region Comandi del pannello

        private void OnToggleCreditsClicked()
        {
            if (isLoadingScene || !view)
                return;

            visitConfirmation.Clear();
            showingCredits = !showingCredits;
            // Costruisce le righe alla prima apertura e le riusa quando si torna ai crediti.
            if (showingCredits && !creditsBuilt && creditsFile)
            {
                view.RenderCreditsFromText(creditsFile.text);
                creditsBuilt = true;
            }
            view.SetCreditsVisible(showingCredits);
            UpdateCreditsHoverText();
            footer.Reset(showingCredits ? CreditsFooterMessage : DefaultFooterMessage);
        }

        private void UpdateCreditsHoverText()
        {
            if (!creditsHoverHelp && view && view.creditsButton)
                creditsHoverHelp = view.creditsButton.GetComponent<UIHoverHelp>();

            if (creditsHoverHelp)
                creditsHoverHelp.HelpText = showingCredits ? CloseCreditsHoverText : OpenCreditsHoverText;
        }

        private void OnRestartVisitClicked()
        {
            if (isLoadingScene || !visitConfirmation.TryConfirm(VisitAction.Restart))
                return;

            isLoadingScene = true;
            view?.SetActionsInteractable(false);
            MuseumUIAudio.PlayConfirm();
            footer.ShowFeedback("Riavvio della visita in corso…", duration: 5f);

            Scene active = SceneManager.GetActiveScene();
            SceneManager.LoadScene(active.buildIndex >= 0 ? active.buildIndex : 0, LoadSceneMode.Single);
        }

        private void OnBackToTitleClicked()
        {
            if (isLoadingScene || !visitConfirmation.TryConfirm(VisitAction.ReturnToTitle))
                return;

            if (!Application.CanStreamedLevelBeLoaded(startMenuSceneName))
            {
                MuseumUIAudio.PlayError();
                footer.ShowFeedback($"Scena '{startMenuSceneName}' non trovata nei Build Settings.", isWarning: true);
                return;
            }

            isLoadingScene = true;
            view?.SetActionsInteractable(false);
            MuseumUIAudio.PlayConfirm();
            footer.ShowFeedback("Ritorno alla schermata iniziale…", duration: 5f);
            SceneManager.LoadScene(startMenuSceneName, LoadSceneMode.Single);
        }

        private void SetVisitConfirmVisual(VisitAction action, bool confirming)
        {
            if (!view) return;
            if (action == VisitAction.Restart)
                view.SetConfirmVisual(view.restartVisitButton, view.restartVisitLabel, confirming,
                    isPrimary: true, RestartNormalLabel, RestartConfirmLabel);
            else
                view.SetConfirmVisual(view.backToTitleButton, view.backToTitleLabel, confirming,
                    isPrimary: false, TitleNormalLabel, TitleConfirmLabel);
        }

        private void BindButtons()
        {
            if (!view) return;
            if (view.creditsButton) view.creditsButton.onClick.AddListener(OnToggleCreditsClicked);
            if (view.restartVisitButton) view.restartVisitButton.onClick.AddListener(OnRestartVisitClicked);
            if (view.backToTitleButton) view.backToTitleButton.onClick.AddListener(OnBackToTitleClicked);
            UpdateCreditsHoverText();
        }

        private void UnbindButtons()
        {
            if (!view) return;
            if (view.creditsButton) view.creditsButton.onClick.RemoveListener(OnToggleCreditsClicked);
            if (view.restartVisitButton) view.restartVisitButton.onClick.RemoveListener(OnRestartVisitClicked);
            if (view.backToTitleButton) view.backToTitleButton.onClick.RemoveListener(OnBackToTitleClicked);
        }

        #endregion

        #region Collegamenti alla scena ed eventi

        private void ResolveSceneDependencies()
        {
            if (!xrOrigin)
                xrOrigin = FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            if (!progress)
                progress = FindFirstObjectByType<MuseumProgress>(FindObjectsInactive.Include);
            if (!triceratopsReward && progress && progress.Triceratops)
                triceratopsReward = progress.Triceratops.Reward;
            if (!triceratopsReward)
                triceratopsReward = FindFirstObjectByType<TriceratopsReward>(FindObjectsInactive.Include);
            if (!scanner)
                scanner = FindFirstObjectByType<FossilAnalysisController>(FindObjectsInactive.Include);

            Camera cam = ResolveCamera();
            if (cam && view && view.canvas)
                view.canvas.worldCamera = cam;
        }

        private Camera ResolveCamera()
        {
            if (xrOrigin && xrOrigin.Camera)
                return xrOrigin.Camera;
            return Camera.main;
        }

        private Transform ResolveHeadTransform()
        {
            Camera cam = ResolveCamera();
            if (cam) return cam.transform;
            return xrOrigin ? xrOrigin.transform : null;
        }

        private bool IsAnalysisPanelOpen() =>
            scanner && scanner.resultUI && scanner.resultUI.IsVisible;

        private void SubscribeGameplayEvents()
        {
            if (progress && !subscribedToProgress)
            {
                progress.Changed += HandleMuseumProgressChanged;
                subscribedToProgress = true;
            }

            if (triceratopsReward && !subscribedToReward)
            {
                triceratopsReward.RewardFinished += HandleTriceratopsRewardFinished;
                subscribedToReward = true;
            }
        }

        private void UnsubscribeGameplayEvents()
        {
            if (progress && subscribedToProgress)
                progress.Changed -= HandleMuseumProgressChanged;
            subscribedToProgress = false;

            if (triceratopsReward && subscribedToReward)
                triceratopsReward.RewardFinished -= HandleTriceratopsRewardFinished;
            subscribedToReward = false;
        }

        private void HandleMuseumProgressChanged()
        {
            EvaluateCompletionState();
        }

        private void HandleTriceratopsRewardFinished()
        {
            if (state == RevealState.WaitingForReward)
            {
                ScheduleReveal(postTriceratopsDelaySeconds);
                return;
            }

            if (state == RevealState.Monitoring && progress && progress.IsExperienceCompleted)
                ScheduleReveal(postTriceratopsDelaySeconds);
        }

        private void RestoreParkedToolsIfNeeded()
        {
            if (!toolsParkedByCompletion)
                return;

            toolsParkedByCompletion = false;
            if (!isLoadingScene)
                ToolEquipToggleSession.RestoreParkedToolsFromUI();
        }

        #endregion
    }
}
