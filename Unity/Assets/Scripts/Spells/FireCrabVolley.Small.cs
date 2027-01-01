using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Preview;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Spells
{
    internal sealed partial class FireCrabVolley
    {
        private const float SmallFlightLifetime = 8f;
        private const float FireballRadius = 10f * Unit;
        private const float FireballHalfHeight = 22f * Unit;
        private const float ImpactRadius = 2000f * Unit;
        private const string ImpactCue = "Magic_sfx.spell_hit";
        private const float RotatorDegrees = 360f / 65536f;
        private const float TurnThreshold = 100f * RotatorDegrees;

        private enum SmallContact { None, Harry, Pawn, GridMover, SpellTrigger, Other, Wall }

        private Dictionary<Transform, ActorProperties> smallPawns;
        private Dictionary<Transform, ActorProperties> smallTriggers;
        private static bool IsSmallShot(Ball kind) =>
            kind == Ball.Small || kind == Ball.SmallWallFireball || kind == Ball.SmallPawnFireball;

        private void BeginSmallTurn(Phase phase, Vector3 target)
        {
            state.phase = phase;
            state.turnTarget = target;
            state.remaining = 0f;
        }

        private bool PollSmallTurn(float delta)
        {
            var direction = state.turnTarget - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < .000001f) return true;
            float current = transform.eulerAngles.y;
            float desired = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            if (Mathf.Abs(Mathf.DeltaAngle(current, desired)) < TurnThreshold) return true;
            float rate = data.YawRate != 0f ? data.YawRate : 100000f * RotatorDegrees;
            crab.FaceCrab(Quaternion.Euler(0f, ActorProperties.StepYaw(current, desired, rate, delta), 0f));
            return false;
        }

        private Vector3 AwayTurnPoint => transform.position + transform.position - HarryCenter;

        private void AdvanceSmallVolley(float delta)
        {
            if (state.phase == Phase.Strafe)
                MoveAlongFloor(state.smallMoveDirection, rules.strafeSpeed);
            else if (state.phase == Phase.Reposition)
                MoveAlongFloor(state.smallMoveDirection, data.GroundSpeed.GetValueOrDefault(), reflect: true);
            if (state.remaining > 0f) return;

            bool inRange = (HarryCenter - transform.position).sqrMagnitude < Mathf.Pow(rules.range * Unit, 2);
            switch (state.phase)
            {
                case Phase.Patrol:
                    if (!inRange || !Visible(HarryCenter))
                    {
                        state.remaining = 2f;
                        break;
                    }
                    model.SetIdle("Idle");
                    SetSmallWalkingSound(false);
                    BeginSmallTurn(rules.playRoar ? Phase.SmallTurnRoar : Phase.SmallTurnPrepare,
                        rules.playRoar ? HarryCenter : AwayTurnPoint);
                    break;
                case Phase.SmallTurnRoar:
                    if (!PollSmallTurn(delta)) break;
                    int sample = Random.Range(0, 4);
                    string roar = sample == 0 ? rules.roar : rules.roar + "_" + (char)('A' + sample - 1);
                    sounds?.PlaySpatial(transform.position, "Critters_sfx." + roar, 10000f * Unit,
                        Random.Range(.6f, 1f), AudioRolloffMode.Logarithmic, Random.Range(.8f, 1.2f));
                    Play(Phase.Roar, "roar");
                    break;
                case Phase.Roar:
                    BeginSmallTurn(Phase.SmallTurnPrepare, AwayTurnPoint);
                    break;
                case Phase.SmallTurnPrepare:
                    if (PollSmallTurn(delta))
                    {
                        state.phase = Phase.SmallPrepareDelay;
                        state.remaining = .05f;
                    }
                    break;
                case Phase.SmallPrepareDelay:
                    BeginSmallThrowing();
                    break;
                case Phase.Prepare:
                case Phase.SmallShotSpacing:
                    if (state.shots <= 0)
                    {
                        if (rules.canStrafe) BeginSmallTurn(Phase.SmallTurnStrafe, AwayTurnPoint);
                        else if (inRange) BeginSmallThrowing();
                        else DelaySmallPatrol(.3f);
                    }
                    else if (Visible(HarryCenter))
                        BeginSmallTurn(Phase.SmallTurnShot, AwayTurnPoint);
                    else DelaySmallPatrol(.8f);
                    break;
                case Phase.SmallTurnShot:
                    if (!PollSmallTurn(delta)) break;
                    state.shots--;
                    FireSmall();
                    Sound(rules.attack);
                    Play(Phase.Volley, "Attack");
                    break;
                case Phase.Volley:
                    // FinishAnim precedes the LOS test, even after the final shot.
                    if (rules.moveAround && !Visible(HarryCenter))
                        BeginSmallTurn(Phase.SmallTurnCover, AwayTurnPoint);
                    else DelaySmallShot();
                    break;
                case Phase.SmallTurnCover:
                    if (PollSmallTurn(delta)) BeginSmallReposition();
                    break;
                case Phase.Reposition:
                    DelaySmallShot();
                    break;
                case Phase.SmallTurnStrafe:
                    if (PollSmallTurn(delta)) BeginSmallStrafe();
                    break;
                case Phase.Strafe:
                    BeginSmallTurn(Phase.SmallFinishStrafe, AwayTurnPoint);
                    break;
                case Phase.SmallFinishStrafe:
                    if (!PollSmallTurn(delta)) break;
                    if (inRange) BeginSmallThrowing();
                    else DelaySmallPatrol(.3f);
                    break;
                case Phase.SmallPatrolDelay:
                    EndVolley();
                    SetSmallWalkingSound(true);
                    break;
                case Phase.KnockBack:
                    Play(Phase.Look, "Look");
                    break;
                case Phase.Look:
                    model.SetIdle("Idle");
                    FinishSmallRecovery();
                    break;
            }
        }

        private void BeginSmallThrowing()
        {
            state.shots = rules.shots;
            Sound("firecrab_preattack");
            Play(Phase.Prepare, "preattack");
        }

        private void DelaySmallShot()
        {
            state.phase = Phase.SmallShotSpacing;
            state.remaining = rules.spacing;
        }

        private void DelaySmallPatrol(float delay)
        {
            state.phase = Phase.SmallPatrolDelay;
            state.remaining = delay;
        }

        private void BeginSmallStrafe()
        {
            Vector3 toward = Vector3.ProjectOnPlane(HarryCenter - transform.position, Vector3.up).normalized;
            bool left = state.left;
            // StrafeLeft is the next direction, initially false in firecrabSmall.
            Vector3 sideways = Vector3.Cross(toward, Vector3.up);
            state.smallMoveDirection = left ? -sideways : sideways;
            state.smallMoveDirection = Quaternion.Euler(0f, (left ? -4000f : 4000f) * RotatorDegrees, 0f) *
                state.smallMoveDirection;
            model.PlaySequence(left ? "StrafeLeft" : "StrafeRight", true, 2f);
            state.left = !left;
            state.phase = Phase.Strafe;
            state.remaining = .65f;
        }

        private void BeginSmallStrafeFromSavedState()
        {
            float remaining = state.remaining;
            // The legacy flag recorded the selected side. Recreate that step and alternate afterwards.
            BeginSmallStrafe();
            state.remaining = remaining;
        }

        private void BeginSmallRepositionFromSavedState()
        {
            float remaining = state.remaining;
            BeginSmallReposition();
            state.remaining = remaining;
        }

        private void BeginSmallReposition()
        {
            Vector3 toward = Vector3.ProjectOnPlane(HarryCenter - transform.position, Vector3.up).normalized;
            // The source uses UE (Location cross Harry.Location).Z. UE X/Y become Unity Z/X.
            float side = Vector3.Cross(transform.position, HarryCenter).y;
            Vector3 sideways = Vector3.Cross(toward, Vector3.up);
            state.smallMoveDirection = side > 0f ? -sideways : side < 0f ? sideways : -toward;
            model.PlaySequence(side > 0f ? "StrafeLeft" : side < 0f ? "StrafeRight" : "Walk", true);
            state.phase = Phase.Reposition;
            state.remaining = 1.5f;
        }

        private void ReflectSmallReposition(Vector3 wallNormal)
        {
            if (wallNormal.sqrMagnitude > 0f)
                state.smallMoveDirection = Vector3.Reflect(state.smallMoveDirection, wallNormal).normalized;
        }

        private void FireSmall()
        {
            // HPawn.SpawnSpell inherits the small crab's Location. The large crab instead specifies Spawn's offset.
            Vector3 origin = transform.position;
            if (large) origin += (Vector3.up * 13f - transform.forward * 3f) * Unit;
            int angle = EnemyVerification.Pattern.HasValue ? 16384 : Random.Range(0, 65536);
            var scatter = Quaternion.Euler(0f, angle * RotatorDegrees, 0f) * Vector3.forward *
                ((rules.accuracyMin + (EnemyVerification.Pattern ?? Random.Range(0, rules.accuracyMax))) * Unit);
            Vector3 target = HarryCenter + scatter;
            float distance = Vector3.Distance(origin, HarryCenter);
            float travelTime = Mathf.Max(.0001f, distance / (rules.flightDistance * Unit) * rules.flightInterval);
            var velocity = (target - origin) / travelTime - Vector3.up * (.5f * Gravity * travelTime);
            AddShot(new Shot
            {
                kind = Ball.Small, position = origin, velocity = velocity, gravity = Gravity,
                remaining = SmallFlightLifetime, smallUsesScriptLifetime = true
            });
            Debug.Log($"Fire crab {name} launched fire at {target:F3} origin={origin:F3} flight={travelTime:F3}");
        }

        private bool BuildSmallVisual(Shot shot)
        {
            if (!IsSmallShot(shot.kind)) return false;
            if (shot.kind == Ball.Small && particles)
            {
                // Native script keeps Crabfire at its authored rotation, with Location set before projectile physics.
                Transform trail = particles.CreateEmitter("Crabfire", root, root.InverseTransformPoint(shot.position), true);
                if (trail) shot.smallTrail = trail.GetComponent<OriginalParticleEmitter>();
            }
            return true;
        }

        private bool AdvanceSmallShot(int index, Shot shot, float delta)
        {
            if (shot.kind != Ball.Small) return AdvanceSmallFireball(index, shot, delta);
            shot.remaining -= delta;
            if (shot.remaining < 0f)
            {
                RemoveAt(index);
                return true;
            }
            if (shot.smallTrail) shot.smallTrail.transform.position = shot.position;
            SmallContact contact = AdvanceSmallFalling(shot, delta, out var pawn);
            if (contact == SmallContact.None) return true;

            var activeState = state;
            if (contact == SmallContact.Harry)
            {
                health.HurtByProjectile((int)rules.damage);
                Debug.Log($"Fire crab {name} hit Harry (Small, {(int)rules.damage})");
            }
            else if (contact == SmallContact.Pawn)
            {
                AddSmallResidue(shot.position, pawn: true);
                if (pawn != null && pawn.SpellCausesTrigger && !string.IsNullOrEmpty(pawn.Event))
                    root.GetComponentInParent<MapPreview>()?.SendTrigger(pawn.Event);
            }
            else if (contact == SmallContact.Wall)
                AddSmallResidue(shot.position, pawn: false);

            // Damage or a map event can synchronously restore the checkpoint while this contact is being processed.
            if (!isActiveAndEnabled || state != activeState || index >= state.fire.Count || state.fire[index] != shot)
                return false;

            if (contact is SmallContact.Harry or SmallContact.Pawn or SmallContact.GridMover or SmallContact.SpellTrigger)
                SpawnSmallImpact(shot.position);
            if (contact != SmallContact.Harry)
                Debug.Log($"Fire crab {name} fire impact={contact} at {shot.position:F3}");
            RemoveAt(index);
            return true;
        }

        private SmallContact AdvanceSmallFalling(Shot shot, float remaining, out ActorProperties pawn)
        {
            pawn = null;
            // Engine physFalling splits long frames before movement/collision.
            for (int stepIndex = 0; stepIndex < 8 && remaining > .000001f; stepIndex++)
            {
                float stepTime = remaining > .1f ? Mathf.Min(.1f, remaining * .5f) : remaining;
                remaining -= stepTime;
                Vector3 step = (shot.velocity + Vector3.up * (.5f * shot.gravity * stepTime)) * stepTime;
                shot.velocity += Vector3.up * (shot.gravity * stepTime);
                float distance = step.magnitude;
                if (distance <= 0f) continue;
                var ray = new Ray(shot.position, step / distance);
                var contact = FindSmallContact(ray, ref distance, out pawn);
                shot.position = ray.GetPoint(distance);
                if (contact != SmallContact.None) return contact;
            }
            return SmallContact.None;
        }

        private void AddSmallResidue(Vector3 position, bool pawn) =>
            AddShot(new Shot {kind = pawn ? Ball.SmallPawnFireball : Ball.SmallWallFireball,
                position = position, remaining = pawn ? .3f : 3f});

        private void SpawnSmallImpact(Vector3 position)
        {
            sounds?.PlayAt(position, ImpactCue, ImpactRadius);
            if (particles)
                particles.CreateEmitter("SmokeExplo_01", root, root.InverseTransformPoint(position), true);
        }

        private bool AdvanceSmallFireball(int index, Shot shot, float delta)
        {
            shot.remaining -= delta;
            if (shot.remaining <= 0f)
            {
                RemoveAt(index);
                return true;
            }
            // Fireball and FireballOnHarry inherit HiddenHPawn; they keep collision without a visible flame.
            Vector3 offset = HarryCenter - shot.position;
            float radius = harry.radius + FireballRadius;
            bool inside = harry.enabled && Mathf.Abs(offset.y) <= harry.height * .5f + FireballHalfHeight &&
                offset.x * offset.x + offset.z * offset.z <= radius * radius;
            bool entered = inside && !shot.harryInsideFireball;
            shot.harryInsideFireball = inside;
            if (!entered) return true;

            var activeState = state;
            if (!shot.touched)
            {
                shot.touched = true;
                health.Hurt(5);
                Debug.Log($"Fire crab {name} residual {shot.kind} hit Harry (5)");
            }
            if (!isActiveAndEnabled || state != activeState || index >= state.fire.Count || state.fire[index] != shot)
                return false;
            sounds?.PlayAt(shot.position, ImpactCue, ImpactRadius);
            return true;
        }

        private SmallContact FindSmallContact(Ray ray, ref float distance, out ActorProperties pawn)
        {
            pawn = null;
            SmallContact contact = SmallContact.None;
            foreach (var hit in Physics.SphereCastAll(ray, ShotRadius, distance,
                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
            {
                var collider = hit.collider;
                if (!collider || hit.distance > distance || collider == harry ||
                    collider.transform.IsChildOf(transform) || !collider.transform.IsChildOf(root) ||
                    collider.GetComponent<PlayerOnlyBlocker>()) continue;

                Transform actor = collider.transform;
                while (actor.parent && actor.parent != root) actor = actor.parent;
                if (smallPawns.ContainsKey(actor) || smallTriggers.ContainsKey(actor)) continue;

                if (collider.GetComponentInParent<GnomeAI>() || collider.GetComponentInParent<GenericSpellSpawner>())
                    contact = SmallContact.Pawn;
                else if (collider.GetComponentInParent<GridSpellMovers>())
                    contact = SmallContact.GridMover;
                else if (collider.isTrigger)
                    continue;
                else if (collider is CharacterController)
                    contact = SmallContact.Other;
                else
                    contact = SmallContact.Wall;
                distance = hit.distance;
            }

            if (harry.enabled && ActorCollision.IntersectsCylinder(ray, HarryCenter, harry.radius + ShotRadius,
                    harry.height * .5f + ShotRadius, distance, out float playerEnter))
            {
                distance = playerEnter;
                contact = SmallContact.Harry;
            }
            FindSmallPlacedContact(ray, smallPawns, SmallContact.Pawn, ref contact, ref distance, ref pawn);
            FindSmallPlacedContact(ray, smallTriggers, SmallContact.SpellTrigger, ref contact, ref distance, ref pawn);
            return contact;
        }

        private void FindSmallPlacedContact(Ray ray, Dictionary<Transform, ActorProperties> candidates,
            SmallContact kind, ref SmallContact contact, ref float distance, ref ActorProperties pawn)
        {
            foreach (var entry in candidates)
            {
                Transform actor = entry.Key;
                var properties = entry.Value;
                if (!actor || actor == transform || !actor.gameObject.activeInHierarchy || !properties.CollideActors ||
                    !ActorCollision.IntersectsCylinder(ray, actor.position, properties.CollisionRadius + ShotRadius,
                        properties.CollisionHeight + ShotRadius, distance, out float enter) ||
                    (contact != SmallContact.None && enter >= distance)) continue;
                pawn = properties;
                contact = kind;
                distance = enter;
            }
        }
    }
}
