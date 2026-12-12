using System;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Excavation
{
    [DisallowMultipleComponent, RequireComponent(typeof(XRGrabInteractable))]
    public sealed class PickaxeTool : MonoBehaviour
    {
        public event Action<Vector3, RockStrikeOutcome> Struck;

        [Header("Riferimenti")]
        [SerializeField] StratifiedDigSite stratifiedSite;
        [SerializeField] Transform toolTip;
        [Tooltip("Press Grip to equip; release the button and press Grip again to drop. Applies only while this tool is held.")]
        [SerializeField] bool toggleEquip = true;

        [Header("Colpo")]
        [Tooltip("Velocità minima della punta verso il basso, in metri al secondo.")]
        [SerializeField, Min(.01f)] float minimumSpeed = .2f;
        [Tooltip("Di quanto rialzare la punta dopo un colpo, in metri.")]
        [SerializeField, Min(.01f)] float liftToRearm = .05f;

        [Header("Vibrazione")]
        [SerializeField] bool enableHaptics = true;
        [SerializeField, Range(0, 1)] float hitHapticAmplitude = .18f;
        [SerializeField, Min(.01f)] float hitHapticDuration = .035f;
        const float EquipSettleTime = .2f;
        const float MaxSampleDistance = .5f;

        XRGrabInteractable grab;
        ToolEquipToggleSession equipSession;
        float miningAllowedAt;
        float? rearmHeight;
        Vector3 previousTip;
        bool hasPrevious;

        void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            if (!stratifiedSite)
                stratifiedSite = FindFirstObjectByType<StratifiedDigSite>();
            ExcavationDropRecovery.IgnoreGrabbableCollisions(gameObject);
            ExcavationDropRecovery.Protect(GetComponent<Rigidbody>(), grab);
        }

        void OnEnable()
        {
            ResetStroke();
            if (grab == null) grab = GetComponent<XRGrabInteractable>();
            grab.selectEntered.AddListener(OnToolSelected);
            grab.selectExited.AddListener(OnToolReleased);
            if (toggleEquip)
                foreach (var selector in grab.interactorsSelecting)
                    if (selector is XRBaseInputInteractor hand)
                        equipSession = ToolEquipToggleSession.Acquire(hand, grab);
        }
        void OnDisable()
        {
            ResetStroke();
            if (grab != null)
            {
                grab.selectEntered.RemoveListener(OnToolSelected);
                grab.selectExited.RemoveListener(OnToolReleased);
            }
            ReleaseEquipSession();
        }

        void OnToolSelected(SelectEnterEventArgs args)
        {
            miningAllowedAt = Time.time + EquipSettleTime;
            ResetStroke();
            if (toggleEquip && args.interactorObject is XRBaseInputInteractor hand)
                equipSession = ToolEquipToggleSession.Acquire(hand, grab);
        }

        void OnToolReleased(SelectExitEventArgs args)
        {
            ResetStroke();
            ReleaseEquipSession();
        }

        // Scarta i campioni precedenti quando cambia la presa, così il nuovo gesto parte da zero.
        void ResetStroke()
        {
            hasPrevious = false;
            rearmHeight = null;
        }

        void ReleaseEquipSession()
        {
            if (equipSession != null) equipSession.Release(grab);
            equipSession = null;
        }
        void Reset() => toolTip = transform.Find("ToolTip");

        // Segue la punta solo quando il piccone è in mano e si è assestato dopo la presa.
        void LateUpdate()
        {
            if (!toggleEquip && equipSession)
                ReleaseEquipSession();
            if (!toolTip || !stratifiedSite || !grab || !grab.isSelected ||
                Time.time < miningAllowedAt || !HeldByInputHand())
            {
                ResetStroke();
                return;
            }

            Vector3 from = previousTip;
            Vector3 current = toolTip.position;
            previousTip = current;
            if (hasPrevious)
                TryStrike(from, current);
            else
                hasPrevious = true;
        }

        // Conta un colpo quando la punta scende abbastanza veloce e la sua traiettoria raggiunge una roccia.
        // Prima del colpo seguente, la punta deve risalire sopra l'altezza del colpo precedente.
        void TryStrike(Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from;
            float deltaTime = Time.deltaTime;
            // Esclude frame troppo lunghi e salti della punta, per esempio durante un teletrasporto.
            if (deltaTime <= 0f || deltaTime > .25f || !(delta.sqrMagnitude <= MaxSampleDistance * MaxSampleDistance))
                return;

            if (rearmHeight.HasValue)
            {
                if (to.y >= rearmHeight.Value)
                    rearmHeight = null;
                return;
            }

            float downwardSpeed = -delta.y / deltaTime;
            if (downwardSpeed < minimumSpeed ||
                !stratifiedSite.TryFindRockOnStroke(from, to, transform, out var rock, out var hitPoint))
                return;

            var outcome = rock.Strike(hitPoint);
            if (outcome == RockStrikeOutcome.None)
                return;

            rearmHeight = to.y + liftToRearm;
            PulseStroke();
            Struck?.Invoke(hitPoint, outcome);
        }

        bool HeldByInputHand()
        {
            foreach (var selector in grab.interactorsSelecting)
                if (selector is XRBaseInputInteractor) return true;
            return false;
        }

        // Invia la vibrazione solo al controller che impugna il piccone.
        void PulseStroke()
        {
            if (!enableHaptics) return;
            foreach (var selector in grab.interactorsSelecting)
            {
                if (selector is not XRBaseInputInteractor hand)
                    continue;
                var isLeft = hand.handedness == InteractorHandedness.Left;
                if (hand.handedness == InteractorHandedness.None)
                    for (var parent = hand.transform; parent != null; parent = parent.parent)
                        if (parent.name.IndexOf("Left", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        { isLeft = true; break; }
                var device = InputDevices.GetDeviceAtXRNode(isLeft ? XRNode.LeftHand : XRNode.RightHand);
                if (device.isValid && device.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse)
                    device.SendHapticImpulse(0, hitHapticAmplitude, hitHapticDuration);
                return;
            }
        }

        void OnDrawGizmosSelected()
        {
            if (toolTip == null) return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(toolTip.position, .025f);
        }
    }
}
