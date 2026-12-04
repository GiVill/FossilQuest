using UnityEngine;
using UnityEngine.XR;

namespace FossilAR.UI.StartMenu
{
    /// <summary>
    /// Anchors the StartMenu spatial stage directly in front of the user's tracked head pose at launch,
    /// waiting for genuine XR head tracking (so it never locks onto floor origin y=0 during Quest Link startup),
    /// with gentle lazy recentering if the user turns far away.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StartMenuHeadAnchor : MonoBehaviour
    {
        [SerializeField] private Transform headTransform;
        [SerializeField, Min(0.8f)] private float distance = 1.85f;
        [SerializeField] private float heightOffset = 0.04f;
        [SerializeField, Range(0f, 1f)] private float settleDelay = 0.15f;
        [SerializeField, Range(0.5f, 5f)] private float trackingWaitTimeout = 2.5f;
        [SerializeField] private bool enableLazyRecenter = true;
        [SerializeField, Range(35f, 120f)] private float recenterAngleThreshold = 68f;
        [SerializeField, Min(1f)] private float recenterSmoothSpeed = 4.5f;

        private bool initialPlaced;
        private float elapsed;
        private float trackedStableTime;
        private float lastSnappedHeadY;
        private bool recentering;
        private Vector3 targetPosition;
        private Quaternion targetRotation;

        public void Configure(Transform head, float stageDistance = 1.85f, float yOffset = 0.04f)
        {
            headTransform = head;
            distance = stageDistance;
            heightOffset = yOffset;
        }

        private void Start()
        {
            if (!headTransform && Camera.main)
                headTransform = Camera.main.transform;

            // Place tentatively using a comfortable eye height until real HMD tracking arrives.
            if (headTransform)
                SnapToHead(useFallbackEyeHeightIfUntracked: true);
        }

        private void LateUpdate()
        {
            if (!headTransform)
            {
                if (Camera.main) headTransform = Camera.main.transform;
                else return;
            }

            elapsed += Time.unscaledDeltaTime;

            bool hasRealPose = HasValidTrackedHeadPose();
            if (!initialPlaced)
            {
                if (hasRealPose)
                {
                    // Continuously follow the arriving tracking pose for a short settle window, then lock in.
                    SnapToHead(useFallbackEyeHeightIfUntracked: false);
                    trackedStableTime += Time.unscaledDeltaTime;
                    if (trackedStableTime >= settleDelay)
                        initialPlaced = true;
                }
                else if (!XRSettings.isDeviceActive && elapsed >= settleDelay)
                {
                    SnapToHead(useFallbackEyeHeightIfUntracked: true);
                    initialPlaced = true;
                }
                else if (elapsed >= trackingWaitTimeout)
                {
                    SnapToHead(useFallbackEyeHeightIfUntracked: true);
                    initialPlaced = true;
                }
                return;
            }

            // If XR tracking/floor calibration jumps head height significantly after startup, re-snap immediately.
            if (hasRealPose && Mathf.Abs(headTransform.position.y - lastSnappedHeadY) > 0.32f)
            {
                SnapToHead(useFallbackEyeHeightIfUntracked: false);
                return;
            }

            if (!enableLazyRecenter)
                return;

            Vector3 flatForward = GetHorizontalForward(headTransform);
            Vector3 toStage = transform.position - headTransform.position;
            toStage.y = 0f;

            if (toStage.sqrMagnitude > 0.001f)
            {
                float angle = Vector3.Angle(flatForward, toStage.normalized);
                if (angle > recenterAngleThreshold)
                {
                    ComputeTargetPose(out targetPosition, out targetRotation, useFallbackEyeHeightIfUntracked: false);
                    recentering = true;
                }
            }

            if (recentering)
            {
                float t = 1f - Mathf.Exp(-recenterSmoothSpeed * Time.unscaledDeltaTime);
                transform.position = Vector3.Lerp(transform.position, targetPosition, t);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, t);

                if (Vector3.Distance(transform.position, targetPosition) < 0.01f &&
                    Quaternion.Angle(transform.rotation, targetRotation) < 0.5f)
                {
                    transform.SetPositionAndRotation(targetPosition, targetRotation);
                    lastSnappedHeadY = headTransform.position.y;
                    recentering = false;
                }
            }
        }

        public void SnapToHead(bool useFallbackEyeHeightIfUntracked = false)
        {
            if (!headTransform) return;
            ComputeTargetPose(out targetPosition, out targetRotation, useFallbackEyeHeightIfUntracked);
            transform.SetPositionAndRotation(targetPosition, targetRotation);
            lastSnappedHeadY = headTransform.position.y;
            recentering = false;
        }

        private bool HasValidTrackedHeadPose()
        {
            if (!headTransform) return false;
            // On Quest / Quest Link, untracked startup frames sit at local (0,0,0) before floor-level height (~1.1-1.8m) arrives.
            return headTransform.localPosition.y > 0.35f || headTransform.position.y > 0.35f;
        }

        private void ComputeTargetPose(out Vector3 position, out Quaternion rotation, bool useFallbackEyeHeightIfUntracked)
        {
            Vector3 headPos = headTransform.position;
            if (useFallbackEyeHeightIfUntracked && headPos.y < 0.35f)
                headPos.y = 1.45f;

            Vector3 flatForward = GetHorizontalForward(headTransform);
            position = headPos + flatForward * distance + Vector3.up * heightOffset;
            // Front of the Canvas and 3D logo faces -Z, so LookRotation(flatForward) makes the stage face the viewer.
            rotation = Quaternion.LookRotation(flatForward, Vector3.up);
        }

        private static Vector3 GetHorizontalForward(Transform source)
        {
            Vector3 forward = source.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f)
            {
                forward = source.up;
                forward.y = 0f;
            }
            return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        }
    }
}
