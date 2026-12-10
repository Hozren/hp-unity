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

namespace Hp2.Spells
{
    internal sealed partial class FireCrabVolley : MonoBehaviour, IMapCheckpoint
    {
        private const float Unit = .0254f;
        private const float Gravity = -512f * Unit;
        private const float ShotRadius = 2f * Unit;
        private const float GrenadeFuse = 2.5f;
        private const float GrenadeContactRadius = 10f * Unit;
        private enum Phase
        {
            Patrol, Roar, Prepare, Volley, Grenade, Strafe, Reposition, GrenadeRecovery, KnockBack, Look,
            SmallTurnRoar, SmallTurnPrepare, SmallPrepareDelay, SmallTurnShot, SmallShotSpacing,
            SmallTurnCover, SmallTurnStrafe, SmallFinishStrafe, SmallPatrolDelay,
            LargeRoarTurn, LargeVolleyTurn, LargeReturnTurn
        }
        private enum Ball { Small, Grenade, Burst, Shard, BurstCenter, SmallWallFireball, SmallPawnFireball }

        [Serializable]
        private sealed class Shot
        {
            public Ball kind;
            public Vector3 position, velocity;
            public float gravity, remaining, bounceTime;
            public bool touched;
            public bool largeInitialized, largeTrailBounced, largeHarryContact;
            public Quaternion largeRotation, largeTrailRotation;
            [NonSerialized] public Transform largeTrail;
            [NonSerialized] public HashSet<Transform> largeContacts;
            public bool smallUsesScriptLifetime, harryInsideFireball;
            [NonSerialized] public Transform visual;
            [NonSerialized] public OriginalParticleEmitter smallTrail;
        }

        [Serializable]
        private sealed class Snapshot
        {
            public Phase phase;
            public float remaining;
            public int shots;
            public bool left, usesSmallAttackPhases;
            public bool smallRecoveryTimerHeld;
            public float smallRecoveryTimer;
            public bool largeTurning, usesLargeReturnHeading;
            public float largeYaw, largeReturnYaw;
            public Vector3 turnTarget, smallMoveDirection;
            public List<Shot> fire = new List<Shot>();
        }

        private sealed class Rules
        {
            public float range, cooldown, spacing, damage, grenadeAccuracyDistance, grenadeDamage,
                grenadeRadius, grenadeGravity, bounceTime, shardsGravity, strafeSpeed, flightDistance, flightInterval,
                grenadeFlightDistance, grenadeFlightInterval;
            public float walkingRadius, walkingGain = 1f, walkingPitch = 1f;
            public int shots, accuracyMin, accuracyMax;
            public bool canStrafe, playRoar, moveAround;
            public string roar, attack, walking;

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
                Sound("WalkingSound", ref walking);
                Number("SoundRadius", ref walkingRadius);
                if (TaggedDefaults.TryFloat(pkg, actor, "SoundVolume", out float volume)) walkingGain = volume / 128f;
                if (TaggedDefaults.TryFloat(pkg, actor, "SoundPitch", out float pitch)) walkingPitch = pitch / 64f;
            }
        }

        private Snapshot state = new Snapshot();
        private Rules rules;
        private ActorProperties data;
        private CharacterModel model;
        private CharacterController harry;
        private CutsceneDirector director;
        private Transform root;
        private AudioSource audioSource, walkingSource;
        private MapSoundEffects sounds;
        private MapParticleEffects particles;
        private MapSavePoints health;
        private PlacedSpellTargets crab;
        private bool large, restoreShotVisuals;

        internal bool Busy => state.phase != Phase.Patrol;

