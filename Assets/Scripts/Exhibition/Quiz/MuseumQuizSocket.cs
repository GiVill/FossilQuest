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

        public MuseumLabelQuiz Quiz => quiz;
        public bool ReceivesLabel => receivesLabel;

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

        // Il socket mostra l'anteprima quando una mano avvicina un oggetto valido.
        public override bool CanHover(IXRHoverInteractable interactable) =>
            base.CanHover(interactable) && interactable is XRGrabInteractable grab &&
            (IsSelecting(grab) || (CanOffer(grab) && HeldByPlayer(grab)));

        // La presa XR può iniziare dopo il rilascio del giocatore. Una presa già iniziata può proseguire.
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
            if (!quiz || args.interactableObject is not XRGrabInteractable grab)
                return;

            if (!receivesLabel)
                quiz.PreviewSpecimen(grab);
            else if (grab.TryGetComponent<MuseumLabelCard>(out var card))
                quiz.BeginLabelHover(card);
        }

        protected override void OnHoverExiting(HoverExitEventArgs args)
        {
            if (quiz && args.interactableObject is XRGrabInteractable grab)
                ClearPreview(grab);
            base.OnHoverExiting(args);
        }

        private void ClearPreview(XRGrabInteractable grab)
        {
            if (!receivesLabel)
                quiz.EndSpecimenPreview(grab);
            else if (grab.TryGetComponent<MuseumLabelCard>(out var card))
                quiz.EndLabelHover(card);
        }

        // Lo snap XR allinea la targhetta. Per il reperto il quiz mostra il suo modello espositivo.
        protected override bool StartSocketSnapping(XRGrabInteractable grab) =>
            receivesLabel && base.StartSocketSnapping(grab);

        // Memorizza l'oggetto rilasciato dentro il volume perché il socket lo prenda a fine frame.
        private void OnHandReleased(SelectExitEventArgs args)
        {
            if (args.interactableObject is not XRGrabInteractable grab || !quiz)
                return;

            ClearPreview(grab);

            if (!args.isCanceled && !pending && isSelectActive && CanOffer(grab) && OverlapsReleaseVolume(grab))
                pending = grab;
        }

        // Controlla il contatto nella posa di rilascio, anche se la fisica deve ancora inviare l'evento di hover.
        private bool OverlapsReleaseVolume(XRGrabInteractable grab)
        {
            if (!volume || !volume.enabled)
                return false;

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

        // Prima completa la presa XR, poi chiede al quiz di depositare il reperto o valutare la targhetta.
        private void LateUpdate()
        {
            var grab = pending;
            var manager = interactionManager;
            if (grab && manager && isSelectActive && !grab.isSelected && CanOffer(grab))
                manager.SelectEnter((IXRSelectInteractor)this, grab);
            // CanSelect legge pending anche durante SelectEnter.
            pending = null;
            if (!grab || !IsSelecting(grab))
                return;

            if (quiz && quiz.isActiveAndEnabled &&
                (receivesLabel ? quiz.PlaceLabel(grab) : quiz.PlaceSpecimen(grab, interactionManager)))
                return;
            if (manager)
                manager.SelectExit((IXRSelectInteractor)this, grab);
        }

        // Smette di ascoltare i rilasci e scarta eventuali depositi rimasti in attesa.
        protected override void OnDisable()
        {
            pending = null;
            if (receivesLabel && quiz)
                quiz.ClearLabelHover();
            if (quiz)
                foreach (var hand in quiz.PlayerHands)
                    if (hand)
                        hand.selectExited.RemoveListener(OnHandReleased);
            base.OnDisable();
        }
    }
}
