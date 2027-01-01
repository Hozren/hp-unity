using System;
using System.Collections.Generic;
using System.Globalization;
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
    internal sealed class PixieAI : MonoBehaviour, IMapCheckpoint
    {
        private const float Unit = .0254f;
        private const float TerminalRadius = 6f * Unit;
        private const float LandingBackoff = .5f * Unit;
        private static readonly Vector3 TerminalExtent = new Vector3(TerminalRadius, .001f, TerminalRadius);
        private const string Critters = "Critters_sfx.";
        // Existing snapshot enum values stay intact.
        private enum Mode
        {
            Waiting, Flying, Hit, Recovering, Spin, Falling, Gone,
            InitialDelay, Spline, Approach, BiteWindup, BiteContact, Withdraw, Exploding, Lost
        }

        private CharacterModel model;
        private CharacterController player;
        private CutsceneDirector cutscene;
        private MapSoundEffects sounds;
        private MapParticleEffects effects;
        private Collider worldGeometry;
        private AudioSource wingFlaps;
        private CutsceneSpline spline;
        private Transform particles;
        private string tagName, flightEffect;
        private Vector3 home, withdrawalHome;
        private Vector3? patrolPoint;
        private readonly RaycastHit[] rayHits = new RaycastHit[16];
        private float sight, speed, damage, stunSeconds, radius, splineDelay, stopAttackDistance, encroachRadius;
        private float phaseTime, lifeTime, dropSpeed, splineTime, talkRemaining;
        private int hitsLeft;
        private bool spellEnabled;
        private Mode mode;

        internal static void Install(UnrealPackage map, Transform root, SpellInteraction spells,
            MapLightSettings settings, string stateAtLoad)
        {
            var player = root.GetComponentInChildren<CharacterController>(true);
            var actors = LevelActors.InLevel(map);
            var patrolPoints = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
            foreach (var actor in actors)
            {
                if (map.ClassName(actor) != "PatrolPoint") continue;
                var data = settings.Read(actor);
                if (!data.PresentIn(stateAtLoad) || string.IsNullOrEmpty(data.Tag)) continue;
                if (!patrolPoints.ContainsKey(data.Tag)) patrolPoints.Add(data.Tag, data.Position);
            }

            foreach (var actor in actors)
            {
                if (!string.Equals(map.ClassName(actor), "CornishPixie", StringComparison.OrdinalIgnoreCase)) continue;
                var data = settings.Read(actor).CloneLighting();
                if (!data.PresentIn(stateAtLoad)) continue;
                var host = root.Find(actor.Name);
                var skin = host ? host.GetComponentInChildren<CharacterModel>(true) : null;
                if (!skin) continue;
                if (data.DrawScale != 2f)
                {
                    float scale = data.DrawScale / 2f;
                    data.CollisionRadius = 30f * Unit * scale;
                    data.CollisionHeight = 20f * Unit * scale;
                }

                var pixie = host.gameObject.AddComponent<PixieAI>();
                pixie.model = skin;
                pixie.player = player;
                pixie.cutscene = root.GetComponent<CutsceneDirector>();
                pixie.sounds = root.GetComponent<MapSoundEffects>();
                pixie.effects = root.GetComponent<MapParticleEffects>();
                pixie.worldGeometry = pixie.effects?.MotionWorld?.Geometry;
                pixie.home = pixie.withdrawalHome = host.position;
                pixie.tagName = data.Tag;
                pixie.mode = data.SpiderWait ? Mode.Waiting : Mode.InitialDelay;
                pixie.phaseTime = Random.Range(0f, 2f);
                pixie.sight = data.SpiderSightRadius * Unit;
                pixie.speed = (data.GroundSpeed > 0f ? data.GroundSpeed.Value : 120f) * Unit;
                pixie.damage = data.ImpDamage ?? 2f;
                pixie.hitsLeft = Mathf.Max(1, data.PixieHits ?? 1);
                pixie.stunSeconds = data.PixieStunSeconds ?? 2f;
                pixie.splineDelay = data.PixieStayOnSpline;
                pixie.encroachRadius = data.PixieEncroachRadius * Unit;
                pixie.stopAttackDistance = data.PixieStopAttackDistance * Unit;
                pixie.flightEffect = data.PixieFlightEffect ?? "PixieFlying";
                pixie.radius = data.CollisionRadius;
                pixie.spellEnabled = true;
                pixie.wingFlaps = host.gameObject.AddComponent<AudioSource>();
                pixie.wingFlaps.playOnAwake = false;
                pixie.wingFlaps.spatialBlend = 1f;
                pixie.wingFlaps.maxDistance = 288f * Unit;
                if (data.PixieGoToPatrolPoint && !string.IsNullOrEmpty(data.PixiePatrolPointTag) &&
                    patrolPoints.TryGetValue(data.PixiePatrolPointTag, out var point))
                    pixie.patrolPoint = point;
                if (!string.IsNullOrEmpty(data.SpiderGroup) && data.SpiderGroup != "None")
                {
                    float speed = data.PawnSplineSpeed > 0f ? data.PawnSplineSpeed : pixie.speed / Unit;
                    CutsceneSpline.TryCreate(map, new[] { data.SpiderGroup, "speed=" + speed.ToString(CultureInfo.InvariantCulture), "align" },
                        0, out pixie.spline, pawnMotion: true);
                }
                skin.SetIdle("Fly");
                spells.TrackPixie(pixie);
                if (data.VulnerableToSpell != 0)
                {
                    data.CollideActors = data.ProjTarget = true;
                    spells.Register(actor, data, _ => pixie.Hit(), () => host.position,
                        () => pixie.isActiveAndEnabled && pixie.CanHit);
                }
            }
        }

        internal bool Receive(string tag)
        {
            if (mode != Mode.Waiting || !string.Equals(tag, tagName, StringComparison.OrdinalIgnoreCase)) return false;
            PlaySound(Critters + "PIX_talk_" + Random.Range(1, 7).ToString("00", CultureInfo.InvariantCulture), 1000f, .8f);
            if (patrolPoint.HasValue) mode = Mode.Approach;
            else EnterSpline();
            return true;
        }

        private bool CanHit => spellEnabled && hitsLeft > 0 && !(cutscene && cutscene.PlayerCaptured);

        private bool Hit()
        {
            if (!CanHit) return false;
            Debug.Log($"Pixie {name} hit remaining={hitsLeft-1}");
            PlaySound(Critters + "SPI_hit", 2000f, .9f, 1.6f, 2.2f);
            Ouch();
            DrainParticles();
            if (--hitsLeft > 0)
            {
                mode = Mode.Hit;
                model.PlaySequence("stun", holdAtEnd: true);
                phaseTime = model.SequenceDuration("stun");
            }
            else
            {
                spellEnabled = false;
                mode = Mode.Spin;
                model.PlaySequence("stunspin", true);
                model.SetSurfaceContact(false);
                transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                particles = SpawnEffect("PixieHit", true);
                phaseTime = .15f;
                lifeTime = stunSeconds;
                dropSpeed = 0f;
            }
            return true;
        }

        private Vector3 HarryPosition => player.transform.TransformPoint(player.center);

        private bool CanChase()
        {
            var delta = HarryPosition - transform.position;
            return EnemyRules.WithinSight(delta.sqrMagnitude, sight) && ClearPath(HarryPosition);
        }

        private bool ClearPath(Vector3 destination)
        {
            var offset = destination - transform.position;
            if (offset.sqrMagnitude < .0001f) return true;
            int count = Physics.RaycastNonAlloc(transform.position, offset.normalized, rayHits, offset.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = rayHits[i];
                if (hit.collider != player && !hit.transform.IsChildOf(transform)) return false;
            }
            return true;
        }

        private void EnterSpline()
        {
            mode = Mode.Spline;
            phaseTime = splineDelay;
            splineTime = 0f;
            talkRemaining = Random.Range(1f, 6f);
            spellEnabled = false;
            model.PlaySequence("Fly", true);
            RestorePresentation();
        }

        private void RestorePresentation()
        {
            if (!isActiveAndEnabled) return;
            if (mode == Mode.Spline)
            {
                if (!particles) particles = SpawnEffect(flightEffect, false);
                if (wingFlaps && !wingFlaps.isPlaying)
                    sounds?.PlayControlled(wingFlaps, Critters + "PIX_wingflap_loop", 1f, 1f, true);
            }
            else if (!particles)
            {
                if (mode == Mode.Spin) particles = SpawnEffect("PixieHit", true);
                if (mode == Mode.Exploding) particles = SpawnEffect("PixieExplode", true);
            }
        }

        private void EnterChase()
        {
            if (mode == Mode.Spline) DrainParticles();
            // Encroachment can leave the spline before its delay expires.
            // The spline's temporary protection must end on either exit path.
            spellEnabled = hitsLeft > 0;
            withdrawalHome = transform.position;
            mode = Mode.Flying;
            model.PlaySequence("Fly", true);
            AttackCry();
        }

        private void EnterWithdraw()
        {
            mode = Mode.Withdraw;
            model.PlaySequence("Fly", true);
        }

        private void Update()
        {
            float delta = Time.deltaTime;
            if (delta <= 0f || !player) return;

            switch (mode)
            {
                case Mode.Waiting:
                case Mode.Gone:
                    return;
                case Mode.InitialDelay:
                    if ((phaseTime -= delta) <= 0f) EnterSpline();
                    return;
                case Mode.Approach:
                    if (patrolPoint.HasValue && !MoveToward(patrolPoint.Value, 10f * Unit, delta)) return;
                    if (CanChase()) EnterChase();
                    else EnterSpline();
                    return;
                case Mode.Spline:
                    if ((phaseTime -= delta) < 0f)
                    {
                        spellEnabled = true;
                        if (CanChase()) { EnterChase(); return; }
                        if ((talkRemaining -= delta) <= 0f)
                        {
                            talkRemaining = Random.Range(1f, 6f);
                            PlaySound(Critters + "PIX_talk_" + Random.Range(1, 7).ToString("00", CultureInfo.InvariantCulture), 1000f, .8f);
                        }
                    }
                    if (EnemyRules.WithinSight((HarryPosition - transform.position).sqrMagnitude, encroachRadius)
                        && ClearPath(HarryPosition))
                    {
                        EnterChase();
                        return;
                    }
                    if (spline != null)
                    {
                        splineTime += delta;
                        transform.position = spline.Sample(splineTime, out var facing);
                        if (facing.sqrMagnitude > .0001f) transform.rotation = Quaternion.LookRotation(facing);
                    }
                    if (particles) particles.position = transform.position;
                    return;
                case Mode.Flying:
                    float biteDistance = player.radius + radius + 5f * Unit;
                    Vector3 harry = HarryPosition;
                    if (EnemyRules.BiteInReach((harry - transform.position).sqrMagnitude, biteDistance,
                        cutscene && cutscene.PlayerCaptured) && ClearPath(harry))
                    {
                        model.PlaySequence("Attack", playbackRate: 3f, holdAtEnd: true);
                        mode = Mode.BiteWindup;
                        phaseTime = .3f;
                    }
                    else if ((harry - withdrawalHome).sqrMagnitude > stopAttackDistance * stopAttackDistance)
                    {
                        mode = Mode.Lost;
                        phaseTime = 1.5f;
                        model.PlaySequence("Taunt", true);
                        AttackCry();
                    }
                    else MoveToward(harry + player.transform.forward * biteDistance - Vector3.up * (25f * Unit), 0f, delta);
                    return;
                case Mode.BiteWindup:
                    if ((phaseTime -= delta) > 0f) return;
                    PlaySound(Critters + "PIX_bite" + Random.Range(1, 6), 10000f);
                    mode = Mode.BiteContact;
                    phaseTime = .1f;
                    return;
                case Mode.BiteContact:
                    if ((phaseTime -= delta) > 0f) return;
                    if (EnemyRules.BiteInReach((HarryPosition - transform.position).sqrMagnitude,
                        player.radius + radius + 5f * Unit, cutscene && cutscene.PlayerCaptured) && ClearPath(HarryPosition))
                    {
                        MapSavePoints.Current?.Hurt((int)damage);
                        Debug.Log("Pixie attacked for " + damage);
                    }
                    EnterWithdraw();
                    return;
                case Mode.Lost:
                    if ((phaseTime -= delta) <= 0f) EnterWithdraw();
                    return;
                case Mode.Hit:
                    if ((phaseTime -= delta) > 0f) return;
                    mode = Mode.Recovering;
                    phaseTime = .1f;
                    model.PlaySequence("Idle", true);
                    return;
                case Mode.Recovering:
                    if ((phaseTime -= delta) <= 0f) EnterWithdraw();
                    return;
                case Mode.Withdraw:
                    if (MoveToward(withdrawalHome, 35f * Unit, delta)) EnterSpline();
                    return;
                case Mode.Spin:
                    if ((lifeTime -= delta) <= 0f) { Explode(); return; }
                    if ((phaseTime -= delta) > 0f) return;
                    DrainParticles();
                    AttackCry();
                    mode = Mode.Falling;
                    return;
                case Mode.Falling:
                    StepTerminalFall(delta);
                    return;
                case Mode.Exploding:
                    if ((phaseTime -= delta) > 0f) return;
                    DrainParticles();
                    mode = Mode.Gone;
                    gameObject.SetActive(false);
                    return;
            }
        }

        private void StepTerminalFall(float delta)
        {
            lifeTime -= delta;
            const float gravity = 512f * Unit;
            Vector3 movement = Vector3.down * ((dropSpeed + gravity * .5f * delta) * delta);
            dropSpeed += gravity * delta;
            Vector3 position = transform.position;

            for (int step = 0; step < 3; step++)
            {
                float distance = movement.magnitude;
                if (distance < .00001f) break;
                Vector3 direction = movement / distance;
                if (!TryTraceTerminalMovement(position, direction, distance, out var hit))
                {
                    position += movement;
                    break;
                }

                float travel = hit.distance - LandingBackoff;
                if (hit.normal.y > .7f)
                {
                    transform.position = position + direction * travel;
                    lifeTime = 0f;
                    Ouch();
                    Explode();
                    return;
                }

                // A steep surface blocks the fall without counting as ground.
                travel = Mathf.Max(0f, travel);
                position += direction * Mathf.Max(0f, travel - .001f);
                movement = Vector3.ProjectOnPlane(direction * (distance - travel), hit.normal);
            }

            transform.position = position;
            if (lifeTime <= 0f) Explode();
        }

        private bool TryTraceTerminalMovement(Vector3 from, Vector3 direction, float distance, out RaycastHit nearest)
        {
            var origin = from - direction * LandingBackoff;
            float traceLength = distance + LandingBackoff;
            int count = Physics.BoxCastNonAlloc(origin, TerminalExtent, direction, rayHits,
                Quaternion.identity, traceLength, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var hits = count < rayHits.Length ? rayHits : Physics.BoxCastAll(origin, TerminalExtent, direction,
                Quaternion.identity, traceLength, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (hits != rayHits) count = hits.Length;

            nearest = default;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (!hit.collider || hit.distance <= 0f || Vector3.Dot(direction, hit.normal) >= -.00001f ||
                    (nearest.collider && hit.distance >= nearest.distance)) continue;
                // Terminal stun disables contact with pawns.
                if (hit.collider == worldGeometry || (hit.collider.TryGetComponent<MoverBrush>(out var brush) &&
                    brush.ProjectileBlocker == hit.collider && brush.transform.IsChildOf(transform.parent)))
                    nearest = hit;
            }
            return nearest.collider;
        }

        private bool MoveToward(Vector3 target, float threshold, float delta)
        {
            Vector3 heading = target - transform.position;
            if (heading.sqrMagnitude <= threshold * threshold || heading.sqrMagnitude < .0001f) return true;
            Vector3 next = Vector3.MoveTowards(transform.position, target, speed * delta);
            if (ClearPath(next)) transform.position = next;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(heading), 6f * delta);
            return false;
        }

        private void Ouch() => PlaySound(Critters + "pixie_ouch" + Random.Range(1, 7), 10000f);
        private void AttackCry() => PlaySound(Critters + "PIX_attack_" + Random.Range(1, 6).ToString("00", CultureInfo.InvariantCulture), 10000f);
        private void PlaySound(string key, float range, float lowGain = .6f, float lowPitch = .8f, float highPitch = 1.2f) =>
            sounds?.PlaySpatial(transform.position, key, range * Unit, Random.Range(lowGain, 1f),
                AudioRolloffMode.Logarithmic, Random.Range(lowPitch, highPitch));

        private Transform SpawnEffect(string key, bool rotate)
        {
            if (!effects) return null;
            var result = effects.CreateEmitter(key, effects.transform, effects.transform.InverseTransformPoint(transform.position), true, rotate);
            if (result && rotate) result.rotation = transform.rotation;
            return result;
        }

        private void DrainParticles()
        {
            if (particles) particles.GetComponent<OriginalParticleEmitter>()?.Shutdown();
            particles = null;
            if (wingFlaps) wingFlaps.Stop();
        }

        private void Explode()
        {
            DrainParticles();
            PlaySound("General.horklump_mushroom_head_explode", 70000f);
            particles = SpawnEffect("PixieExplode", true);
            mode = Mode.Exploding;
            phaseTime = .1f;
        }

        [Serializable]
        private sealed class Snapshot
        {
            public Mode mode;
            public float nextStage, fallUntil, dropSpeed, splineTime, talkRemaining;
            public int hits, version;
            public bool spellEnabled;
            public Vector3 position, withdrawalHome;
            public Quaternion rotation;
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot {
            version = 1, mode = mode, hits = hitsLeft, dropSpeed = dropSpeed, nextStage = phaseTime, fallUntil = lifeTime,
            splineTime = splineTime, talkRemaining = talkRemaining, spellEnabled = spellEnabled,
            position = transform.position, rotation = transform.rotation, withdrawalHome = withdrawalHome
        });

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            if (saved == null) return;
            DrainParticles();
            mode = saved.mode;
            if (saved.version == 0 && mode == Mode.Flying) mode = Mode.InitialDelay;
            hitsLeft = saved.hits;
            dropSpeed = saved.dropSpeed;
            phaseTime = saved.nextStage;
            lifeTime = saved.fallUntil;
            splineTime = saved.splineTime;
            talkRemaining = saved.talkRemaining;
            spellEnabled = saved.version == 0 ? hitsLeft > 0 : saved.spellEnabled;
            if (saved.version > 0)
            {
                transform.SetPositionAndRotation(saved.position, saved.rotation);
                withdrawalHome = saved.withdrawalHome;
            }
            else withdrawalHome = home;
            gameObject.SetActive(mode != Mode.Gone);
            RestorePresentation();
        }

        private void OnEnable() => RestorePresentation();
        private void OnDisable() => DrainParticles();
    }
}