        internal static FireCrabVolley Install(UnrealPackage map, PackageExport actor, UnrealPackage game,
            Transform root, PlacedSpellTargets crab, CharacterModel model, ActorProperties data, bool large,
            Dictionary<Transform, ActorProperties> smallPawns, Dictionary<Transform, ActorProperties> smallTriggers)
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
            if (large) volley.largeCamera = root.GetComponentInChildren<StandardFollowCamera>(true);
            volley.smallPawns = smallPawns;
            volley.smallTriggers = smallTriggers;
            volley.crab = crab;
            volley.health = root.GetComponent<MapSavePoints>();
            volley.sounds = root.GetComponent<MapSoundEffects>();
            volley.particles = root.GetComponent<MapParticleEffects>();
            volley.audioSource = crab.gameObject.AddComponent<AudioSource>();
            volley.audioSource.spatialBlend = 1f;
            volley.audioSource.playOnAwake = false;
            volley.state.remaining = rules.cooldown;
            volley.state.usesSmallAttackPhases = !large;
            return volley;
        }

        private void Start()
        {
            director = root.GetComponent<CutsceneDirector>();
            if (director) director.PlayerReleased += OnPlayerReleased;
            if (!large && state.phase == Phase.Patrol && crab.CanFire) SetSmallWalkingSound(true);
        }

        private void OnPlayerReleased()
        {
            if (!isActiveAndEnabled) return;
            if (Busy)
            {
                state.smallRecoveryTimerHeld = false;
                Interrupt();
            }
            state.remaining = rules.cooldown;
            if (state.smallRecoveryTimerHeld) state.smallRecoveryTimer = rules.cooldown;
            crab.RestoreCrabRictusempraVulnerability();
        }

        private void OnDestroy()
        {
            if (director) director.PlayerReleased -= OnPlayerReleased;
        }

        internal void Interrupt()
        {
            state.phase = Phase.Patrol;
            state.largeTurning = false;
            state.remaining = rules.cooldown;
            state.shots = 0;
            crab.ResumeCrabPatrol();
        }

        internal void Recoil()
        {
            BeginSmallRecovery();
            Play(Phase.KnockBack, "KnockBack");
        }

        internal void BeginSmallRecovery()
        {
            if (!state.smallRecoveryTimerHeld)
            {
                state.smallRecoveryTimer = state.phase == Phase.Patrol ? state.remaining : rules.cooldown;
                state.smallRecoveryTimerHeld = true;
            }
            Interrupt();
            SetSmallWalkingSound(false);
        }

        internal void FinishSmallRecovery()
        {
            float remaining = state.smallRecoveryTimerHeld ? state.smallRecoveryTimer : rules.cooldown;
            Interrupt();
            state.remaining = remaining + 1f;
            state.smallRecoveryTimerHeld = false;
            SetSmallWalkingSound(true);
        }

        private void SetSmallWalkingSound(bool enabled)
        {
            if (!enabled)
            {
                if (walkingSource) walkingSource.Stop();
                return;
            }
            if (!sounds || string.IsNullOrEmpty(rules.walking)) return;
            if (!walkingSource) walkingSource = MapSoundEffects.CreateActorSoundSource(gameObject);
            if (!walkingSource.isPlaying)
                sounds.PlayControlled(walkingSource, "Critters_sfx." + rules.walking,
                    rules.walkingGain, rules.walkingPitch, true, radius: rules.walkingRadius * data.SoundRadiusMultiplier * Unit);
        }

        private Vector3 HarryCenter => harry.transform.TransformPoint(harry.center);

        private void Update()
        {
            if (!harry || !health || Time.deltaTime <= 0f) return;
            if (restoreShotVisuals)
            {
                restoreShotVisuals = false;
                foreach (var shot in state.fire) BuildVisual(shot);
            }
            // PlayerCutCapture is dispatched to HPawn. Airborne spells and the quiet
            // Fireball residue keep their normal update/timer through capture.
            var activeState = state;
            if (!AdvanceShots(Time.deltaTime) || !isActiveAndEnabled || state != activeState) return;
            if (director && (director.PlayerCaptured || director.HoldsActor(data.CutName)))
            {
                if (Busy)
                {
                    state.smallRecoveryTimerHeld = false;
                    Interrupt();
                }
                return;
            }
            if (!crab.CanFire)
            {
                if (Busy) Interrupt();
                return;
            }
            // The mover may have advanced in Update since the last physics tick.
            crab.FollowCrabBase();
            state.remaining -= Time.deltaTime;
            if (large) AdvanceLargeAttack(HarryCenter - transform.position, Time.deltaTime);
            else AdvanceSmallVolley(Time.deltaTime);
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

        private void MoveAlongFloor(Vector3 direction, float speed, bool reflect = false)
        {
            float step = speed * Unit * Time.deltaTime;
            if (step <= 0f || direction.sqrMagnitude < .0001f) return;
            if (crab.HasCrabBase)
            {
                if (!crab.MoveCrabOnBase(direction, step, out var contact) && reflect &&
                    contact.collider && contact.normal.y < .7f)
                    ReflectSmallReposition(contact.normal);
                return;
            }
            if (Physics.SphereCast(transform.position, data.CollisionRadius * .85f, direction, out var wall,
                step, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (reflect) ReflectSmallReposition(wall.normal);
                return;
            }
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

        private void AddShot(Shot shot)
        {
            BuildVisual(shot);
            state.fire.Add(shot);
        }

        private void BuildVisual(Shot shot)
        {
            if (!BuildSmallVisual(shot)) BuildLargeVisual(shot);
        }
        private bool AdvanceShots(float dt)
        {
            for (int i = state.fire.Count - 1; i >= 0; i--)
            {
                var shot = state.fire[i];
                if (!(IsSmallShot(shot.kind) ? AdvanceSmallShot(i, shot, dt) : AdvanceLargeShot(shot, i, dt))) return false;
            }
            return true;
        }
        private bool TouchesGrenade(Vector3 point)
        {
            var offset = HarryCenter - point;
            float combinedRadius = harry.radius + GrenadeContactRadius;
            return Mathf.Abs(offset.y) <= harry.height * .5f + GrenadeContactRadius &&
                offset.x * offset.x + offset.z * offset.z <= combinedRadius * combinedRadius;
        }

        private static void DestroyShot(Shot shot)
        {
            if (shot.smallTrail) Destroy(shot.smallTrail.gameObject);
            if (shot.visual) Destroy(shot.visual.gameObject);
        }

        private void RemoveAt(int index)
        {
            var shot = state.fire[index];
            if (shot.smallTrail) shot.smallTrail.Shutdown();
            var visual = shot.visual;
            if (visual)
            {
                foreach (var emitter in visual.GetComponentsInChildren<OriginalParticleEmitter>()) emitter.Shutdown();
                Destroy(visual.gameObject, 3f);
            }
            state.fire.RemoveAt(index);
        }

        private void ClearShots()
        {
            restoreShotVisuals = false;
            foreach (var shot in state.fire) DestroyShot(shot);
            state.fire.Clear();
        }

        private void OnEnable()
        {
            if (crab && !large && state.phase == Phase.Patrol && crab.CanFire) SetSmallWalkingSound(true);
        }

        private void OnDisable()
        {
            ClearShots();
            if (walkingSource) walkingSource.Stop();
        }

        internal void ReportForVerification()
        {
            Debug.Log($"MECH CRAB VOLLEY {name} phase={state.phase} remaining={state.remaining:F2} " +
                      $"left={state.left} strafeSpeed={rules.strafeSpeed:F1} attached={crab.HasCrabBase} pos={transform.position:F3}");
            if (state.phase == Phase.Strafe && crab.HasCrabBase)
                Debug.Log($"MECH CRAB STEP {name} {crab.DescribeCrabBaseStep(state.smallMoveDirection, rules.strafeSpeed * Unit * Time.deltaTime)}");
            if (!large)
                Debug.Log($"MECH CRAB FIRE SMALL {name} yaw={transform.eulerAngles.y:F3} " +
                          $"fixedHeading={state.smallMoveDirection:F3} turnTarget={state.turnTarget:F3} " +
                          $"activeFire={state.fire.Count}");
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(state);

        public void RestoreCheckpoint(string json)
        {
            ClearShots();
            state = JsonUtility.FromJson<Snapshot>(json) ?? new Snapshot();
            state.fire ??= new List<Shot>();
            foreach (var shot in state.fire)
            {
                if (shot.kind == Ball.Small && !shot.smallUsesScriptLifetime)
                {
                    // Older saves stored the actor's ten-second lifespan in place of script time.
                    shot.remaining -= 2f;
                    shot.smallUsesScriptLifetime = true;
                }
                else if (!IsSmallShot(shot.kind)) RestoreLargeShot(shot);
            }
            state.fire.RemoveAll(shot => (shot.kind == Ball.Small || shot.kind == Ball.Grenade || shot.kind == Ball.Shard) &&
                shot.remaining < 0f);
            // Old checkpoints kept the actor pose but no separate pre-volley heading.
            if (large && state.phase != Phase.Patrol && !state.usesLargeReturnHeading)
            {
                state.largeReturnYaw = transform.eulerAngles.y;
                state.usesLargeReturnHeading = true;
            }
            if (!large && state.phase == Phase.Strafe && state.smallMoveDirection == Vector3.zero)
                BeginSmallStrafeFromSavedState();
            else if (!large && state.phase == Phase.Reposition && state.smallMoveDirection == Vector3.zero)
                BeginSmallRepositionFromSavedState();
            else if (!large && state.phase == Phase.Volley && !state.usesSmallAttackPhases)
                state.phase = Phase.SmallShotSpacing;
            state.usesSmallAttackPhases = !large;
            if (!large) SetSmallWalkingSound(isActiveAndEnabled && state.phase == Phase.Patrol && crab.CanFire);
            restoreShotVisuals = !isActiveAndEnabled;
            if (!restoreShotVisuals)
                foreach (var shot in state.fire) BuildVisual(shot);
        }
    }
}
