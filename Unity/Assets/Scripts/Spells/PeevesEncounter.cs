using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Dialogue;
using Hp2.Geometry;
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
    internal sealed class PeevesEncounter : MonoBehaviour, IMapCheckpoint
    {
        private const float Unit = .0254f;
        private const float ThrowRadius = 95000f * Unit;
        private const float ImpactRadius = 2000f * Unit;
        private const float VoiceRadius = 700f * Unit;
        private static readonly Quaternion HarryImpactRotation = Quaternion.Euler(-16464f * (360f / 65536f), 0f, 0f);
        private enum ShotContact { None, Wall, GridMover, Harry, Blob, Spawner }
        private enum Phase { Idle, Patrol, Pause, Prepare, Throw, Recover, Hit, Defeated,
            AnnoyanceTaunt, AnnoyanceAim, AnnoyanceThrow, AnnoyanceRecover, AnnoyanceHit, AnnoyanceLeave, AnnoyanceFade }
        [Serializable] private sealed class Shot
        {
            public Vector3 position, direction, emissionDirection;
            public Quaternion launchRotation;
            public float remaining, speed;
            public bool firstStep;
            public OriginalParticleEmitter.PlacedState trailState;
            [NonSerialized] public OriginalParticleEmitter trail;
        }
        [Serializable] private sealed class State
        {
            public Phase phase;
            public int hits, throwsLeft;
            public bool firstThrow, canPause, triggered, chestEjectionEnded;
            public Vector3 target, hitOrigin;
            public Quaternion hitRotation;
            public float elapsed, desiredYaw, desiredPitch, moveLimit;
            public bool hasDesiredYaw;
            public List<Shot> shots = new List<Shot>();
        }

        private State state = new State();
        private ActorProperties boss, trigger;
        private Vector3 railA, railB;
        private Vector3 railEntrance;
        private bool hasRailEntrance, checkRestoredRail, railTouchingHarry;
        private CharacterModel model;
        private CharacterController harry;
        private PreviewMovement railHarryMovement;
        internal static readonly bool TraceRailTouch =
            Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-peeves-rail-touch") >= 0;
        private SpellInteraction spells;
        private MapSoundEffects sounds;
        private AudioSource source;
        private AudioSource annoyanceVoice;
        private MapParticleEffects particles;
        private Transform root;
        private string gameData;
        private string idleAnimation;
        private int difficulty;
        private bool annoyance;
        private CutsceneDirector director;
        private OriginalParticleEmitter ghostTrail;
        private Rigidbody chestBody;
        private Action unregisterChestTarget;
        private Vector3 chestDeathPoint;
        private const float AnnoyanceAirSpeed = 190f * Unit;
        private float shotSpeed, shotLifetime, shotRadius, shotHalfHeight;
        private string trailClass, harryImpactClass, wallImpactClass;
        private readonly RaycastHit[] movementContacts = new RaycastHit[16];
        private readonly HashSet<Transform> mapPawns = new HashSet<Transform>();
        private readonly List<EctoplasmTargets> ectoplasm = new List<EctoplasmTargets>();
        private readonly List<GenericSpellSpawner> spawners = new List<GenericSpellSpawner>();
        private readonly BossHealthDisplay display = new BossHealthDisplay();
        private Func<string,bool> dispatch;

        internal static void Install(UnrealPackage package, Transform root, SpellInteraction spells, MapLightSettings settings,
            string stateAtLoad, Func<string,bool> dispatch)
        {
            var actors = LevelActors.InLevel(package);
            foreach (var item in actors)
            {
                string actorClass = package.ClassName(item);
                bool annoyance = actorClass == "Peeves";
                if (actorClass != "BossRailMove" && !annoyance) continue;
                var boss = settings.Read(item).CloneLighting();
                if (!boss.PresentIn(stateAtLoad)) continue;
                var placed = root.Find(item.Name);
                if (!placed) continue;
                var model = placed.GetComponentInChildren<CharacterModel>(true);
                if (!model) continue;
                ActorProperties trigger = null;
                var rail = new List<Vector3>();
                foreach (var other in actors)
                {
                    var markerClass = package.ClassName(other);
                    if (markerClass != "NavigationPoint" && markerClass != "BossEncounterTrigger") continue;
                    var p = settings.Read(other);
                    if (markerClass == "NavigationPoint" && string.Equals(p.Tag,boss.RailTag,StringComparison.OrdinalIgnoreCase)) rail.Add(p.Position);
                    if (markerClass == "BossEncounterTrigger" && string.Equals(p.Event,boss.Tag,StringComparison.OrdinalIgnoreCase)) trigger = p;
                }
                if (!annoyance && (trigger == null || rail.Count < 2 || boss.BossHits <= 0)) continue;
                var encounter = placed.gameObject.AddComponent<PeevesEncounter>();
                root.GetComponent<MapSceneContents>().Peeves = encounter;
                encounter.trigger = trigger;
                if (!annoyance)
                {
                    encounter.railA = rail[0];
                    encounter.railB = rail[1];
                    var marks = new CutsceneMarks(package, root.GetComponent<MapMoverAttachments>());
                    encounter.hasRailEntrance = marks.TryPosition("PeevesTarget01", out encounter.railEntrance);
                }
                encounter.Initialize(package, root, spells, settings, boss, model, annoyance, dispatch);
                spells.Register(item,boss,encounter.Hit,() => placed.position,() => encounter.Active);
                if (annoyance)
                    Debug.Log($"Peeves {item.Name} loaded in Annoyance mode");
                else
                    Debug.Log("Peeves rail loaded: " + boss.BossHits + " hits, projectile speed " + encounter.shotSpeed);
            }
        }

        internal static void InstallSpawned(UnrealPackage package, UnrealPackage game, Transform root,
            SpellInteraction spells, MapLightSettings settings, string stateAtLoad, ActorProperties boss,
            Rigidbody body, CharacterModel model)
        {
            if (!model) return;
            var encounter = body.gameObject.AddComponent<PeevesEncounter>();
            encounter.chestBody = body;
            body.detectCollisions = false;
            body.useGravity = false;
            body.linearDamping = 0f;
            body.maxLinearVelocity = float.MaxValue;
            encounter.Initialize(package, root, spells, settings, boss, model, annoyance: true,
                dispatch: null, game);
            // FindClosestDeathPoint runs before the chest adds its ejection velocity.
            float nearest = float.PositiveInfinity;
            string deathPoint = null;
            foreach (var item in LevelActors.InLevel(package))
            {
                if (!settings.IsSubclassOf(package, item.ClassIndex, "PatrolPoint")) continue;
                var point = settings.Read(item);
                if (!string.Equals(point.Tag, "DeathPatrolPoint", StringComparison.OrdinalIgnoreCase) ||
                    !point.PresentIn(stateAtLoad)) continue;
                float distance = (point.Position - body.position).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                encounter.chestDeathPoint = point.Position;
                deathPoint = item.Name;
            }
            encounter.unregisterChestTarget = spells.RegisterSpawned(body.name, boss, encounter.Hit,
                () => body.position, () => encounter && encounter.Active);
            Debug.Log($"Peeves {body.name} spawned in Annoyance mode exit={deathPoint ?? "-"} at={encounter.chestDeathPoint:F3}");
        }

        private void Initialize(UnrealPackage package, Transform root, SpellInteraction spells, MapLightSettings settings,
            ActorProperties boss, CharacterModel model, bool annoyance, Func<string, bool> dispatch, UnrealPackage game = null)
        {
            this.root = root;
            this.boss = boss;
            this.model = model;
            this.annoyance = annoyance;
            this.spells = spells;
            this.dispatch = dispatch;
            harry = root.GetComponentInChildren<CharacterController>(true);
            if (!annoyance && harry && harry.TryGetComponent(out railHarryMovement))
                railHarryMovement.RailPeeves = this;
            particles = root.GetComponent<MapParticleEffects>();
            sounds = root.GetComponent<MapSoundEffects>();
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.maxDistance = annoyance ? VoiceRadius : ThrowRadius;
            foreach (var actor in LevelActors.InLevel(package))
                if (settings.IsSubclassOf(package, actor.ClassIndex, "HPawn"))
                {
                    var pawn = root.Find(actor.Name);
                    if (pawn) mapPawns.Add(pawn);
                }
            gameData = Directory.GetParent(Path.GetDirectoryName(package.Path)).FullName;
            string system = Path.Combine(gameData, "System");
            difficulty = PlayerSettings.Difficulty;
            game ??= UnrealPackage.Open(Path.Combine(system, "hgame.u"));
            var railBoss = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name == "BossRailMove");
            if (railBoss != null && TaggedDefaults.TryName(game, railBoss, "StartAnim", out var idle))
            {
                idleAnimation = idle;
                model.SetIdle(idle);
            }
            var spell = Array.Find(game.Exports, e => e.ClassIndex == 0 && string.Equals(e.Name, "spellEcto", StringComparison.OrdinalIgnoreCase));
            LoadShotDefaults(game, spell);
            boss.CollideActors = boss.ProjTarget = true;
        }

        private void LoadShotDefaults(UnrealPackage game, PackageExport spell)
        {
            float Number(string property, float fallback)
            {
                for (var type = spell; type != null; type = type.SuperIndex > 0 ? game.Exports[type.SuperIndex - 1] : null)
                    if (TaggedDefaults.TryFloat(game, type, property, out float value)) return value;
                return fallback;
            }

            string Effect(string property)
            {
                for (var type = spell; type != null; type = type.SuperIndex > 0 ? game.Exports[type.SuperIndex - 1] : null)
                    if (TaggedDefaults.TryObject(game, type, property, out int effect, includeClass: true))
                        return game.ObjectName(effect);
                return null;
            }

            shotSpeed = Number("Speed", 400f) * Unit;
            shotLifetime = Number("SpellLifeTime", 8f);
            shotRadius = Number("CollisionRadius", 2f) * Unit;
            shotHalfHeight = Number("CollisionHeight", 2f) * Unit;
            trailClass = Effect("fxFlyParticleEffectClass");
            harryImpactClass = Effect("fxHitHarryParticleEffectClass");
            wallImpactClass = Effect("fxHitWallParticleEffectClass");
        }

        private bool Active => state.phase != Phase.Idle && state.phase != Phase.Defeated;
        internal bool DefeatedRail => !annoyance && state.phase == Phase.Defeated;
        internal bool Trigger(string tag)
        {
            if (annoyance) return false;
            if (tag.Equals(trigger.Tag,StringComparison.OrdinalIgnoreCase))
            {
                if (!state.triggered) { state.triggered = true; Begin(); }
                return true;
            }
            if (!tag.Equals(boss.Tag,StringComparison.OrdinalIgnoreCase)) return false;
            Begin();
            return true;
        }

        private void Begin()
        {
            if (Active || state.phase == Phase.Defeated) return;
            spells.ExtendedSight = true;
            if (BelowRail(transform.position.y)) transform.position = railEntrance;
            Patrol();
            DialoguePlayback.GetOrCreate(root.gameObject,gameData).TryStart("PC_PVS_happy01fx",out _);
            Debug.Log("Peeves encounter started");
        }

        private bool BelowRail(float height) => hasRailEntrance && height < Mathf.Min(railA.y, railB.y);

        private void Patrol()
        {
            state.phase = Phase.Patrol;
            float min = Vector3.ProjectOnPlane(railB - railA, Vector3.up).magnitude / 5f;
            for (int i=0;i<5;i++)
            {
                state.target = Vector3.Lerp(railA,railB,Random.value);
                if (Vector3.ProjectOnPlane(state.target-transform.position,Vector3.up).magnitude > min) break;
            }
            state.target.y = transform.position.y;
            model.PlaySequence("Flying", true, 1f, 1f);
        }

        private bool Hit(double now)
        {
            if (!Active) return false;
            if (annoyance)
            {
                ChangeAnnoyancePhase(Phase.AnnoyanceHit);
                model.PlaySequence("prefly", holdAtEnd: true);
                return true;
            }
            state.hits++;
            if (sounds)
            {
                string ouch = "AllDialog.peeves_ow0" + (2 + (state.hits - 1) % 2);
                // Both retail PlayDialogLoud calls use the actor's Talk slot.
                sounds.PlayActorTalk(gameObject, ouch, 1f, this, spatial: true, radius: VoiceRadius);
                sounds.PlayActorTalk(gameObject, "AllDialog.peeves_ow_long", 1f, this, spatial: true,
                    pitch: Random.Range(.8f, 1.2f), radius: VoiceRadius);
            }
            if (state.hits >= boss.BossHits)
            {
                state.phase = Phase.Defeated;
                dispatch(boss.BossDefeatedEvent);
                spells.ExtendedSight = false;
                ClearShots();
                foreach (var ecto in root.GetComponentsInChildren<EctoplasmTargets>()) ecto.RestoreBehindPeeves();
                model.SetIdle(idleAnimation);
                Debug.Log("Peeves defeated: " + boss.BossDefeatedEvent);
            }
            else if (state.phase != Phase.Hit)
            {
                state.phase = Phase.Hit;
                state.hitOrigin = transform.position;
                state.hitRotation = Quaternion.Euler(0,transform.eulerAngles.y,0);
                state.elapsed = 0;
                model.PlaySequence("prefly", false, 1f, .3f, holdAtEnd: true);
            }
            return true;
        }

        private void FixedUpdate()
        {
            if (!chestBody || chestBody.isKinematic) return;
            var gravity = particles?.MotionWorld?.GravityAt(chestBody.position) ?? Vector3.down * (512f * Unit);
            chestBody.AddForce(gravity, ForceMode.Acceleration);
        }

        private void Update()
        {
            if (!harry) return;
            if (annoyance)
            {
                UpdateAnnoyance(Time.deltaTime);
                return;
            }
            if (!director) director = root.GetComponent<CutsceneDirector>();
            if (director && director.HoldsActor(boss.CutName)) return;
            if (checkRestoredRail)
            {
                // The model restores its actor transform after this component restores the encounter.
                checkRestoredRail = false;
                float height = state.phase == Phase.Hit ? state.hitOrigin.y : transform.position.y;
                if (Active && BelowRail(height))
                {
                    ClearShots();
                    transform.position = railEntrance;
                    state.elapsed = 0;
                    Patrol();
                }
            }
            if (!state.triggered && harry.enabled && TriggerVolume.Overlaps(trigger,harry.transform.TransformPoint(harry.center),harry.radius,harry.height*.5f))
                Trigger(trigger.Tag);
            if (!Active) return;
            float dt = Time.deltaTime;
            if (!AdvanceShots(dt)) return;
            state.elapsed += dt;
            if (state.phase == Phase.Hit)
            {
                float angle = state.elapsed*4.5f;
                transform.position = state.hitOrigin + state.hitRotation * (Vector3.forward * (.5f-Mathf.Cos(angle)) + Vector3.up*Mathf.Sin(angle)) * (100f*Unit);
                transform.rotation = state.hitRotation * Quaternion.Euler(angle*Mathf.Rad2Deg,0,0);
                if (angle >= Mathf.PI*2) { transform.rotation = state.hitRotation; Patrol(); }
                return;
            }
            if (!state.hasDesiredYaw)
            {
                state.desiredYaw = transform.eulerAngles.y;
                state.hasDesiredYaw = true;
            }
            if (state.phase == Phase.Patrol)
            {
                state.target.y = transform.position.y;
                float speed = Mathf.Lerp(boss.GroundSpeed.GetValueOrDefault(),boss.EndSpeed,(float)state.hits/boss.BossHits)*Unit;
                if (state.hits > 0) speed *= difficulty == 2 ? 1.8f : difficulty == 1 ? 1.3f : 1f;
                float gap = Vector3.Distance(transform.position,state.target);
                Vector3 previous = transform.position;
                transform.position = Vector3.MoveTowards(transform.position,state.target,speed*dt*Mathf.Clamp01((gap+50*Unit)/(100*Unit)));
                if (harry.enabled)
                {
                    Vector3 center = harry.transform.TransformPoint(harry.center);
                    TrackRailTouch(center - previous, center - transform.position, bossMoved: true);
                }
                FaceHarry();
                Turn(dt);
                if (Vector3.Distance(transform.position, state.target) >= speed * dt) return;
                state.elapsed = 0;
                if (state.canPause && Random.value < .25f)
                {
                    state.phase = Phase.Pause;
                    state.canPause = false;
                    state.desiredYaw = transform.eulerAngles.y;
                    model.PlaySequence("prefly", false, 2f, .25f, holdAtEnd: true);
                    return;
                }
                model.PlaySequence("prefly", false, 2f, .2f, holdAtEnd: true);
                state.phase = Phase.Prepare;
                state.canPause = true;
                state.throwsLeft = 2 + 2*difficulty;
                if (!state.firstThrow)
                {
                    state.firstThrow = true;
                    if (!string.IsNullOrEmpty(boss.FirstThrowEvent)) dispatch(boss.FirstThrowEvent);
                }
                return;
            }

            Turn(dt);
            if (state.phase == Phase.Pause || state.phase == Phase.Prepare)
            {
                float tween = state.phase == Phase.Pause ? .25f : .2f;
                if (state.elapsed < tween + model.SequenceDuration("prefly")*.5f) return;
                if (state.phase == Phase.Pause) Patrol(); else StartThrow();
            }
            else if (state.phase == Phase.Throw && state.elapsed >= 17f/30f)
            {
                FaceHarry();
                LaunchShot(WithRailYaw(state.desiredYaw));
                PlayThrowCue();
                state.throwsLeft--;
                state.phase = Phase.Recover;
                state.elapsed = 0;
            }
            else if (state.phase == Phase.Recover && state.elapsed >= (state.throwsLeft > 0 ? .3f : Mathf.Max(0, .2f + model.SequenceDuration("throw") - 17f/30f)))
            {
                if (state.throwsLeft > 0) StartThrow();
                else
                {
                    FaceHarry();
                    Patrol();
                }
            }
        }

        internal void CheckHarryRailTouch(Vector3 start)
        {
            if (!harry.enabled) return;
            Vector3 end = harry.transform.TransformPoint(harry.center);
            TrackRailTouch(start - transform.position, end - transform.position, bossMoved: false);
        }

        private void TrackRailTouch(Vector3 start, Vector3 end, bool bossMoved)
        {
            // The stock rail pawn has a touching cylinder with no player blocking.
            float radius = boss.CollisionRadius + harry.radius;
            float height = boss.CollisionHeight + harry.height * .5f;
            bool wasTouching = railTouchingHarry;
            railTouchingHarry = Mathf.Abs(end.y) <= height && end.x * end.x + end.z * end.z <= radius * radius;
            if (wasTouching || state.phase != Phase.Patrol || !railHarryMovement) return;
            Vector3 travel = end - start;
            if (!railTouchingHarry && (travel.sqrMagnitude == 0f ||
                !ActorCollision.IntersectsCylinder(new Ray(start, travel.normalized), Vector3.zero,
                    radius, height, travel.magnitude, out _))) return;

            // ProcessAccel adds the PatrolForHarry Touch value once, before movement limits.
            Vector3 value = Vector3.Cross(railB - railA, Vector3.up) * 400f;
            railHarryMovement.QueueRailAcceleration(value);
            if (TraceRailTouch)
                Debug.Log(FormattableString.Invariant($"PEEVES RAIL TOUCH frame={Time.frameCount} bossMoved={bossMoved} accel={value:F5} center={transform.position:F5}"));
        }

        private void ChangeAnnoyancePhase(Phase phase)
        {
            state.phase = phase;
            state.elapsed = 0;
            Debug.Log($"Peeves {name} {phase} pos={transform.position:F3}");
        }

        private void CreateGhostTrail()
        {
            if (!particles || ghostTrail) return;
            var offset = Vector3.down * (15f * Unit);
            var position = particles.transform.InverseTransformPoint(transform.position + offset);
            var node = particles.CreateEmitter("GhostTrail", particles.transform, position, true);
            if (!node) return;
            ghostTrail = node.GetComponent<OriginalParticleEmitter>();
            ghostTrail.FollowPawn(transform, offset, false);
        }

        private void StopGhostTrail()
        {
            if (ghostTrail) ghostTrail.Shutdown();
            ghostTrail = null;
        }

        private void StartLeaving()
        {
            ChangeAnnoyancePhase(Phase.AnnoyanceLeave);
            model.SetIdle("Flying");
            // The stock placement has no DeathPatrolPoint. Its native MoveTo receives the zero vector.
            state.target = chestDeathPoint;
            EndChestEjection();
            state.moveLimit = 1f + 1.3f * Vector3.Distance(transform.position, state.target) / AnnoyanceAirSpeed;
        }

        private void UpdateAnnoyance(float dt)
        {
            if (!AdvanceShots(dt)) return;
            if (state.phase == Phase.Defeated)
            {
                if (chestBody && state.shots.Count == 0)
                {
                    if (root.TryGetComponent<WorldLights>(out var lights)) lights.UnregisterRenderer(model.Renderer);
                    Destroy(gameObject);
                }
                return;
            }
            if (!director) director = root.GetComponent<CutsceneDirector>();
            if (state.phase == Phase.Idle)
                CreateGhostTrail();
            // Harry's first cutscene capture sends PlayerCutCapture to all pawns.
            if (director && director.PlayerCaptured && state.phase != Phase.AnnoyanceLeave &&
                state.phase != Phase.AnnoyanceFade)
            {
                StartLeaving();
                return;
            }
            if (state.phase == Phase.Idle)
            {
                ChangeAnnoyancePhase(Phase.AnnoyanceTaunt);
                model.SetIdle("Flying");
                model.PlaySequence("taunt_2", holdAtEnd: true);
                PlayAnnoyanceVoice($"PC_PVS_happy0{Random.Range(1, 4)}fx");
                return;
            }
            state.elapsed += dt;
            switch (state.phase)
            {
                case Phase.AnnoyanceTaunt when state.elapsed >= 1f:
                    EndChestEjection();
                    ChangeAnnoyancePhase(Phase.AnnoyanceAim);
                    break;
                case Phase.AnnoyanceAim when state.elapsed >= .5f:
                    state.throwsLeft = 2;
                    StartAnnoyanceThrow();
                    break;
                case Phase.AnnoyanceThrow:
                    TurnAnnoyance(dt);
                    if (state.elapsed < .68f) break;
                    PlayThrowCue();
                    LaunchShot(transform.rotation);
                    state.throwsLeft--;
                    ChangeAnnoyancePhase(Phase.AnnoyanceRecover);
                    break;
                case Phase.AnnoyanceRecover when state.elapsed >= .3f:
                    if (state.throwsLeft > 0) StartAnnoyanceThrow();
                    else StartLeaving();
                    break;
                case Phase.AnnoyanceHit when state.elapsed >= model.SequenceDuration("prefly"):
                    PlayAnnoyanceVoice($"peeves_ow0{Random.Range(1, 4)}");
                    StartLeaving();
                    break;
                case Phase.AnnoyanceLeave:
                    Vector3 step = Vector3.MoveTowards(transform.position, state.target, AnnoyanceAirSpeed * dt) - transform.position;
                    float distance = step.magnitude;
                    if (distance > 0f)
                    {
                        if (chestBody) transform.position += step;
                        else
                        {
                            var ray = new Ray(transform.position, step / distance);
                            FindWall(ray, boss.CollisionRadius, ref distance, out _);
                            transform.position = ray.GetPoint(distance);
                        }
                        AimAnnoyance(step);
                        TurnAnnoyance(dt);
                    }
                    if (state.elapsed < state.moveLimit && Vector3.Distance(transform.position, state.target) > Unit) break;
                    StopGhostTrail();
                    ChangeAnnoyancePhase(Phase.AnnoyanceFade);
                    break;
                case Phase.AnnoyanceFade when state.elapsed >= .2f:
                    model.Renderer.enabled = false;
                    ChangeAnnoyancePhase(Phase.Defeated);
                    break;
            }
        }

        private void PlayAnnoyanceVoice(string cue)
        {
            if (!sounds) return;
            // The hub pawn starts taunting even in the remote actor room.
            // Linear falloff reaches silence at the edge of the voice radius.
            if (!annoyanceVoice)
            {
                annoyanceVoice = MapSoundEffects.CreateActorSoundSource(gameObject, VoiceRadius);
                annoyanceVoice.rolloffMode = AudioRolloffMode.Linear;
            }
            sounds.PlayControlled(annoyanceVoice, "AllDialog." + cue, 1f, 1f, false);
        }

        private void EndChestEjection()
        {
            if (!chestBody || chestBody.isKinematic) return;
            state.chestEjectionEnded = true;
            chestBody.isKinematic = true;
        }

        private void StartAnnoyanceThrow()
        {
            AimAnnoyance(harry.transform.position - transform.position);
            ChangeAnnoyancePhase(Phase.AnnoyanceThrow);
            model.PlaySequence("throw", false, 1.2f, holdAtEnd: true);
        }

        private void AimAnnoyance(Vector3 direction)
        {
            float horizontal = new Vector2(direction.x, direction.z).magnitude;
            state.desiredPitch = -Mathf.Atan2(direction.y, horizontal) * Mathf.Rad2Deg;
            if (horizontal > .001f)
                state.desiredYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        }

        private void TurnAnnoyance(float dt)
        {
            Vector3 oldAngles = transform.eulerAngles;
            transform.rotation = Quaternion.Euler(
                ActorProperties.StepYaw(oldAngles.x, state.desiredPitch, boss.YawRate, dt),
                ActorProperties.StepYaw(oldAngles.y, state.desiredYaw, boss.YawRate, dt), 0f);
        }

        private float EncounterShotSpeed => shotSpeed * (annoyance ? 1 + difficulty : 1);

        private void LaunchShot(Quaternion rotation)
        {
            Vector3 direction = rotation * Vector3.forward;
            var shot = new Shot
            {
                position = transform.position, direction = direction, emissionDirection = direction, launchRotation = rotation,
                speed = EncounterShotSpeed, remaining = shotLifetime, firstStep = true
            };
            CreateTrail(shot);
            state.shots.Add(shot);
            Debug.Log($"Peeves cast spellEcto speed={shot.speed:F3} m/s trail={shot.trail?.name}");
        }

        private void PlayThrowCue()
        {
            string cue = Random.value < .5f ? "Critters_sfx.peeves_throw" : "Critters_sfx.peeves_throw2";
            float gain = Random.Range(.6f, 1f), pitch = Random.Range(.8f, 1.2f);
            if (sounds && (harry.transform.position - transform.position).sqrMagnitude < source.maxDistance * source.maxDistance)
                sounds.PlayAt(source, cue, gain, pitch);
        }

        private void FaceHarry()
        {
            Vector3 facing = harry.transform.position - transform.position;
            if (facing.x * facing.x + facing.z * facing.z > .001f)
                state.desiredYaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
        }

        private Quaternion WithRailYaw(float yaw) =>
            Quaternion.AngleAxis(Mathf.DeltaAngle(transform.eulerAngles.y, yaw), Vector3.up) * transform.rotation;

        private void Turn(float dt)
        {
            float yaw = ActorProperties.StepYaw(transform.eulerAngles.y, state.desiredYaw, boss.YawRate, dt);
            transform.rotation = WithRailYaw(yaw);
        }

        private void StartThrow()
        {
            FaceHarry();
            state.phase = Phase.Throw;
            state.elapsed = 0;
            model.PlaySequence("throw", false, 1f, .2f, holdAtEnd: true);
        }

        private void CreateTrail(Shot shot)
        {
            if (!particles || string.IsNullOrEmpty(trailClass)) return;
            var node = particles.CreateEmitter(trailClass, particles.transform,
                particles.transform.InverseTransformPoint(shot.position), true);
            if (!node) return;
            Vector3 emissionDirection = shot.emissionDirection == Vector3.zero ? shot.direction : shot.emissionDirection;
            node.rotation = Quaternion.Dot(shot.launchRotation, shot.launchRotation) > .5f
                ? shot.launchRotation : Quaternion.LookRotation(emissionDirection);
            shot.trail = node.GetComponent<OriginalParticleEmitter>();
            if (!annoyance) shot.trail.ScaleEmissionRateBase(4f);
            if (shot.trailState != null) shot.trail.RestorePlaced(shot.trailState);
        }

        private bool AdvanceShots(float dt)
        {
            if (dt <= 0f || state.shots.Count == 0) return true;
            root.GetComponentsInChildren(false, ectoplasm);
            root.GetComponentsInChildren(false, spawners);
            var currentState = state;
            for (int i = currentState.shots.Count - 1; i >= 0; i--)
            {
                var shot = currentState.shots[i];
                shot.remaining -= dt;
                if (shot.remaining < 0f)
                {
                    EndShot(i, shot);
                    continue;
                }

                // StateFlying starts at full speed. The rail's transient .35 velocity precedes this state.
                if (!shot.firstStep)
                {
                    Vector3 target = (harry.transform.position - shot.position).normalized;
                    shot.direction = Vector3.Lerp(shot.direction, target, .5f * dt).normalized;
                }
                shot.firstStep = false;
                if (shot.trail) shot.trail.transform.position = shot.position;

                var ray = new Ray(shot.position, shot.direction);
                float distance = shot.speed * dt;
                var kind = FindShotContact(ray, ref distance, out var targetComponent, out var contactName);
                shot.position = ray.GetPoint(distance);
                if (kind == ShotContact.None) continue;

                // A damage/event callback can restore the map and replace the encounter's shot list.
                if (kind == ShotContact.Harry)
                    root.GetComponent<MapSavePoints>()?.HurtByProjectile(15);
                else if (kind == ShotContact.GridMover)
                    ((GridSpellMovers)targetComponent).Bump(new Ray(shot.position, shot.direction));
                else if (kind == ShotContact.Blob)
                    ((EctoplasmTargets)targetComponent).ReceiveEcto();
                else if (kind == ShotContact.Spawner)
                    ((GenericSpellSpawner)targetComponent).ReceiveEcto();
                if (!isActiveAndEnabled || state != currentState || i >= state.shots.Count || state.shots[i] != shot)
                    return false;

                string effect = kind == ShotContact.Harry ? harryImpactClass :
                    kind == ShotContact.Wall ? wallImpactClass : null;
                Quaternion pose = kind == ShotContact.Harry ? HarryImpactRotation : Quaternion.LookRotation(shot.direction);
                if (!SpawnShotImpact(effect, shot.position, pose)) effect = "none";
                if (kind != ShotContact.Wall) sounds?.PlayAt(shot.position, "Magic_sfx.spell_hit", ImpactRadius);
                Debug.Log($"Peeves spellEcto hit {contactName}, effect={effect}");
                EndShot(i, shot);
            }
            return true;
        }

        private ShotContact FindShotContact(Ray ray, ref float distance, out MonoBehaviour target, out string contactName)
        {
            ShotContact result = ShotContact.None;
            target = null;
            contactName = null;
            foreach (var hit in Physics.SphereCastAll(ray, shotRadius, distance, Physics.DefaultRaycastLayers,
                         QueryTriggerInteraction.Ignore))
            {
                var collider = hit.collider;
                if (!collider || hit.distance > distance || !collider.transform.IsChildOf(root) ||
                    collider.transform.IsChildOf(transform) || IsPawnCollider(collider) ||
                    collider.GetComponent<PlayerOnlyBlocker>()) continue;
                distance = hit.distance;
                target = collider.GetComponentInParent<GridSpellMovers>();
                result = target ? ShotContact.GridMover : ShotContact.Wall;
                contactName = collider.name;
            }

            if (harry.enabled && ActorCollision.IntersectsCylinder(ray, harry.transform.TransformPoint(harry.center),
                    harry.radius + shotRadius, harry.height * .5f + shotHalfHeight, distance, out float playerContact))
            {
                distance = playerContact;
                result = ShotContact.Harry;
                contactName = "Harry";
                target = null;
            }

            foreach (var blob in ectoplasm)
            {
                if (!blob || !blob.EctoContact(ray, shotRadius, shotHalfHeight, distance, out float enter) ||
                    result != ShotContact.None && enter >= distance) continue;
                distance = enter;
                result = ShotContact.Blob;
                contactName = blob.name;
                target = blob;
            }

            foreach (var spawner in spawners)
            {
                if (!spawner || !spawner.EctoContact(ray, shotRadius, shotHalfHeight, distance, out float enter) ||
                    result != ShotContact.None && enter >= distance) continue;
                distance = enter;
                result = ShotContact.Spawner;
                contactName = spawner.name;
                target = spawner;
            }
            return result;
        }

        private bool IsPawnCollider(Collider collider)
        {
            if (collider is CharacterController || collider.GetComponentInParent<GenericSpellSpawner>() ||
                collider.GetComponentInParent<GnomeAI>()) return true;
            for (var owner = collider.transform; owner && owner != root; owner = owner.parent)
                if (mapPawns.Contains(owner)) return true;
            return false;
        }

        private bool FindWall(Ray ray, float radius, ref float distance, out RaycastHit nearest)
        {
            nearest = default;
            int count = Physics.SphereCastNonAlloc(ray, radius, movementContacts, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var contact = movementContacts[i];
                if (contact.collider == harry || contact.transform.IsChildOf(transform) ||
                    !contact.transform.IsChildOf(root) || contact.distance > distance) continue;
                distance = contact.distance;
                nearest = contact;
            }
            return nearest.collider;
        }

        private bool SpawnShotImpact(string effect, Vector3 position, Quaternion rotation)
        {
            if (!particles || string.IsNullOrEmpty(effect)) return false;
            // Skurge_hitHarry inherits the PreBeginPlay override to DesiredRotation. Wall dust retains the projectile angle.
            var node = particles.CreateEmitter(effect, particles.transform, particles.transform.InverseTransformPoint(position),
                placedEmitter: true, inheritRotation: true);
            if (!node) return false;
            node.rotation = rotation;
            return true;
        }

        private void EndShot(int index, Shot shot)
        {
            if (shot.trail) shot.trail.Shutdown();
            state.shots.RemoveAt(index);
        }

        private void ClearShots()
        {
            foreach (var shot in state.shots)
                if (shot.trail) shot.trail.Shutdown();
            state.shots.Clear();
        }

        public string CaptureCheckpoint()
        {
            foreach (var shot in state.shots)
                if (shot.trail) shot.trailState = shot.trail.CapturePlaced();
            return JsonUtility.ToJson(state);
        }
        public void RestoreCheckpoint(string data)
        {
            ClearShots();
            state = JsonUtility.FromJson<State>(data);
            if (!annoyance)
            {
                spells.ExtendedSight = Active;
                checkRestoredRail = Active;
            }
            else if (Active && state.phase != Phase.AnnoyanceFade) CreateGhostTrail();
            else StopGhostTrail();
            if (state.chestEjectionEnded)
                EndChestEjection();
            foreach (var shot in state.shots)
            {
                if (shot.speed <= 0f) shot.speed = EncounterShotSpeed;
                CreateTrail(shot);
            }
        }

        internal void ReportForVerification()
        {
            if (annoyanceVoice && annoyanceVoice.clip)
            {
                var listener = FindFirstObjectByType<AudioListener>();
                float distance = listener ? Vector3.Distance(listener.transform.position, annoyanceVoice.transform.position) : -1f;
                Debug.Log($"MECH PEEVES VOICE cue={annoyanceVoice.clip.name} playing={annoyanceVoice.isPlaying} actor={annoyanceVoice.gameObject.name} spatial={annoyanceVoice.spatialBlend:F2} rolloff={annoyanceVoice.rolloffMode} distance={distance:F3} min={annoyanceVoice.minDistance:F3} max={annoyanceVoice.maxDistance:F3} throw={source.maxDistance:F3}");
            }
            Debug.Log($"MECH PEEVES phase={state.phase} hits={state.hits} elapsed={state.elapsed:F3}" +
                      $" yaw={transform.eulerAngles.y:F3} target={state.desiredYaw:F3} clip={model.PlayingSequence}" +
                      $" position={transform.position:F3}");
            if (!annoyance)
                Debug.Log($"MECH PEEVES RAIL target={state.target:F3} entrance={railEntrance:F3}");
            foreach (var shot in state.shots)
                Debug.Log($"MECH PEEVES SHOT remain={shot.remaining:F4} pos={shot.position:F5}" +
                          $" dir={shot.direction:F5} trail={(shot.trail ? shot.trail.LiveCount : 0)} speed={shot.speed:F3}");
        }

        private void OnGUI()
        {
            if(!annoyance && Active) display.Draw(gameData,"HP2EnemyHealthPeeves",1f-(float)state.hits/boss.BossHits);
        }

        private void OnDestroy()
        {
            unregisterChestTarget?.Invoke();
            StopGhostTrail();
            ClearShots();
            display.Dispose();
        }
    }
}
