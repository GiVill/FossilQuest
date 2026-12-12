using System.Collections.Generic;
using FossilAR.Excavation;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace FossilAR.UI.Analysis
{
    /// <summary>Configura temporaneamente i controller XR per interagire con il pannello.</summary>
    internal sealed class AnalysisPanelXRInput
    {
        readonly UIDocument document;
        readonly AnalysisPanelView view;
        readonly BoxCollider handleCollider;
        readonly List<(InteractionAttachController controller, bool enabled)> savedManipulation = new();
        readonly List<(NearFarInteractor hand, bool uiEnabled, bool blockUI)> savedHands = new();
        readonly List<(NearFarInteractor hand, bool near, bool far, CurveInteractionCaster caster,
            LayerMask mask, QueryTriggerInteraction triggers, CurveInteractionCaster.HitDetectionType detection)> casters = new();
        bool open;
        InteractionAttachController panelAttachController;
        bool wasManipulationEnabled;
        public XRGrabInteractable Grab { get; }

        public AnalysisPanelXRInput(UIDocument document, AnalysisPanelView view)
        {
            this.document = document;
            this.view = view;
            // Il titolo ha un collider per la presa. Il resto del documento riceve i clic della UI.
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

        public void Open(XRBaseInteractor[] interactors, InteractionAttachController[] attachments)
        {
            if (open) return;
            open = true;
            ToolEquipToggleSession.ParkHeldToolsForUI(interactors);
            foreach (var controller in attachments)
            {
                if (!controller) continue;
                savedManipulation.Add((controller, controller.useManipulationInput));
                controller.useManipulationInput = false;
            }

            int panelMask = 1 << document.gameObject.layer;
            foreach (var interactor in interactors)
            {
                if (interactor is not NearFarInteractor hand || !hand) continue;
                savedHands.Add((hand, hand.enableUIInteraction, hand.blockUIOnInteractableSelection));
                hand.enableUIInteraction = true;
                hand.blockUIOnInteractableSelection = false;

                if (hand.farInteractionCaster is not CurveInteractionCaster caster || !caster) continue;
                casters.Add((hand, hand.enableNearCasting, hand.enableFarCasting, caster,
                    caster.raycastMask, caster.raycastTriggerInteraction, caster.hitDetectionType));
                hand.enableNearCasting = false;
                hand.enableFarCasting = true;
                // La presa del pannello usa lo stesso raggio rettilineo del puntatore della UI.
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

                // Scorre la chat con lo stick della mano che la sta puntando.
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

            foreach (var (controller, enabled) in savedManipulation)
                if (controller) controller.useManipulationInput = enabled;
            savedManipulation.Clear();

            foreach (var (hand, uiEnabled, blockUI) in savedHands)
            {
                if (!hand) continue;
                hand.enableUIInteraction = uiEnabled;
                hand.blockUIOnInteractableSelection = blockUI;
            }
            savedHands.Clear();
            ToolEquipToggleSession.RestoreParkedToolsFromUI();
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
}
