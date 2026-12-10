using System;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class ChocolateFrogMotion : MonoBehaviour, IMapCheckpoint
    {
        private enum Phase { Croak, Breath, Crouch, Hop }
        private const float Unit = .0254f;
        private const float ContactGap = .5f * Unit;
        private static readonly bool TraceHop = Environment.GetEnvironmentVariable("HP2_MECH_TRACE_FROG") == "1";

        [Serializable] private sealed class Snapshot
        {
            public Phase phase;
            public float remaining, hopElapsed, hopDuration, evadeWait;
            public int escapes;
            public bool hasHome, planned, hopping;
            public Vector3 home, from, to;
            public bool hasFlightState, airborneBreath;
            public float supportOffset;
            public Vector3 position, velocity;
            public Quaternion rotation;
        }

        private CharacterModel model;
        private PickupFlight pickup;
        private Rigidbody body;
        private Collider world;
        private Transform mapRoot;
        private ParticleMotion.World motionWorld;
        private CharacterController player;
        private SpellInteraction spellTriggers;
        private ActorProperties collision;
        private bool placed;
        private bool planned, hopping, airborneBreath;
        private readonly RaycastHit[] contacts = new RaycastHit[16];
        private Phase phase;
        private float nextAt;
        private float hopRadius, hopSeconds, hopDuration, hopAge, evadeAt, supportOffset;
        private Vector3 extent, velocity;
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
            var scene = actor.GetComponentInParent<MapSceneContents>();
            motion.mapRoot = scene ? scene.transform : actor.parent;
            motion.player = player;
            motion.collision = data;
            motion.body = actor.GetComponent<Rigidbody>();
            motion.hopRadius = data.FrogJumpRadius;
            motion.hopSeconds = data.FrogJumpSeconds;
            float width = data.CollideType == 2 && data.CollisionWidth > 0f
                ? data.CollisionWidth : data.CollisionRadius;
            motion.extent = new Vector3(width, data.CollisionHeight, data.CollisionRadius);
            motion.Play(Phase.Croak);
            return motion;
        }

        private void Start()
        {
            pickup = GetComponent<PickupFlight>();
            if (mapRoot) spellTriggers = mapRoot.GetComponent<SpellInteraction>();
            motionWorld = mapRoot ? mapRoot.GetComponent<MapParticleEffects>()?.MotionWorld : null;
        }

        private void Update()
        {
            if (pickup && pickup.Busy) return;
            if (hopping)
            {
                AdvanceHop(Time.deltaTime);
                return;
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
                    if (planned) BeginHop();
                    planned = false;
                    break;
            }
            nextAt = Time.time + delay;
        }

        private bool TryEvade()
        {
            if (!player || !player.enabled || Time.time < evadeAt) return false;
            evadeAt = Time.time + .125f;
            if (!TryEvasionDirection(transform.position - player.transform.position, player.velocity, out var direction))
                return false;
            float distance = (escapes >= 3 ? 25f : 100f) * Unit;
            if (!PlanHop(transform.position + direction * distance, hopSeconds * .5f)) return false;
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
            // holdstill remembers Location just before its first routine hop.
            if (home.Equals(Vector3.zero)) home = transform.position;
            if (!(hopRadius > 0f) || float.IsInfinity(hopRadius)) return false;
            var radial = UnityEngine.Random.insideUnitCircle.normalized * hopRadius;
            return PlanHop(home + new Vector3(radial.x, 0f, radial.y), hopSeconds);
        }

        private bool PlanHop(Vector3 target, float duration)
        {
            if (!world || !(duration > 0f) || float.IsInfinity(duration)) return false;
            hopTo = target;
            hopDuration = duration;
            var heading = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
            if (heading.sqrMagnitude > 0f) transform.rotation = Quaternion.LookRotation(heading);
            return true;
        }

        private Vector3 GravityAt(Vector3 position) => motionWorld?.GravityAt(position) ?? Vector3.down * (512f * Unit);

        private void BeginHop()
        {
            hopFrom = transform.position;
            supportOffset = ContactOffset(hopFrom);
            // ComputeTrajectoryByTime samples the current zone's vertical gravity. The
            // subsequent falling simulation samples the zone again as the frog moves.
            float duration = Mathf.Max(.0001f, hopDuration);
            velocity = (hopTo - hopFrom) / duration - Vector3.up * (.5f * GravityAt(hopFrom).y * duration);
            hopping = true;
            hopAge = 0f;
            airborneBreath = false;
            model.SetSurfaceContact(false);
            PauseBody();
            if (TraceHop)
                Debug.Log(FormattableString.Invariant(
                    $"Frog hop begin {name} placed={placed} start={hopFrom:F3} target={hopTo:F3} velocity={velocity:F3} gravity={GravityAt(hopFrom).y:F3} duration={hopDuration:F3}"));
        }

        private float ContactOffset(Vector3 origin)
        {
            // The inherited drop Rigidbody rests on its small art collider. Sweep the
            // actor extent above that contact point while keeping the visual pivot continuous.
            float lift = extent.y + 2f * ContactGap;
            var probe = origin + Vector3.up * lift;
            if (TraceFlight(probe, Vector3.down, lift, out var support) && support.normal.y > .7f)
                return Mathf.Max(0f, lift + ContactGap - support.distance);

            // A low ceiling can overlap the raised probe. The contact below the pivot
            // still supplies the minimum correction for a resting actor.
            float nearest = lift;
            foreach (var hit in Physics.RaycastAll(origin + Vector3.up * ContactGap, Vector3.down, lift,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (hit.distance < nearest && hit.normal.y > .7f && IsWorldCollider(hit.collider))
                    nearest = hit.distance;
            return Mathf.Max(0f, lift - nearest);
        }

        private void PauseBody()
        {
            if (!body) return;
            body.detectCollisions = false;
            body.isKinematic = true;
        }

        private void AdvanceHop(float deltaTime)
        {
            float remaining = deltaTime;
            // The native falling loop splits long frames and bounds its work.
            for (int iteration = 0; iteration < 8 && remaining > 0f; iteration++)
            {
                float step = remaining > .1f ? Mathf.Min(.1f, remaining * .5f) : remaining;
                remaining -= step;
                if (StepFlight(step)) return;
                hopAge += step;
                if (hopAge >= .2f && !airborneBreath)
                {
                    airborneBreath = true;
                    model.PlaySequence("Breath", tween: .7f, holdAtEnd: true);
                    if (TraceHop)
                        Debug.Log(FormattableString.Invariant(
                            $"Frog hop breath {name} placed={placed} point={transform.position:F3} elapsed={hopAge:F3}"));
                }
            }
        }

        private bool StepFlight(float remaining)
        {
            var position = transform.position;
            var firstWall = Vector3.zero;
            float elapsed = 0f;
            for (int impact = 0; impact < 3 && remaining > .00001f; impact++)
            {
                var center = position + Vector3.up * supportOffset;
                var gravity = GravityAt(center);
                var displacement = (velocity + gravity * (.5f * remaining)) * remaining;
                float distance = displacement.magnitude;
                if (distance < .00001f)
                {
                    // A near-zero displacement at the apex still advances velocity.
                    velocity += gravity * remaining;
                    break;
                }
                var direction = displacement / distance;
                if (!TraceFlight(center, direction, distance, out var hit))
                {
                    MoveFlight(ref position, position + displacement);
                    velocity += gravity * remaining;
                    break;
                }
                MoveFlight(ref position, position + direction * Mathf.Max(0f, hit.distance - ContactGap));
                float contactTime = remaining * Mathf.Clamp01(hit.distance / distance);
                velocity += gravity * contactTime;
                remaining -= contactTime;
                elapsed += contactTime;
                if (hit.normal.y > .7f)
                {
                    SetPosition(position);
                    Land(hopAge + elapsed, hit.normal.y);
                    return true;
                }
                if (TraceHop && firstWall == Vector3.zero)
                    Debug.Log(FormattableString.Invariant($"Frog hop wall {name} point={position:F3} normal={hit.normal:F3}"));

                if (firstWall != Vector3.zero && Vector3.Dot(firstWall, hit.normal) <= 0f)
                {
                    var crease = Vector3.Cross(firstWall, hit.normal).normalized;
                    velocity = Vector3.Project(velocity, crease);
                }
                else if (Vector3.Dot(velocity, hit.normal) < 0f)
                    velocity = Vector3.ProjectOnPlane(velocity, hit.normal);
                firstWall = hit.normal;
            }
            SetPosition(position);
            return false;
        }

        private void MoveFlight(ref Vector3 position, Vector3 end)
        {
            // Report each collision-resolved leg, including motion up to a wall or floor.
            if (spellTriggers) spellTriggers.CheckCylinderSpellTriggerMovement(collision, name, position, end);
            position = end;
        }

        private bool TraceFlight(Vector3 center, Vector3 direction, float distance, out RaycastHit nearest)
        {
            nearest = default;
            if (CollectFlightHits(center, direction, distance, 0f, ref nearest))
            {
                // A BoxCast that begins in shallow contact can report zero with a
                // synthetic normal. Recover the actual contact plane from the clear side.
                float backstep = 2f * ContactGap;
                CollectFlightHits(center - direction * backstep, direction, distance + backstep, backstep, ref nearest);
            }
            return nearest.collider;
        }

        private bool CollectFlightHits(Vector3 center, Vector3 direction, float distance,
            float backstep, ref RaycastHit nearest)
        {
            var hits = contacts;
            int count = Physics.BoxCastNonAlloc(center, extent, direction, hits, Quaternion.identity, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.BoxCastAll(center, extent, direction, Quaternion.identity, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            bool startsInContact = false;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (!hit.collider || !IsWorldCollider(hit.collider)) continue;
                if (!(hit.distance > 0f))
                {
                    startsInContact = true;
                    continue;
                }
                if (Vector3.Dot(hit.normal, direction) >= 0f) continue;
                hit.distance = Mathf.Max(0f, hit.distance - backstep);
                if (!nearest.collider || hit.distance < nearest.distance) nearest = hit;
            }
            return startsInContact;
        }

        private bool IsWorldCollider(Collider collider) =>
            collider == world || (collider.TryGetComponent<MoverBrush>(out var brush) &&
                brush.ProjectileBlocker == collider && brush.transform.IsChildOf(mapRoot));

        private void SetPosition(Vector3 position)
        {
            transform.position = position;
            if (body) body.position = position;
        }

        private void Land(float elapsed, float floorNormal)
        {
            hopping = false;
            velocity = Vector3.zero;
            model.SetSurfaceContact(true);
            if (body)
            {
                body.isKinematic = false;
                body.detectCollisions = true;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            if (TraceHop)
                Debug.Log(FormattableString.Invariant(
                    $"Frog hop landed {name} placed={placed} point={transform.position:F3} elapsed={elapsed:F3} normalY={floorNormal:F3}"));
            Play(Phase.Croak);
        }

        private static Vector3 LegacyHopPosition(Vector3 start, Vector3 end, float seconds, float phase) =>
            Vector3.Lerp(start, end, phase) + Physics.gravity * (.5f * seconds * seconds * phase * (phase - 1f));

        internal string CaptureMotion() => JsonUtility.ToJson(new Snapshot {
            phase = phase, remaining = Mathf.Max(0f, nextAt - Time.time),
            hasHome = !home.Equals(Vector3.zero), home = home, from = hopFrom, to = hopTo, planned = planned, hopping = hopping,
            hopElapsed = hopping ? hopAge : 0f, hopDuration = hopDuration,
            evadeWait = Mathf.Max(0f, evadeAt - Time.time), escapes = escapes,
            hasFlightState = true, airborneBreath = airborneBreath, supportOffset = supportOffset,
            position = transform.position, rotation = transform.rotation, velocity = velocity
        });

        public string CaptureCheckpoint() => placed ? CaptureMotion() : null;

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            if (saved == null) return;
            if (!pickup) pickup = GetComponent<PickupFlight>();
            phase = saved.phase;
            nextAt = Time.time + saved.remaining;
            home = saved.hasHome ? saved.home : Vector3.zero;
            hopFrom = saved.from;
            hopTo = saved.to;
            hopDuration = saved.hopDuration > 0f ? saved.hopDuration : hopSeconds;
            bool validDuration = hopDuration > 0f && !float.IsInfinity(hopDuration);
            planned = saved.planned && validDuration;
            hopping = saved.hopping && validDuration && world;
            hopAge = Mathf.Max(0f, saved.hopElapsed);
            evadeAt = Time.time + saved.evadeWait;
            escapes = saved.escapes;
            airborneBreath = saved.airborneBreath;
            if (saved.hasFlightState)
            {
                if (placed && !(pickup && pickup.Busy))
                {
                    SetPosition(saved.position);
                    transform.rotation = saved.rotation;
                }
                velocity = saved.velocity;
                supportOffset = saved.supportOffset;
            }
            else if (hopping)
            {
                // Old saves stored the interpolation, without flight velocity. Keep the
                // displayed point and carry the derivative forward into the collision step.
                if (placed) SetPosition(LegacyHopPosition(hopFrom, hopTo, hopDuration, Mathf.Clamp01(hopAge / hopDuration)));
                velocity = (hopTo - hopFrom) / hopDuration + Physics.gravity * (hopAge - .5f * hopDuration);
                supportOffset = ContactOffset(hopFrom);
            }
            else if (planned && phase == Phase.Crouch && saved.hasHome)
                hopTo.y = home.y;
            if (hopping)
            {
                model.SetSurfaceContact(false);
                PauseBody();
            }
        }
    }
}
