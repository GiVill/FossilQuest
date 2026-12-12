using System;
using FossilAR.Locomotion;
using FossilAR.UI.Analysis;
using FossilAR.UI.Excavation;
using FossilAR.UI.Tutorial;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.UI.Shared
{
    public enum HintToolKind
    {
        Other = 0,
        Shovel = 1,
        Pickaxe = 2,
        Brush = 3
    }

    public enum ContextualHintPriority
    {
        None = 0,
        ToolWristRoutine = 10,
        FossilAnalysis = 20,
        FossilCleaning = 30,
        StationGuidance = 40,
        StationAction = 50,
        StationBlocker = 60,
        ToolAlert = 70
    }

    /// <summary>
    /// Central runtime arbitrator and experience-fading tracker for all contextual VR hints:
    /// - Prevents visual overlap between ToolGuidanceHint, FossilAnalysisHintView, station cues
    ///   (display cases &amp; Triceratops pedestal), and the active TutorialController banner.
    /// - Progressively tones down routine hints after the first 2-3 uses so the second half of the
    ///   visit stays clean and immersive, while keeping blocker and snap cues crisp.
    /// - Renders unified hints for display cases and the Triceratops station.
    /// Runs at DefaultExecutionOrder(200) so all gameplay producers submit requests before resolution.
    /// </summary>
    [DisallowMultipleComponent, AddComponentMenu(""), DefaultExecutionOrder(200)]
    public sealed class HintManager : MonoBehaviour
    {
        private const float HoverOverlapAngleDegrees = 14f;
        private const float HoverOverlapWorldDistance = 0.24f;
        private const float TutorialOverlapAngleDegrees = 15f;

        private static HintManager instance;
        private static bool sceneHooked;
        private static bool analysisPanelOpen;

        // Session familiarity counters (reset on domain reload, scene load, or explicit restart)
        private static readonly int[] toolUseCounts = new int[4];
        private static int analysisOpenCount;
        private static int cleanedFossilCount;
        private static int labelQuizHintShownCount;
        private static int labelQuizSolvedCount;
        private static int specimenExhibitedCount;
        private static int triceratopsMountedCount;

        private struct StationRequest
        {
            public bool Active;
            public object Owner;
            public ContextualHintPriority Priority;
            public Vector3 WorldPosition;
            public Transform Eye;
            public string Badge;
            public string Message;
            public ContextualHintTone Tone;
            public float MaxAlpha;
            public bool SuppressWhenTutorialLabelQuiz;
            public Action OnShown;
            public IXRSelectInteractor GripReleaseInteractor;
            public float DistanceSq;
        }

        private struct FossilRequest
        {
            public bool Active;
            public FossilAnalysisHintView Presenter;
            public ContextualHintPriority Priority;
            public Transform Hand;
            public Transform Eye;
            public bool IsDirty;
            public bool Analysed;
            public float CleanProgress;
            public string LabelText;
            public float MaxAlpha;
        }

        private struct ToolWristRequest
        {
            public bool Active;
            public object Owner;
            public ContextualHintPriority Priority;
            public Vector3 WorldPosition;
            public Transform Eye;
            public string Instruction;
            public string SecondaryCue;
            public bool EmphasizeAlert;
            public float MaxAlpha;
        }

        private struct ToolHoverRequest
        {
            public bool Active;
            public object Owner;
            public Vector3 WorldPosition;
            public Transform Eye;
            public string ToolName;
            public string Summary;
            public int FamiliarityTier;
            public float MaxAlpha;
        }

        private StationRequest stationRequest;
        private FossilRequest fossilRequest;
        private ToolWristRequest toolWristRequest;
        private ToolHoverRequest toolHoverRequest;

        private FossilAnalysisHintView lastFossilPresenter;
        private WorldStationPill stationPill;

        public static bool IsAnalysisPanelOpen => analysisPanelOpen;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            analysisPanelOpen = false;
            ResetSessionExperience();
            if (!sceneHooked)
            {
                SceneManager.sceneLoaded += HandleSceneLoaded;
                sceneHooked = true;
            }
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single)
            {
                analysisPanelOpen = false;
                ResetSessionExperience();
            }
        }

        public static void ResetSessionExperience()
        {
            Array.Clear(toolUseCounts, 0, toolUseCounts.Length);
            analysisOpenCount = 0;
            cleanedFossilCount = 0;
            labelQuizHintShownCount = 0;
            labelQuizSolvedCount = 0;
            specimenExhibitedCount = 0;
            triceratopsMountedCount = 0;
        }

        public static void SetAnalysisPanelOpen(bool isOpen)
        {
            analysisPanelOpen = isOpen;
            if (isOpen && instance)
                instance.HideAllImmediateChannels();
        }

        // ─────────────────────────────────────────────────────────────────────────
        // Experience fading (0 = Novel [0-1], 1 = Familiar [2], 2 = Expert [3+])
        // ─────────────────────────────────────────────────────────────────────────

        public static int GetFamiliarityTier(int count)
        {
            if (count < 2) return 0;
            if (count == 2) return 1;
            return 2;
        }

        public static void RecordToolUse(HintToolKind kind)
        {
            int idx = (int)kind;
            if (idx >= 0 && idx < toolUseCounts.Length)
                toolUseCounts[idx]++;
        }

        public static int GetToolUseCount(HintToolKind kind)
        {
            int idx = (int)kind;
            return idx >= 0 && idx < toolUseCounts.Length ? toolUseCounts[idx] : 0;
        }

        public static int GetToolFamiliarityTier(HintToolKind kind) => GetFamiliarityTier(GetToolUseCount(kind));

        public static void RecordAnalysisOpened() => analysisOpenCount++;
        public static int AnalysisOpenCount => analysisOpenCount;

        public static void RecordFossilCleaned() => cleanedFossilCount++;
        public static int CleanedFossilCount => cleanedFossilCount;

        public static void RecordLabelQuizHintShown() => labelQuizHintShownCount++;
        public static void RecordLabelQuizSolved() => labelQuizSolvedCount++;
        public static void RecordSpecimenExhibited() => specimenExhibitedCount++;

        public static void RecordTriceratopsMounted() => triceratopsMountedCount++;

        /// <summary>
        /// Computes experience-faded display parameters for the held clean fossil (A) pill.
        /// Returns false when the brief hold duration has elapsed for familiar/expert visitors.
        /// </summary>
        public static bool EvaluateFossilAnalysisHint(
            bool analysed,
            float heldSeconds,
            string configuredAnalyse,
            string configuredReviewed,
            out string labelText,
            out float maxAlpha)
        {
            int tier = GetFamiliarityTier(analysisOpenCount);

            if (!analysed)
            {
                if (tier == 0)
                {
                    labelText = GetFossilLabel(configuredAnalyse, "Analizza reperto");
                    maxAlpha = 1f;
                    return true;
                }

                if (tier == 1)
                {
                    labelText = "Analizza";
                    maxAlpha = 0.86f;
                    return heldSeconds <= 4.0f;
                }

                labelText = "Analizza";
                maxAlpha = 0.74f;
                return heldSeconds <= 2.4f;
            }
            else
            {
                if (tier == 0)
                {
                    labelText = GetFossilLabel(configuredReviewed, "Rivedi analisi");
                    maxAlpha = 0.94f;
                    return heldSeconds <= 3.6f;
                }

                if (tier == 1)
                {
                    labelText = "Rivedi";
                    maxAlpha = 0.82f;
                    return heldSeconds <= 2.2f;
                }

                labelText = "Rivedi";
                maxAlpha = 0.72f;
                return heldSeconds <= 1.5f;
            }
        }

        public static void GetDirtyFossilHintStyle(out string labelText, out float maxAlpha)
        {
            if (cleanedFossilCount < 2)
            {
                labelText = "Usa il pennello";
                maxAlpha = 1f;
            }
            else
            {
                labelText = "Pulisci";
                maxAlpha = 0.86f;
            }
        }

        public static float GetAnalyzeButtonHighlightIntensity()
        {
            int tier = GetFamiliarityTier(analysisOpenCount);
            return tier switch
            {
                0 => 0.62f,
                1 => 0.46f,
                _ => 0.34f
            };
        }

        public static bool TryGetLabelQuizHint(out string labelText, out float durationSeconds, out float maxAlpha)
        {
            if (labelQuizSolvedCount >= 2 || labelQuizHintShownCount >= 2)
            {
                labelText = null;
                durationSeconds = 0f;
                maxAlpha = 0f;
                return false;
            }

            if (labelQuizHintShownCount == 0 && labelQuizSolvedCount == 0)
            {
                labelText = "Abbina la targhetta giusta";
                durationSeconds = 4.6f;
                maxAlpha = 1f;
                return true;
            }

            labelText = "Abbina la targhetta";
            durationSeconds = 2.6f;
            maxAlpha = 0.85f;
            return true;
        }

        public static void GetExhibitPlaceCue(out string labelText, out float maxAlpha) =>
            GetReleaseToPlaceCue(specimenExhibitedCount, out labelText, out maxAlpha);

        public static void GetLabelGrabCue(out string labelText, out float maxAlpha)
        {
            int tier = GetFamiliarityTier(labelQuizSolvedCount);
            switch (tier)
            {
                case 0:
                    labelText = "Premi Grip per afferrare";
                    maxAlpha = 1f;
                    break;
                case 1:
                    labelText = "Grip per afferrare";
                    maxAlpha = 0.86f;
                    break;
                default:
                    labelText = "Afferra";
                    maxAlpha = 0.76f;
                    break;
            }
        }

        public static void GetLabelReleaseCue(out string labelText, out float maxAlpha) =>
            GetReleaseToPlaceCue(labelQuizSolvedCount, out labelText, out maxAlpha);

        public static bool ShouldShowLabelCarryGuidance() => labelQuizSolvedCount < 2;

        public static void GetTriceratopsMountCue(out string labelText, out float maxAlpha) =>
            GetReleaseToPlaceCue(triceratopsMountedCount, out labelText, out maxAlpha);

        private static void GetReleaseToPlaceCue(int count, out string labelText, out float maxAlpha)
        {
            int tier = GetFamiliarityTier(count);
            switch (tier)
            {
                case 0:
                    labelText = "Rilascia Grip per posizionare";
                    maxAlpha = 1f;
                    break;
                case 1:
                    labelText = "Rilascia per posizionare";
                    maxAlpha = 0.88f;
                    break;
                default:
                    labelText = "Rilascia";
                    maxAlpha = 0.78f;
                    break;
            }
        }

        private static string GetFossilLabel(string configured, string fallback) =>
            string.IsNullOrWhiteSpace(configured) ? fallback : configured.Trim();

        // ─────────────────────────────────────────────────────────────────────────
        // Frame submissions (called by gameplay scripts during Update/LateUpdate)
        // ─────────────────────────────────────────────────────────────────────────

        public static void SubmitStationHint(
            object owner,
            ContextualHintPriority priority,
            Vector3 anchorWorldPosition,
            Transform eye,
            string badge,
            string message,
            ContextualHintTone tone,
            float maxAlpha = 1f,
            bool suppressWhenTutorialLabelQuiz = false,
            Action onShown = null,
            IXRSelectInteractor gripReleaseInteractor = null)
        {
            if (analysisPanelOpen || owner == null || !eye || string.IsNullOrWhiteSpace(message))
                return;

            var coord = EnsureInstance();
            float distSq = (anchorWorldPosition - eye.position).sqrMagnitude;

            if (coord.stationRequest.Active)
            {
                if (priority < coord.stationRequest.Priority)
                    return;
                if (priority == coord.stationRequest.Priority && distSq >= coord.stationRequest.DistanceSq)
                    return;
            }

            coord.stationRequest = new StationRequest
            {
                Active = true,
                Owner = owner,
                Priority = priority,
                WorldPosition = anchorWorldPosition,
                Eye = eye,
                Badge = badge,
                Message = message.Trim(),
                Tone = tone,
                MaxAlpha = Mathf.Clamp01(maxAlpha),
                SuppressWhenTutorialLabelQuiz = suppressWhenTutorialLabelQuiz,
                OnShown = onShown,
                GripReleaseInteractor = gripReleaseInteractor,
                DistanceSq = distSq
            };
        }

        public static void SubmitFossilHint(
            FossilAnalysisHintView presenter,
            ContextualHintPriority priority,
            Transform hand,
            Transform eye,
            bool isDirty,
            bool analysed,
            float cleanProgress,
            string labelText,
            float maxAlpha = 1f)
        {
            if (analysisPanelOpen || presenter == null || !hand || !eye)
                return;

            var coord = EnsureInstance();
            coord.lastFossilPresenter = presenter;
            coord.fossilRequest = new FossilRequest
            {
                Active = true,
                Presenter = presenter,
                Priority = priority,
                Hand = hand,
                Eye = eye,
                IsDirty = isDirty,
                Analysed = analysed,
                CleanProgress = cleanProgress,
                LabelText = labelText,
                MaxAlpha = Mathf.Clamp01(maxAlpha)
            };
        }

        public static void ClearFossilHint(FossilAnalysisHintView presenter)
        {
            if (instance && (presenter == null || ReferenceEquals(instance.fossilRequest.Presenter, presenter)))
                instance.fossilRequest.Active = false;

            presenter?.Hide();
        }

        public static void SubmitToolWristHint(
            object owner,
            ContextualHintPriority priority,
            Vector3 anchorWorldPosition,
            Transform eye,
            string instruction,
            string secondaryCue,
            bool emphasizeAlert,
            float maxAlpha = 1f)
        {
            if (analysisPanelOpen || owner == null || !eye)
                return;

            var coord = EnsureInstance();
            if (coord.toolWristRequest.Active && priority < coord.toolWristRequest.Priority)
                return;

            coord.toolWristRequest = new ToolWristRequest
            {
                Active = true,
                Owner = owner,
                Priority = priority,
                WorldPosition = anchorWorldPosition,
                Eye = eye,
                Instruction = instruction,
                SecondaryCue = secondaryCue,
                EmphasizeAlert = emphasizeAlert,
                MaxAlpha = Mathf.Clamp01(maxAlpha)
            };
        }

        public static void ClearToolWristHint(object owner)
        {
            if (instance && (owner == null || ReferenceEquals(instance.toolWristRequest.Owner, owner)))
                instance.toolWristRequest.Active = false;

            ToolGuidanceHint.HideWrist(owner);
        }

        public static void SubmitToolHoverHint(
            object owner,
            Vector3 anchorWorldPosition,
            Transform eye,
            string toolName,
            string summary,
            int familiarityTier,
            float maxAlpha = 1f)
        {
            if (analysisPanelOpen || owner == null || !eye)
                return;

            var coord = EnsureInstance();
            coord.toolHoverRequest = new ToolHoverRequest
            {
                Active = true,
                Owner = owner,
                WorldPosition = anchorWorldPosition,
                Eye = eye,
                ToolName = toolName,
                Summary = summary,
                FamiliarityTier = familiarityTier,
                MaxAlpha = Mathf.Clamp01(maxAlpha)
            };
        }

        public static void ClearToolHoverHint(object owner)
        {
            if (instance && (owner == null || ReferenceEquals(instance.toolHoverRequest.Owner, owner)))
                instance.toolHoverRequest.Active = false;

            ToolGuidanceHint.HideHover(owner);
        }

        // ─────────────────────────────────────────────────────────────────────────
        // Arbitration tick (order 200 — runs after all producers)
        // ─────────────────────────────────────────────────────────────────────────

        private void LateUpdate()
        {
            if (analysisPanelOpen)
            {
                HideAllImmediateChannels();
                ResetFrameRequests();
                return;
            }

            var tutorial = TutorialController.ActiveInstance;
            bool tutorialProminent = tutorial && tutorial.IsBannerProminent;
            bool tutorialCelebrating = tutorial && tutorial.IsCelebratingOrCompleting;
            bool tutorialLabelQuiz = tutorial && tutorial.IsShowingLabelQuizPrompt;
            bool tutorialBlocksRoutine = tutorialProminent || tutorialCelebrating;

            // Filter requests against active tutorial banner so hints never fight the tutorial
            bool stationAllowed = stationRequest.Active &&
                                  !(stationRequest.SuppressWhenTutorialLabelQuiz && tutorialLabelQuiz) &&
                                  !(stationRequest.Priority == ContextualHintPriority.StationGuidance && tutorialCelebrating);

            bool fossilAllowed = fossilRequest.Active && !tutorialBlocksRoutine;

            bool toolWristAllowed = toolWristRequest.Active &&
                                    (toolWristRequest.Priority == ContextualHintPriority.ToolAlert || !tutorialBlocksRoutine);

            // Pick the single highest-priority active pill (0 = none, 1 = station, 2 = fossil, 3 = toolWrist)
            int winner = 0;
            ContextualHintPriority bestPriority = ContextualHintPriority.None;

            if (toolWristAllowed && toolWristRequest.Priority > bestPriority)
            {
                bestPriority = toolWristRequest.Priority;
                winner = 3;
            }
            if (stationAllowed && stationRequest.Priority > bestPriority)
            {
                bestPriority = stationRequest.Priority;
                winner = 1;
            }
            if (fossilAllowed && fossilRequest.Priority > bestPriority)
            {
                bestPriority = fossilRequest.Priority;
                winner = 2;
            }

            bool hasActivePill = false;
            Vector3 activePillPos = Vector3.zero;

            ControllerButtonHighlighter.SetPlacementGripHint(winner == 1 ? stationRequest.GripReleaseInteractor : null);
            if (winner == 1)
            {
                var pill = EnsureStationPill();
                pill.Show(stationRequest.WorldPosition, stationRequest.Eye, stationRequest.Badge,
                    stationRequest.Message, stationRequest.Tone, stationRequest.MaxAlpha);
                stationRequest.OnShown?.Invoke();
                hasActivePill = true;
                activePillPos = pill.TargetWorldPosition;
            }
            else
            {
                stationPill?.Hide();
            }

            if (winner == 2)
            {
                if (fossilRequest.IsDirty)
                {
                    fossilRequest.Presenter.ShowCleaningRequired(
                        fossilRequest.Hand,
                        fossilRequest.Eye,
                        fossilRequest.CleanProgress,
                        fossilRequest.LabelText,
                        fossilRequest.MaxAlpha);
                }
                else
                {
                    fossilRequest.Presenter.Show(
                        fossilRequest.Hand,
                        fossilRequest.Eye,
                        fossilRequest.Analysed,
                        fossilRequest.LabelText,
                        fossilRequest.MaxAlpha);
                }
                hasActivePill = true;
                activePillPos = fossilRequest.Presenter.TargetWorldPosition;
            }
            else
            {
                if (fossilRequest.Presenter != null)
                    fossilRequest.Presenter.Hide();
                else if (lastFossilPresenter != null)
                    lastFossilPresenter.Hide();
            }

            if (winner == 3)
            {
                ToolGuidanceHint.ShowWrist(
                    toolWristRequest.Owner,
                    toolWristRequest.WorldPosition,
                    toolWristRequest.Eye,
                    toolWristRequest.Instruction,
                    toolWristRequest.SecondaryCue,
                    toolWristRequest.EmphasizeAlert,
                    toolWristRequest.MaxAlpha);
                hasActivePill = true;
                activePillPos = toolWristRequest.WorldPosition;
            }
            else
            {
                ToolGuidanceHint.HideWrist(null);
            }

            // Tool hover card arbitration: avoid overlapping the active pill or prominent tutorial banner
            if (toolHoverRequest.Active)
            {
                bool blockedByPill = hasActivePill &&
                    (HintVisuals.AngularSeparationDegrees(toolHoverRequest.Eye, toolHoverRequest.WorldPosition, activePillPos) < HoverOverlapAngleDegrees ||
                     (toolHoverRequest.WorldPosition - activePillPos).sqrMagnitude < HoverOverlapWorldDistance * HoverOverlapWorldDistance);

                bool blockedByTutorial = tutorialProminent &&
                    HintVisuals.AngularSeparationDegrees(toolHoverRequest.Eye, toolHoverRequest.WorldPosition, tutorial.BannerWorldPosition) < TutorialOverlapAngleDegrees;

                if (!blockedByPill && !blockedByTutorial)
                {
                    ToolGuidanceHint.ShowHover(
                        toolHoverRequest.Owner,
                        toolHoverRequest.WorldPosition,
                        toolHoverRequest.Eye,
                        toolHoverRequest.ToolName,
                        toolHoverRequest.Summary,
                        toolHoverRequest.FamiliarityTier,
                        toolHoverRequest.MaxAlpha);
                }
                else
                {
                    ToolGuidanceHint.HideHover(null);
                }
            }
            else
            {
                ToolGuidanceHint.HideHover(null);
            }

            ResetFrameRequests();
        }

        private void HideAllImmediateChannels()
        {
            ControllerButtonHighlighter.SetPlacementGripHint(null);
            stationPill?.Hide();
            if (fossilRequest.Presenter != null)
                fossilRequest.Presenter.Hide();
            if (lastFossilPresenter != null)
                lastFossilPresenter.Hide();
            ToolGuidanceHint.HideWrist(null);
            ToolGuidanceHint.HideHover(null);
        }

        private void ResetFrameRequests()
        {
            stationRequest.Active = false;
            stationRequest.OnShown = null;
            stationRequest.GripReleaseInteractor = null;
            fossilRequest.Active = false;
            toolWristRequest.Active = false;
            toolHoverRequest.Active = false;
        }

        private WorldStationPill EnsureStationPill()
        {
            if (!stationPill)
                stationPill = WorldStationPill.Create();
            return stationPill;
        }

        private static HintManager EnsureInstance()
        {
            if (instance)
                return instance;

            var go = new GameObject("HintManager")
            {
                layer = HintVisuals.IgnoreRaycastLayer
            };
            instance = go.AddComponent<HintManager>();
            return instance;
        }

        private void OnDisable() => ControllerButtonHighlighter.SetPlacementGripHint(null);

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;
            if (stationPill)
                Destroy(stationPill.gameObject);
            stationPill = null;
            lastFossilPresenter = null;
        }

        // ─────────────────────────────────────────────────────────────────────────
        // Unified world-space micro-pill for display cases & Triceratops station
        // ─────────────────────────────────────────────────────────────────────────

        private sealed class WorldStationPill : MonoBehaviour
        {
            private const float MinPillWidthMm = 210f;
            private const float MaxPillWidthMm = 640f;

            private RectTransform rootRect;
            private CanvasGroup canvasGroup;
            private Image borderImage;
            private Image badgeImage;
            private RectTransform badgeRect;
            private TextMeshProUGUI badgeText;
            private RectTransform labelRect;
            private TextMeshProUGUI labelText;

            private Vector3 targetPosition;
            private Quaternion targetRotation = Quaternion.identity;
            private bool hasTarget;
            private bool targetVisible;
            private float currentAlpha;
            private float targetMaxAlpha = 1f;
            private string lastBadge;
            private string lastMessage;

            public Vector3 TargetWorldPosition => targetPosition;

            public static WorldStationPill Create()
            {
                var go = HintVisuals.CreateCanvasRoot(
                    "StationContextualHint_Runtime",
                    new Vector2(360f, HintVisuals.PillHeightMm),
                    sortingOrder: 54);

                var pill = go.AddComponent<WorldStationPill>();
                pill.rootRect = go.GetComponent<RectTransform>();
                pill.canvasGroup = go.GetComponent<CanvasGroup>();

                var border = HintVisuals.CreateImage("PillBorder", go.transform, HintVisuals.PillSprite, HintVisuals.BorderSand);
                pill.borderImage = border;
                HintVisuals.Stretch(border.rectTransform, 0f);

                var fill = HintVisuals.CreateImage("PillFill", border.transform, HintVisuals.PillSprite, HintVisuals.BgFill);
                HintVisuals.Stretch(fill.rectTransform, HintVisuals.BorderThicknessMm);

                var badge = HintVisuals.CreateImage("KeyBadge", fill.transform, HintVisuals.CircleSprite, HintVisuals.AccentTerracotta);
                pill.badgeImage = badge;
                pill.badgeRect = badge.rectTransform;
                pill.badgeRect.anchorMin = new Vector2(0f, 0.5f);
                pill.badgeRect.anchorMax = new Vector2(0f, 0.5f);
                pill.badgeRect.pivot = new Vector2(0f, 0.5f);
                pill.badgeRect.anchoredPosition = new Vector2(HintVisuals.PillPadLeftMm, 0f);
                pill.badgeRect.sizeDelta = new Vector2(HintVisuals.BadgeHeightMm, HintVisuals.BadgeHeightMm);

                pill.badgeText = HintVisuals.CreateLabel(
                    "BadgeCap",
                    badge.transform,
                    HintVisuals.SingleCharBadgeFontSize,
                    FontStyles.Bold,
                    HintVisuals.BadgeInk,
                    TextAlignmentOptions.Center);
                HintVisuals.Stretch(pill.badgeText.rectTransform, 0f);

                pill.labelText = HintVisuals.CreateLabel(
                    "Message",
                    fill.transform,
                    HintVisuals.PrimaryLabelFontSize,
                    FontStyles.Bold,
                    HintVisuals.InkPrimary,
                    TextAlignmentOptions.MidlineLeft);
                pill.labelRect = pill.labelText.rectTransform;
                pill.labelRect.anchorMin = Vector2.zero;
                pill.labelRect.anchorMax = Vector2.one;
                pill.labelRect.offsetMin = new Vector2(HintVisuals.PillPadLeftMm + HintVisuals.BadgeHeightMm + HintVisuals.BadgeTextGapMm, 4f);
                pill.labelRect.offsetMax = new Vector2(-HintVisuals.PillPadRightMm, -4f);

                go.SetActive(false);
                return pill;
            }

            public void Show(
                Vector3 worldPosition,
                Transform eye,
                string badge,
                string message,
                ContextualHintTone tone,
                float maxAlpha)
            {
                if (!eye) return;

                HintVisuals.ResolveToneColors(tone, out var borderCol, out var badgeFillCol, out var badgeInkCol, out var textCol);
                borderImage.color = borderCol;
                badgeImage.color = badgeFillCol;
                badgeText.color = badgeInkCol;
                labelText.color = textCol;
                targetMaxAlpha = Mathf.Clamp(maxAlpha, 0.25f, 1f);

                string safeBadge = string.IsNullOrWhiteSpace(badge) ? string.Empty : badge.Trim();
                string safeMsg = string.IsNullOrWhiteSpace(message) ? string.Empty : message.Trim();

                if (!string.Equals(lastBadge, safeBadge, StringComparison.Ordinal) ||
                    !string.Equals(lastMessage, safeMsg, StringComparison.Ordinal))
                {
                    lastBadge = safeBadge;
                    lastMessage = safeMsg;
                    ApplyContentAndLayout(safeBadge, safeMsg);
                }

                HintVisuals.ComputeFacingPose(worldPosition, eye, HintVisuals.MinEyeDistance, out var pos, out var rot);
                bool snap = !gameObject.activeSelf || currentAlpha <= 0.01f;
                targetPosition = pos;
                targetRotation = rot;
                hasTarget = true;
                targetVisible = true;

                if (!gameObject.activeSelf)
                    gameObject.SetActive(true);
                if (snap)
                    transform.SetPositionAndRotation(pos, rot);
            }

            public void Hide() => targetVisible = false;

            private void ApplyContentAndLayout(string badge, string message)
            {
                bool hasBadge = !string.IsNullOrEmpty(badge);
                badgeImage.gameObject.SetActive(hasBadge);

                float textLeft;
                if (hasBadge)
                {
                    bool isCircle = badge.Length <= 1;
                    float badgeWidth = HintVisuals.ComputeBadgeWidthMm(badge);
                    badgeImage.sprite = isCircle ? HintVisuals.CircleSprite : HintVisuals.PillSprite;
                    badgeImage.type = isCircle ? Image.Type.Simple : Image.Type.Sliced;
                    badgeRect.sizeDelta = new Vector2(badgeWidth, HintVisuals.BadgeHeightMm);
                    badgeText.fontSize = HintVisuals.ComputeBadgeFontSize(badge);
                    badgeText.text = badge;
                    textLeft = HintVisuals.PillPadLeftMm + badgeWidth + HintVisuals.BadgeTextGapMm;
                }
                else
                {
                    textLeft = HintVisuals.PillPadRightMm;
                }

                labelRect.offsetMin = new Vector2(textLeft, 4f);
                labelRect.offsetMax = new Vector2(-HintVisuals.PillPadRightMm, -4f);
                labelText.text = message;

                // Auto-fit pill width at fixed fontSize (no autoSizing) with generous safety margin so text never clips
                Vector2 preferred = labelText.GetPreferredValues(message);
                float neededWidth = textLeft + preferred.x + HintVisuals.PillPadRightMm + HintVisuals.BorderThicknessMm * 2f + 26f;
                float width = Mathf.Clamp(Mathf.Ceil(neededWidth), MinPillWidthMm, MaxPillWidthMm);
                rootRect.sizeDelta = new Vector2(width, HintVisuals.PillHeightMm);
            }

            private void LateUpdate()
            {
                if (!canvasGroup) return;

                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float goal = targetVisible ? targetMaxAlpha : 0f;
                float step = dt / Mathf.Max(0.02f, HintVisuals.FadeDuration);
                currentAlpha = Mathf.MoveTowards(currentAlpha, goal, step);
                canvasGroup.alpha = currentAlpha;

                float normalized = targetMaxAlpha > 0.01f ? Mathf.Clamp01(currentAlpha / targetMaxAlpha) : 0f;
                float eased = normalized * normalized * (3f - 2f * normalized);
                transform.localScale = Vector3.one * (HintVisuals.BaseScale * Mathf.Lerp(HintVisuals.ScaleFrom, 1f, eased));

                if (hasTarget && currentAlpha > 0.001f)
                {
                    float t = 1f - Mathf.Exp(-HintVisuals.FollowSharpness * dt);
                    transform.SetPositionAndRotation(
                        Vector3.Lerp(transform.position, targetPosition, t),
                        Quaternion.Slerp(transform.rotation, targetRotation, t));
                }

                if (!targetVisible && currentAlpha <= 0.001f)
                    gameObject.SetActive(false);
            }
        }
    }
}
