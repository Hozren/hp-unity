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
        private enum Phase { Idle, Patrol, Pause, Prepare, Throw, Recover, Hit, Defeated,
            AnnoyanceTaunt, AnnoyanceAim, AnnoyanceThrow, AnnoyanceRecover, AnnoyanceHit, AnnoyanceLeave, AnnoyanceFade }
        [Serializable] private sealed class Shot
        {
            public Vector3 position, direction, emissionDirection;
            public float remaining;
            public bool firstStep;
            [NonSerialized] public OriginalParticleEmitter trail;
        }
        [Serializable] private sealed class State
        {
            public Phase phase;
            public int hits, throwsLeft;
            public bool firstThrow, canPause, triggered;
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
        private bool hasRailEntrance, checkRestoredRail;
        private CharacterModel model;
        private CharacterController harry;
        private SpellInteraction spells;
        private MapSoundEffects sounds;
        private AudioSource source;
        private MapParticleEffects particles;
        private Transform root;
        private string gameData;
        private string idleAnimation;
        private int difficulty;
        private bool annoyance;
        private CutsceneDirector director;
        private OriginalParticleEmitter ghostTrail;
        private const float AnnoyanceAirSpeed = 190f * Unit;
        private float shotSpeed, shotLifetime, shotRadius, shotHalfHeight;
        private string trailClass, harryImpactClass, wallImpactClass;
        private readonly RaycastHit[] shotContacts = new RaycastHit[16];
        private readonly BossHealthDisplay display = new BossHealthDisplay();
        private Func<string,bool> dispatch;

        internal static void Install(UnrealPackage package, Transform root, SpellInteraction spells, MapLightSettings settings,
            string stateAtLoad, Func<string,bool> dispatch)
        {
            foreach (var item in LevelActors.InLevel(package))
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
                foreach (var other in LevelActors.InLevel(package))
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
                encounter.root = root;
                encounter.boss = boss;
                encounter.trigger = trigger;
                encounter.annoyance = annoyance;
                if (!annoyance)
                {
                    encounter.railA = rail[0];
                    encounter.railB = rail[1];
                    var marks = new CutsceneMarks(package, root.GetComponent<MapMoverAttachments>());
                    encounter.hasRailEntrance = marks.TryPosition("PeevesTarget01", out encounter.railEntrance);
                }
                encounter.model = model;
                encounter.harry = root.GetComponentInChildren<CharacterController>(true);
                encounter.spells = spells;
                encounter.dispatch = dispatch;
                encounter.particles = root.GetComponent<MapParticleEffects>();
                encounter.sounds = root.GetComponent<MapSoundEffects>();
                encounter.source = placed.gameObject.AddComponent<AudioSource>();
                encounter.source.playOnAwake = false;
                encounter.source.spatialBlend = 1;
                encounter.gameData = Directory.GetParent(Path.GetDirectoryName(package.Path)).FullName;
                string system = Path.Combine(encounter.gameData,"System");
                encounter.difficulty = SpellLesson.ReadDifficulty(Path.Combine(system,"DefUser.ini"));
                var game = UnrealPackage.Open(Path.Combine(system,"hgame.u"));
                var railBoss = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name == "BossRailMove");
                if (railBoss != null && TaggedDefaults.TryName(game, railBoss, "StartAnim", out var idle))
                {
                    encounter.idleAnimation = idle;
                    model.SetIdle(idle);
                }
                var spell = Array.Find(game.Exports,e => e.ClassIndex == 0 && string.Equals(e.Name,"spellEcto",StringComparison.OrdinalIgnoreCase));
                encounter.LoadShotDefaults(game, spell);
                boss.CollideActors = boss.ProjTarget = true;
                spells.Register(item,boss,encounter.Hit,() => placed.position,() => encounter.Active);
                if (annoyance)
                    Debug.Log($"Peeves {item.Name} loaded in Annoyance mode");
                else
                    Debug.Log("Peeves rail loaded: " + boss.BossHits + " hits, projectile speed " + encounter.shotSpeed);
            }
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
                if (state.phase == Phase.AnnoyanceHit || state.phase == Phase.AnnoyanceFade) return false;
                ChangeAnnoyancePhase(Phase.AnnoyanceHit);
                model.PlaySequence("prefly", holdAtEnd: true);
                return true;
            }
            state.hits++;
            var dialogue = DialoguePlayback.GetOrCreate(root.gameObject,gameData);
            dialogue.TryStart("peeves_ow0" + (2 + (state.hits-1)%2), out _);
            dialogue.TryStart("peeves_ow_long",out _);
            if (state.hits >= boss.BossHits)
            {
                state.phase = Phase.Defeated;
                model.SetIdle(idleAnimation);
                spells.ExtendedSight = false;
                ClearShots();
                dispatch(boss.BossDefeatedEvent);
                foreach (var ecto in root.GetComponentsInChildren<EctoplasmTargets>()) ecto.RestoreBehindPeeves();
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
            AdvanceShots(dt);
            if (!isActiveAndEnabled) return;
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
                transform.position = Vector3.MoveTowards(transform.position,state.target,speed*dt*Mathf.Clamp01((gap+50*Unit)/(100*Unit)));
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
                LaunchShot(Quaternion.Euler(0f, state.desiredYaw, 0f) * Vector3.forward);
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
            // The stock placement has no DeathPatrolPoint. The original MoveTo receives the zero vector.
            state.target = Vector3.zero;
            state.moveLimit = 1f + 1.3f * Vector3.Distance(transform.position, state.target) / AnnoyanceAirSpeed;
        }

        private void UpdateAnnoyance(float dt)
        {
            AdvanceShots(dt);
            if (!isActiveAndEnabled || state.phase == Phase.Defeated) return;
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
                DialoguePlayback.GetOrCreate(root.gameObject, gameData)
                    .TryStart($"PC_PVS_happy0{Random.Range(1, 4)}fx", out _, showSubtitle: false);
                return;
            }
            state.elapsed += dt;
            switch (state.phase)
            {
                case Phase.AnnoyanceTaunt when state.elapsed >= 1f:
                    ChangeAnnoyancePhase(Phase.AnnoyanceAim);
                    break;
                case Phase.AnnoyanceAim when state.elapsed >= .5f:
                    state.throwsLeft = 2;
                    StartAnnoyanceThrow();
                    break;
                case Phase.AnnoyanceThrow:
                    TurnAnnoyance(dt);
                    if (state.elapsed < .68f) break;
                    LaunchShot(transform.forward);
                    state.throwsLeft--;
                    ChangeAnnoyancePhase(Phase.AnnoyanceRecover);
                    break;
                case Phase.AnnoyanceRecover when state.elapsed >= .3f:
                    if (state.throwsLeft > 0) StartAnnoyanceThrow();
                    else StartLeaving();
                    break;
                case Phase.AnnoyanceHit when state.elapsed >= model.SequenceDuration("prefly"):
                    DialoguePlayback.GetOrCreate(root.gameObject, gameData)
                        .TryStart($"peeves_ow0{Random.Range(1, 4)}", out _, showSubtitle: false);
                    StartLeaving();
                    break;
                case Phase.AnnoyanceLeave:
                    Vector3 step = Vector3.MoveTowards(transform.position, state.target, AnnoyanceAirSpeed * dt) - transform.position;
                    float distance = step.magnitude;
                    if (distance > 0f)
                    {
                        var ray = new Ray(transform.position, step / distance);
                        FindWall(ray, boss.CollisionRadius, ref distance, out _);
                        transform.position = ray.GetPoint(distance);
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

        private void LaunchShot(Vector3 direction)
        {
            var shot = new Shot { position = transform.position, direction = direction, emissionDirection = direction,
                remaining = shotLifetime, firstStep = true };
            CreateTrail(shot);
            state.shots.Add(shot);
            Debug.Log($"Peeves cast spellEcto speed={shotSpeed:F3} m/s trail={shot.trail?.name}");
            sounds.PlayAt(source, Random.value < .5f ? "Critters_sfx.peeves_throw" : "Critters_sfx.peeves_throw2",
                Random.Range(.6f, 1f), Random.Range(.8f, 1.2f));
        }

        private void FaceHarry()
        {
            Vector3 facing = harry.transform.position - transform.position;
            if (facing.x * facing.x + facing.z * facing.z > .001f)
                state.desiredYaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
        }

        private void Turn(float dt)
        {
            float yaw = ActorProperties.StepYaw(transform.eulerAngles.y, state.desiredYaw, boss.YawRate, dt);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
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
            node.rotation = Quaternion.LookRotation(emissionDirection);
            shot.trail = node.GetComponent<OriginalParticleEmitter>();
            if (!annoyance) shot.trail.ScaleEmissionRateBase(4f);
        }

        private void AdvanceShots(float dt)
        {
            if (dt <= 0f) return;
            for (int i = state.shots.Count - 1; i >= 0; i--)
            {
                var shot = state.shots[i];
                shot.remaining -= dt;
                if (shot.remaining < 0f)
                {
                    EndShot(i, shot);
                    continue;
                }

                // The first StateFlying step uses the launch direction at full class speed.
                if (!shot.firstStep)
                {
                    Vector3 target = (harry.transform.position - shot.position).normalized;
                    shot.direction = Vector3.Lerp(shot.direction, target, .5f * dt).normalized;
                }
                shot.firstStep = false;
                if (shot.trail) shot.trail.transform.position = shot.position;
                var ray = new Ray(shot.position, shot.direction);
                float distance = shotSpeed * dt;
                bool wall = FindWall(ray, shotRadius, ref distance, out var contact);
                float hitDistance = 0f;
                bool player = harry.enabled && ActorCollision.IntersectsCylinder(ray, harry.transform.TransformPoint(harry.center),
                    harry.radius + shotRadius, harry.height * .5f + shotHalfHeight, distance, out hitDistance);
                shot.position = ray.GetPoint(player ? hitDistance : distance);
                if (!player && !wall) continue;

                EndShot(i, shot);
                if (player)
                {
                    bool effect = SpawnShotImpact(harryImpactClass, shot.position);
                    sounds?.PlayAt(shot.position, "Magic_sfx.spell_hit", 2000f * Unit);
                    root.GetComponent<MapSavePoints>()?.Hurt(15);
                    Debug.Log($"Peeves spellEcto hit Harry, effect={(effect ? harryImpactClass : "none")}");
                    if (!isActiveAndEnabled) return;
                }
                else
                {
                    bool effect = SpawnShotImpact(wallImpactClass, shot.position);
                    Debug.Log($"Peeves spellEcto hit {contact.collider.name}, effect={(effect ? wallImpactClass : "none")}");
                }
            }
        }

        private bool FindWall(Ray ray, float radius, ref float distance, out RaycastHit nearest)
        {
            nearest = default;
            int count = Physics.SphereCastNonAlloc(ray, radius, shotContacts, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var contact = shotContacts[i];
                if (contact.collider == harry || contact.transform.IsChildOf(transform) ||
                    !contact.transform.IsChildOf(root) || contact.distance > distance) continue;
                distance = contact.distance;
                nearest = contact;
            }
            return nearest.collider;
        }

        private bool SpawnShotImpact(string effect, Vector3 position) => particles && !string.IsNullOrEmpty(effect) &&
            particles.SpawnAt(effect, particles.transform.InverseTransformPoint(position));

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

        public string CaptureCheckpoint() => JsonUtility.ToJson(state);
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
            foreach (var shot in state.shots) CreateTrail(shot);
        }

        internal void ReportForVerification()
        {
            Debug.Log($"MECH PEEVES phase={state.phase} hits={state.hits} elapsed={state.elapsed:F3}" +
                      $" yaw={transform.eulerAngles.y:F3} target={state.desiredYaw:F3} clip={model.PlayingSequence}" +
                      $" position={transform.position:F3}");
            if (!annoyance)
                Debug.Log($"MECH PEEVES RAIL target={state.target:F3} entrance={railEntrance:F3}");
            foreach (var shot in state.shots)
                Debug.Log($"MECH PEEVES SHOT remain={shot.remaining:F4} pos={shot.position:F5}" +
                          $" dir={shot.direction:F5} trail={shot.trail?.LiveCount ?? 0}");
        }

        private void OnGUI()
        {
            if(!annoyance && Active) display.Draw(gameData,"HP2EnemyHealthPeeves",1f-(float)state.hits/boss.BossHits);
        }

        private void OnDestroy()
        {
            StopGhostTrail();
            ClearShots();
            display.Dispose();
        }
    }
}
