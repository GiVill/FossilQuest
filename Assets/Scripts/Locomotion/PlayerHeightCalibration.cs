using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;

namespace FossilAR.Locomotion
{
    /// <summary>
    /// Calibrazione automatica ibrida dell'altezza del giocatore XR:
    /// - Forza TrackingOriginMode.Floor dopo l'inizializzazione OpenXR.
    /// - In piedi (altezza reale dentro [standingMinHeight, standingMaxHeight]): mantiene scala 1:1 (offset 0).
    /// - Seduto, utente sotto soglia o fallback su Device/Guardian sfasato: porta gli occhi a targetEyeHeight.
    /// - Se l'utente parte seduto (boost attivo) e poi si alza in piedi, azzera progressivamente l'offset
    ///   per evitare di ritrovarsi fuori scala (~2,3 m), senza alterare l'accovacciamento 1:1 negli scavi.
    /// - Non applica offset fittizi finché il visore non è effettivamente indossato e tracciato.
    /// - Si ricalibra automaticamente al Recenter del visore (tasto Meta) e al rientro nel focus.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerHeightCalibration : MonoBehaviour
    {
        private const float SeatedHeadroomMeters = 0.08f;

        [Header("Riferimenti")]
        [SerializeField] private XROrigin origin;

        [Header("Taratura ibrida (metri)")]
        [Tooltip("Altezza occhi target dal pavimento quando si è seduti, sotto soglia o in modalità Device (~1,58 m = persona alta ~1,70 m).")]
        [SerializeField, Min(1.0f)] private float targetEyeHeight = 1.58f;

        [Tooltip("Sotto questa quota occhi HMD (in Floor mode) il giocatore viene considerato seduto e portato a targetEyeHeight.")]
        [SerializeField, Min(0.8f)] private float standingMinHeight = 1.38f;

        [Tooltip("Sopra questa quota occhi HMD (in Floor mode) viene applicata una correzione di sicurezza verso targetEyeHeight.")]
        [SerializeField, Min(1.6f)] private float standingMaxHeight = 2.00f;

        [Header("Stabilizzazione avvio / recenter")]
        [SerializeField, Range(0.05f, 1.5f)] private float settleDuration = 0.25f;
        [SerializeField, Range(0.5f, 5.0f)] private float maxWaitDuration = 3.0f;

        private readonly List<XRInputSubsystem> activeSubsystems = new();
        private readonly HashSet<XRInputSubsystem> subscribedSubsystems = new();

        private Coroutine calibrationRoutine;
        private float stableTime;
        private bool wasFocused = true;
        private bool hasLastUserPresence;
        private bool lastUserPresence;
        private bool pendingCalibration;

        public float AppliedOffsetY { get; private set; }
        public float LastMeasuredHeadY { get; private set; }
        public TrackingOriginModeFlags ActiveTrackingMode { get; private set; }
        public bool IsCalibrated { get; private set; }

        private void Awake()
        {
            if (!origin)
                origin = GetComponent<XROrigin>();

            if (origin)
            {
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                origin.CameraYOffset = targetEyeHeight;
            }
        }

        private void OnEnable()
        {
            BindInputSubsystems();
        }

        private void Start()
        {
            Recalibrate();
        }

        private void OnDisable()
        {
            if (calibrationRoutine != null)
            {
                StopCoroutine(calibrationRoutine);
                calibrationRoutine = null;
            }
            pendingCalibration = false;
            UnbindInputSubsystems();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && !wasFocused && isActiveAndEnabled)
                Recalibrate();
            wasFocused = hasFocus;
        }

