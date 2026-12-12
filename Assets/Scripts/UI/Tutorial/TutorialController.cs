using System;
using FossilAR.Analysis;
using FossilAR.Audio;
using FossilAR.Excavation;
using FossilAR.Exhibition;
using FossilAR.Locomotion;
using FossilAR.UI.Shared;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;

namespace FossilAR.UI.Tutorial
{
    /// <summary>Avanza la guida rapida in base alle azioni del giocatore.</summary>
    [DisallowMultipleComponent]
    public sealed partial class TutorialController : MonoBehaviour
    {
        private const string TutorialHighlightSource = "museum_tutorial";

        private enum TutorialPhase
        {
            NotStarted,
            Guiding,
            CelebratingStep,
            ShowingCompletion,
            Finished
        }

        [Header("Stato")]
        [Tooltip("Salta la guida rapida (utile per test veloci in sviluppo).")]
        [SerializeField] private bool skipTutorial;
        [Tooltip("Rileva anche l'uscita dalla zona museo come completamento del passo 1.")]
        [SerializeField] private bool completeMoveOnLeavingMuseumZone = true;
        [SerializeField, Min(0.5f)] private float requiredMoveDistanceMeters = 1.8f;
        [SerializeField, Min(0.3f)] private float stepCelebrationSeconds = 1.05f;
        [SerializeField, Min(1.0f)] private float completionBannerSeconds = 3.6f;

        [Header("Ergonomia VR (Lazy Follow)")]
        [SerializeField, Range(0.9f, 2.0f)] private float distanceMeters = 1.45f;
        [SerializeField, Range(-0.65f, 0.25f)] private float verticalOffsetMeters = -0.42f;
        [SerializeField, Range(8f, 60f)] private float horizontalDeadzoneDegrees = 26f;
        [SerializeField, Range(8f, 45f)] private float pitchDeadzoneDegrees = 22f;
        [SerializeField, Min(1f)] private float followSharpness = 5.5f;

        [Header("Attenuazione durante lo scavo")]
        [Tooltip("Opacità del banner quando guardi in basso nella buca o lavori con uno strumento.")]
        [SerializeField, Range(0f, 1f)] private float digFocusDimAlpha = 0.20f;
        [Tooltip("Inclinazione sguardo verso il basso (gradi) oltre cui il banner si attenua.")]
        [SerializeField, Range(-60f, -10f)] private float lookDownDimPitchDegrees = -28f;
        [Tooltip("Inclinazione verso il basso (gradi) oltre cui il banner si attenua mentre impugni uno strumento.")]
        [SerializeField, Range(-45f, -5f)] private float toolLookDownDimPitchDegrees = -18f;

        [Header("Riferimenti UI")]
        [SerializeField] private TutorialView view;

        [Header("Riferimenti scena (risolti automaticamente se vuoti)")]
        [SerializeField] private XROrigin xrOrigin;
        [SerializeField] private FossilAnalysisController scanner;
        [SerializeField] private MuseumProgress progress;
        [SerializeField] private AmbientZone museumZone;
        [SerializeField] private ShovelTool[] shovels = Array.Empty<ShovelTool>();
        [SerializeField] private PickaxeTool[] pickaxes = Array.Empty<PickaxeTool>();
        [SerializeField] private BrushTool[] brushes = Array.Empty<BrushTool>();

        private Vector3 startPlayerPosition;
        private bool startedInsideMuseumZone;
        private int sessionStartExhibitedCount;
        private int sessionStartTriceratopsPlaced;

        private TutorialPhase phase;
        private float phaseEndsAt;
        private int completedStepCount;
        private TutorialStepId displayedStep;
        private bool showingContextPrompt;
        private bool awaitingLabelQuizAnswer;

        public static TutorialController ActiveInstance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => ActiveInstance = null;

        public bool IsFinished => phase == TutorialPhase.Finished;
        public bool IsBannerProminent => isActiveAndEnabled && !IsFinished && currentAlpha > 0.35f && !isDimmedForDigging;
        public bool IsCelebratingOrCompleting => isActiveAndEnabled &&
            (phase == TutorialPhase.CelebratingStep || phase == TutorialPhase.ShowingCompletion);
        public bool IsShowingLabelQuizPrompt => IsBannerProminent && phase == TutorialPhase.Guiding &&
            displayedStep == TutorialStepId.Exhibit && showingContextPrompt;
        public Vector3 BannerWorldPosition => transform.position;

        private void Awake()
        {
            if (!view)
                view = GetComponentInChildren<TutorialView>(true);
        }

        private void OnEnable()
        {
            if (!view)
            {
                Debug.LogWarning("TutorialController richiede una TutorialView valida.", this);
                enabled = false;
                return;
            }

            ActiveInstance = this;
            view.BindSkip(SkipTutorial);
            ResolveSceneReferences();
            SubscribeEvents();
        }

