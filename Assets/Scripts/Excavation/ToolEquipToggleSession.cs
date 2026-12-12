using System.Collections.Generic;
using FossilAR.UI.Shared;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Excavation
{
    // Runtime-only lease of a hand's input mode. Tool handoffs share one lease,
    // so an old tool's cleanup cannot overwrite a newly equipped tool's mode.
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class ToolEquipToggleSession : MonoBehaviour
    {
        private sealed class ParkedToolEntry
        {
            public XRBaseInputInteractor Hand;
            public XRGrabInteractable Tool;
            public Rigidbody Body;
            public bool OriginalThrowOnDetach;
            public bool OriginalKinematic;
            public bool OriginalGravity;
            public bool OriginalCollisions;
            public readonly List<Renderer> DisabledRenderers = new();
            public readonly List<Collider> DisabledColliders = new();
        }

        private static readonly List<ParkedToolEntry> ParkedTools = new();

        XRBaseInputInteractor hand;
        XRGrabInteractable owner;
        ToolHoloHandVisual holoVisual;
        XRBaseInputInteractor.InputTriggerType originalTrigger;
        bool originalKeepSelected, leased;
        int releasedFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => ParkedTools.Clear();

        public static bool IsExcavationTool(XRGrabInteractable grab) =>
            grab && (grab.GetComponent<ShovelTool>() ||
                     grab.GetComponent<PickaxeTool>() ||
                     grab.GetComponent<BrushTool>() ||
                     grab.GetComponent<ToolGuidanceProfile>());

        /// <summary>
        /// Temporarily parks any excavation tools currently held by the given hands while a modal UI
        /// (such as the Fossil Analysis panel) is open. This frees NearFarInteractor's far UI ray
        /// (which XRI disables while a Near-attached object is selected) and restores the controller visual.
        /// </summary>
        public static void ParkHeldToolsForUI(IEnumerable<XRBaseInteractor> hands)
        {
            HintManager.ClearToolHoverHint(null);
            HintManager.ClearToolWristHint(null);

            if (hands == null)
                return;

            var snapshot = new List<IXRSelectInteractable>(2);
            foreach (var candidate in hands)
            {
                if (candidate is not XRBaseInputInteractor inputHand || !inputHand || !inputHand.hasSelection)
                    continue;

                snapshot.Clear();
                foreach (var selected in inputHand.interactablesSelected)
                    snapshot.Add(selected);

                for (int i = 0; i < snapshot.Count; i++)
                {
                    if (snapshot[i] is not XRGrabInteractable tool || !IsExcavationTool(tool))
                        continue;

                    var entry = new ParkedToolEntry
                    {
                        Hand = inputHand,
                        Tool = tool,
                        Body = tool.GetComponent<Rigidbody>(),
                        OriginalThrowOnDetach = tool.throwOnDetach
                    };

                    tool.throwOnDetach = false;

                    if (inputHand.interactionManager && inputHand.interactablesSelected.Contains(tool))
                        inputHand.interactionManager.SelectExit((IXRSelectInteractor)inputHand, tool);

                    if (inputHand.TryGetComponent<ToolEquipToggleSession>(out var session))
                        session.Restore();

                    if (entry.Body)
                    {
                        entry.OriginalKinematic = entry.Body.isKinematic;
                        entry.OriginalGravity = entry.Body.useGravity;
                        entry.OriginalCollisions = entry.Body.detectCollisions;
                        if (!entry.Body.isKinematic)
                        {
                            entry.Body.linearVelocity = Vector3.zero;
                            entry.Body.angularVelocity = Vector3.zero;
                        }
                        entry.Body.useGravity = false;
                        entry.Body.isKinematic = true;
                        entry.Body.detectCollisions = false;
                    }

                    foreach (var r in tool.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!r || !r.enabled) continue;
                        r.enabled = false;
                        entry.DisabledRenderers.Add(r);
                    }

                    foreach (var c in tool.GetComponentsInChildren<Collider>(true))
                    {
                        if (!c || !c.enabled) continue;
                        c.enabled = false;
                        entry.DisabledColliders.Add(c);
                    }

                    ParkedTools.Add(entry);
                }
            }
        }

        /// <summary>
        /// Restores and re-equips any excavation tools parked by <see cref="ParkHeldToolsForUI"/>.
        /// </summary>
        public static void RestoreParkedToolsFromUI()
        {
            if (ParkedTools.Count == 0)
                return;

            var entries = new List<ParkedToolEntry>(ParkedTools);
            ParkedTools.Clear();

            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var tool = entry.Tool;
                if (!tool)
                    continue;

                for (int r = 0; r < entry.DisabledRenderers.Count; r++)
                    if (entry.DisabledRenderers[r])
                        entry.DisabledRenderers[r].enabled = true;

                for (int c = 0; c < entry.DisabledColliders.Count; c++)
                    if (entry.DisabledColliders[c])
                        entry.DisabledColliders[c].enabled = true;

                tool.throwOnDetach = entry.OriginalThrowOnDetach;

                if (entry.Body)
                {
                    entry.Body.isKinematic = entry.OriginalKinematic;
                    entry.Body.useGravity = entry.OriginalGravity;
                    entry.Body.detectCollisions = entry.OriginalCollisions;
                    if (!entry.Body.isKinematic)
                    {
                        entry.Body.linearVelocity = Vector3.zero;
                        entry.Body.angularVelocity = Vector3.zero;
                    }
                }

                var targetHand = entry.Hand;
                if (targetHand && targetHand.isActiveAndEnabled && tool.isActiveAndEnabled &&
                    !targetHand.hasSelection && !targetHand.isPerformingManualInteraction &&
                    targetHand.interactionManager && targetHand.interactionManager.isActiveAndEnabled &&
                    targetHand.interactionManager.IsRegistered((IXRInteractor)targetHand) &&
                    targetHand.interactionManager.IsRegistered((IXRInteractable)tool))
                {
                    targetHand.PreprocessInteractor(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
                    targetHand.interactionManager.SelectEnter((IXRSelectInteractor)targetHand, tool);
                }
            }
        }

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

            session.holoVisual = ToolHoloHandVisual.GetOrCreate(hand);
            if (session.holoVisual && tool)
                session.holoVisual.Show();

            return session;
        }

        public void Release(XRGrabInteractable tool)
        {
            if (!leased || !ReferenceEquals(owner, tool)) return;
            owner = null;
            releasedFrame = Time.frameCount;
            if (holoVisual)
                holoVisual.Hide();
        }

        void LateUpdate()
        {
            if (!leased) return;
            if (hand == null || !hand.isActiveAndEnabled) { Restore(); return; }
            if (owner != null && hand.interactablesSelected.Contains(owner)) return;
            if (releasedFrame < 0) releasedFrame = Time.frameCount;
            owner = null;
            if (holoVisual)
                holoVisual.Hide();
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
            if (holoVisual)
                holoVisual.Hide();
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