        private void Update()
        {
            if (!XRSettings.isDeviceActive)
                return;

            // Se l'avvio è scaduto prima che il visore fosse indossato, calibra appena diventa pronto.
            if (pendingCalibration && calibrationRoutine == null && Application.isFocused && IsHeadReadyForCalibration())
            {
                pendingCalibration = false;
                Recalibrate();
                return;
            }

            // Se l'utente aveva un boost da seduto (offset > 0) e poi si alza in piedi,
            // riduce subito l'offset verso 0 per mantenere scala 1:1 credibile senza mai superare il soffitto.
            if (IsCalibrated &&
                calibrationRoutine == null &&
                ActiveTrackingMode == TrackingOriginModeFlags.Floor &&
                AppliedOffsetY > 0.001f &&
                origin && origin.Camera && origin.CameraFloorOffsetObject)
            {
                float hmdY = origin.Camera.transform.localPosition.y;
                float ceiling = targetEyeHeight + SeatedHeadroomMeters;
                if (hmdY + AppliedOffsetY > ceiling)
                {
                    float clamped = Mathf.Max(0f, ceiling - hmdY);
                    if (hmdY >= standingMinHeight)
                        clamped = Mathf.Min(clamped, Mathf.Max(0f, targetEyeHeight - hmdY));

                    if (clamped < AppliedOffsetY - 0.001f)
                        SetOffsetY(clamped);
                }
            }

            InputDevice head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (!head.isValid || !head.TryGetFeatureValue(CommonUsages.userPresence, out bool present))
                return;

            if (hasLastUserPresence && !lastUserPresence && present)
                Recalibrate();

            lastUserPresence = present;
            hasLastUserPresence = true;
        }

        [ContextMenu("Ricalibra altezza")]
        public void Recalibrate()
        {
            if (!isActiveAndEnabled)
                return;

            if (calibrationRoutine != null)
                StopCoroutine(calibrationRoutine);

            pendingCalibration = false;
            calibrationRoutine = StartCoroutine(CalibrateRoutine());
        }

        private IEnumerator CalibrateRoutine()
        {
            if (!origin)
                origin = GetComponent<XROrigin>();

            if (!origin || !origin.Camera || !origin.CameraFloorOffsetObject)
            {
                Debug.LogWarning("PlayerHeightCalibration: XROrigin, Camera o CameraFloorOffsetObject mancanti.", this);
                calibrationRoutine = null;
                yield break;
            }

            float elapsed = 0f;
            stableTime = 0f;
            bool floorChecked = false;
            bool headSettled = false;

            while (elapsed < maxWaitDuration)
            {
                BindInputSubsystems();

                if (!XRSettings.isDeviceActive)
                {
                    stableTime += Time.unscaledDeltaTime;
                    if (stableTime >= settleDuration)
                    {
                        headSettled = true;
                        break;
                    }
                }
                else if (Application.isFocused && IsHeadReadyForCalibration())
                {
                    if (!floorChecked)
                    {
                        floorChecked = true;
                        if (TryEnsureFloorOrigin())
                        {
                            stableTime = 0f;
                            elapsed += Time.unscaledDeltaTime;
                            yield return null;
                            continue;
                        }
                    }

                    stableTime += Time.unscaledDeltaTime;
                    if (stableTime >= settleDuration)
                    {
                        headSettled = true;
                        break;
                    }
                }
                else
                {
                    stableTime = 0f;
                }

                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            if (XRSettings.isDeviceActive && !headSettled && !IsHeadReadyForCalibration())
            {
                // Visore ancora non indossato/tracciato (es. appena lanciato via USB): non applicare offset falsati.
                SetOffsetY(0f);
                ActiveTrackingMode = GetCurrentTrackingMode();
                IsCalibrated = false;
                pendingCalibration = true;
                calibrationRoutine = null;
                yield break;
            }

            ApplyHybridOffset();
            calibrationRoutine = null;
        }

        private bool IsHeadReadyForCalibration()
        {
            InputDevice head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (head.isValid)
            {
                if (head.TryGetFeatureValue(CommonUsages.userPresence, out bool present) && !present)
                    return false;

                if (head.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked))
                    return tracked;
            }

            return origin.Camera.transform.localPosition.sqrMagnitude > 0.0001f;
        }

