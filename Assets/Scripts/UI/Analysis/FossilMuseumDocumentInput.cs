using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

/// <summary>Temporarily configures the rig's native XRI rays for the analysis document.</summary>
internal sealed class FossilMuseumDocumentInput
{
    readonly UIDocument document;
    readonly FossilMuseumDocumentView view;
    readonly BoxCollider handleCollider;
    readonly List<(NearFarInteractor hand, bool near, bool far, CurveInteractionCaster caster,
        LayerMask mask, QueryTriggerInteraction triggers, CurveInteractionCaster.HitDetectionType detection)> casters = new();
    bool open;
    InteractionAttachController panelAttachController;
    bool wasManipulationEnabled;
    public XRGrabInteractable Grab { get; }

    public FossilMuseumDocumentInput(UIDocument document, FossilMuseumDocumentView view)
    {
        this.document = document;
        this.view = view;
        // Register the trigger explicitly as the sole grab collider. The document keeps its own click surface.
        var handle = new GameObject("Presa pannello analisi");
        handle.transform.SetParent(document.transform, false);
        handle.layer = document.gameObject.layer;
        handleCollider = handle.AddComponent<BoxCollider>();
        handleCollider.isTrigger = true;
        handleCollider.enabled = false;
        Grab = document.gameObject.AddComponent<XRGrabInteractable>();
        Grab.enabled = false;
        Grab.colliders.Clear();
        Grab.colliders.Add(handleCollider);
        Grab.selectMode = InteractableSelectMode.Single;
        Grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
        Grab.farAttachMode = InteractableFarAttachMode.Far;
        Grab.useDynamicAttach = true;
        Grab.trackScale = false;
        Grab.throwOnDetach = false;
        Grab.forceGravityOnDetach = false;
        Grab.retainTransformParent = true;
        var body = document.GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        Grab.selectEntered.AddListener(OnGrab);
        Grab.selectExited.AddListener(OnRelease);
    }

    public void Open(IEnumerable<XRBaseInteractor> interactors)
    {
        if (open) return;
        open = true;
        int panelMask = 1 << document.gameObject.layer;

        foreach (var hand in interactors.OfType<NearFarInteractor>())
        {
            if (!hand || hand.farInteractionCaster is not CurveInteractionCaster caster || !caster) continue;
            casters.Add((hand, hand.enableNearCasting, hand.enableFarCasting, caster,
                caster.raycastMask, caster.raycastTriggerInteraction, caster.hitDetectionType));
            hand.enableNearCasting = false;
            hand.enableFarCasting = true;
            // Match UI Toolkit's straight tracked pointer while the panel is open.
            caster.raycastMask = panelMask;
            caster.raycastTriggerInteraction = QueryTriggerInteraction.Collide;
            caster.hitDetectionType = CurveInteractionCaster.HitDetectionType.Raycast;
        }
    }

    public void Update(float deltaTime, Vector2 leftStick, Vector2 rightStick)
    {
        if (!open) return;
        if (view.TryGetGrabBounds(out var bounds))
        {
            if (handleCollider.center != bounds.center) handleCollider.center = bounds.center;
            if (handleCollider.size != bounds.size) handleCollider.size = bounds.size;
            if (!Grab.enabled)
            {
                handleCollider.enabled = true;
                Grab.enabled = true;
            }
        }
        if (Grab.isSelected) return;

        foreach (var entry in casters)
        {
            var hand = entry.hand;
            if (!hand || !hand.isActiveAndEnabled || hand.hasSelection ||
                hand.TryGetCurveEndPoint(out var hit) != EndPointType.UI ||
                ((IXRRayProvider)hand).rayEndTransform != document.transform ||
                !view.IsOverConversation(hit))
                continue;

            // XRI identifies the hand and chat hit. The analysis action map supplies that hand's stick.
            float y = hand.handedness == InteractorHandedness.Left ? leftStick.y : rightStick.y;
            if (Mathf.Abs(y) <= .2f) continue;
            view.ScrollConversation(-y * (600 * deltaTime));
            break;
        }
    }

    public void ReleaseGrab()
    {
        if (Grab && Grab.isSelected) Grab.enabled = false;
    }

    void OnGrab(SelectEnterEventArgs args)
    {
        view.SetGrabbed(true);
        if (args.interactorObject is not NearFarInteractor hand ||
            hand.interactionAttachController is not InteractionAttachController attach) return;
        panelAttachController = attach;
        wasManipulationEnabled = attach.useManipulationInput;
        attach.useManipulationInput = true;
    }

    void OnRelease(SelectExitEventArgs args) => EndPanelManipulation();

    void EndPanelManipulation()
    {
        if (panelAttachController) panelAttachController.useManipulationInput = wasManipulationEnabled;
        panelAttachController = null;
        view.SetGrabbed(false);
    }

    public void Close()
    {
        if (!open) return;
        open = false;
        if (Grab) Grab.enabled = false;
        if (handleCollider) handleCollider.enabled = false;
        EndPanelManipulation();
        foreach (var (hand, near, far, caster, mask, triggers, detection) in casters)
        {
            if (hand)
            {
                hand.enableNearCasting = near;
                hand.enableFarCasting = far;
            }
            if (caster)
            {
                caster.raycastMask = mask;
                caster.raycastTriggerInteraction = triggers;
                caster.hitDetectionType = detection;
            }
        }
        casters.Clear();
    }

    public void Dispose()
    {
        Close();
        if (Grab)
        {
            Grab.selectEntered.RemoveListener(OnGrab);
            Grab.selectExited.RemoveListener(OnRelease);
            Object.Destroy(Grab);
        }
        if (handleCollider) Object.Destroy(handleCollider.gameObject);
    }
}
