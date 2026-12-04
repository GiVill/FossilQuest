using System;
using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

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

        internal MuseumLabelQuiz Owner { get; private set; }
        internal string Id { get; private set; }
        internal bool IsReady => ready;

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            shape = GetComponent<BoxCollider>();
            grab.selectExited.AddListener(OnReleased);
        }

        private void OnDestroy()
        {
            if (grab)
                grab.selectExited.RemoveListener(OnReleased);
        }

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
            foreach (var point in visual.GetComponentsInChildren<Transform>(true))
                if (point.name == "GripAttach_" + Id)
                {
                    grab.attachTransform = point;
                    break;
                }

            transform.SetPositionAndRotation(HiddenPosition, spawn.rotation);
            MoveTo(spawn.position, spawn.rotation, 1f, .32f, delay, 0f, EnableGrab);
        }

        internal void ReturnHome()
        {
            SuspendGrab();
            MoveTo(spawn.position, spawn.rotation, 1f, .32f, 0f, .08f, EnableGrab);
        }

        internal void FixIn(Transform slot)
        {
            CancelMotion();
            SuspendGrab();
            transform.SetParent(slot, false);
            transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;
        }

        internal void Withdraw()
        {
            SuspendGrab();
            MoveTo(HiddenPosition, spawn.rotation, 0f, .24f, 0f, 0f, () => Destroy(gameObject));
        }

        private Vector3 HiddenPosition => spawn.position + Vector3.down * RevealDepth;

        private void OnReleased(SelectExitEventArgs args)
        {
            if (ready && Owner && Owner.IsPlayerHand(args.interactorObject))
                returnAt = Time.unscaledTime + DropGrace;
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

        private void SuspendGrab()
        {
            ready = false;
            returnAt = float.PositiveInfinity;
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
