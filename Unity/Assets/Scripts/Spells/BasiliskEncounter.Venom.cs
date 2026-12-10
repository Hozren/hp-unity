using System.Collections;
using System.IO;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed partial class BasiliskEncounter
    {
        private const float SpitTween = .5f;
        private const float SpitPeriod = 1f / 20f;
        private const float SpitExtent = 10f * Unit;
        private const float PoolFloorTolerance = SpitExtent * .5f + 10f * Unit;
        private const float SpitLifetime = 8f;
        private const float SpitSoundDistance = 1000000f * Unit;
        private const int AcidHitDamage = 25;
        private const float AcidHitInterval = .333f;
        private const float PoolDamageInterval = .5f;
        private const float RotatorUnit = 360f / 65536f;

        private readonly RaycastHit[] venomWallHits = new RaycastHit[16];
        private static readonly ActorProperties venomPoolAppearance = new ActorProperties { AmbientGlow = 128, RenderStyle = 3 };

        private EctoplasmContactAudio ectoplasmFeedback;
        private float venomFloor = -317.658081f * Unit;
        private int venomGeneration;
        private int venomRestoreEpoch;
        private bool retaliating;
        private float retaliatoryYaw;
        private UnrealPackage venomModels;
        private PackageExport venomPoolMesh;
        private PlacedModelDefaults.Settings venomPoolDefaults;

        private void InitializeVenom()
        {
            mouth.maxDistance = SpitSoundDistance;
            mouth.rolloffMode = AudioRolloffMode.Linear;
            string system = Path.Combine(gameData, "System");
            venomModels = UnrealPackage.Open(Path.Combine(system, "HProps.u"));
            var game = UnrealPackage.Open(Path.Combine(system, "hgame.u"));
            new ClassModelCatalog(game, venomModels).TryFind("AcidSpitPool", out venomPoolMesh);
            if (venomPoolMesh != null)
            {
                var engine = UnrealPackage.Open(Path.Combine(system, "Engine.u"));
                venomPoolDefaults = new PlacedModelDefaults(game, engine).Get("hgame", "AcidSpitPool");
            }
        }

        private void BeginVenomSpray(string sequence)
        {
            Animate(Move.Spit, sequence, .75f, SpitTween);
            state.duration += SpitTween;
            state.spitTime = SpitPeriod;
        }

        private void TickVenomAttack(float delta)
        {
            if (delta <= 0f) return;
            if (state.move == Move.Spit)
            {
                float sample = state.time - SpitTween;
                float duration = state.duration - SpitTween;
                float start = state.blind ? 18f / 61f : 10f / 46f;
                float end = state.blind ? 53f / 61f : 38f / 46f;
                if (sample >= start * duration && sample <= end * duration)
                {
                    state.spitTime += delta;
                    if (state.spitTime >= SpitPeriod)
                    {
                        state.spitTime %= SpitPeriod;
                        LaunchVenom(aimed: true);
                    }
                }
                // Blind spray sets DesiredRotation.Yaw from 36 UU ahead of the body.
                if (state.blind)
                {
                    Vector3 direction = harry.position - boss.position - boss.forward * (36f * Unit);
                    if (direction.x * direction.x + direction.z * direction.z > .0001f)
                        TurnVenomYaw(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, delta);
                }
            }

            if (!state.blind || state.move != Move.Hit)
            {
                retaliating = false;
                return;
            }
            if (!retaliating)
            {
                retaliating = true;
                retaliatoryYaw = boss.eulerAngles.y;
            }
            // stateHit_2_ rolls once per actor tick and changes DesiredRotation.
            if (Random.Range(0, 12) == 0)
            {
                retaliatoryYaw += (Random.Range(0, 2) * 2 - 1) * 4000 * RotatorUnit;
                LaunchVenom(aimed: false);
            }
            TurnVenomYaw(retaliatoryYaw, delta);
        }

        private void TurnVenomYaw(float target, float delta)
        {
            var angles = boss.eulerAngles;
            angles.y = ActorProperties.StepYaw(angles.y, target, 50000 * RotatorUnit, delta);
            boss.rotation = Quaternion.Euler(angles);
        }

        private void LaunchVenom(bool aimed)
        {
            if (!head) return;
            Vector3 origin = head.position;
            Vector3 velocity;
            Quaternion rotation = head.rotation;
            if (aimed)
            {
                float flight = difficulty == 2 ? .18f : difficulty == 1 ? .5f : 1.3f;
                // CastSpitSpell solves the aim using -200 UU/s^2 regardless of the
                // chamber's actual -512 UU/s^2 falling acceleration.
                velocity = (harry.position - origin) / flight + Vector3.up * (100f * Unit * flight);
                if (velocity.sqrMagnitude > 0f) rotation = Quaternion.LookRotation(velocity);
                velocity.y += 40f * Unit * Mathf.Cos(8f * Time.time);
            }
            else velocity = rotation * Vector3.forward * (1000f * Unit);

            sounds?.PlayAt(mouth, "Critters_sfx.Basilisk_spit_acid", .7f, Random.Range(.8f, 1.2f));
            var projectile = new GameObject("AcidSpit").transform;
            projectile.SetParent(transform, false);
            projectile.SetPositionAndRotation(origin, rotation);
            if (sounds)
            {
                var source = projectile.gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 1f;
                source.maxDistance = SpitSoundDistance;
                source.rolloffMode = AudioRolloffMode.Linear;
                sounds.PlayControlled(source, "Critters_sfx.Basilisk_spit_acid2", .7f, Random.Range(.8f, 1.2f), false);
            }
            var emitter = particles?.CreateEmitter("SnakeVenomFX", transform,
                transform.InverseTransformPoint(origin), true);
            if (emitter) emitter.rotation = rotation;
            StartCoroutine(FlyVenom(projectile, emitter, velocity, venomGeneration, state.blind ? 1f : .2f));
        }

        private IEnumerator FlyVenom(Transform projectile, Transform emitter, Vector3 velocity, int generation, float poolShrinkMultiplier)
        {
            int restoreEpoch = venomRestoreEpoch;
            float remaining = SpitLifetime;
            yield return null;
            bool flying = true;
            while (projectile && flying && restoreEpoch == venomRestoreEpoch)
            {
                float delta = Time.deltaTime;
                remaining -= delta;
                if (remaining < 0f) break;

                // StateFlying.Tick updates the detached emitter before falling physics moves the actor.
                if (emitter) emitter.position = projectile.position;
                // AActor::physFalling steps at most eight times. On a long frame
                // it uses min(.1, remaining-frame-time/2), even for a single actor tick.
                for (int iteration = 0; delta > 0f && flying && iteration < 8; iteration++)
                {
                    float tick = delta > .1f ? Mathf.Min(.1f, delta * .5f) : delta;
                    delta -= tick;
                    flying = AdvanceVenom(projectile, ref velocity, tick, generation, poolShrinkMultiplier);
                }
                if (flying) yield return null;
            }
            if (emitter)
            {
                if (restoreEpoch == venomRestoreEpoch) emitter.GetComponent<OriginalParticleEmitter>().Shutdown();
                else Destroy(emitter.gameObject);
            }
            if (projectile) Destroy(projectile.gameObject);
        }

        private bool AdvanceVenom(Transform projectile, ref Vector3 velocity, float delta, int generation, float poolShrinkMultiplier)
        {
            Vector3 origin = projectile.position;
            Vector3 previousVelocity = velocity;
            velocity += Vector3.down * (512f * Unit * delta);
            velocity.y = Mathf.Max(velocity.y, -2500f * Unit);
            Vector3 step = (previousVelocity + velocity) * (.5f * delta);
            float distance = step.magnitude;
            if (distance <= 0f) return true;

            var ray = new Ray(origin, step / distance);
            bool blocked = TraceVenomWall(ray, distance, out var wall);
            float wallDistance = blocked ? wall.distance : distance;
            bool armed = generation == venomGeneration;
            if (armed && harry && ActorCollision.IntersectsCylinder(ray, harry.position,
                15f * Unit + SpitExtent, 42f * Unit + SpitExtent, wallDistance, out float contact))
            {
                projectile.position = ray.GetPoint(contact);
                ApplyDirectVenom(projectile.position);
                return false;
            }

            projectile.position = ray.GetPoint(wallDistance);
            if (!blocked) return true;

            if (projectile.position.y <= venomFloor + PoolFloorTolerance)
            {
                if (armed) StartCoroutine(GrowVenomPool(projectile.position, generation, poolShrinkMultiplier));
                return false;
            }

            // HitWall reflects at 25% of incoming speed with a 100 UU/s minimum.
            velocity = Vector3.Reflect(velocity, wall.normal) * .25f;
            float bounceSpeed = velocity.magnitude;
            if (bounceSpeed < 100f * Unit)
                velocity = (bounceSpeed > 0f ? velocity / bounceSpeed : wall.normal) * (100f * Unit);
            projectile.position += wall.normal * .001f;
            return true;
        }

        private bool TraceVenomWall(Ray ray, float distance, out RaycastHit nearest)
        {
            nearest = default;
            Vector3 extent = Vector3.one * SpitExtent;
            int count = Physics.BoxCastNonAlloc(ray.origin, extent, ray.direction, venomWallHits, Quaternion.identity,
                distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var contacts = venomWallHits;
            if (count == contacts.Length)
            {
                contacts = Physics.BoxCastAll(ray.origin, extent, ray.direction, Quaternion.identity, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = contacts.Length;
            }
            for (int i = 0; i < count; i++)
            {
                var hit = contacts[i];
                if (hit.distance > distance || hit.collider is CharacterController ||
                    hit.collider.GetComponent<PlayerOnlyBlocker>() || !hit.transform.IsChildOf(transform) ||
                    hit.transform.IsChildOf(boss)) continue;
                distance = hit.distance;
                nearest = hit;
            }
            return nearest.collider;
        }

        private void ApplyDirectVenom(Vector3 contact)
        {
            // AcidHit's damage gate does not suppress the projectile's native
            // CreateHitEffects call. Generic Harry reaction work is shared.
            int restoreEpoch = venomRestoreEpoch;
            if (playerHealth)
            {
                int damage = playerHealth.HurtByProjectile(AcidHitDamage, suppressHealthDamage: state.acidHitCooldown > 0f);
                if (restoreEpoch != venomRestoreEpoch) return;
                if (damage > 0) state.acidHitCooldown = AcidHitInterval;
            }
            sounds?.PlaySpatial(contact, "Adv11_COS.ss_COS_venom_hit_Harry", 2000f * Unit);
            if (particles) particles.CreateEmitter("Flip_hit", transform, transform.InverseTransformPoint(contact), true);
        }

        private IEnumerator GrowVenomPool(Vector3 point, int generation, float shrinkMultiplier)
        {
            int restoreEpoch = venomRestoreEpoch;
            var pool = new GameObject("AcidSpitPool").transform;
            pool.SetParent(transform, false);
            pool.SetPositionAndRotation(point, Quaternion.Euler(0f, Random.Range(0, 65536) * RotatorUnit, 0f));
            var lights = GetComponent<WorldLights>();
            CharacterModel visual = null;
            if (venomPoolMesh != null)
            {
                visual = CharacterModel.Create(venomModels, venomPoolMesh, pool);
                GetComponent<WorldCharacterModels>()?.DressModel(visual, venomPoolDefaults, venomPoolAppearance);
                lights?.RegisterModel(visual, pool, venomPoolAppearance);
                if (visual.PlaySequence("idle1", loop: true)) visual.SeekNormalizedPhase(Random.Range(0f, .9f));
            }
            pool.localScale = Vector3.zero;
            float grow = .3f * Random.Range(.8f, 1.2f);
            float shrink = 17f * shrinkMultiplier * Random.Range(.8f, 1.2f);
            if (Random.value > .75f)
                sounds?.PlaySpatial(point, $"Adv11_COS.ss_COS_venomland_0{Random.Range(1, 7)}E", 1600f * Unit,
                    Random.Range(.3f, .6f), AudioRolloffMode.Linear, Random.Range(.8f, 1.2f));

            float elapsed = 0f, damageElapsed = 0f;
            bool growing = true;
            while (pool && restoreEpoch == venomRestoreEpoch)
            {
                yield return null;
                if (restoreEpoch != venomRestoreEpoch) break;
                float delta = Time.deltaTime;
                elapsed += delta;
                float scale = growing ? Mathf.Clamp01(elapsed / grow) : 1f - elapsed / shrink;
                if (scale <= 0f && !growing) break;
                pool.localScale = Vector3.one * scale;
                if (growing && scale >= 1f)
                {
                    growing = false;
                    elapsed = 0f;
                }

                damageElapsed += delta;
                if (damageElapsed >= PoolDamageInterval)
                {
                    damageElapsed %= PoolDamageInterval;
                    if (generation != venomGeneration || !harry) continue;
                    Vector3 offset = harry.position - point;
                    float reach = (15f + 44f * scale) * Unit;
                    if (Mathf.Abs(offset.y) < 47f * Unit && offset.x * offset.x + offset.z * offset.z < reach * reach)
                    {
                        int damage = playerHealth ? playerHealth.Hurt(2) : 0;
                        if (ectoplasmFeedback) ectoplasmFeedback.FlashOnVenomPoolDamage(damage);
                    }
                }
            }
            if (visual) lights?.UnregisterRenderer(visual.Renderer);
            if (pool) Destroy(pool.gameObject);
        }

        private void DisarmVenom()
        {
            // BeatBoss turns off damage and pool creation for existing actors.
            // Their particles and meshes still finish their native lifetimes.
            venomGeneration++;
        }

        private void InvalidateRestoredVenom()
        {
            venomRestoreEpoch++;
            retaliating = false;
        }
    }
}
