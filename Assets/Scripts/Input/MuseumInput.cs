using System;
using System.Linq;
using FossilAR.Analysis;
using FossilAR.UI.Analysis;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;

namespace FossilAR.Locomotion
{
    [DisallowMultipleComponent]
    public sealed class MuseumInput : MonoBehaviour
    {
        [SerializeField] InputActionAsset actions;
        [SerializeField] FossilAnalysisController scanner;

        InputActionAsset controls;
        InputAction analyze, close, recenter, leftStick, rightStick, speak;
        InputActionMap activeMap;
        InputDevice voiceDevice;
        LocomotionProvider[] locomotion = Array.Empty<LocomotionProvider>();
        bool[] enabledLocomotion;
        bool locomotionPaused;

        AnalysisPanel Analysis => scanner.resultUI;

        void Awake()
        {
            if (!actions || !scanner || !Analysis)
            {
                Debug.LogError("Museum Input richiede l'asset delle azioni e lo scanner di analisi.", this);
                enabled = false;
                return;
            }

            controls = Instantiate(actions);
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

        void Start() => SyncContext();

        // Il pannello può aprirsi o chiudersi leggendo un comando, quindi ricontrolla la mappa a fine frame.
        void Update()
        {
            SyncContext();
            if (activeMap == analyze.actionMap)
            {
                if (analyze.WasPressedThisFrame() && scanner.isActiveAndEnabled)
                    scanner.ScanHeldFossil();
            }
            else
            {
                ReadAnalysisInput();
            }

            SyncContext();
        }

        void ReadAnalysisInput()
        {
            if (close.WasPressedThisFrame())
            {
                Analysis.CloseResult();
                return;
            }

            if (recenter.WasPressedThisFrame()) Analysis.Recenter();
            ReadVoiceInput();
            Analysis.SetStickInput(leftStick.ReadValue<Vector2>(), rightStick.ReadValue<Vector2>());
        }

        // Cancella la registrazione se si scollega il controller che ha avviato la domanda.
        void ReadVoiceInput()
        {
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
        }

        // Attiva i comandi adatti allo stato del pannello di analisi.
        void SyncContext()
        {
            var next = Analysis.IsVisible ? close.actionMap : analyze.actionMap;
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

        // Al ritorno in esplorazione ripristina solo i provider che erano abilitati.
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
            }
        }

        void OnDestroy()
        {
            if (controls) Destroy(controls);
        }
    }
}
