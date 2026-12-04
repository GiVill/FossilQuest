using System;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;

namespace FossilAR.Locomotion
{
    [DisallowMultipleComponent]
    public sealed class MuseumInput : MonoBehaviour, IXRSelectFilter
    {
        [SerializeField] InputActionAsset actions;
        [SerializeField] MuseumWelcomeScreen introduction;
        [SerializeField] FossilModelScanner scanner;

        InputActionAsset controls;
        InputAction advance, analyze, close, recenter, leftStick, rightStick, speak;
        InputActionMap activeMap;
        InputDevice voiceDevice;
        LocomotionProvider[] locomotion = Array.Empty<LocomotionProvider>();
        bool[] enabledLocomotion;
        bool locomotionPaused;

        bool IntroOpen => introduction && introduction.isActiveAndEnabled;
        FossilMuseumPreview Analysis => scanner.resultUI;
        public bool canProcess => isActiveAndEnabled && controls && IntroOpen;
        public bool Process(IXRSelectInteractor hand, IXRSelectInteractable target) =>
            hand.interactablesSelected.Contains(target);

        void Awake()
        {
            if (!actions || !scanner || !Analysis)
            {
                Debug.LogError("Museum Input richiede l'asset delle azioni e lo scanner di analisi.", this);
                enabled = false;
                return;
            }

            controls = Instantiate(actions);
            advance = controls.FindAction("Introduction/Continue", true);
            analyze = controls.FindAction("Exploration/Analyze", true);
            close = controls.FindAction("Analysis/Close", true);
            recenter = controls.FindAction("Analysis/Recenter", true);
            leftStick = controls.FindAction("Analysis/Left Stick", true);
            rightStick = controls.FindAction("Analysis/Right Stick", true);
            speak = controls.FindAction("Analysis/Speak", true);

            var origin = Analysis.centerEye ? Analysis.centerEye.GetComponentInParent<XROrigin>() : null;
            if (origin)
                locomotion = origin.GetComponentsInChildren<LocomotionProvider>(true)
                    .Where(provider => provider is not GravityProvider).ToArray();
            enabledLocomotion = new bool[locomotion.Length];
        }

        void OnEnable()
        {
            if (!controls) return;
            foreach (var hand in scanner.hands)
                if (hand) hand.selectFilters.Add(this);
        }

        void Start() => SyncContext();

        void Update()
        {
            SyncContext();
            if (activeMap == advance.actionMap)
            {
                if (advance.WasPressedThisFrame()) introduction.Advance();
            }
            else if (activeMap == analyze.actionMap)
            {
                if (analyze.WasPressedThisFrame() && scanner.isActiveAndEnabled)
                    scanner.ScanHeldFossil();
            }
            else if (close.WasPressedThisFrame())
            {
                Analysis.CloseResult();
            }
            else
            {
                if (recenter.WasPressedThisFrame()) Analysis.Recenter();
                if (voiceDevice != null && (!voiceDevice.added || !voiceDevice.enabled))
                {
                    voiceDevice = null;
                    scanner.CancelVoiceQuestion();
                }
                if (speak.WasPressedThisFrame())
                {
                    voiceDevice = speak.activeControl?.device;
                    if (voiceDevice != null) scanner.BeginVoiceQuestion();
                }
                if (voiceDevice != null && speak.WasReleasedThisFrame())
                {
                    voiceDevice = null;
                    scanner.EndVoiceQuestion();
                }
                Analysis.SetStickInput(leftStick.ReadValue<Vector2>(), rightStick.ReadValue<Vector2>());
            }

            SyncContext();
        }

        void SyncContext()
        {
            var next = IntroOpen ? advance.actionMap : Analysis.IsVisible ? close.actionMap : analyze.actionMap;
            if (next == activeMap) return;
            if (activeMap == close.actionMap)
            {
                voiceDevice = null;
                scanner.CancelVoiceQuestion();
            }
            activeMap?.Disable();
            activeMap = next;
            activeMap.Enable();
            SetLocomotionPaused(next != analyze.actionMap);
        }

        void SetLocomotionPaused(bool paused)
        {
            if (paused == locomotionPaused) return;
            for (int i = 0; i < locomotion.Length; i++)
            {
                var provider = locomotion[i];
                if (!provider) continue;
                if (paused) enabledLocomotion[i] = provider.enabled;
                provider.enabled = !paused && enabledLocomotion[i];
            }
            locomotionPaused = paused;
        }

        void OnDisable()
        {
            if (!controls) return;
            activeMap?.Disable();
            activeMap = null;
            voiceDevice = null;
            SetLocomotionPaused(false);
            if (scanner)
            {
                scanner.CancelVoiceQuestion();
                if (Analysis) Analysis.SetStickInput(Vector2.zero, Vector2.zero);
                foreach (var hand in scanner.hands)
                    if (hand) hand.selectFilters.Remove(this);
            }
        }

        void OnDestroy()
        {
            if (controls) Destroy(controls);
        }
    }
}
