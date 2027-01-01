using Hp2.Geometry;
using Hp2.Models;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class LedgeMount
    {
        private readonly CharacterController body;
        private readonly float limit;
        private const float MetresPerUnit = .0254f;
        private const float LandingClearance = 2f * MetresPerUnit;
        private Vector3 start, destination, feetOffset, animationCorrection;
        private float elapsed, duration, startClipDuration;
        private float settleElapsed, settleDuration;
        private Vector3 settleFeet, settleModelStart, settleModelTarget;
        private float settleDrop;
        private float rootOffset, visibleRise, frameDelta;
        internal float PlaybackDelta => frameDelta;
        private Collider support;
        private Transform feet;
        private CharacterModel model;
        private PlayableHarryVisual player;
        public bool Active { get; private set; }

        public LedgeMount(CharacterController body, float limit)
        {
            this.body = body;
            this.limit = limit;
        }

        public bool TryGetWall(ControllerColliderHit contact, Vector3 movement, out RaycastHit wall)
        {
            wall = default;
            var normal = contact.normal;
            if (!(contact.collider is MeshCollider) || normal.y <= -.1f || normal.y >= .7f ||
                Vector3.Dot(movement, normal) >= 0f)
                return false;

            // CharacterController contacts carry no triangle index. Probe the contacted
            // face on the same mesh to recover its Unreal BSP surface flag.
            float reach = Mathf.Max(body.skinWidth * 2f, LandingClearance);
            var ray = new Ray(contact.point + normal * reach, -normal);
            return contact.collider.Raycast(ray, out wall, 2f * reach) &&
                wall.normal.y > -.1f && wall.normal.y < .7f &&
                Vector3.Dot(body.transform.forward, wall.normal) < 0f && WorldGeometry.IsMountable(wall);
        }

        // The probe mask spans every layer, so without filtering it can land on
        // the rider's own capsule top and "mount" him onto his own head - the
        // ledge then tracks his body and the scripted ascent falls apart.
        private bool TryFindTop(Vector3 probe, out RaycastHit top)
        {
            var hits = Physics.RaycastAll(probe, Vector3.down, limit, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (hit.collider == body || hit.collider.transform.IsChildOf(body.transform)) continue;
                top = hit;
                return true;
            }
            top = default;
            return false;
        }

        public bool TryBegin(RaycastHit wall, PlayableHarryVisual visual, bool falling)
        {
            if (!visual || !visual.Model || limit <= 0f) return false;

            Vector3 origin = body.transform.position;
            Vector3 bottom = body.bounds.center - Vector3.up * (body.height * .5f);
            Vector3 inward = -Vector3.ProjectOnPlane(wall.normal, Vector3.up).normalized;
            float depth = Vector3.Dot(wall.point - bottom, inward) + body.radius + LandingClearance;
            Vector3 probe = bottom + inward * depth + Vector3.up * limit;
            if (!TryFindTop(probe, out var top))
                return false;
            float height = top.point.y - bottom.y;
            if (height <= (falling ? 0f : body.stepOffset) ||
                Vector3.Angle(top.normal, Vector3.up) > body.slopeLimit)
                return false;

            Vector3 lift = Vector3.up * (height + LandingClearance);
            Vector3 across = inward * depth;
            float radius = Mathf.Max(.01f, body.radius - body.skinWidth);
            Vector3 lower = bottom + Vector3.up * body.radius;
            Vector3 upper = bottom + Vector3.up * (body.height - body.radius);
            if (Physics.CapsuleCast(lower, upper, radius, Vector3.up, lift.magnitude, ~0, QueryTriggerInteraction.Ignore) ||
                Physics.CapsuleCast(lower + lift, upper + lift, radius, inward, depth, ~0, QueryTriggerInteraction.Ignore) ||
                Physics.CheckCapsule(lower + lift + across, upper + lift + across, radius, ~0, QueryTriggerInteraction.Ignore))
                return false;

            support = top.collider;
            start = support.transform.InverseTransformPoint(origin);
            destination = support.transform.InverseTransformPoint(origin + lift + across);
            body.transform.rotation = Quaternion.LookRotation(inward);
            player = visual;
            model = visual.Model;
            feet = model.transform.parent;
            feetOffset = feet.localPosition;
            rootOffset = model.Bones[0].position.y - origin.y;
            visibleRise = frameDelta = 0f;
            model.ActiveClimb = this;
            elapsed = 0;
            float uu = lift.y / MetresPerUnit;
            bool twoClips = uu >= 80f && !falling;
            string clip = uu < 48f ? "climb32" : uu < 80f ? "climb64" : twoClips ? "climb96start" : "climb96end";
            float animatedHeight = uu < 48f ? 32f : uu < 80f ? 64f : 96f;
            float tween = clip == "climb96end" ? .2f : 0f;
            // The Move bone supplies the authored displacement. Correct its nominal
            // rise and advance to match the ledge found by the collision probes.
            // With no resolvable clip there is no authored displacement at all:
            // track the body directly instead of leaving the model behind and
            // snapping it at End().
            float animatedAdvance = 30f;
            if (!model.PlaySequence(clip, tween: tween, holdAtEnd: true)) animatedHeight = animatedAdvance = 0f;
            animationCorrection = new Vector3(0f, lift.y - animatedHeight * MetresPerUnit,
                depth - animatedAdvance * MetresPerUnit);
            startClipDuration = twoClips ? model.SequenceDuration(clip) : 0f;
            // Never compress the ascent into a toss: hold a physical rise speed
            // (~1.75 m/s, the pace of the authored climb clips) even when the
            // clip is missing or shorter than the ledge actually found.
            duration = Mathf.Max(Mathf.Max(.35f, model.SequenceDuration(clip) + tween +
                (twoClips ? model.SequenceDuration("climb96end") : 0f)), lift.y / 1.75f);
            model.SetSurfaceContact(false);
            Active = true;
            Debug.Log($"MOUNT begin clip={clip} height={height:F3} start={origin:F3} dest={origin + lift + across:F3}");
            return true;
        }

        public void Advance(float dt)
        {
            frameDelta = dt;
            if (settleDuration > 0f)
            {
                float previous = settleElapsed;
                settleElapsed = Mathf.Min(settleDuration, previous + dt);
                float settle = Mathf.Clamp01(settleElapsed / settleDuration);
                float advance = (settleElapsed - previous) / settleDuration;
                // The capsule finished the pull-up just above the ledge. Seat it
                // during the same transition instead of falling onto the floor,
                // which would trigger the landing animation right after the climb.
                if (settleDrop > 0f) body.Move(Vector3.down * (settleDrop * advance));
                feet.localPosition = Vector3.Lerp(settleFeet, feetOffset, settle);
                model.transform.localPosition = Vector3.Lerp(settleModelStart, settleModelTarget, settle);
                if (settle >= 1f) FinishSettle();
                return;
            }
            if (!support || !support.enabled)
            {
                BeginSettle(body.transform.position);
                return;
            }
            elapsed += dt;
            if (startClipDuration > 0f && elapsed >= startClipDuration)
            {
                model.PlaySequence("climb96end", holdAtEnd: true);
                startClipDuration = 0f;
            }
            float t = Mathf.Clamp01(elapsed / duration);
            Vector3 from = support.transform.TransformPoint(start);
            Vector3 to = support.transform.TransformPoint(destination);
            Vector3 next = Vector3.Lerp(from, to, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.65f, 1f, t)));
            next.y = Mathf.Lerp(from.y, to.y, Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / .65f)));
            if (Vector3.Dot(next - to, from - to) <= 0f) next = to; // never overshoot past the ledge
            var collision = body.Move(next - body.transform.position);
            feet.localPosition = feetOffset + animationCorrection * t -
                body.transform.InverseTransformVector(body.transform.position - from);
            if ((collision & CollisionFlags.Above) != 0 || t >= 1f)
                BeginSettle(t >= 1f ? to - Vector3.up * (LandingClearance - body.skinWidth) : body.transform.position);
        }

        // Run after playback, so the correction uses this frame's actual pose.
        internal void AlignPose()
        {
            float dt = frameDelta;
            frameDelta = 0f;
            if (!support || settleDuration > 0f) return;
            float bottom = support.transform.TransformPoint(start).y + rootOffset;
            float rise = support.transform.TransformPoint(destination).y - LandingClearance +
                player.IdleRootOffset - bottom;
            float current = model.Bones[0].position.y;
            visibleRise = GroundHeight.Climb(visibleRise, current - bottom, rise,
                Mathf.Clamp01(elapsed / duration), dt);
            feet.position += Vector3.up * (bottom + visibleRise - current);
        }

        // The climb clip leaves the Move bone at the top of the ledge. Idle is
        // entered with a short pose tween from that held frame, so releasing the
        // feet correction immediately would fling the mesh upwards for the length
        // of the tween. Fade the correction in step with the pose instead: the
        // rendered character stays put while the skeleton settles into Idle.
        private void BeginSettle(Vector3 targetActor)
        {
            if (settleDuration > 0f) return;
            AlignPose();
            settleFeet = feet.localPosition;
            settleDrop = Mathf.Max(0f, body.transform.position.y - targetActor.y);
            settleModelStart = model.transform.localPosition;
            // Keep floor following disabled while the mount's feet offset is
            // active: Harry's model uses that helper transform as its floor
            // reference, so enabling it mid-climb would align against the
            // compensated pose. Compute the final grounded placement instead and
            // fade the model into it together with the feet correction.
            Vector3 finalFeet = targetActor + body.transform.TransformPoint(feetOffset) - body.transform.position;
            settleModelTarget = model.AlignedLocalPositionAt(finalFeet);
            settleElapsed = 0f;
            settleDuration = PlayableHarryVisual.MountSettleTween;
            player.ResumeAfterMount();
        }

        private void FinishSettle()
        {
            if (!Active) return;
            settleDuration = 0f;
            Active = false;
            model.ActiveClimb = null;
            feet.localPosition = feetOffset;
            model.transform.localPosition = settleModelTarget;
            model.SetSurfaceContact(true);
        }

        public void Cancel()
        {
            if (!Active) return;
            Active = false;
            if (model) model.ActiveClimb = null;
            settleDuration = 0f;
            if (feet) feet.localPosition = feetOffset;
        }
    }
}
