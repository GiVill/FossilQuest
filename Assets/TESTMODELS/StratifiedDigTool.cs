using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using FossilAR.Excavation;

namespace FossilAR.TestExcavation
{
    [DisallowMultipleComponent, RequireComponent(typeof(XRGrabInteractable))]
    public sealed class StratifiedDigTool : MonoBehaviour
    {
        [SerializeField] StratifiedExcavation site;
        [SerializeField] Transform tip;
        [SerializeField] Transform bladeLoad;
        [SerializeField] MeshRenderer[] soilOnBlade;
        [SerializeField, Min(.01f)] float insertionDistance = .045f;
        [SerializeField, Min(.01f)] float liftDistance = .075f;
        [SerializeField, Min(.01f)] float strikeDistance = .065f;
        [SerializeField, Min(.01f)] float strikeSpeed = .55f;
        [SerializeField, Range(0, 90)] float dumpAngle = 60f;

        XRGrabInteractable grab;
        ToolEquipToggleSession equip;
        XRBaseInputInteractor hand;
        Transform trackingFrame;
        Collider insertedInto;
        Vector3 previousTip, entryTip, bladeUpAtLoading;
        Quaternion previousFrameRotation;
        float selectedAt, insertedAt, lowestY, downTravel, upwardTravel, loadedAt, hitAt;
        bool hasPrevious, strikeNeedsLift;
        int load = -1;

        void Awake() => grab = GetComponent<XRGrabInteractable>();

        void OnEnable()
        {
            grab.selectEntered.AddListener(Selected);
            grab.selectExited.AddListener(Released);
        }

        void OnDisable()
        {
            grab.selectEntered.RemoveListener(Selected);
            grab.selectExited.RemoveListener(Released);
            StopHolding();
        }

        void Selected(SelectEnterEventArgs args)
        {
            if (args.interactorObject is not XRBaseInputInteractor input) return;
            hand = input;
            var origin = input.GetComponentInParent<XROrigin>();
            trackingFrame = origin ? origin.transform : null;
            equip = ToolEquipToggleSession.Acquire(input, grab);
            selectedAt = Time.time;
            hitAt = float.NegativeInfinity;
            ResetGesture();
            strikeNeedsLift = false;
        }

        void Released(SelectExitEventArgs args)
        {
            if (load >= 0 && !args.isCanceled) Dump();
            StopHolding();
        }

        void StopHolding()
        {
            if (equip) equip.Release(grab);
            equip = null;
            hand = null;
            trackingFrame = null;
            if (load >= 0) soilOnBlade[load].enabled = false;
            load = -1;
            ResetGesture();
        }

        void ResetGesture()
        {
            hasPrevious = false;
            insertedInto = null;
            downTravel = upwardTravel = 0;
        }

        void LateUpdate()
        {
            if (!hand || !grab.isSelected || !site || !tip || Time.time - selectedAt < .22f) return;
            if (load >= 0)
            {
                if (Time.time - loadedAt > .14f &&
                    Vector3.Angle(Vector3.up, bladeLoad.up) >= dumpAngle &&
                    Vector3.Angle(bladeUpAtLoading, bladeLoad.up) >= 28f)
                    Dump();
                return;
            }

            Vector3 current = trackingFrame ? trackingFrame.InverseTransformPoint(tip.position) : tip.position;
            Vector3 from = trackingFrame ? trackingFrame.TransformPoint(previousTip) : previousTip;
            Quaternion frameRotation = trackingFrame ? trackingFrame.rotation : Quaternion.identity;
            Vector3 motion = tip.position - from;
            bool valid = hasPrevious && Time.deltaTime > 0 && Time.deltaTime <= .15f &&
                motion.sqrMagnitude <= .25f && Quaternion.Angle(previousFrameRotation, frameRotation) < 15f;
            if (!valid) ResetGesture();
            previousTip = current;
            previousFrameRotation = frameRotation;
            hasPrevious = true;
            if (!valid) return;

            if (bladeLoad) SampleShovel(from, motion);
            else SamplePickaxe(from, motion);
        }

        void SampleShovel(Vector3 from, Vector3 motion)
        {
            if (insertedInto)
            {
                if (!insertedInto.enabled || Time.time - insertedAt > 1.8f ||
                    (previousTip - entryTip).sqrMagnitude > .36f)
                {
                    insertedInto = null;
                    downTravel = 0;
                    return;
                }

                lowestY = Mathf.Min(lowestY, previousTip.y);
                if (previousTip.y - lowestY < liftDistance || motion.y <= 0) return;
                if (site.TryScoop(insertedInto, out int layer))
                {
                    load = layer;
                    soilOnBlade[layer].enabled = true;
                    bladeUpAtLoading = bladeLoad.up;
                    loadedAt = Time.time;
                    Pulse(.13f, .032f);
                }
                ResetGesture();
                return;
            }

            TrackDescent(motion.y);
            if (downTravel >= insertionDistance && motion.y / Time.deltaTime < -.12f &&
                site.TryContactSoil(from, tip.position, out var hit))
            {
                insertedInto = hit;
                entryTip = previousTip;
                lowestY = previousTip.y;
                insertedAt = Time.time;
            }
        }

        void SamplePickaxe(Vector3 from, Vector3 motion)
        {
            if (strikeNeedsLift)
            {
                upwardTravel = Mathf.Max(0, upwardTravel + motion.y);
                if (upwardTravel >= .07f) strikeNeedsLift = false;
                return;
            }

            TrackDescent(motion.y);
            if (downTravel < strikeDistance || motion.y / Time.deltaTime > -strikeSpeed ||
                Time.time - hitAt < .22f || !site.TryStrikeRock(from, tip.position)) return;
            hitAt = Time.time;
            strikeNeedsLift = true;
            upwardTravel = downTravel = 0;
            Pulse(.32f, .045f);
        }

        void TrackDescent(float vertical)
        {
            downTravel = vertical > .003f ? 0 : Mathf.Max(0, downTravel - vertical);
        }

        void Dump()
        {
            site.Spill(bladeLoad.position, bladeLoad.up, tip.position, load);
            soilOnBlade[load].enabled = false;
            load = -1;
            ResetGesture();
        }

        void Pulse(float amplitude, float duration)
        {
            if (hand) hand.SendHapticImpulse(amplitude, duration);
        }
    }
}
