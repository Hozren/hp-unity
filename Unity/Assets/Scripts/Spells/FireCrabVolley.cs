using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Spells
{
    internal sealed class FireCrabVolley : MonoBehaviour, IMapCheckpoint
    {
        private const float Unit = .0254f;
        private const float Gravity = -512f * Unit;
        private const float ShotRadius = 2f * Unit;
        private const float SpellLifetime = 10f;
        private const float GrenadeFuse = 2.5f;
        private const float GrenadeContactRadius = 10f * Unit;
        private enum Phase { Patrol, Roar, Prepare, Volley, Grenade, Strafe, Reposition, GrenadeRecovery, KnockBack, Look }
        private enum Ball { Small, Grenade, Burst, Shard, BurstCenter }

        [Serializable]
        private sealed class Shot
        {
            public Ball kind;
            public Vector3 position, velocity;
            public float gravity, remaining, bounceTime;
            public bool touched;
            [NonSerialized] public Transform visual;
        }

        [Serializable]
        private sealed class Snapshot
        {
            public Phase phase;
            public float remaining;
            public int shots;
            public bool left;
            public List<Shot> fire = new List<Shot>();
        }

        private sealed class Rules
        {
            public float range, cooldown, spacing, damage, grenadeAccuracyDistance, grenadeDamage,
                grenadeRadius, grenadeGravity, bounceTime, shardsGravity, strafeSpeed, flightDistance, flightInterval,
                grenadeFlightDistance, grenadeFlightInterval;
            public int shots, accuracyMin, accuracyMax;
            public bool canStrafe, playRoar, moveAround;
            public string roar, attack;

            public void Read(UnrealPackage pkg, PackageExport actor, bool large)
            {
                void Number(string key, ref float value)
                {
                    if (TaggedDefaults.TryFloat(pkg, actor, key, out float found)) value = found;
                }
                void Integer(string key, ref int value)
                {
                    if (TaggedDefaults.TryInt(pkg, actor, key, out int found)) value = found;
                }
                void Flag(string key, ref bool value)
                {
                    if (TaggedDefaults.TryBool(pkg, actor, key, out bool found)) value = found;
                }
                void Sound(string key, ref string value)
                {
                    if (TaggedDefaults.TryObject(pkg, actor, key, out int found)) value = pkg.ObjectName(found);
                }
                Number("fAttackRange", ref range);
                Number("TimeUntilNextFireDefault", ref cooldown);
                Number("timeBetweenShots", ref spacing);
                Number(large ? "smallSpellDamage" : "SpellDamage", ref damage);
                Number("largeSpellDamage", ref grenadeDamage);
                Number("GrenadeOnlyDistance", ref grenadeAccuracyDistance);
                Number("GrenadeRadius", ref grenadeRadius);
                Number("GrenadeGravity", ref grenadeGravity);
                Number("GrenadeExplosionGravity", ref shardsGravity);
                Number("GrenadeBounceInterval", ref bounceTime);
                Number("strafeSpeed", ref strafeSpeed);
                Number(large ? "fSmallIncreaseHitTimeDistance" : "fIncreaseHitTimeDistance", ref flightDistance);
                Number(large ? "fSmallHitTimeIncrement" : "fHitTimeIncrement", ref flightInterval);
                Number("fLargeIncreaseHitTimeDistance", ref grenadeFlightDistance);
                Number("fLargeHitTimeIncrement", ref grenadeFlightInterval);
                Integer("iNumShotsBetweenPreAttack", ref shots);
                Integer("iAccuracyMin", ref accuracyMin);
                Integer("iAccuracyMax", ref accuracyMax);
                Flag("bCanStrafe", ref canStrafe);
                Flag("bPlayRoar", ref playRoar);
                Flag("bMoveAround", ref moveAround);
                Sound("RoarSound", ref roar);
                Sound("AttackSound", ref attack);
            }
        }

        private Snapshot state = new Snapshot();
        private Rules rules;
        private ActorProperties data;
        private CharacterModel model;
        private CharacterController harry;
        private CutsceneDirector director;
        private Transform root;
        private AudioSource audioSource;
        private MapSoundEffects sounds;
        private MapParticleEffects particles;
        private MapSavePoints health;
        private PlacedSpellTargets crab;
        private readonly RaycastHit[] shotHits = new RaycastHit[16];
        private bool large;

        internal bool Busy => state.phase != Phase.Patrol;

        internal static FireCrabVolley Install(UnrealPackage map, PackageExport actor, UnrealPackage game,
            Transform root, PlacedSpellTargets crab, CharacterModel model, ActorProperties data, bool large)
        {
            var player = root.GetComponentInChildren<CharacterController>(true);
            if (!player) return null;
            var rules = new Rules();
            void ReadDefaults(string name)
            {
                var type = Array.Find(game.Exports, item => item.ClassIndex == 0 && item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (type != null) rules.Read(game, type, large);
            }
            ReadDefaults("firecrab");
            ReadDefaults(large ? "firecrabLarge" : "firecrabSmall");
            string actorClass = map.ClassName(actor);
            if (!large && !actorClass.Equals("firecrabSmall", StringComparison.OrdinalIgnoreCase)) ReadDefaults(actorClass);
            rules.Read(map, actor, large);
            var volley = crab.gameObject.AddComponent<FireCrabVolley>();
            volley.root = root;
            volley.harry = player;
            volley.model = model;
            volley.data = data;
            volley.rules = rules;
            volley.large = large;
            volley.crab = crab;
            volley.health = root.GetComponent<MapSavePoints>();
            volley.sounds = root.GetComponent<MapSoundEffects>();
            volley.particles = root.GetComponent<MapParticleEffects>();
            volley.audioSource = crab.gameObject.AddComponent<AudioSource>();
            volley.audioSource.spatialBlend = 1f;
            volley.audioSource.playOnAwake = false;
            volley.state.remaining = rules.cooldown;
            return volley;
        }

        private void Start() => director = root.GetComponent<CutsceneDirector>();

        internal void Interrupt()
        {
            state.phase = Phase.Patrol;
            state.remaining = rules.cooldown;
            state.shots = 0;
            crab.ResumeCrabPatrol();
        }

        internal void Recoil() => Play(Phase.KnockBack, "KnockBack");

        private Vector3 HarryCenter => harry.transform.TransformPoint(harry.center);

        private void Update()
        {
            if (!harry || !health || Time.deltaTime <= 0f) return;
            if (director && (director.PlayerCaptured || director.HoldsActor(data.CutName)))
            {
                ClearShots();
                if (Busy) Interrupt();
                return;
            }
            AdvanceShots(Time.deltaTime);
            if (!isActiveAndEnabled) return;
            if (!crab.CanFire)
            {
                if (Busy) Interrupt();
                return;
            }
            // The mover may have advanced in Update since the last physics tick.
            crab.FollowCrabBase();
            state.remaining -= Time.deltaTime;
            Vector3 offset = HarryCenter - transform.position;
            if (state.phase == Phase.Strafe) Strafe(offset);
            else if (state.phase == Phase.Reposition) StrafeTowardCover(offset);
            if (state.remaining > 0f) return;
            bool inRange = offset.sqrMagnitude < Mathf.Pow(rules.range * Unit, 2);
            switch (state.phase)
            {
                case Phase.Patrol:
                    if (!inRange || (!large && !Visible(HarryCenter)))
                    {
                        if (!large) state.remaining = 2f;
                        return;
                    }
                    if (rules.playRoar)
                    {
                        Face(offset);
                        int sample = Random.Range(0, 4);
                        Sound(sample == 0 ? rules.roar : rules.roar + "_" + (char)('A' + sample - 1),
                            Random.Range(.6f, 1f), Random.Range(.8f, 1.2f));
                        Play(Phase.Roar, "roar");
                    }
                    else Prepare(offset);
                    break;
                case Phase.Roar:
                    Prepare(offset);
                    break;
                case Phase.Prepare:
                case Phase.Volley:
                    if (!large && state.phase == Phase.Volley && !Visible(HarryCenter) &&
                        rules.moveAround)
                    {
                        Face(-offset);
                        float side = Vector3.Cross(transform.position, HarryCenter).y;
                        model.PlaySequence(side > 0f ? "StrafeLeft" : side < 0f ? "StrafeRight" : "Walk", true);
                        state.phase = Phase.Reposition;
                        state.remaining = 1.5f;
                    }
                    else ContinueVolley(offset, inRange);
                    break;
                case Phase.Grenade:
                    Face(-offset);
                    Fire(true);
                    state.phase = Phase.GrenadeRecovery;
                    state.remaining = .8f;
                    break;
                case Phase.GrenadeRecovery:
                    EndVolley();
                    break;
                case Phase.Strafe:
                    if (inRange) Prepare(offset);
                    else EndVolley(.3f);
                    break;
                case Phase.Reposition:
                    if (Visible(HarryCenter)) ContinueVolley(offset, inRange);
                    else EndVolley(.8f);
                    break;
                case Phase.KnockBack:
                    Play(Phase.Look, "Look");
                    break;
                case Phase.Look:
                    EndVolley(1f);
                    break;
            }
        }

        private void ContinueVolley(Vector3 offset, bool inRange)
        {
            if (!large && !Visible(HarryCenter) && state.shots > 0)
            {
                EndVolley(.8f);
                return;
            }
            if (state.shots > 0)
            {
                state.shots--;
                if (large && offset.magnitude >= rules.grenadeAccuracyDistance * Unit)
                {
                    state.phase = Phase.Volley;
                    state.remaining = rules.spacing;
                }
                else
                {
                    Face(-offset);
                    Sound(rules.attack);
                    Fire(false);
                    Play(Phase.Volley, "Attack", rules.spacing);
                }
            }
            else if (large) PrepareGrenade(offset);
            else if (rules.canStrafe)
            {
                state.left = !state.left;
                model.PlaySequence(state.left ? "StrafeLeft" : "StrafeRight", true, 2f);
                state.phase = Phase.Strafe;
                state.remaining = .65f;
            }
            else if (inRange) Prepare(offset);
            else EndVolley(.3f);
        }

        private void Prepare(Vector3 offset)
        {
            Face(-offset);
            state.shots = large ? 4 : rules.shots;
            if (large && offset.magnitude >= rules.grenadeAccuracyDistance * Unit)
            {
                state.phase = Phase.Prepare;
                state.remaining = 0f;
            }
            else
            {
                Sound("firecrab_preattack");
                Play(Phase.Prepare, "preattack");
            }
        }

        private void PrepareGrenade(Vector3 offset)
        {
            Face(-offset);
            Sound("firecrab_preattack");
            Play(Phase.Grenade, "preattack");
        }

        private void EndVolley(float pause = 0f)
        {
            Interrupt();
            state.remaining += pause;
            model.SetIdle("Idle");
        }

        private void Play(Phase phase, string animation, float pause = 0f)
        {
            model.PlaySequence(animation, holdAtEnd: true);
            state.phase = phase;
            state.remaining = model.SequenceDuration(animation) + pause;
        }

        private bool Visible(Vector3 point)
        {
            var start = transform.position + Vector3.up * (12f * Unit);
            var delta = point - start;
            return !Physics.Raycast(start, delta.normalized, out var obstruction, delta.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || obstruction.collider == harry;
        }

        private void Face(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude > .0001f) crab.FaceCrab(Quaternion.LookRotation(direction));
        }

        private void Strafe(Vector3 offset)
        {
            Face(-offset);
            MoveAlongFloor(StrafeDirection(), rules.strafeSpeed);
        }

        private Vector3 StrafeDirection() =>
            Quaternion.Euler(0f, (state.left ? -1f : 1f) * (90f - 4000f * 360f / 65536f), 0f) * transform.forward;

        private void StrafeTowardCover(Vector3 offset)
        {
            Vector3 away = new Vector3(-offset.x, 0f, -offset.z).normalized;
            float side = Vector3.Cross(transform.position, HarryCenter).y;
            var direction = side == 0f ? away : Quaternion.Euler(0f, Mathf.Sign(side) * 90f, 0f) * away;
            MoveAlongFloor(direction, data.GroundSpeed.GetValueOrDefault());
        }

        private void MoveAlongFloor(Vector3 direction, float speed)
        {
            float step = speed * Unit * Time.deltaTime;
            if (step <= 0f || direction.sqrMagnitude < .0001f) return;
            if (crab.HasCrabBase)
            {
                crab.MoveCrabOnBase(direction, step);
                return;
            }
            if (Physics.SphereCast(transform.position, data.CollisionRadius * .85f, direction, out _,
                step, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return;
            Vector3 next = transform.position + direction * step;
            var foot = next - Vector3.up * data.CollisionHeight;
            if (!Physics.Raycast(foot + Vector3.up * .4f, Vector3.down, out var floor, .8f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || floor.normal.y < .7f) return;
            next.y = floor.point.y + data.CollisionHeight;
            crab.MoveCrabAlongFloor(next, floor.transform);
        }

        private void Sound(string name, float gain = 1f, float pitch = 1f)
        {
            if (!string.IsNullOrEmpty(name)) sounds?.PlayAt(audioSource, "Critters_sfx." + name, gain, pitch);
        }

        private void Fire(bool grenade)
        {
            var start = transform.position + Vector3.up * (12f * Unit);
            Vector3 target = HarryCenter;
            if (grenade)
            {
                float towardCrab = transform.eulerAngles.y;
                float random = towardCrab + Random.Range(-4095, 8193) * 360f / 65536f;
                float angle = towardCrab + (Random.value < .5f ? -random : random);
                target += Quaternion.Euler(0f, angle, 0f) * Vector3.forward * (Random.Range(100, 200) * Unit);
            }
            else
            {
                start += (-transform.forward * 3f + Vector3.up) * Unit;
                var direction = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                target += direction * ((rules.accuracyMin + Random.Range(0, rules.accuracyMax)) * Unit);
            }
            float gravity = grenade ? rules.grenadeGravity * Unit : Gravity;
            float authoredDistance = grenade ? rules.grenadeFlightDistance : rules.flightDistance;
            float interval = grenade ? rules.grenadeFlightInterval : rules.flightInterval;
            float flight = Mathf.Max(.06f, Vector3.Distance(start, HarryCenter) / (Mathf.Max(authoredDistance, 1f) * Unit) * interval);
            AddShot(new Shot {
                kind = grenade ? Ball.Grenade : Ball.Small, position = start, gravity = gravity,
                velocity = (target - start) / flight - Vector3.up * (.5f * gravity * flight),
                remaining = SpellLifetime, bounceTime = grenade ? rules.bounceTime : 0f
            });
            Debug.Log($"Fire crab {name} launched {(grenade ? "grenade" : "fire")} at {target:F3}");
        }

        private void AddShot(Shot shot)
        {
            BuildVisual(shot);
            state.fire.Add(shot);
        }

        private void BuildVisual(Shot shot)
        {
            shot.visual = new GameObject("Crab " + shot.kind).transform;
            shot.visual.SetParent(root, false);
            shot.visual.position = shot.position;
            string effect = shot.kind == Ball.Burst ? "Crabfire3" : shot.kind == Ball.BurstCenter ? "Crabfireball" : "Crabfire";
            // These original emitters have no ParticlesMax and emit until the projectile shuts them down.
            particles?.CreateEmitter(effect, shot.visual, Vector3.zero, true);
            if (shot.kind == Ball.Grenade)
                particles?.CreateEmitter("Crabfireball", shot.visual, Vector3.zero, true);
        }

        private void AdvanceShots(float dt)
        {
            for (int i = state.fire.Count - 1; i >= 0; i--)
            {
                var shot = state.fire[i];
                shot.remaining -= dt;
                shot.bounceTime -= dt;
                if (shot.kind == Ball.Burst || shot.kind == Ball.BurstCenter)
                {
                    if (!shot.touched && TouchesGrenade(shot.position))
                    {
                        shot.touched = true;
                        if (shot.kind == Ball.Burst) shot.remaining = .2f;
                        health?.Hurt((int)rules.grenadeDamage);
                        if (!isActiveAndEnabled) return;
                    }
                    if (shot.remaining > 0f) continue;
                    RemoveAt(i);
                    if (shot.kind == Ball.Burst) Explode(shot.position);
                    if (!isActiveAndEnabled) return;
                    continue;
                }
                Vector3 step = (shot.velocity + Vector3.up * (.5f * shot.gravity * dt)) * dt;
                shot.velocity += Vector3.up * (shot.gravity * dt);
                var ray = new Ray(shot.position, step.normalized);
                bool wall = FindWall(ray, step.magnitude, out var hit);
                bool player = ActorCollision.IntersectsCylinder(ray, HarryCenter,
                    harry.radius + ShotRadius, harry.height * .5f + ShotRadius, wall ? hit.distance : step.magnitude, out _);
                if (player)
                {
                    RemoveAt(i);
                    int damage = (int)(shot.kind == Ball.Grenade ? rules.grenadeDamage : rules.damage);
                    health?.Hurt(damage);
                    Debug.Log($"Fire crab {name} hit Harry ({shot.kind}, {damage})");
                    if (!isActiveAndEnabled) return;
                }
                else if (wall)
                {
                    if (shot.kind == Ball.Grenade && hit.normal.y < .6f && shot.bounceTime > 0f)
                    {
                        shot.position = ray.GetPoint(hit.distance) + hit.normal * .001f;
                        shot.velocity = Vector3.Reflect(shot.velocity, hit.normal) * .4f;
                        shot.visual.position = shot.position;
                        continue;
                    }
                    RemoveAt(i);
                    if (shot.kind == Ball.Grenade)
                        AddShot(new Shot { kind = Ball.Burst, position = ray.GetPoint(hit.distance), remaining = GrenadeFuse });
                    else particles?.SpawnAt("SmokeExplo_01", hit.point);
                }
                else if (shot.remaining <= 0f) RemoveAt(i);
                else
                {
                    shot.position += step;
                    shot.visual.position = shot.position;
                }
            }
        }

        private bool FindWall(Ray ray, float distance, out RaycastHit nearest)
        {
            nearest = default;
            int hits = Physics.SphereCastNonAlloc(ray, ShotRadius, shotHits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                var hit = shotHits[i];
                if (hit.collider == harry || hit.transform.IsChildOf(transform) || hit.distance > distance) continue;
                distance = hit.distance;
                nearest = hit;
            }
            return nearest.collider;
        }

        private bool TouchesGrenade(Vector3 point)
        {
            var offset = HarryCenter - point;
            float combinedRadius = harry.radius + GrenadeContactRadius;
            return Mathf.Abs(offset.y) <= harry.height * .5f + GrenadeContactRadius &&
                offset.x * offset.x + offset.z * offset.z <= combinedRadius * combinedRadius;
        }

        private void Explode(Vector3 point)
        {
            float radius = rules.grenadeRadius * Unit;
            float distance = Vector3.Distance(point, HarryCenter);
            if (distance < radius)
            {
                int damage = (int)(rules.grenadeDamage * (1f - distance / radius));
                if (damage > 0) health?.Hurt(damage);
            }
            if (!isActiveAndEnabled) return;
            AddShot(new Shot { kind = Ball.BurstCenter, position = point, remaining = GrenadeFuse });
            Vector3 origin = point + Vector3.up * (5f * Unit);
            var behind = (origin - HarryCenter).normalized;
            float distanceBehind = Vector3.Distance(origin, HarryCenter + 2f * harry.radius * behind) / Unit;
            float speed = distanceBehind > 390f ? 350f : 300f;
            float gravity = distanceBehind > 390f ? 350f : distanceBehind > 356f ? 300f : 200f;
            float elevation = Mathf.Sin(distanceBehind * gravity / (speed * speed)) * .5f;
            for (int i = 0; i < 10; i++)
            {
                var rotation = Quaternion.Euler(0f, i * 36f + Random.Range(0, 10000) * 360f / 65536f, 0f);
                var direction = (rotation * Vector3.forward + Vector3.up * elevation).normalized;
                AddShot(new Shot {
                    kind = Ball.Shard, gravity = rules.shardsGravity * Unit, remaining = SpellLifetime,
                    position = origin, velocity = direction * (speed * Unit)
                });
            }
        }

        private static void DestroyShot(Shot shot)
        {
            if (shot.visual) Destroy(shot.visual.gameObject);
        }

        private void RemoveAt(int index)
        {
            var visual = state.fire[index].visual;
            if (visual)
            {
                foreach (var emitter in visual.GetComponentsInChildren<OriginalParticleEmitter>()) emitter.Shutdown();
                Destroy(visual.gameObject, 3f);
            }
            state.fire.RemoveAt(index);
        }

        private void ClearShots()
        {
            foreach (var shot in state.fire) DestroyShot(shot);
            state.fire.Clear();
        }

        private void OnDisable() => ClearShots();

        internal void ReportForVerification()
        {
            Debug.Log($"MECH CRAB VOLLEY {name} phase={state.phase} remaining={state.remaining:F2} " +
                      $"left={state.left} strafeSpeed={rules.strafeSpeed:F1} attached={crab.HasCrabBase} pos={transform.position:F3}");
            if (state.phase == Phase.Strafe && crab.HasCrabBase)
                Debug.Log($"MECH CRAB STEP {name} {crab.DescribeCrabBaseStep(StrafeDirection(), rules.strafeSpeed * Unit * Time.deltaTime)}");
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(state);

        public void RestoreCheckpoint(string json)
        {
            ClearShots();
            state = JsonUtility.FromJson<Snapshot>(json);
            if (!isActiveAndEnabled) { state.fire.Clear(); return; }
            foreach (var shot in state.fire) BuildVisual(shot);
        }
    }
}
