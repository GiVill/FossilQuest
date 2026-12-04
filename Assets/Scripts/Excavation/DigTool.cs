using System;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Excavation
{
    [DisallowMultipleComponent, RequireComponent(typeof(XRGrabInteractable))]
    public sealed class DigTool : MonoBehaviour
    {
        public event Action<Vector3, RockStrikeOutcome> Struck;

        [SerializeField] DigSite digSite;
        [SerializeField] StratifiedDigSite stratifiedSite;
        [SerializeField] Transform toolTip;
        [Tooltip("Press Grip to equip; release the button and press Grip again to drop. Applies only while this tool is held.")]
        [SerializeField] bool toggleEquip = true;
        [Tooltip("Ignore pickup snap motion before allowing mining strokes.")]
        [SerializeField, Min(0)] float equipSettleTime = .2f;
        [SerializeField] DigMotion motion = DigMotion.DownwardStrike;
        [SerializeField, Min(.01f)] float minimumSpeed = .2f;
        [SerializeField, Min(.01f)] float strokeDistance = .06f;
        [SerializeField, Min(.01f)] float liftToRearm = .05f;
        [SerializeField, Min(0)] float cooldown = .3f;
        [SerializeField, Min(.1f)] float maximumSampleDistance = .5f;
        [SerializeField] bool enableHaptics = true;
        [SerializeField, Range(0, 1)] float hitHapticAmplitude = .18f;
        [SerializeField, Min(.01f)] float hitHapticDuration = .035f;
        readonly DigStrokeTracker tracker = new DigStrokeTracker();
        XRGrabInteractable grab;
        ToolEquipToggleSession equipSession;
        float miningAllowedAt;
        Vector3 previous;
        bool hasPrevious;

        void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            ExcavationDropRecovery.IgnoreGrabbableCollisions(gameObject);
            ExcavationDropRecovery.Protect(GetComponent<Rigidbody>(), grab, parkUntilGrabbed: false,
                stratifiedSite ? stratifiedSite.RecoveryFloors : null);
        }
        void OnEnable()
        {
            hasPrevious = false; tracker.Reset();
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
            hasPrevious = false; tracker.Reset();
            if (grab != null)
            {
                grab.selectEntered.RemoveListener(OnToolSelected);
                grab.selectExited.RemoveListener(OnToolReleased);
            }
            ReleaseEquipSession();
        }

        void OnToolSelected(SelectEnterEventArgs args)
        {
            miningAllowedAt = Time.time + equipSettleTime;
            hasPrevious = false; tracker.Reset();
            if (toggleEquip && args.interactorObject is XRBaseInputInteractor hand)
                equipSession = ToolEquipToggleSession.Acquire(hand, grab);
        }

        void OnToolReleased(SelectExitEventArgs args)
        { hasPrevious = false; tracker.Reset(); ReleaseEquipSession(); }

        void ReleaseEquipSession()
        {
            if (equipSession != null) equipSession.Release(grab);
            equipSession = null;
        }
        void Reset() { toolTip = transform.Find("ToolTip"); }

        void LateUpdate()
        {
            if (!toggleEquip && equipSession != null) ReleaseEquipSession();
            if (toolTip == null || (digSite == null && stratifiedSite == null) || grab == null) return;
            Vector3 current = toolTip.position;
            if (!hasPrevious) { previous = current; hasPrevious = true; return; }
            Vector3 delta = current - previous;
            tracker.Motion = motion; tracker.MinimumSpeed = minimumSpeed;
            tracker.StrokeDistance = strokeDistance; tracker.LiftToRearm = liftToRearm;
            tracker.Cooldown = cooldown; tracker.MaximumSampleDistance = maximumSampleDistance;
            bool held = grab.isSelected && Time.time >= miningAllowedAt && HeldByInputHand();
            if (stratifiedSite)
            {
                BreakableExcavationRock rock = null;
                Vector3 hitPoint = current;
                bool hasRock = held && delta.sqrMagnitude <= maximumSampleDistance * maximumSampleDistance &&
                    stratifiedSite.TryFindRockOnStroke(previous, current, transform, out rock, out hitPoint);
                if (tracker.Sample(delta.magnitude, -delta.y, Time.deltaTime, held, true, Time.time,
                        contact: hasRock))
                {
                    var outcome = rock != null ? rock.Strike(hitPoint) : RockStrikeOutcome.None;
                    if (outcome != RockStrikeOutcome.None)
                    {
                        PulseStroke();
                        Struck?.Invoke(hitPoint, outcome);
                    }
                }
            }
            else if (tracker.Sample(delta.magnitude, -delta.y, Time.deltaTime, held && digSite.CanDig,
                         digSite.IntersectsStroke(previous, current), Time.time) &&
                     digSite.TryDigStroke(previous, current))
            {
                PulseStroke();
                Struck?.Invoke(current, RockStrikeOutcome.Hit);
            }
            previous = current;
        }

        bool HeldByInputHand()
        {
            foreach (var selector in grab.interactorsSelecting)
                if (selector is XRBaseInputInteractor) return true;
            return false;
        }

        void PulseStroke()
        {
            if (!enableHaptics) return;
            foreach (var selector in grab.interactorsSelecting)
            {
                if (!(selector is XRBaseInputInteractor hand)) continue;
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
