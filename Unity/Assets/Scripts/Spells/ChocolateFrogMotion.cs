using System;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Player;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class ChocolateFrogMotion : MonoBehaviour, IMapCheckpoint
    {
        private enum Phase { Croak, Breath, Crouch, Hop }
        private const float Unit = .0254f;

        [Serializable] private sealed class Snapshot
        {
            public Phase phase;
            public float remaining, hopElapsed, hopDuration, evadeWait;
            public int escapes;
            public bool hasHome, planned, hopping;
            public Vector3 home, from, to;
        }

        private CharacterModel model;
        private PickupFlight pickup;
        private Rigidbody body;
        private Collider world;
        private CharacterController player;
        private bool placed;
        private bool planned, hopping;
        private Phase phase;
        private float nextAt;
        private float hopRadius, hopSeconds, hopDuration, hopAt, halfHeight, evadeAt;
        private int escapes;
        private Vector3 home, hopFrom, hopTo;

        internal static bool IsFrog(string type) => string.Equals(type, "ChocolateFrog", StringComparison.OrdinalIgnoreCase);

        internal static ChocolateFrogMotion Install(Transform actor, CharacterModel model, ActorProperties data,
            Collider world, CharacterController player, bool placed)
        {
            var motion = actor.gameObject.AddComponent<ChocolateFrogMotion>();
            motion.model = model;
            motion.placed = placed;
            motion.world = world;
            motion.player = player;
            motion.body = actor.GetComponent<Rigidbody>();
            motion.home = actor.position;
            motion.hopRadius = data.FrogJumpRadius;
            motion.hopSeconds = data.FrogJumpSeconds;
            motion.halfHeight = data.CollisionHeight;
            motion.Play(Phase.Croak);
            return motion;
        }

        private void Start() => pickup = GetComponent<PickupFlight>();

        private void Update()
        {
            if (pickup && pickup.Busy) return;
            if (hopping)
            {
                AdvanceHop();
                if (hopping) return;
            }
            if (phase != Phase.Hop && TryEvade()) return;
            if (Time.time < nextAt) return;
            if (phase == Phase.Crouch) escapes = 0;
            Play(phase == Phase.Hop ? Phase.Croak : phase + 1);
        }

        private void Play(Phase next)
        {
            phase = next;
            float delay;
            switch (phase)
            {
                case Phase.Croak:
                    model.PlaySequence("croak", tween: .2f, holdAtEnd: true);
                    delay = .2f + model.SequenceDuration("croak");
                    break;
                case Phase.Breath:
                    const float rate = .6f;
                    model.PlaySequence("Breath", true, rate, .2f);
                    float cycle = model.SequenceDuration("Breath", loop: true) / rate;
                    delay = .2f;
                    if (cycle > 0f)
                    {
                        int cycles = Mathf.Max(1, Mathf.CeilToInt(UnityEngine.Random.Range(0f, 3f) / cycle));
                        delay += cycles * cycle;
                    }
                    break;
                case Phase.Crouch:
                    planned = TryPlanHop();
                    model.PlaySequence("trans2hop2", tween: .2f, holdAtEnd: true);
                    delay = 7f / 30f;
                    break;
                default:
                    model.PlaySequence("hop2", tween: .05f, holdAtEnd: true);
                    delay = Mathf.Max(.2f, .05f + model.SequenceDuration("hop2"));
                    if (planned && !BodyInMotion)
                    {
                        hopping = true;
                        hopFrom = transform.position;
                        hopAt = Time.time;
                        delay = Mathf.Max(delay, hopDuration);
                        model.SetSurfaceContact(false);
                        PauseBody();
                    }
                    planned = false;
                    break;
            }
            nextAt = Time.time + delay;
        }

        private bool BodyInMotion => body && !body.isKinematic && body.linearVelocity.sqrMagnitude > .04f;

        private bool TryEvade()
        {
            if (!player || !player.enabled || Time.time < evadeAt) return false;
            evadeAt = Time.time + .125f;
            if (!TryEvasionDirection(transform.position - player.transform.position, player.velocity, out var direction))
                return false;
            float distance = (escapes >= 3 ? 25f : 100f) * Unit;
            if (!TryPlanLanding(transform.position + direction * distance, hopSeconds * .5f)) return false;
            planned = true;
            escapes++;
            Play(Phase.Hop);
            return true;
        }

        internal static bool TryEvasionDirection(Vector3 offset, Vector3 velocity, out Vector3 direction)
        {
            direction = Vector3.zero;
            if (offset.sqrMagnitude >= 100f * Unit * 100f * Unit) return false;
            Vector3 heading = Vector3.ProjectOnPlane(velocity, Vector3.up).normalized;
            Vector3 relative = Vector3.ProjectOnPlane(offset, Vector3.up);
            float forward = Vector3.Dot(heading, relative);
            if (forward <= 0f) return false;
            Vector3 sideways = relative - heading * forward;
            if (sideways.sqrMagnitude >= 40f * Unit * 40f * Unit) return false;
            direction = sideways.sqrMagnitude > .00001f ? sideways.normalized : Vector3.Cross(Vector3.up, heading);
            return true;
        }

        private bool TryPlanHop()
        {
            if (!(hopRadius > 0f) || float.IsInfinity(hopRadius)) return false;
            var radial = UnityEngine.Random.insideUnitCircle.normalized * hopRadius;
            var destination = new Vector3(home.x + radial.x, transform.position.y, home.z + radial.y);
            return TryPlanLanding(destination, hopSeconds);
        }

        private bool TryPlanLanding(Vector3 destination, float duration)
        {
            if (!world || !(duration > 0f) || float.IsInfinity(duration) || BodyInMotion) return false;
            var origin = transform.position;
            if (!FindFloor(origin, out float floor)) return false;
            float clearance = origin.y - floor;
            if (clearance > Mathf.Max(.4f, halfHeight + .1f) || clearance < -.05f) return false;
            if (!FindFloor(destination, out float landing) || Mathf.Abs(floor - landing) > .65f) return false;
            destination.y = landing + clearance;
            Vector3 heading = Vector3.ProjectOnPlane(destination - origin, Vector3.up);
            if (heading.sqrMagnitude < .0025f) return false;
            Vector3 previous = origin + Vector3.up * .03f;
            for (int i = 1; i <= 4; i++)
            {
                Vector3 point = SampleHop(origin, destination, duration, i * .25f) + Vector3.up * .03f;
                var step = point - previous;
                if (world.Raycast(new Ray(previous, step.normalized), out _, step.magnitude)) return false;
                previous = point;
            }
            hopFrom = origin;
            hopTo = destination;
            hopDuration = duration;
            transform.rotation = Quaternion.LookRotation(heading);
            return true;
        }

        private bool FindFloor(Vector3 point, out float height)
        {
            bool found = world.Raycast(new Ray(point + Vector3.up * .6f, Vector3.down), out var hit, 2.5f) &&
                hit.normal.y >= .7f;
            height = found ? hit.point.y : 0f;
            return found;
        }

        internal static Vector3 SampleHop(Vector3 start, Vector3 end, float seconds, float phase) =>
            Vector3.Lerp(start, end, phase) + Physics.gravity * (.5f * seconds * seconds * phase * (phase - 1f));

        private void PauseBody()
        {
            if (!body) return;
            body.detectCollisions = false;
            body.isKinematic = true;
        }

        private void AdvanceHop()
        {
            float progress = Mathf.Clamp01((Time.time - hopAt) / hopDuration);
            transform.position = SampleHop(hopFrom, hopTo, hopDuration, progress);
            if (body) body.position = transform.position;
            if (progress < 1f) return;
            hopping = false;
            model.SetSurfaceContact(true);
            if (!body) return;
            body.isKinematic = false;
            body.detectCollisions = true;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        internal string CaptureMotion() => JsonUtility.ToJson(new Snapshot {
            phase = phase, remaining = Mathf.Max(0f, nextAt - Time.time),
            hasHome = true, home = home, from = hopFrom, to = hopTo, planned = planned, hopping = hopping,
            hopElapsed = hopping ? Mathf.Max(0f, Time.time - hopAt) : 0f, hopDuration = hopDuration,
            evadeWait = Mathf.Max(0f, evadeAt - Time.time), escapes = escapes
        });

        public string CaptureCheckpoint() => placed ? CaptureMotion() : null;

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            phase = saved.phase;
            nextAt = Time.time + saved.remaining;
            if (saved.hasHome) home = saved.home;
            hopFrom = saved.from;
            hopTo = saved.to;
            hopDuration = saved.hopDuration > 0f ? saved.hopDuration : hopSeconds;
            bool validDuration = hopDuration > 0f && !float.IsInfinity(hopDuration);
            planned = saved.planned && validDuration;
            hopping = saved.hopping && validDuration;
            hopAt = Time.time - saved.hopElapsed;
            evadeAt = Time.time + saved.evadeWait;
            escapes = saved.escapes;
            if (hopping) PauseBody();
        }
    }
}
