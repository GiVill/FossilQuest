using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Excavation
{
    // Runtime-only lease of a hand's input mode. Tool handoffs share one lease,
    // so an old tool's cleanup cannot overwrite a newly equipped tool's mode.
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class ToolEquipToggleSession : MonoBehaviour
    {
        XRBaseInputInteractor hand;
        XRGrabInteractable owner;
        XRBaseInputInteractor.InputTriggerType originalTrigger;
        bool originalKeepSelected, leased;
        int releasedFrame = -1;

        public static ToolEquipToggleSession Acquire(XRBaseInputInteractor hand, XRGrabInteractable tool)
        {
            var session = hand.GetComponent<ToolEquipToggleSession>();
            if (session == null) session = hand.gameObject.AddComponent<ToolEquipToggleSession>();
            session.enabled = true;
            if (!session.leased)
            {
                session.hand = hand;
                session.originalTrigger = hand.selectActionTrigger;
                session.originalKeepSelected = hand.keepSelectedTargetValid;
                session.leased = true;
            }
            session.owner = tool;
            session.releasedFrame = -1;
            hand.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.Toggle;
            hand.keepSelectedTargetValid = true;
            return session;
        }

        public void Release(XRGrabInteractable tool)
        {
            if (!leased || !ReferenceEquals(owner, tool)) return;
            owner = null;
            releasedFrame = Time.frameCount;
        }

        void LateUpdate()
        {
            if (!leased) return;
            if (hand == null || !hand.isActiveAndEnabled) { Restore(); return; }
            if (owner != null && hand.interactablesSelected.Contains(owner)) return;
            if (releasedFrame < 0) releasedFrame = Time.frameCount;
            owner = null;
            // Another ordinary object can be selected programmatically during a
            // handoff. Restore its normal input immediately in that case.
            if (hand.hasSelection) { Restore(); return; }
            // Restoring StateChange on the drop-press frame would reactivate
            // selection and could instantly pick the tool up again. Keep XRI's
            // inactive Toggle state until that physical press has been released.
            if (Time.frameCount > releasedFrame && !hand.logicalSelectState.isPerformed &&
                !hand.logicalSelectState.wasPerformedThisFrame)
                Restore();
        }

        void Restore()
        {
            if (leased && hand != null)
            {
                hand.selectActionTrigger = originalTrigger;
                hand.keepSelectedTargetValid = originalKeepSelected;
            }
            leased = false;
            owner = null;
            hand = null;
            releasedFrame = -1;
        }

        void OnDisable() { Restore(); }
        void OnDestroy() { Restore(); }
    }
}
