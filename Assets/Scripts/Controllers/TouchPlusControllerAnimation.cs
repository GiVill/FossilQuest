using UnityEngine;
using UnityEngine.XR;

namespace FossilAR.Locomotion
{
    [DisallowMultipleComponent]
    public sealed class TouchPlusControllerAnimation : MonoBehaviour
    {
        [SerializeField] XRNode hand;
        [SerializeField] Transform visual;

        public XRNode Hand => hand;
        public Transform Visual => visual;

        static readonly int Primary = Animator.StringToHash("Button 1");
        static readonly int Secondary = Animator.StringToHash("Button 2");
        static readonly int Menu = Animator.StringToHash("Button 3");
        static readonly int Grip = Animator.StringToHash("Grip");
        static readonly int Trigger = Animator.StringToHash("Trigger");
        static readonly int StickX = Animator.StringToHash("Joy X");
        static readonly int StickY = Animator.StringToHash("Joy Y");

        Animator animator;

        void Awake()
        {
            if (visual)
                ControllerButtonHighlighter.Attach(gameObject, hand, visual);

            animator = visual ? visual.GetComponent<Animator>() : null;
            if (!animator || !animator.runtimeAnimatorController)
            {
                enabled = false;
                return;
            }
            animator.keepAnimatorStateOnDisable = true;
        }

        // Trasferisce gli input XR ai parametri delle animazioni del modello Touch Plus.
        void Update()
        {
            if (!animator || !animator.isActiveAndEnabled) return;
            var device = InputDevices.GetDeviceAtXRNode(hand);
            device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick);
            device.TryGetFeatureValue(CommonUsages.grip, out float grip);
            device.TryGetFeatureValue(CommonUsages.trigger, out float trigger);

            animator.SetFloat(Primary, Pressed(device, CommonUsages.primaryButton));
            animator.SetFloat(Secondary, Pressed(device, CommonUsages.secondaryButton));
            animator.SetFloat(Menu, Pressed(device, CommonUsages.menuButton));
            animator.SetFloat(Grip, grip);
            animator.SetFloat(Trigger, trigger);
            animator.SetFloat(StickX, stick.x);
            animator.SetFloat(StickY, stick.y);
        }

        static float Pressed(InputDevice device, InputFeatureUsage<bool> usage) =>
            device.TryGetFeatureValue(usage, out bool pressed) && pressed ? 1f : 0f;
    }
}
