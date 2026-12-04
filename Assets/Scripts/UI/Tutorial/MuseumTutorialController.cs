using System;
using System.Collections.Generic;
using FossilAR.Audio;
using FossilAR.Excavation;
using FossilAR.Exhibition;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace FossilAR.UI.Tutorial
{
    /// <summary>
    /// Lightweight, non-blocking 4-step "learn by doing" VR tutorial controller.
    /// Shows one concise step at a time with comfortable lazy-follow positioning,
    /// automatically hides while the AI Analysis panel is open, and listens to existing gameplay events.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MuseumTutorialController : MonoBehaviour
    {
        private const float FadeSharpness = 12f;
        private const float MinCameraDistance = 0.75f;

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
        [SerializeField, Range(-0.55f, 0.35f)] private float verticalOffsetMeters = -0.34f;
        [SerializeField, Range(8f, 60f)] private float horizontalDeadzoneDegrees = 26f;
        [SerializeField, Range(8f, 45f)] private float pitchDeadzoneDegrees = 22f;
        [SerializeField, Min(1f)] private float followSharpness = 5.5f;

        [Header("Riferimenti UI")]
        [SerializeField] private MuseumTutorialView view;

        [Header("Riferimenti scena (risolti automaticamente se vuoti)")]
        [SerializeField] private XROrigin xrOrigin;
        [SerializeField] private FossilModelScanner scanner;
        [SerializeField] private MuseumProgress progress;
        [SerializeField] private StratifiedDigSite stratifiedDigSite;
        [SerializeField] private AmbientZone museumZone;
        [SerializeField] private ShovelDigTool[] shovels = Array.Empty<ShovelDigTool>();
        [SerializeField] private DigTool[] pickaxes = Array.Empty<DigTool>();

        private readonly bool[] completed = new bool[MuseumTutorialCatalog.StepCount];
        private readonly List<ShovelDigTool> subscribedShovels = new();
        private readonly List<DigTool> subscribedPickaxes = new();

        private Transform cameraTransform;
        private Vector3 startPlayerPosition;
        private bool hasStartPlayerPosition;
        private bool startedInsideMuseumZone;

        private int displayedStepIndex;
        private bool celebratingStep;
        private float celebrationEndsAt;
        private bool allCompleted;
        private float completionHideAt;
        private bool dismissed;
        private bool tutorialFinished;

        private Vector3 targetForward = Vector3.forward;
        private Vector3 targetPosition;
        private Quaternion targetRotation = Quaternion.identity;
        private bool hasAnchorPose;
        private float currentAlpha;

        public bool IsFinished => tutorialFinished || dismissed;

        public void WireReferences(
            MuseumTutorialView tutorialView,
            XROrigin origin,
            FossilModelScanner modelScanner,
            MuseumProgress museumProgress,
            StratifiedDigSite digSite,
            AmbientZone startingMuseumZone,
            ShovelDigTool[] sceneShovels,
            DigTool[] scenePickaxes)
        {
            view = tutorialView;
            xrOrigin = origin;
            scanner = modelScanner;
            progress = museumProgress;
            stratifiedDigSite = digSite;
            museumZone = startingMuseumZone;
            shovels = sceneShovels ?? Array.Empty<ShovelDigTool>();
            pickaxes = scenePickaxes ?? Array.Empty<DigTool>();
        }

        private void Awake()
        {
            if (!view)
                view = GetComponentInChildren<MuseumTutorialView>(true);
        }

        private void OnEnable()
        {
            if (!view)
            {
                Debug.LogWarning("MuseumTutorialController richiede una MuseumTutorialView valida.", this);
                enabled = false;
                return;
            }

            view.BindSkip(SkipTutorial);
            ResolveSceneReferences();
            SubscribeEvents();
        }

        private void Start()
        {
            if (skipTutorial)
            {
                dismissed = true;
                tutorialFinished = true;
                currentAlpha = 0f;
                view.SetAlpha(0f, allowInteraction: false);
                gameObject.SetActive(false);
                return;
            }

            BeginTutorialSession(playOpenAudio: true);
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
        }

        public void RestartTutorial()
        {
            skipTutorial = false;
            gameObject.SetActive(true);
            ResolveSceneReferences();
            UnsubscribeEvents();
            SubscribeEvents();
            BeginTutorialSession(playOpenAudio: true);
        }

        public void SkipTutorial()
        {
            if (dismissed || tutorialFinished) return;
            dismissed = true;
            tutorialFinished = true;
            MuseumUIAudio.PlayPanelClose();
        }

        [ContextMenu("Test/Completa passo corrente")]
        private void DebugCompleteCurrentStep()
        {
            if (!Application.isPlaying || IsFinished) return;
            int next = MuseumTutorialCatalog.FindFirstIncomplete(completed);
            if (next >= 0)
                CompleteStep((TutorialStepId)next);
        }

        [ContextMenu("Test/Riavvia tutorial")]
        private void DebugRestartTutorial()
        {
            if (!Application.isPlaying) return;
            RestartTutorial();
        }

        private void BeginTutorialSession(bool playOpenAudio)
        {
            Array.Clear(completed, 0, completed.Length);
            displayedStepIndex = 0;
            celebratingStep = false;
            allCompleted = false;
            dismissed = false;
            tutorialFinished = false;
            hasAnchorPose = false;
            currentAlpha = 0f;

            CaptureStartingPosition();
            SnapPoseInFrontOfCamera();
            RefreshView();
            view.SetAlpha(0f, allowInteraction: false);

            if (playOpenAudio)
                MuseumUIAudio.PlayPanelOpen();
        }

        private void Update()
        {
            if (!view) return;

            bool analysisOpen = scanner && scanner.resultUI && scanner.resultUI.IsVisible;
            if (analysisOpen)
            {
                if (celebratingStep) celebrationEndsAt += Time.unscaledDeltaTime;
                if (allCompleted) completionHideAt += Time.unscaledDeltaTime;
            }

            UpdateStepDetection();
            UpdateStepTransitions();

            bool shouldBeVisible = !dismissed && !tutorialFinished && !analysisOpen;

            if (shouldBeVisible)
                UpdateLazyFollow(Time.unscaledDeltaTime);

            float targetAlpha = shouldBeVisible ? 1f : 0f;
            float blend = 1f - Mathf.Exp(-FadeSharpness * Time.unscaledDeltaTime);
            currentAlpha = Mathf.MoveTowards(Mathf.Lerp(currentAlpha, targetAlpha, blend), targetAlpha, Time.unscaledDeltaTime * 0.5f);
            view.SetAlpha(currentAlpha, allowInteraction: shouldBeVisible && !allCompleted);

            if ((dismissed || tutorialFinished) && currentAlpha <= 0.005f)
            {
                view.SetAlpha(0f, allowInteraction: false);
                gameObject.SetActive(false);
            }
        }

        private void UpdateStepDetection()
        {
            if (allCompleted || dismissed) return;

            // Step 1: Move in the museum or cross out of the museum zone into the excavation cave
            if (!completed[(int)TutorialStepId.Move] && hasStartPlayerPosition)
            {
                Vector3 currentPos = GetPlayerHorizontalOrigin();
                Vector3 delta = currentPos - startPlayerPosition;
                delta.y = 0f;

                bool movedEnough = delta.sqrMagnitude >= requiredMoveDistanceMeters * requiredMoveDistanceMeters;
                bool leftMuseumZone = completeMoveOnLeavingMuseumZone && startedInsideMuseumZone && museumZone &&
                                      cameraTransform && !museumZone.ContainsPoint(cameraTransform.position);

                if (movedEnough || leftMuseumZone)
                    CompleteStep(TutorialStepId.Move);
            }

            // Step 3: First AI fossil analysis introduction completed
            if (!completed[(int)TutorialStepId.Analyze] && scanner && scanner.Dialogue?.HasIntroduction == true)
            {
                CompleteStep(TutorialStepId.Analyze);
            }

            // Step 4 safety net: in case progress changed before subscription
            if (!completed[(int)TutorialStepId.Exhibit] && HasAnyExhibitionProgress())
            {
                CompleteStep(TutorialStepId.Exhibit);
            }
        }

        private void UpdateStepTransitions()
        {
            if (dismissed || tutorialFinished) return;

            if (allCompleted)
            {
                if (Time.unscaledTime >= completionHideAt)
                {
                    tutorialFinished = true;
                    MuseumUIAudio.PlayPanelClose();
                }
                return;
            }

            if (celebratingStep && Time.unscaledTime >= celebrationEndsAt)
            {
                celebratingStep = false;
                AdvanceOrFinish();
            }
        }

        private void CompleteStep(TutorialStepId stepId)
        {
            if (allCompleted || dismissed) return;

            int index = (int)stepId;
            if (index < 0 || index >= completed.Length || completed[index])
                return;

            // Order-free progression: completing a later step implicitly satisfies earlier prerequisite steps
            // so experienced players never get stuck on "Walk 2 meters" after already digging or analyzing.
            for (int i = 0; i <= index; i++)
                completed[i] = true;

            MuseumUIAudio.PlayConfirm();

            int nextIncomplete = MuseumTutorialCatalog.FindFirstIncomplete(completed);
            if (nextIncomplete < 0)
            {
                allCompleted = true;
                celebratingStep = false;
                completionHideAt = Time.unscaledTime + completionBannerSeconds;
                RefreshView();
                return;
            }

            // Show a brief positive green feedback flash on the step that was displayed, then advance.
            displayedStepIndex = index;
            celebratingStep = true;
            celebrationEndsAt = Time.unscaledTime + stepCelebrationSeconds;
            RefreshView();
        }

        private void AdvanceOrFinish()
        {
            int nextIncomplete = MuseumTutorialCatalog.FindFirstIncomplete(completed);
            if (nextIncomplete < 0)
            {
                allCompleted = true;
                completionHideAt = Time.unscaledTime + completionBannerSeconds;
            }
            else
            {
                displayedStepIndex = nextIncomplete;
            }

            RefreshView();
        }

        private void RefreshView()
        {
            if (!view) return;

            if (allCompleted)
            {
                view.RenderStep(MuseumTutorialCatalog.CompletedBanner, completed, MuseumTutorialCatalog.StepCount - 1,
                    allDone: true, celebratingStep: true);
                return;
            }

            var data = MuseumTutorialCatalog.GetStep(displayedStepIndex);
            view.RenderStep(data, completed, displayedStepIndex, allDone: false, celebratingStep: celebratingStep);
        }

        private void UpdateLazyFollow(float deltaTime)
        {
            if (!cameraTransform)
            {
                ResolveCamera();
                if (!cameraTransform) return;
            }

            Vector3 camPos = cameraTransform.position;
            Vector3 flatCamForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up);
            if (flatCamForward.sqrMagnitude < 0.0001f)
                flatCamForward = targetForward;
            else
                flatCamForward.Normalize();

            if (!hasAnchorPose)
            {
                SnapPoseInFrontOfCamera();
                return;
            }

            float yawDiff = Vector3.Angle(targetForward, flatCamForward);
            if (yawDiff > horizontalDeadzoneDegrees)
                targetForward = Vector3.Slerp(targetForward, flatCamForward, 1f - Mathf.Exp(-followSharpness * deltaTime)).normalized;

            float camPitch = Mathf.Asin(Mathf.Clamp(cameraTransform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            float desiredY = camPos.y + verticalOffsetMeters;
            if (Mathf.Abs(camPitch) > pitchDeadzoneDegrees)
                desiredY = camPos.y + Mathf.Clamp(cameraTransform.forward.y * distanceMeters * 0.45f, -0.45f, 0.25f) + verticalOffsetMeters * 0.65f;

            float safeDistance = Mathf.Max(MinCameraDistance, distanceMeters);
            targetPosition = new Vector3(
                camPos.x + targetForward.x * safeDistance,
                desiredY,
                camPos.z + targetForward.z * safeDistance);

            Vector3 lookDirection = targetPosition - camPos;
            if (lookDirection.sqrMagnitude > 0.0001f)
                targetRotation = Quaternion.LookRotation(lookDirection.normalized, Vector3.up);

            float t = 1f - Mathf.Exp(-followSharpness * deltaTime);
            transform.position = Vector3.Lerp(transform.position, targetPosition, t);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, t);
        }

        private void SnapPoseInFrontOfCamera()
        {
            if (!cameraTransform)
                ResolveCamera();
            if (!cameraTransform) return;

            Vector3 flatForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up);
            targetForward = flatForward.sqrMagnitude > 0.0001f ? flatForward.normalized : Vector3.forward;

            Vector3 camPos = cameraTransform.position;
            float safeDistance = Mathf.Max(MinCameraDistance, distanceMeters);
            targetPosition = new Vector3(
                camPos.x + targetForward.x * safeDistance,
                camPos.y + verticalOffsetMeters,
                camPos.z + targetForward.z * safeDistance);

            Vector3 lookDir = targetPosition - camPos;
            targetRotation = lookDir.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(lookDir.normalized, Vector3.up)
                : Quaternion.LookRotation(targetForward, Vector3.up);

            transform.SetPositionAndRotation(targetPosition, targetRotation);
            hasAnchorPose = true;
        }

        private void ResolveSceneReferences()
        {
            if (!xrOrigin)
                xrOrigin = FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            ResolveCamera();

            if (!scanner)
                scanner = FindFirstObjectByType<FossilModelScanner>(FindObjectsInactive.Include);
            if (!progress)
                progress = FindFirstObjectByType<MuseumProgress>(FindObjectsInactive.Include);
            if (!stratifiedDigSite)
                stratifiedDigSite = FindFirstObjectByType<StratifiedDigSite>(FindObjectsInactive.Include);

            if (!museumZone)
            {
                var zones = FindObjectsByType<AmbientZone>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < zones.Length; i++)
                {
                    if (zones[i] && zones[i].name.IndexOf("Museo", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        museumZone = zones[i];
                        break;
                    }
                }
            }

            if (shovels == null || shovels.Length == 0)
                shovels = FindObjectsByType<ShovelDigTool>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (pickaxes == null || pickaxes.Length == 0)
                pickaxes = FindObjectsByType<DigTool>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        }

        private void ResolveCamera()
        {
            if (xrOrigin && xrOrigin.Camera)
            {
                cameraTransform = xrOrigin.Camera.transform;
                if (view && view.canvas)
                    view.canvas.worldCamera = xrOrigin.Camera;
                return;
            }

            if (Camera.main)
            {
                cameraTransform = Camera.main.transform;
                if (view && view.canvas)
                    view.canvas.worldCamera = Camera.main;
            }
        }

        private void CaptureStartingPosition()
        {
            startPlayerPosition = GetPlayerHorizontalOrigin();
            hasStartPlayerPosition = true;
            startedInsideMuseumZone = museumZone && cameraTransform && museumZone.ContainsPoint(cameraTransform.position);
        }

        private Vector3 GetPlayerHorizontalOrigin()
        {
            if (cameraTransform) return cameraTransform.position;
            if (xrOrigin) return xrOrigin.transform.position;
            return transform.position;
        }

        private void SubscribeEvents()
        {
            subscribedShovels.Clear();
            if (shovels != null)
            {
                for (int i = 0; i < shovels.Length; i++)
                {
                    var shovel = shovels[i];
                    if (!shovel || subscribedShovels.Contains(shovel)) continue;
                    shovel.Scooped += HandleShovelScooped;
                    subscribedShovels.Add(shovel);
                }
            }

            subscribedPickaxes.Clear();
            if (pickaxes != null)
            {
                for (int i = 0; i < pickaxes.Length; i++)
                {
                    var pickaxe = pickaxes[i];
                    if (!pickaxe || subscribedPickaxes.Contains(pickaxe)) continue;
                    pickaxe.Struck += HandlePickaxeStruck;
                    subscribedPickaxes.Add(pickaxe);
                }
            }

            if (progress)
                progress.Changed += HandleMuseumProgressChanged;

            MuseumLabelQuiz.SpecimenPlaced += HandleLabelQuizSpecimenPlaced;

            if (scanner && scanner.resultUI)
                scanner.resultUI.VisibilityChanged += HandleAnalysisVisibilityChanged;
        }

        private void UnsubscribeEvents()
        {
            for (int i = 0; i < subscribedShovels.Count; i++)
            {
                if (subscribedShovels[i])
                    subscribedShovels[i].Scooped -= HandleShovelScooped;
            }
            subscribedShovels.Clear();

            for (int i = 0; i < subscribedPickaxes.Count; i++)
            {
                if (subscribedPickaxes[i])
                    subscribedPickaxes[i].Struck -= HandlePickaxeStruck;
            }
            subscribedPickaxes.Clear();

            if (progress)
                progress.Changed -= HandleMuseumProgressChanged;

            MuseumLabelQuiz.SpecimenPlaced -= HandleLabelQuizSpecimenPlaced;

            if (scanner && scanner.resultUI)
                scanner.resultUI.VisibilityChanged -= HandleAnalysisVisibilityChanged;
        }

        private void HandleShovelScooped(Vector3 point, int layerIndex)
        {
            CompleteStep(TutorialStepId.Excavate);
        }

        private void HandlePickaxeStruck(Vector3 point, RockStrikeOutcome outcome)
        {
            if (outcome != RockStrikeOutcome.None)
                CompleteStep(TutorialStepId.Excavate);
        }

        private void HandleMuseumProgressChanged()
        {
            if (HasAnyExhibitionProgress())
                CompleteStep(TutorialStepId.Exhibit);
        }

        private void HandleLabelQuizSpecimenPlaced(Vector3 worldPosition)
        {
            CompleteStep(TutorialStepId.Exhibit);
        }

        private void HandleAnalysisVisibilityChanged(bool isVisible)
        {
            if (!isVisible && !dismissed && !tutorialFinished)
                SnapPoseInFrontOfCamera();
        }

        private bool HasAnyExhibitionProgress()
        {
            if (!progress) return false;
            int placedTriceratops = Mathf.Max(0, progress.TriceratopsTotal - progress.TriceratopsMissing);
            return progress.ExhibitedCount > 0 || placedTriceratops > 0;
        }
    }
}