        private bool TryEnsureFloorOrigin()
        {
            bool requestedChange = false;
            SubsystemManager.GetSubsystems(activeSubsystems);

            for (int i = 0; i < activeSubsystems.Count; i++)
            {
                var subsystem = activeSubsystems[i];
                if (subsystem == null || !subsystem.running)
                    continue;

                var current = subsystem.GetTrackingOriginMode();
                var supported = subsystem.GetSupportedTrackingOriginModes();
                if (current != TrackingOriginModeFlags.Floor && (supported & TrackingOriginModeFlags.Floor) != 0)
                {
                    if (subsystem.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor))
                        requestedChange = true;
                }
            }

            return requestedChange;
        }

        private void ApplyHybridOffset()
        {
            TrackingOriginModeFlags mode = GetCurrentTrackingMode();
            float hmdY = origin.Camera.transform.localPosition.y;
            float offsetY;

            if (!XRSettings.isDeviceActive)
            {
                offsetY = Mathf.Max(0f, targetEyeHeight - hmdY);
            }
            else if (mode == TrackingOriginModeFlags.Floor)
            {
                bool inStandingRange = hmdY >= standingMinHeight && hmdY <= standingMaxHeight;
                offsetY = inStandingRange ? 0f : (targetEyeHeight - hmdY);
            }
            else
            {
                offsetY = targetEyeHeight - hmdY;
            }

            offsetY = Mathf.Clamp(offsetY, -1.0f, 1.5f);
            SetOffsetY(offsetY);

            ActiveTrackingMode = mode;
            LastMeasuredHeadY = hmdY;
            IsCalibrated = true;

            Debug.Log(
                $"PlayerHeightCalibration: mode={mode}, hmdY={hmdY:0.00}m, offsetY={offsetY:+0.00;-0.00;0.00}m, eyeHeight={hmdY + offsetY:0.00}m",
                this);
        }

        private void SetOffsetY(float offsetY)
        {
            if (!origin || !origin.CameraFloorOffsetObject)
                return;

            Transform offsetTransform = origin.CameraFloorOffsetObject.transform;
            Vector3 localPos = offsetTransform.localPosition;
            localPos.y = offsetY;
            offsetTransform.localPosition = localPos;
            AppliedOffsetY = offsetY;
        }

        private TrackingOriginModeFlags GetCurrentTrackingMode()
        {
            SubsystemManager.GetSubsystems(activeSubsystems);
            for (int i = 0; i < activeSubsystems.Count; i++)
            {
                var subsystem = activeSubsystems[i];
                if (subsystem != null && subsystem.running)
                    return subsystem.GetTrackingOriginMode();
            }

            return origin ? origin.CurrentTrackingOriginMode : TrackingOriginModeFlags.Unknown;
        }

        private void BindInputSubsystems()
        {
            SubsystemManager.GetSubsystems(activeSubsystems);
            for (int i = 0; i < activeSubsystems.Count; i++)
            {
                var subsystem = activeSubsystems[i];
                if (subsystem == null)
                    continue;

                if (!subsystem.running)
                    subsystem.Start();

                if (!subscribedSubsystems.Add(subsystem))
                    continue;

                subsystem.trackingOriginUpdated += OnTrackingOriginUpdated;
            }
        }

        private void UnbindInputSubsystems()
        {
            foreach (var subsystem in subscribedSubsystems)
            {
                if (subsystem != null)
                    subsystem.trackingOriginUpdated -= OnTrackingOriginUpdated;
            }
            subscribedSubsystems.Clear();
        }

        private void OnTrackingOriginUpdated(XRInputSubsystem subsystem)
        {
            if (!isActiveAndEnabled)
                return;

            // Se la calibrazione è già in corso (es. cambi di AppSpace all'avvio), attende nuova stabilizzazione.
            if (calibrationRoutine != null)
            {
                stableTime = 0f;
                return;
            }

            Recalibrate();
        }
    }
}
