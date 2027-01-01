using System;

namespace Hp2.Models
{
    internal enum MarkContact { KeepHeight, Stand, CheckFall }

    internal struct GroundHeight
    {
        // An instant FlyTo can stage a walking pawn at a navigation point with
        // a different cylinder height. A distant aerial mark stays airborne.
        internal static MarkContact AtMark(bool teleport, bool preserveHeight, bool supported) =>
            preserveHeight ? MarkContact.KeepHeight : supported ? MarkContact.Stand :
            teleport ? MarkContact.CheckFall : MarkContact.KeepHeight;

        // Presentation only. The collision cylinder always stays on the real tread.
        private bool initialized;
        private float previous, height, velocity;

        internal float Follow(float target, float dt, bool walking)
        {
            if (!initialized || !walking || Math.Abs(target - previous) > .635f)
            {
                initialized = walking;
                height = target;
                velocity = 0;
            }
            previous = target;
            // Exact critically damped spring for a constant target over this frame.
            const float rate = 28f;
            float decay = (float)Math.Exp(-rate * dt);
            float error = height - target;
            float change = (velocity + rate * error) * dt;
            velocity = (velocity - rate * change) * decay;
            height = target + (error + change) * decay;
            return height;
        }

        internal static float Climb(float previousRise, float authoredRise, float rise, float t, float dt)
        {
            // Preserve the authored timing inside a monotone envelope, including
            // the seam between climb96start and climb96end.
            float lower = Math.Max(previousRise, rise * (1f - 2f * (1f - t)));
            float upper = Math.Min(rise, previousRise + 4f * dt);
            return Math.Max(lower, Math.Min(upper, authoredRise));
        }
    }
}
