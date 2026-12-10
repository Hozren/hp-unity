using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Preview;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Spells
{
    internal sealed partial class FireCrabVolley
    {
        private const float DegreesPerRotator = 360f / 65536f;
        private const float LargeLifetime = 8f;
        private const float MaxProjectileSpeed = 2000f * Unit;
        private const float CrabYawRate = 100000f * DegreesPerRotator;
        private const float LargeImpactRadius = 2000f * Unit;
        private const string LargeImpactCue = "Magic_sfx.spell_hit";
        private readonly RaycastHit[] largeWallHits = new RaycastHit[24];
        private readonly Collider[] largeOverlapHits = new Collider[16];
        private readonly HashSet<Transform> largeOverlapScratch = new HashSet<Transform>();
        private StandardFollowCamera largeCamera;

        private enum LargeContact { None, Harry, Pawn, World, GridMover, SpellTrigger, Other }

        private static bool IsStationaryGrenade(Ball kind) => kind == Ball.Burst || kind == Ball.BurstCenter;

        private void AdvanceLargeAttack(Vector3 offset, float dt)
        {
            if (state.largeTurning)
            {
                float current = transform.eulerAngles.y;
                float yawRate = data.YawRate > 0f ? data.YawRate : CrabYawRate;
                float next = ActorProperties.StepYaw(current, state.largeYaw, yawRate, dt);
                crab.FaceCrab(Quaternion.Euler(0f, next, 0f));
                if (Mathf.Abs(Mathf.DeltaAngle(next, state.largeYaw)) < 100f * DegreesPerRotator)
                    state.largeTurning = false;
            }
            if (state.remaining > 0f) return;
            switch (state.phase)
            {
                case Phase.KnockBack:
                    Play(Phase.Look, "Look");
                    break;
                case Phase.Look:
                    EndVolley(1f);
                    break;
                case Phase.Patrol:
                    if (offset.sqrMagnitude >= (rules.range * Unit) * (rules.range * Unit)) return;
                    state.largeReturnYaw = transform.eulerAngles.y;
                    state.usesLargeReturnHeading = true;
                    model.SetIdle("Idle");
                    if (rules.playRoar)
                    {
                        SetLargeYaw(offset);
                        state.phase = Phase.LargeRoarTurn;
                    }
                    else BeginLargeTurnForVolley(offset);
                    break;
                case Phase.LargeRoarTurn:
                    if (state.largeTurning) return;
                    int sample = Random.Range(0, 4);
                    string cue = sample == 0 ? rules.roar : rules.roar + "_" + (char)('A' + sample - 1);
                    if (!string.IsNullOrEmpty(cue))
                        sounds?.PlaySpatial(transform.position, "Critters_sfx." + cue, 10000f * Unit,
                            Random.Range(.6f, 1f), pitch: Random.Range(.8f, 1.2f));
                    Play(Phase.Roar, "roar");
                    break;
                case Phase.Roar:
                    BeginLargeTurnForVolley(offset);
                    break;
                case Phase.LargeVolleyTurn:
                    if (state.largeTurning) return;
                    state.shots = 4;
                    if (WithinGrenadeOnlyDistance(offset))
                    {
                        Sound("firecrab_preattack");
                        Play(Phase.Prepare, "preattack");
                    }
                    else FireLargeVolleyStep(offset);
                    break;
                case Phase.Prepare:
                case Phase.Volley:
                    FireLargeVolleyStep(offset);
                    break;
                case Phase.Grenade:
                    FireGrenade();
                    state.phase = Phase.GrenadeRecovery;
                    state.remaining = .8f;
                    break;
                case Phase.GrenadeRecovery:
                    state.largeYaw = state.largeReturnYaw;
                    state.largeTurning = true;
                    state.phase = Phase.LargeReturnTurn;
                    break;
                case Phase.LargeReturnTurn:
                    if (state.largeTurning) return;
                    EndVolley();
                    break;
            }
        }

        private bool WithinGrenadeOnlyDistance(Vector3 offset) =>
            offset.sqrMagnitude < (rules.grenadeAccuracyDistance * Unit) * (rules.grenadeAccuracyDistance * Unit);

        private void SetLargeYaw(Vector3 direction)
        {
            if (direction.x * direction.x + direction.z * direction.z <= .0001f) return;
            state.largeYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            state.largeTurning = true;
        }

        private void BeginLargeTurnForVolley(Vector3 offset)
        {
            SetLargeYaw(-offset);
            state.phase = Phase.LargeVolleyTurn;
        }

        private void FireLargeVolleyStep(Vector3 offset)
        {
            if (state.shots <= 0)
            {
                Sound("firecrab_preattack");
                Play(Phase.Grenade, "preattack");
                return;
            }
            state.shots--;
            if (WithinGrenadeOnlyDistance(offset))
            {
                // Throwing writes DesiredRotation.Yaw before Spawn with current Rotation.
                SetLargeYaw(-offset);
                FireSmall();
                Sound(rules.attack);
                Play(Phase.Volley, "Attack", rules.spacing);
            }
            else
            {
                state.phase = Phase.Volley;
                state.remaining = rules.spacing;
            }
        }

        private void FireGrenade()
        {
            Vector3 start = transform.position + Vector3.up * (12f * Unit);
            Vector3 fromHarry = transform.position - HarryCenter;
            float ownerYaw = Mathf.Atan2(fromHarry.x, fromHarry.z) / DegreesPerRotator;
            int yawUnits = Mathf.RoundToInt(ownerYaw) & 65535;
            int jitter = yawUnits - 4095 + Random.Range(0, 12288);
            int targetYaw = yawUnits + (Random.Range(0, 2) == 0 ? -jitter : jitter);
            Vector3 target = HarryCenter + Quaternion.Euler(0f, targetYaw * DegreesPerRotator, 0f) *
                Vector3.forward * (Random.Range(100, 200) * Unit);
            float flight = Vector3.Distance(start, HarryCenter) / (rules.grenadeFlightDistance * Unit) * rules.grenadeFlightInterval;
            if (flight <= 0f || !float.IsFinite(flight)) return;
            float gravity = rules.grenadeGravity * Unit;
            AddShot(new Shot
            {
                kind = Ball.Grenade,
                position = start,
                gravity = gravity,
                velocity = (target - start) / flight - Vector3.up * (.5f * gravity * flight),
                remaining = LargeLifetime,
                bounceTime = rules.bounceTime,
                largeInitialized = true,
                largeRotation = transform.rotation * Quaternion.Euler(0f, 180f, 0f)
            });
            Debug.Log($"Fire crab {name} launched grenade at {target:F3}");
        }

        private static Quaternion ParticlePitch(int pitch) => Quaternion.Euler(-pitch * DegreesPerRotator, 0f, 0f);

        private static void RestoreLargeShot(Shot shot)
        {
            if (shot.largeInitialized) return;
            // Older Unity checkpoints stored a 10-second airborne clock and no emitter pose.
            if (!IsStationaryGrenade(shot.kind)) shot.remaining -= 2f;
            shot.largeRotation = shot.velocity.sqrMagnitude > 0f ? Quaternion.LookRotation(shot.velocity) : Quaternion.identity;
            shot.largeInitialized = true;
        }

        private void BuildLargeVisual(Shot shot)
        {
            shot.visual = new GameObject("Crab " + shot.kind).transform;
            shot.visual.SetParent(root, false);
            shot.visual.position = shot.position;
            if (IsStationaryGrenade(shot.kind))
            {
                shot.largeContacts = new HashSet<Transform>();
                shot.largeTrail = CreateLargeEmitter(shot.kind == Ball.Burst ? "Crabfire3" : "Crabfireball",
                    shot.visual, shot.position, shot.largeRotation);
                return;
            }
            Quaternion flyPose = shot.largeTrailBounced ? shot.largeTrailRotation : ParticlePitch(16368);
            shot.largeTrail = CreateLargeEmitter("Crabfire", shot.visual, shot.position, flyPose);
            if (shot.kind == Ball.Grenade)
                CreateLargeEmitter("Crabfireball", shot.visual, shot.position, ParticlePitch(16384));
        }

        private Transform CreateLargeEmitter(string effect, Transform parent, Vector3 position, Quaternion rotation)
        {
            var emitter = particles?.CreateEmitter(effect, parent, parent.InverseTransformPoint(position), true, true);
            if (emitter) emitter.rotation = rotation;
            return emitter;
        }

        private bool AdvanceLargeShot(Shot shot, int index, float dt)
        {
            if (IsStationaryGrenade(shot.kind)) return AdvanceGrenadeResidue(shot, index, dt);
            shot.remaining -= dt;
            if (shot.remaining < 0f)
            {
                RemoveAt(index);
                return true;
            }
            shot.bounceTime -= dt;
            if (shot.visual) shot.visual.position = shot.position;
            // StateFlying/StateExplosion script samples the emitters before AActor::physProjectile.
            shot.velocity.y += shot.gravity * dt;
            shot.velocity = Vector3.ClampMagnitude(shot.velocity, MaxProjectileSpeed);
            Vector3 step = shot.velocity * dt;
            float distance = step.magnitude;
            if (distance <= 0f) return true;
            var ray = new Ray(shot.position, step / distance);
            var contact = FindLargeContact(shot.kind == Ball.Shard, ray, ref distance, out var normal, out var pawn);
            if (contact == LargeContact.None)
            {
                shot.position += step;
                return true;
            }
            Vector3 point = ray.GetPoint(distance);
            if (contact == LargeContact.World && shot.kind == Ball.Grenade && shot.bounceTime > 0f)
            {
                // OldLocation is the saved position before MoveActor. Leave shot.position there.
                shot.velocity = Vector3.Reflect(shot.velocity, normal) * .4f;
                if (shot.velocity.sqrMagnitude > 0f)
                {
                    shot.largeTrailRotation = Quaternion.LookRotation(shot.velocity);
                    shot.largeTrailBounced = true;
                    if (shot.largeTrail) shot.largeTrail.rotation = shot.largeTrailRotation;
                }
                var facing = shot.largeRotation * Vector3.forward + normal;
                if (facing.sqrMagnitude > 0f) shot.largeRotation = Quaternion.LookRotation(facing);
                Debug.Log($"Fire crab {name} grenade wall rebound from {shot.position:F3}, velocity={shot.velocity:F3}");
                return true;
            }

            var current = state;
            // SetLocation stops at the swept projectile center, not the wall mesh contact point.
            shot.position = point;
            if (contact == LargeContact.Harry)
            {
                int damage = (int)(shot.kind == Ball.Grenade ? rules.grenadeDamage : rules.damage);
                health?.HurtByProjectile(damage);
                if (state != current || !isActiveAndEnabled || index >= state.fire.Count || state.fire[index] != shot)
                    return false;
                SpawnSmallImpact(point);
                Debug.Log($"Fire crab {name} hit Harry ({shot.kind}, {damage})");
            }
            else if (contact == LargeContact.GridMover || contact == LargeContact.SpellTrigger)
                SpawnSmallImpact(point);
            else if (contact == LargeContact.Pawn)
            {
                AddSmallResidue(point, pawn: true);
                if (pawn != null && pawn.SpellCausesTrigger && !string.IsNullOrEmpty(pawn.Event))
                    root.GetComponentInParent<MapPreview>()?.SendTrigger(pawn.Event);
                if (state != current || !isActiveAndEnabled || index >= state.fire.Count || state.fire[index] != shot)
                    return false;
                SpawnSmallImpact(point);
            }
            else if (shot.kind == Ball.Grenade && contact == LargeContact.World)
            {
                AddShot(new Shot
                {
                    kind = Ball.Burst, position = point, remaining = GrenadeFuse,
                    largeInitialized = true, largeRotation = shot.largeRotation
                });
                Debug.Log($"Fire crab {name} grenade fuse started at {point:F3}");
            }
            else if (contact == LargeContact.World) AddSmallResidue(point, pawn: false);

            RemoveAt(index);
            return true;
        }

        private LargeContact FindLargeContact(bool shard, Ray ray, ref float limit,
            out Vector3 normal, out ActorProperties pawn)
        {
            normal = Vector3.zero;
            pawn = null;
            LargeContact type = LargeContact.None;
            var contacts = largeWallHits;
            int count = Physics.BoxCastNonAlloc(ray.origin, Vector3.one * ShotRadius, ray.direction, contacts,
                Quaternion.identity, limit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            if (count == contacts.Length)
            {
                contacts = Physics.BoxCastAll(ray.origin, Vector3.one * ShotRadius, ray.direction,
                    Quaternion.identity, limit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
                count = contacts.Length;
            }
            for (int i = 0; i < count; i++)
            {
                var hit = contacts[i];
                var collider = hit.collider;
                if (!collider || collider == harry || !hit.transform.IsChildOf(root) ||
                    hit.transform.IsChildOf(transform) || collider.GetComponent<PlayerOnlyBlocker>() || hit.distance > limit) continue;
                var entry = collider.transform;
                while (entry.parent && entry.parent != root) entry = entry.parent;
                if (smallPawns.ContainsKey(entry) || smallTriggers.ContainsKey(entry)) continue;
                if (DynamicLargePawn(collider))
                {
                    if (!shard) continue; // spellFireLarge refuses all HPawns except Harry.
                    type = LargeContact.Pawn;
                }
                else if (collider.GetComponentInParent<GridSpellMovers>())
                    type = LargeContact.GridMover;
                else if (collider.isTrigger)
                    continue;
                else if (collider is CharacterController)
                    type = LargeContact.Other;
                else type = LargeContact.World;
                limit = hit.distance;
                normal = hit.normal;
            }

            if (harry.enabled && ActorCollision.IntersectsCylinder(ray, HarryCenter, harry.radius + ShotRadius,
                harry.height * .5f + ShotRadius, limit, out float enter))
            {
                limit = enter;
                type = LargeContact.Harry;
            }

            var placed = type == LargeContact.None ? SmallContact.None : SmallContact.Other;
            if (shard) FindSmallPlacedContact(ray, smallPawns, SmallContact.Pawn, ref placed, ref limit, ref pawn);
            FindSmallPlacedContact(ray, smallTriggers, SmallContact.SpellTrigger, ref placed, ref limit, ref pawn);
            return placed switch
            {
                SmallContact.Pawn => LargeContact.Pawn,
                SmallContact.SpellTrigger => LargeContact.SpellTrigger,
                _ => type
            };
        }

        private static Transform DynamicLargePawn(Collider collider)
        {
            var gnome = collider.GetComponentInParent<GnomeAI>();
            if (gnome) return gnome.transform;
            var spawner = collider.GetComponentInParent<GenericSpellSpawner>();
            return spawner ? spawner.transform : null;
        }

        private bool AdvanceGrenadeResidue(Shot shot, int index, float dt)
        {
            var currentState = state;
            shot.remaining -= dt;
            if (shot.remaining <= 0f)
            {
                RemoveAt(index);
                return shot.kind != Ball.Burst || ExplodeLargeGrenade(shot.position, shot.largeRotation);
            }

            bool harryContact = harry.enabled && TouchesGrenade(shot.position);
            if (harryContact && !shot.largeHarryContact)
            {
                if (!shot.touched)
                {
                    shot.touched = true;
                    // Both native stationary classes replace their timer on the first hit.
                    shot.remaining = .2f;
                    health?.Hurt((int)rules.grenadeDamage);
                    if (state != currentState || !isActiveAndEnabled) return false;
                }
                sounds?.PlaySpatial(shot.position, LargeImpactCue, LargeImpactRadius);
            }
            shot.largeHarryContact = harryContact;

            largeOverlapScratch.Clear();
            Vector3 extent = Vector3.one * GrenadeContactRadius;
            var contacts = largeOverlapHits;
            int count = Physics.OverlapBoxNonAlloc(shot.position, extent, contacts,
                Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            if (count == contacts.Length)
            {
                contacts = Physics.OverlapBox(shot.position, extent, Quaternion.identity,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
                count = contacts.Length;
            }
            for (int i = 0; i < count; i++)
            {
                var collider = contacts[i];
                if (!collider || collider == harry || collider.transform.IsChildOf(transform) ||
                    !collider.transform.IsChildOf(root)) continue;
                var pawn = DynamicLargePawn(collider);
                if (!pawn || !largeOverlapScratch.Add(pawn) || shot.largeContacts.Contains(pawn)) continue;
                sounds?.PlaySpatial(shot.position, LargeImpactCue, LargeImpactRadius);
            }
            foreach (var entry in smallPawns)
            {
                var pawn = entry.Key;
                var dimensions = entry.Value;
                if (!pawn || pawn == transform || pawn == harry.transform || !pawn.gameObject.activeInHierarchy ||
                    !dimensions.CollideActors) continue;
                Vector3 gap = pawn.position - shot.position;
                float radius = dimensions.CollisionRadius + GrenadeContactRadius;
                if (Mathf.Abs(gap.y) > dimensions.CollisionHeight + GrenadeContactRadius ||
                    gap.x * gap.x + gap.z * gap.z > radius * radius ||
                    !largeOverlapScratch.Add(pawn) || shot.largeContacts.Contains(pawn)) continue;
                sounds?.PlaySpatial(shot.position, LargeImpactCue, LargeImpactRadius);
            }
            shot.largeContacts.Clear();
            shot.largeContacts.UnionWith(largeOverlapScratch);
            return true;
        }

        private bool ExplodeLargeGrenade(Vector3 point, Quaternion rotation)
        {
            var currentState = state;
            float radius = rules.grenadeRadius * Unit;
            float distance = Vector3.Distance(point, HarryCenter);
            if (distance < radius)
            {
                largeCamera?.ShakeBasiliskHit(.3f, 200f);
                float ratio = distance / radius;
                int rawDamage = (int)(rules.grenadeDamage - rules.grenadeDamage * ratio);
                // Even raw zero invokes Harry.TakeDamage and its configured minimum.
                health?.Hurt(rawDamage);
                if (state != currentState || !isActiveAndEnabled) return false;
            }

            Vector3 origin = point + Vector3.up * (5f * Unit);
            Vector3 toHead = HarryCenter + Vector3.up * (harry.height * .25f) - point;
            float pitch = Mathf.Atan2(toHead.y, new Vector2(toHead.x, toHead.z).magnitude) + Mathf.PI;
            Vector3 behind = (origin - HarryCenter).normalized;
            float behindDistance = Vector3.Distance(origin, HarryCenter + 2f * harry.radius * behind) / Unit;
            float speed = behindDistance > 390f ? 350f : 300f;
            float gravity = behindDistance > 390f ? 350f : behindDistance > 356f ? 300f : 200f;
            float elevation = Mathf.Sin(behindDistance * gravity / (speed * speed)) * .5f;
            for (int i = 0; i < 10; i++)
            {
                int yaw = (65536 / 10) * i + Random.Range(0, 10000);
                var horizontal = Quaternion.Euler(0f, yaw * DegreesPerRotator, 0f) * Vector3.forward;
                // PostBeginPlay tilts and normalizes the authored pitch first. StateExplosion then
                // replaces only Z in UE coordinates, preserving its signed horizontal component.
                var vector = (horizontal * Mathf.Cos(pitch) +
                    Vector3.up * (Mathf.Sin(pitch) + .4f)).normalized;
                vector.y = elevation;
                Vector3 direction = vector.normalized;
                AddShot(new Shot
                {
                    kind = Ball.Shard, gravity = rules.shardsGravity * Unit, remaining = LargeLifetime,
                    position = origin, velocity = direction * (speed * Unit),
                    largeInitialized = true,
                    largeRotation = direction == Vector3.zero ? Quaternion.identity : Quaternion.LookRotation(direction)
                });
            }
            AddShot(new Shot
            {
                kind = Ball.BurstCenter, position = point, remaining = GrenadeFuse,
                largeInitialized = true, largeRotation = rotation
            });
            Debug.Log($"Fire crab {name} grenade split into ten shards at {point:F3}");
            return true;
        }
    }
}