        private void Start()
        {
            // Le impostazioni possono aver già avviato la guida prima di Start.
            if (phase != TutorialPhase.NotStarted) return;

            if (skipTutorial)
            {
                phase = TutorialPhase.Finished;
                view.SetAlpha(0f, allowInteraction: false);
                gameObject.SetActive(false);
                return;
            }

            BeginTutorialSession();
        }

        private void OnDisable()
        {
            if (ActiveInstance == this)
                ActiveInstance = null;
            UnsubscribeEvents();
            ControllerButtonHighlighter.ClearSourceAllHands(TutorialHighlightSource);
        }

        public void RestartTutorial()
        {
            HintManager.ResetSessionExperience();
            skipTutorial = false;

            if (isActiveAndEnabled)
            {
                UnsubscribeEvents();
                ResolveSceneReferences();
                SubscribeEvents();
            }
            else
            {
                gameObject.SetActive(true);
            }

            if (isActiveAndEnabled)
                BeginTutorialSession();
        }

        public void SkipTutorial()
        {
            if (IsFinished) return;

            phase = TutorialPhase.Finished;
            ControllerButtonHighlighter.ClearSourceAllHands(TutorialHighlightSource);
            MuseumUIAudio.PlayPanelClose();
        }

        private void BeginTutorialSession()
        {
            phase = TutorialPhase.Guiding;
            completedStepCount = 0;
            displayedStep = TutorialStepId.Move;
            showingContextPrompt = false;
            awaitingLabelQuizAnswer = false;

            // Confronta le azioni successive con lo stato del museo al riavvio della guida.
            sessionStartExhibitedCount = progress ? progress.ExhibitedCount : 0;
            sessionStartTriceratopsPlaced = progress ? progress.TriceratopsPlaced : 0;
            startPlayerPosition = GetPlayerPosition();
            startedInsideMuseumZone = museumZone && cameraTransform && museumZone.ContainsPoint(cameraTransform.position);

            ResetBanner();
            RefreshView();
            MuseumUIAudio.PlayPanelOpen();
        }

        private void Update()
        {
            if (!view) return;

            float deltaTime = Time.unscaledDeltaTime;
            bool analysisOpen = scanner && scanner.resultUI && scanner.resultUI.IsVisible;
            // Durante l'analisi la guida è nascosta, ma continua a rilevare i passi.
            // Le conferme restano in attesa finché il pannello non viene chiuso.
            if (analysisOpen && IsCelebratingOrCompleting)
                phaseEndsAt += deltaTime;

            UpdateStepDetection();
            UpdateStepTransitions();
            UpdateContextualPrompt();
            UpdateBanner(analysisOpen, deltaTime);
        }

        private void UpdateStepDetection()
        {
            if (phase != TutorialPhase.Guiding && phase != TutorialPhase.CelebratingStep) return;

            if (completedStepCount <= (int)TutorialStepId.Move && HasMovedFromStart())
                CompleteStep(TutorialStepId.Move);

            if (completedStepCount <= (int)TutorialStepId.Excavate && scanner && scanner.HasHeldAnalyzableSpecimen)
                CompleteStep(TutorialStepId.Excavate);

            if (completedStepCount <= (int)TutorialStepId.Analyze && scanner && scanner.Dialogue?.HasIntroduction == true)
                CompleteStep(TutorialStepId.Analyze);

            // Il controllo sui contatori recupera anche i cambiamenti per cui non è arrivato un evento.
            if (completedStepCount <= (int)TutorialStepId.Exhibit)
                CheckExhibitionProgress();
        }

        private bool HasMovedFromStart()
        {
            Vector3 delta = GetPlayerPosition() - startPlayerPosition;
            delta.y = 0f;
            bool movedEnough = delta.sqrMagnitude >= requiredMoveDistanceMeters * requiredMoveDistanceMeters;
            bool leftMuseumZone = completeMoveOnLeavingMuseumZone && startedInsideMuseumZone && museumZone &&
                                  cameraTransform && !museumZone.ContainsPoint(cameraTransform.position);
            return movedEnough || leftMuseumZone;
        }

        private Vector3 GetPlayerPosition()
        {
            if (cameraTransform) return cameraTransform.position;
            if (xrOrigin) return xrOrigin.transform.position;
            return transform.position;
        }

        private void CompleteStep(TutorialStepId step)
        {
            int stepIndex = (int)step;
            if (IsFinished || phase == TutorialPhase.NotStarted || stepIndex < completedStepCount)
                return;

            // Un passo avanzato convalida anche i precedenti, quindi basta contare i passi completati.
            completedStepCount = stepIndex + 1;
            displayedStep = step;
            showingContextPrompt = false;
            MuseumUIAudio.PlayConfirm();

            if (completedStepCount == TutorialCatalog.StepCount)
            {
                phase = TutorialPhase.ShowingCompletion;
                phaseEndsAt = Time.unscaledTime + completionBannerSeconds;
            }
            else
            {
                phase = TutorialPhase.CelebratingStep;
                phaseEndsAt = Time.unscaledTime + stepCelebrationSeconds;
            }

            RefreshView();
        }

