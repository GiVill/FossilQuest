using System;
using System.Collections;
using System.Collections.Generic;
using FossilAR.Locomotion;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Exhibition
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(XRGrabInteractable), typeof(BoxCollider))]
    public sealed class MuseumLabelCard : MonoBehaviour
    {
        private const float DropGrace = .30f;
        private const float RevealDepth = .16f;

        private XRGrabInteractable grab;
        private BoxCollider shape;
        private Transform spawn;
        private Coroutine motion;
        private float returnAt = float.PositiveInfinity;
        private bool ready;
        private string hoverHighlightSource;
        private readonly HashSet<IXRHoverInteractor> playerHoverers = new();
        private readonly HashSet<ControllerButtonHighlighter> highlightedControllers = new();

        internal MuseumLabelQuiz Owner { get; private set; }
        internal string Id { get; private set; }
        internal bool IsReady => ready;
        internal bool IsSelected => grab && grab.isSelected;
        internal IXRSelectInteractor SelectingInteractor => IsSelected ? grab.interactorsSelecting[0] : null;
        internal bool IsHoveredByPlayer => ready && !IsSelected && playerHoverers.Count > 0;

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            shape = GetComponent<BoxCollider>();
            hoverHighlightSource = $"label_hover_{GetInstanceID()}";
            // In mano conserva la posa da cui viene afferrata. Il socket usa il GripAttach per allinearla.
            grab.useDynamicAttach = true;
            grab.matchAttachPosition = true;
            grab.matchAttachRotation = true;
            grab.reinitializeDynamicAttachEverySingleGrab = true;
            grab.hoverEntered.AddListener(OnHoverEntered);
            grab.hoverExited.AddListener(OnHoverExited);
            grab.selectEntered.AddListener(OnSelected);
            grab.selectExited.AddListener(OnReleased);
        }

        private void OnDisable() => ClearHover();

        private void OnDestroy()
        {
            ClearHover();
            if (grab)
            {
                grab.hoverEntered.RemoveListener(OnHoverEntered);
                grab.hoverExited.RemoveListener(OnHoverExited);
                grab.selectEntered.RemoveListener(OnSelected);
                grab.selectExited.RemoveListener(OnReleased);
            }
        }

        // Carica il modello dell'opzione e lo fa salire al suo posto prima di abilitare la presa.
        internal void Reveal(MuseumLabelQuiz owner, MuseumExhibitCatalog.LabelOption option, Transform home,
            XRInteractionManager manager, float delay)
        {
            Owner = owner;
            Id = option.Id;
            spawn = home;
            name = option.Id;
            grab.interactionManager = manager;

            var visual = Instantiate(option.Model, transform, false);
            visual.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            visual.transform.localScale = Vector3.one;
            string attachName = "GripAttach_" + Id;
            foreach (var point in visual.GetComponentsInChildren<Transform>(true))
                if (point.name == attachName)
                {
                    grab.attachTransform = point;
                    break;
                }

            transform.SetPositionAndRotation(HiddenPosition, spawn.rotation);
            MoveTo(spawn.position, spawn.rotation, 1f, .32f, delay, 0f, EnableGrab);
        }

        // Riporta la targhetta fra le opzioni quando viene lasciata cadere o rifiutata dalla teca.
        internal void ReturnHome()
        {
            SuspendGrab();
            MoveTo(spawn.position, spawn.rotation, 1f, .32f, 0f, .08f, EnableGrab);
        }

        // Aggancia la risposta corretta alla teca e disabilita la presa.
        internal void FixIn(Transform slot)
        {
            CancelMotion();
            SuspendGrab();
            transform.SetParent(slot, false);
            transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;
        }

        // Fa scomparire un'opzione scartata e la distrugge a fine animazione.
        internal void Withdraw()
        {
            SuspendGrab();
            MoveTo(HiddenPosition, spawn.rotation, 0f, .24f, 0f, 0f, () => Destroy(gameObject));
        }

        private Vector3 HiddenPosition => spawn.position + Vector3.down * RevealDepth;

        // Evidenzia Grip sul controller che sta puntando una targhetta disponibile.
        private void OnHoverEntered(HoverEnterEventArgs args)
        {
            var interactor = args.interactorObject;
            if (!ready || IsSelected || interactor == null || Owner == null || !Owner.IsPlayerHand(interactor))
                return;

            playerHoverers.Add(interactor);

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
            if (interactor == null)
                return;

            playerHoverers.Remove(interactor);
            var highlighter = ControllerButtonHighlighter.ResolveForInteractor(interactor);
            if (highlighter)
            {
                highlighter.SetHighlight(hoverHighlightSource, ControllerButtonMask.None);
                highlightedControllers.Remove(highlighter);
            }
        }

        private void OnSelected(SelectEnterEventArgs args) => ClearHover();

        // Lascia al socket un breve intervallo per prendere la targhetta alla fine del frame.
        private void OnReleased(SelectExitEventArgs args)
        {
            if (ready && Owner && Owner.IsPlayerHand(args.interactorObject))
                returnAt = Time.unscaledTime + DropGrace;
        }

        private void ClearHover()
        {
            foreach (var highlighter in highlightedControllers)
                if (highlighter)
                    highlighter.SetHighlight(hoverHighlightSource, ControllerButtonMask.None);
            highlightedControllers.Clear();
            playerHoverers.Clear();
        }

        private void LateUpdate()
        {
            if (ready && !grab.isSelected && Time.unscaledTime >= returnAt)
                ReturnHome();
        }

        private void EnableGrab()
        {
            ready = true;
            shape.enabled = true;
            grab.enabled = true;
        }

        // Durante un'animazione il giocatore non può afferrare la targhetta o puntarne il collider.
        private void SuspendGrab()
        {
            ready = false;
            returnAt = float.PositiveInfinity;
            ClearHover();
            grab.enabled = false;
            shape.enabled = false;
        }

        private void MoveTo(Vector3 position, Quaternion rotation, float scale, float duration, float delay,
            float lift, Action completed)
        {
            CancelMotion();
            motion = StartCoroutine(Animate(position, rotation, scale, duration, delay, lift, completed));
        }

        private void CancelMotion()
        {
            if (motion != null)
                StopCoroutine(motion);
            motion = null;
        }

        // Interpola posa e scala per salita, ritorno e ritiro. Il ritorno ha un piccolo arco verticale.
        private IEnumerator Animate(Vector3 position, Quaternion rotation, float scale, float duration, float delay,
            float lift, Action completed)
        {
            if (delay > 0f)
                yield return new WaitForSecondsRealtime(delay);

            Vector3 from = transform.position;
            Quaternion fromRotation = transform.rotation;
            Vector3 fromScale = transform.localScale;
            float start = Time.unscaledTime;
            for (float t = 0f; t < 1f; t = (Time.unscaledTime - start) / duration)
            {
                float eased = Mathf.SmoothStep(0f, 1f, t);
                transform.SetPositionAndRotation(
                    Vector3.Lerp(from, position, eased) + Vector3.up * (lift * Mathf.Sin(Mathf.PI * eased)),
                    Quaternion.Slerp(fromRotation, rotation, eased));
                transform.localScale = Vector3.Lerp(fromScale, Vector3.one * scale, eased);
                yield return null;
            }

            transform.SetPositionAndRotation(position, rotation);
            transform.localScale = Vector3.one * scale;
            motion = null;
            completed();
        }
    }
}
