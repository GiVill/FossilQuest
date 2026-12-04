using System;

namespace FossilAR.Excavation
{
    public enum DigMotion { DownwardStrike, Sweeping }

    // Independent of XR/physics so motion filtering can be checked without a headset.
    public sealed class DigStrokeTracker
    {
        public DigMotion Motion = DigMotion.DownwardStrike;
        public float MinimumSpeed = .2f;
        public float StrokeDistance = .06f;
        public float LiftToRearm = .05f;
        public float Cooldown = .3f;
        public float MaximumSampleDistance = .5f;
        bool wasHeld, needsLift;
        float distance, lift, lastStroke = float.NegativeInfinity;

        public void Reset()
        {
            wasHeld = needsLift = false;
            distance = lift = 0;
            lastStroke = float.NegativeInfinity;
        }

        public bool Sample(float movement, float downward, float deltaTime, bool held, bool intersectsZone, float now,
            bool contact = true)
        {
            if (!held) { Reset(); return false; }
            if (!wasHeld) { wasHeld = true; return false; }
            if (deltaTime <= 0 || deltaTime > .25f || float.IsNaN(movement) ||
                float.IsInfinity(movement) || movement > MaximumSampleDistance)
            { distance = lift = 0; return false; }
            if (movement / deltaTime < MinimumSpeed) return false;
            if (needsLift)
            {
                lift = downward < 0 ? lift - downward : 0;
                if (lift >= LiftToRearm) { needsLift = false; distance = lift = 0; }
                return false;
            }
            if (!intersectsZone || now - lastStroke < Cooldown) { distance = 0; return false; }
            if (Motion == DigMotion.DownwardStrike)
                distance = downward > 0 ? distance + downward : 0;
            else
                distance += movement;
            if (distance < StrokeDistance || !contact) return false;
            distance = lift = 0;
            needsLift = Motion == DigMotion.DownwardStrike;
            lastStroke = now;
            return true;
        }
    }
}
