using System.Collections.Generic;
using FossilAR.Locomotion;
using FossilAR.UI.Shared;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Attaches contextual VR guidance to an excavation tool (Shovel, Pickaxe, Brush):
    /// - On hover (ray or near): lights up the physical Grip button on that Touch Plus controller
    ///   and displays a warm hover card above the tool.
    /// - On equip: shows a compact auto-fading wrist hint with usage + drop cue, plus an alert cue
    ///   when the shovel blade is full and needs tilting to dump.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(XRGrabInteractable))]
    public sealed class ToolGuidanceProfile : MonoBehaviour, IXRSelectFilter, IXRHoverFilter
    {
        private const string DropCue = "Grip (1 clic) per lasciare";
        private const string CompactDropCue = "Grip per lasciare";
        private const float FullBladeReminderDuration = 2.4f;
        private const float LoadedIntroDuration = 3.6f;

        [Header("Identità e testi")]
        [SerializeField] private string toolName = "Strumento";
        [SerializeField] private string toolSummary = "Strumento di scavo archeologico";
        [SerializeField] private string useInstruction = "Usa lo strumento nell'area di scavo";
        [SerializeField] private string fullBladeInstruction = "Inclina la pala per scaricare";

        [Header("Indicazioni a schermo")]
        [SerializeField, Range(0.10f, 0.60f)] private float hoverHeightOffset = 0.28f;
        [SerializeField, Range(2.0f, 10.0f)] private float initialHintDuration = 5.5f;

        private XRGrabInteractable grab;
        private ShovelTool shovel;
        private PickaxeTool pickaxe;
        private BrushTool brush;

        private readonly List<IXRHoverInteractor> activeHoverers = new();
        private readonly HashSet<ControllerButtonHighlighter> highlightedControllers = new();

        private XRBaseInputInteractor holdingHand;
        private Transform eyeTransform;
        private string hoverHighlightSource;
        private HintToolKind toolKind;

        private float wristHintHideAt;
        private string currentWristInstruction;
        private string currentWristSecondary;
        private bool currentWristAlert;
        private float currentWristMaxAlpha = 1f;
        private bool hasCompletedFirstAction;
        private bool hasShownLoadedHint;
        private bool countedUseThisEquip;

        bool IXRSelectFilter.canProcess => isActiveAndEnabled;
        bool IXRHoverFilter.canProcess => isActiveAndEnabled;

        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        {
            if (interactable != null && interactable.isSelected)
                return interactable.interactorsSelecting.Contains(interactor);
            return true;
        }

        public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable interactable)
        {
            if (interactable is IXRSelectInteractable selectable && selectable.isSelected)
                return interactor is IXRSelectInteractor selector && selectable.interactorsSelecting.Contains(selector);
            return true;
        }

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            shovel = GetComponent<ShovelTool>();
            pickaxe = GetComponent<PickaxeTool>();
            brush = GetComponent<BrushTool>();
            toolKind = shovel ? HintToolKind.Shovel
                : pickaxe ? HintToolKind.Pickaxe
                : brush ? HintToolKind.Brush
                : HintToolKind.Other;
            hoverHighlightSource = $"tool_hover_{GetInstanceID()}";
        }

        private void OnEnable()
        {
            if (!grab)
                grab = GetComponent<XRGrabInteractable>();

            grab.selectFilters.Remove(this);
            grab.selectFilters.Add(this);
            grab.hoverFilters.Remove(this);
            grab.hoverFilters.Add(this);

            grab.hoverEntered.AddListener(OnHoverEntered);
            grab.hoverExited.AddListener(OnHoverExited);
            grab.selectEntered.AddListener(OnSelectEntered);
            grab.selectExited.AddListener(OnSelectExited);

            if (shovel)
            {
                shovel.Scooped += OnShovelScooped;
                shovel.Dumped += OnShovelDumped;
                shovel.FullBladeBlocked += OnShovelFullBladeBlocked;
            }
            if (pickaxe)
                pickaxe.Struck += OnPickaxeStruck;
            if (brush)
                brush.Brushed += OnBrushUsed;
        }

        private void OnDisable()
        {
            if (grab)
            {
                grab.selectFilters.Remove(this);
                grab.hoverFilters.Remove(this);
                grab.hoverEntered.RemoveListener(OnHoverEntered);
                grab.hoverExited.RemoveListener(OnHoverExited);
                grab.selectEntered.RemoveListener(OnSelectEntered);
                grab.selectExited.RemoveListener(OnSelectExited);
            }

            if (shovel)
            {
                shovel.Scooped -= OnShovelScooped;
                shovel.Dumped -= OnShovelDumped;
                shovel.FullBladeBlocked -= OnShovelFullBladeBlocked;
            }
            if (pickaxe)
                pickaxe.Struck -= OnPickaxeStruck;
            if (brush)
                brush.Brushed -= OnBrushUsed;

            ClearAllHoverHighlights();
            activeHoverers.Clear();
            holdingHand = null;
            HintManager.ClearToolHoverHint(this);
            HintManager.ClearToolWristHint(this);
        }

        private void OnHoverEntered(HoverEnterEventArgs args)
        {
            var interactor = args.interactorObject;
            if (interactor == null || grab.isSelected)
                return;

            if (!activeHoverers.Contains(interactor))
                activeHoverers.Add(interactor);

            var highlighter = ControllerButtonHighlighter.ResolveForInteractor(interactor);
            if (highlighter)
            {
                highlighter.SetHighlight(hoverHighlightSource, ControllerButtonMask.Grip);
                highlightedControllers.Add(highlighter);
            }
        }

        private void OnHoverExited(HoverExitEventArgs args)
        {
            var interactor = args.interactorObject;
            if (interactor != null)
            {
                activeHoverers.Remove(interactor);
                var highlighter = ControllerButtonHighlighter.ResolveForInteractor(interactor);
                if (highlighter)
                {
                    highlighter.SetHighlight(hoverHighlightSource, ControllerButtonMask.None);
                    highlightedControllers.Remove(highlighter);
                }
            }

            if (activeHoverers.Count == 0)
                HintManager.ClearToolHoverHint(this);
        }

        private void OnSelectEntered(SelectEnterEventArgs args)
        {
            ClearAllHoverHighlights();
            activeHoverers.Clear();
            HintManager.ClearToolHoverHint(this);

            if (args.interactorObject is XRBaseInputInteractor inputHand)
            {
                holdingHand = inputHand;
                countedUseThisEquip = false;
                ResolveEye(inputHand.transform);

                int tier = HintManager.GetToolFamiliarityTier(toolKind);
                if (tier == 0 && !hasCompletedFirstAction)
                {
                    ShowWristCue(useInstruction, DropCue, initialHintDuration, alert: false, maxAlpha: 1f);
                }
                else if (tier <= 1)
                {
                    ShowWristCue(toolName, CompactDropCue, tier == 0 ? 2.2f : 1.7f, alert: false, maxAlpha: tier == 0 ? 0.94f : 0.82f);
                }
                else
                {
                    // Expert familiarity (3+ uses): keep routine equip clean and silent; alerts still trigger if needed.
                    wristHintHideAt = 0f;
                    HintManager.ClearToolWristHint(this);
                }
            }
        }

        private void OnSelectExited(SelectExitEventArgs args)
        {
            if (ReferenceEquals(args.interactorObject, holdingHand))
            {
                holdingHand = null;
                countedUseThisEquip = false;
                wristHintHideAt = 0f;
                HintManager.ClearToolWristHint(this);
            }
        }

        private void OnShovelScooped(Vector3 point, int layerIndex)
        {
            hasCompletedFirstAction = true;
            if (!holdingHand) return;

            if (!hasShownLoadedHint && !string.IsNullOrWhiteSpace(fullBladeInstruction))
            {
                hasShownLoadedHint = true;
                ShowWristCue(fullBladeInstruction, DropCue, LoadedIntroDuration, alert: true, maxAlpha: 1f);
            }
            else
            {
                wristHintHideAt = 0f;
                HintManager.ClearToolWristHint(this);
            }
        }

        private void OnShovelDumped(Vector3 point, int layerIndex)
        {
            HintManager.RecordToolUse(HintToolKind.Shovel);
            if (currentWristAlert)
            {
                wristHintHideAt = 0f;
                HintManager.ClearToolWristHint(this);
            }
        }

        private void OnShovelFullBladeBlocked()
        {
            if (!holdingHand || string.IsNullOrWhiteSpace(fullBladeInstruction))
                return;

            int tier = HintManager.GetToolFamiliarityTier(HintToolKind.Shovel);
            float duration = tier >= 2 ? 1.8f : FullBladeReminderDuration;
            string secondary = tier >= 2 ? string.Empty : "Svuota prima di scavare";
            ShowWristCue(fullBladeInstruction, secondary, duration, alert: true, maxAlpha: tier >= 2 ? 0.90f : 1f);
        }

        private void OnPickaxeStruck(Vector3 point, RockStrikeOutcome outcome)
        {
            if (outcome == RockStrikeOutcome.None)
                return;

            hasCompletedFirstAction = true;
            if (!countedUseThisEquip || outcome == RockStrikeOutcome.Broken)
            {
                countedUseThisEquip = true;
                HintManager.RecordToolUse(HintToolKind.Pickaxe);
            }
            wristHintHideAt = 0f;
            HintManager.ClearToolWristHint(this);
        }

        private void OnBrushUsed(Vector3 point, BrushHitOutcome outcome)
        {
            if (outcome == BrushHitOutcome.None)
                return;

            hasCompletedFirstAction = true;
            if (!countedUseThisEquip)
            {
                countedUseThisEquip = true;
                HintManager.RecordToolUse(HintToolKind.Brush);
            }
            wristHintHideAt = 0f;
            HintManager.ClearToolWristHint(this);
        }

        private void ShowWristCue(string instruction, string secondary, float duration, bool alert, float maxAlpha = 1f)
        {
            currentWristInstruction = instruction;
            currentWristSecondary = secondary;
            currentWristAlert = alert;
            currentWristMaxAlpha = Mathf.Clamp(maxAlpha, 0.25f, 1f);
            wristHintHideAt = Time.unscaledTime + duration;
        }

        private void LateUpdate()
        {
            if (grab && !grab.isSelected && activeHoverers.Count > 0)
            {
                var eye = ResolveEye(activeHoverers[0] is Component c ? c.transform : null);
                if (eye)
                {
                    int tier = HintManager.GetToolFamiliarityTier(toolKind);
                    float hoverAlpha = tier == 0 ? 1f : (tier == 1 ? 0.88f : 0.78f);
                    Vector3 anchor = GetHoverAnchorPosition();
                    HintManager.SubmitToolHoverHint(this, anchor, eye, toolName, toolSummary, tier, hoverAlpha);
                }
            }

            if (holdingHand && grab && grab.isSelected && Time.unscaledTime < wristHintHideAt)
            {
                var eye = ResolveEye(holdingHand.transform);
                if (eye)
                {
                    bool isLeft = IsLeftInteractor(holdingHand);
                    Vector3 sideOffset = eye.right * (isLeft ? 0.24f : -0.24f);
                    Vector3 anchor = holdingHand.transform.position + Vector3.up * 0.22f + sideOffset;
                    var priority = currentWristAlert ? ContextualHintPriority.ToolAlert : ContextualHintPriority.ToolWristRoutine;
                    HintManager.SubmitToolWristHint(
                        this,
                        priority,
                        anchor,
                        eye,
                        currentWristInstruction,
                        currentWristSecondary,
                        currentWristAlert,
                        currentWristMaxAlpha);
                }
            }
            else if (wristHintHideAt > 0f && Time.unscaledTime >= wristHintHideAt)
            {
                wristHintHideAt = 0f;
                HintManager.ClearToolWristHint(this);
            }
        }

        private Vector3 GetHoverAnchorPosition()
        {
            bool hasBounds = false;
            Bounds combined = default;

            foreach (var col in grab.colliders)
            {
                if (!col || !col.enabled) continue;
                if (!hasBounds) { combined = col.bounds; hasBounds = true; }
                else combined.Encapsulate(col.bounds);
            }

            if (hasBounds)
                return new Vector3(combined.center.x, combined.max.y + hoverHeightOffset, combined.center.z);

            return transform.position + Vector3.up * hoverHeightOffset;
        }

        private Transform ResolveEye(Transform hintSource)
        {
            if (eyeTransform && eyeTransform.gameObject.activeInHierarchy)
                return eyeTransform;

            if (hintSource)
            {
                var origin = hintSource.GetComponentInParent<XROrigin>();
                if (origin && origin.Camera)
                {
                    eyeTransform = origin.Camera.transform;
                    return eyeTransform;
                }
            }

            if (Camera.main)
                eyeTransform = Camera.main.transform;

            return eyeTransform;
        }

        private static bool IsLeftInteractor(XRBaseInputInteractor hand)
        {
            if (hand.handedness == InteractorHandedness.Left) return true;
            if (hand.handedness == InteractorHandedness.Right) return false;

            for (var t = hand.transform; t != null; t = t.parent)
                if (t.name.IndexOf("Left", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }

        private void ClearAllHoverHighlights()
        {
            foreach (var h in highlightedControllers)
                if (h)
                    h.SetHighlight(hoverHighlightSource, ControllerButtonMask.None);
            highlightedControllers.Clear();
        }
    }
}