        private void UpdateStepTransitions()
        {
            if (Time.unscaledTime < phaseEndsAt) return;

            if (phase == TutorialPhase.ShowingCompletion)
            {
                SkipTutorial();
            }
            else if (phase == TutorialPhase.CelebratingStep)
            {
                phase = TutorialPhase.Guiding;
                displayedStep = (TutorialStepId)completedStepCount;
                showingContextPrompt = ShouldShowContextPrompt();
                RefreshView();
            }
        }

        private void UpdateContextualPrompt()
        {
            if (phase != TutorialPhase.Guiding) return;

            bool showPrompt = ShouldShowContextPrompt();
            if (showPrompt == showingContextPrompt) return;

            showingContextPrompt = showPrompt;
            RefreshView();
        }

        private bool ShouldShowContextPrompt() => displayedStep switch
        {
            TutorialStepId.Excavate => scanner && scanner.HasHeldDirtySpecimen,
            TutorialStepId.Exhibit => awaitingLabelQuizAnswer,
            _ => false
        };

        private void RefreshView()
        {
            if (!view) return;

            bool allDone = phase == TutorialPhase.ShowingCompletion;
            TutorialStep data = allDone
                ? TutorialCatalog.CompletedBanner
                : TutorialCatalog.GetStep(displayedStep, showingContextPrompt);

            view.RenderStep(data, completedStepCount, (int)displayedStep, allDone,
                celebratingStep: phase == TutorialPhase.CelebratingStep);
        }

        private void ResolveSceneReferences()
        {
            if (!xrOrigin)
                xrOrigin = FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            ResolveCamera();

            if (!scanner)
                scanner = FindFirstObjectByType<FossilAnalysisController>(FindObjectsInactive.Include);
            if (!progress)
                progress = FindFirstObjectByType<MuseumProgress>(FindObjectsInactive.Include);

            if (!museumZone)
            {
                var zones = FindObjectsByType<AmbientZone>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                foreach (var zone in zones)
                {
                    if (zone && zone.name.IndexOf("Museo", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        museumZone = zone;
                        break;
                    }
                }
            }

            CacheToolGrabs();
        }

        private void SubscribeEvents()
        {
            if (progress)
                progress.Changed += CheckExhibitionProgress;

            MuseumLabelQuiz.SpecimenPlaced += HandleLabelQuizSpecimenPlaced;
            MuseumLabelQuiz.LabelAnswered += HandleLabelQuizAnswered;

            if (scanner && scanner.resultUI)
                scanner.resultUI.VisibilityChanged += HandleAnalysisVisibilityChanged;
        }

        private void UnsubscribeEvents()
        {
            if (progress)
                progress.Changed -= CheckExhibitionProgress;

            MuseumLabelQuiz.SpecimenPlaced -= HandleLabelQuizSpecimenPlaced;
            MuseumLabelQuiz.LabelAnswered -= HandleLabelQuizAnswered;

            if (scanner && scanner.resultUI)
                scanner.resultUI.VisibilityChanged -= HandleAnalysisVisibilityChanged;
        }

        private void CheckExhibitionProgress()
        {
            if (progress && (progress.ExhibitedCount > sessionStartExhibitedCount ||
                             progress.TriceratopsPlaced > sessionStartTriceratopsPlaced))
                CompleteStep(TutorialStepId.Exhibit);
        }

        private void HandleLabelQuizSpecimenPlaced(Vector3 worldPosition)
        {
            if (IsFinished || phase == TutorialPhase.ShowingCompletion) return;

            awaitingLabelQuizAnswer = true;
            UpdateContextualPrompt();
        }

        private void HandleLabelQuizAnswered(Vector3 worldPosition, bool isCorrect)
        {
            if (isCorrect)
                CompleteStep(TutorialStepId.Exhibit);
        }

        private void HandleAnalysisVisibilityChanged(bool isVisible)
        {
            if (!isVisible && !IsFinished)
                SnapPoseInFrontOfCamera();
        }

        private void UpdateControllerButtonHighlights(bool active)
        {
            if (!active)
            {
                ControllerButtonHighlighter.ClearSourceAllHands(TutorialHighlightSource);
                return;
            }

            // Grip è il comando predefinito. Il passo di analisi passa ad A con un reperto pulito in mano.
            ControllerButtonMask leftMask = ControllerButtonMask.Grip;
            ControllerButtonMask rightMask = ControllerButtonMask.Grip;

            if (displayedStep == TutorialStepId.Move)
            {
                leftMask = ControllerButtonMask.Thumbstick;
                rightMask = ControllerButtonMask.None;
            }
            else if (displayedStep == TutorialStepId.Analyze && scanner && scanner.HasHeldAnalyzableSpecimen)
            {
                leftMask = ControllerButtonMask.None;
                rightMask = ControllerButtonMask.Primary;
            }

            ControllerButtonHighlighter.SetHandHighlight(XRNode.LeftHand, TutorialHighlightSource, leftMask);
            ControllerButtonHighlighter.SetHandHighlight(XRNode.RightHand, TutorialHighlightSource, rightMask);
        }
    }
}
