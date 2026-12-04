using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Exhibition
{
    [DisallowMultipleComponent]
    public sealed class MuseumQuizSocket : XRSocketInteractor
    {
        [SerializeField] private MuseumLabelQuiz quiz;
        [SerializeField] private bool receivesLabel;

        private Collider volume;
        private XRGrabInteractable pending;

        protected override void Awake()
        {
            base.Awake();
            volume = GetComponent<Collider>();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (quiz)
                foreach (var hand in quiz.PlayerHands)
                    if (hand)
                        hand.selectExited.AddListener(OnHandReleased);
        }

        public override bool CanHover(IXRHoverInteractable interactable) =>
            base.CanHover(interactable) && interactable is XRGrabInteractable grab &&
            (IsSelecting(grab) || (CanOffer(grab) && HeldByPlayer(grab)));

        public override bool CanSelect(IXRSelectInteractable interactable) =>
            base.CanSelect(interactable) && interactable is XRGrabInteractable grab &&
            (IsSelecting(grab) || (pending == grab && CanOffer(grab)));

        private bool CanOffer(XRGrabInteractable grab) => quiz && quiz.isActiveAndEnabled &&
            (receivesLabel ? quiz.CanAcceptLabel(grab) : quiz.CanAcceptSpecimen(grab));

        private bool HeldByPlayer(XRGrabInteractable grab)
        {
            if (!quiz)
                return false;
            foreach (var interactor in grab.interactorsSelecting)
                if (quiz.IsPlayerHand(interactor))
                    return true;
            return false;
        }

        protected override void OnHoverEntered(HoverEnterEventArgs args)
        {
            base.OnHoverEntered(args);
            if (!receivesLabel && quiz && args.interactableObject is XRGrabInteractable grab)
                quiz.PreviewSpecimen(grab);
        }

        protected override void OnHoverExiting(HoverExitEventArgs args)
        {
            if (!receivesLabel && quiz && args.interactableObject is XRGrabInteractable grab)
                quiz.EndSpecimenPreview(grab);
            base.OnHoverExiting(args);
        }

        protected override bool StartSocketSnapping(XRGrabInteractable grab) =>
            receivesLabel && base.StartSocketSnapping(grab);

        private void OnHandReleased(SelectExitEventArgs args)
        {
            if (args.interactableObject is not XRGrabInteractable grab || !quiz)
                return;

            if (!receivesLabel)
                quiz.EndSpecimenPreview(grab);

            if (!args.isCanceled && !pending && isSelectActive && CanOffer(grab) && OverlapsReleaseVolume(grab))
                pending = grab;
        }

        private bool OverlapsReleaseVolume(XRGrabInteractable grab)
        {
            if (!volume || !volume.enabled)
                return false;

            // Use the released pose even if physics has not sent a trigger or hover event yet.
            var socketPose = volume.transform;
            foreach (var shape in grab.colliders)
            {
                if (!shape || !shape.enabled || !shape.gameObject.activeInHierarchy || shape.isTrigger)
                    continue;

                var shapePose = shape.transform;
                if (Physics.ComputePenetration(volume, socketPose.position, socketPose.rotation,
                        shape, shapePose.position, shapePose.rotation, out _, out _))
                    return true;
            }

            return false;
        }

        private void LateUpdate()
        {
            var grab = pending;
            var manager = interactionManager;
            if (grab && manager && isSelectActive && !grab.isSelected && CanOffer(grab))
                manager.SelectEnter((IXRSelectInteractor)this, grab);
            pending = null;
            if (!grab || !IsSelecting(grab))
                return;

            // Finish the interaction after XRI has delivered the selection callbacks.
            if (CanOffer(grab) && quiz.Place(this, grab, receivesLabel))
                return;
            if (manager)
                manager.SelectExit((IXRSelectInteractor)this, grab);
        }

        protected override void OnDisable()
        {
            pending = null;
            if (quiz)
                foreach (var hand in quiz.PlayerHands)
                    if (hand)
                        hand.selectExited.RemoveListener(OnHandReleased);
            base.OnDisable();
        }
    }
}
