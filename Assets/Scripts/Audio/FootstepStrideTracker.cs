using UnityEngine;

namespace FossilAR.Audio
{
    /// <summary>
    /// Pure distance-based VR stride accumulator, testable without a Unity scene.
    /// Rejects tracking/teleport jumps, stationary sway, and snap-turn artifacts.
    /// </summary>
    public sealed class FootstepStrideTracker
    {
        public float StrideDistance = 0.88f;
        public float MinimumWalkSpeed = 0.40f;
        public float MaxFrameDisplacement = 0.45f;
        public float MaxVerticalStepDelta = 0.25f;
        public float IdleResetDelay = 0.20f;

        private bool hasPrevious;
        private Vector3 previousPosition;
        private float accumulatedDistance;
        private float idleTime;
        private int footSide = -1;

        public float AccumulatedDistance => accumulatedDistance;

        public void Reset()
        {
            hasPrevious = false;
            accumulatedDistance = 0f;
            idleTime = 0f;
        }

        /// <summary>
        /// Advances the tracker with the current world-space head/listener position.
        /// Returns true when a footstep should trigger and outputs side (-1 = left, +1 = right).
        /// </summary>
        public bool Sample(Vector3 currentPosition, float deltaTime, bool isActive, out int side)
        {
            side = 0;

            if (!isActive || deltaTime <= 0f || deltaTime > 0.25f)
            {
                Reset();
                return false;
            }

            if (!hasPrevious)
            {
                previousPosition = currentPosition;
                hasPrevious = true;
                return false;
            }

            Vector3 delta = currentPosition - previousPosition;
            previousPosition = currentPosition;

            float verticalDelta = Mathf.Abs(delta.y);
            float horizontalDistance = Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z);

            if (float.IsNaN(horizontalDistance) || float.IsInfinity(horizontalDistance) ||
                horizontalDistance > MaxFrameDisplacement || verticalDelta > MaxVerticalStepDelta)
            {
                accumulatedDistance = 0f;
                idleTime = 0f;
                return false;
            }

            float horizontalSpeed = horizontalDistance / deltaTime;
            if (horizontalSpeed < MinimumWalkSpeed)
            {
                idleTime += deltaTime;
                if (idleTime >= IdleResetDelay)
                    accumulatedDistance = 0f;
                return false;
            }

            idleTime = 0f;
            accumulatedDistance += horizontalDistance;

            float stride = Mathf.Max(0.2f, StrideDistance);
            if (accumulatedDistance < stride)
                return false;

            accumulatedDistance %= stride;
            footSide = -footSide;
            side = footSide;
            return true;
        }
    }
}
