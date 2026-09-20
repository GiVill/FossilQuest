using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Meta.XR;
using UnityEngine;
using UnityEngine.XR;

namespace FossilRevive.Diagnostics
{
    // Created by the Editor integration; no scene or Android build changes required.
    public sealed class LinkDiagnosticsRecorder : MonoBehaviour
    {
        [Serializable]
        private sealed class Record
        {
            public string utc, kind, detail;
            public double uptimeSeconds;
            public int frame, displays, runningDisplays, inputs, runningInputs;
            public bool appFocused, ovrManagerPresent, hmdPresent, vrFocused, inputFocused;
            public bool headValid, trackingKnown, tracked, presenceKnown, userPresent;
            public int cameras, playingCameras, updatedCameras;
            public float averageFrameMs, worstFrameMs;
            public int framesOver50Ms, warnings, errors;
            public long managedBytes;
        }

        private readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
        private readonly List<XRInputSubsystem> inputs = new List<XRInputSubsystem>();
        private StreamWriter writer;
        private PassthroughCameraAccess[] cameras = Array.Empty<PassthroughCameraAccess>();
        private double nextSample, nextDiscovery, frameSeconds;
        private float worstFrame;
        private int frames, slowFrames, warnings, errors;
        private long writtenBytes;
        private bool subscribed;

        public void Begin(string folder)
        {
            try
            {
                Directory.CreateDirectory(folder);
                writer = new StreamWriter(new FileStream(Path.Combine(folder, "unity.jsonl"),
                    FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false))
                { AutoFlush = true };
                Subscribe();
                Emit("session_start", "Unity " + Application.unityVersion + "; " +
                    SystemInfo.graphicsDeviceName + "; " + SystemInfo.graphicsDeviceType);
                nextSample = Time.realtimeSinceStartupAsDouble + 1;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Link diagnostics could not start: " + exception.GetType().Name);
                Close();
            }
        }

        private void Update()
        {
            if (writer == null) return;
            float delta = Time.unscaledDeltaTime;
            frameSeconds += delta;
            worstFrame = Mathf.Max(worstFrame, delta);
            frames++;
            if (delta > 0.05f) slowFrames++;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now >= nextDiscovery)
            {
                cameras = FindObjectsByType<PassthroughCameraAccess>(FindObjectsSortMode.None);
                nextDiscovery = now + 5;
            }
            if (now < nextSample) return;
            Emit("sample");
            frames = slowFrames = warnings = errors = 0;
            frameSeconds = worstFrame = 0;
            nextSample = now + 1;
        }

        public void Mark() => Emit("user_marker", "User reported a Link problem");

        private void Emit(string kind, string detail = "")
        {
            if (writer == null) return;
            try
            {
                var record = new Record
                {
                    utc = DateTime.UtcNow.ToString("O"), kind = kind, detail = detail,
                    uptimeSeconds = Time.realtimeSinceStartupAsDouble, frame = Time.frameCount,
                    appFocused = Application.isFocused,
                    averageFrameMs = frames > 0 ? (float)(frameSeconds * 1000 / frames) : 0,
                    worstFrameMs = worstFrame * 1000, framesOver50Ms = slowFrames,
                    warnings = warnings, errors = errors, managedBytes = GC.GetTotalMemory(false)
                };
                displays.Clear(); inputs.Clear();
                SubsystemManager.GetSubsystems(displays);
                SubsystemManager.GetSubsystems(inputs);
                record.displays = displays.Count; record.inputs = inputs.Count;
                foreach (var display in displays) if (display.running) record.runningDisplays++;
                foreach (var input in inputs) if (input.running) record.runningInputs++;
                var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
                record.headValid = head.isValid;
                record.trackingKnown = head.TryGetFeatureValue(CommonUsages.isTracked, out record.tracked);
                record.presenceKnown = head.TryGetFeatureValue(CommonUsages.userPresence, out record.userPresent);
                record.ovrManagerPresent = OVRManager.instance != null;
                if (record.ovrManagerPresent)
                {
                    record.hmdPresent = OVRManager.isHmdPresent;
                    record.vrFocused = OVRManager.hasVrFocus;
                    record.inputFocused = OVRManager.hasInputFocus;
                }
                foreach (var camera in cameras)
                {
                    if (!camera || !camera.isActiveAndEnabled) continue;
                    record.cameras++;
                    if (camera.IsPlaying) record.playingCameras++;
                    if (camera.IsUpdatedThisFrame) record.updatedCameras++;
                }
                string json = JsonUtility.ToJson(record);
                writer.WriteLine(json);
                writtenBytes += Encoding.UTF8.GetByteCount(json) + 1;
                if (writtenBytes > 16 * 1024 * 1024) Close();
            }
            catch (Exception)
            {
                // Diagnostics must never break the experience or recurse through Unity logging.
                Close();
            }
        }

        private void Subscribe()
        {
            subscribed = true;
            Application.logMessageReceived += OnLog;
            OVRManager.HMDAcquired += HmdAcquired;
            OVRManager.HMDLost += HmdLost;
            OVRManager.HMDMounted += HmdMounted;
            OVRManager.HMDUnmounted += HmdUnmounted;
            OVRManager.VrFocusAcquired += VrFocusAcquired;
            OVRManager.VrFocusLost += VrFocusLost;
            OVRManager.InputFocusAcquired += InputFocusAcquired;
            OVRManager.InputFocusLost += InputFocusLost;
            OVRManager.TrackingAcquired += TrackingAcquired;
            OVRManager.TrackingLost += TrackingLost;
        }

        private void OnLog(string message, string stack, LogType type)
        {
            // Counts only: application logs may contain API credentials or photo responses.
            if (type == LogType.Warning) warnings++;
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++;
        }
        private void HmdAcquired() => Emit("hmd_acquired");
        private void HmdLost() => Emit("hmd_lost");
        private void HmdMounted() => Emit("hmd_mounted");
        private void HmdUnmounted() => Emit("hmd_unmounted");
        private void VrFocusAcquired() => Emit("vr_focus_acquired");
        private void VrFocusLost() => Emit("vr_focus_lost");
        private void InputFocusAcquired() => Emit("input_focus_acquired");
        private void InputFocusLost() => Emit("input_focus_lost");
        private void TrackingAcquired() => Emit("tracking_acquired");
        private void TrackingLost() => Emit("tracking_lost");
        private void OnApplicationFocus(bool focused) => Emit("application_focus", focused.ToString());
        private void OnApplicationPause(bool paused) => Emit("application_pause", paused.ToString());
        private void OnApplicationQuit() { Emit("application_quit"); Close(); }
        private void OnDestroy() { Emit("recorder_stopped"); Close(); }

        private void Close()
        {
            if (subscribed)
            {
                subscribed = false;
                Application.logMessageReceived -= OnLog;
                OVRManager.HMDAcquired -= HmdAcquired; OVRManager.HMDLost -= HmdLost;
                OVRManager.HMDMounted -= HmdMounted; OVRManager.HMDUnmounted -= HmdUnmounted;
                OVRManager.VrFocusAcquired -= VrFocusAcquired; OVRManager.VrFocusLost -= VrFocusLost;
                OVRManager.InputFocusAcquired -= InputFocusAcquired; OVRManager.InputFocusLost -= InputFocusLost;
                OVRManager.TrackingAcquired -= TrackingAcquired; OVRManager.TrackingLost -= TrackingLost;
            }
            var oldWriter = writer;
            writer = null;
            try { oldWriter?.Dispose(); } catch (IOException) { }
        }
    }
}
