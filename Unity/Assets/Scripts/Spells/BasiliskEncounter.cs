using System;
using System.IO;
using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed partial class BasiliskEncounter : MonoBehaviour, ISwordTarget, IMapCheckpoint
    {
        private const float Unit = .0254f;
        private enum Move { Idle, Birth, Watch, Warn, Lunge, Spit, Hearing, Rattle, Emerge, Sniff, Dodge, Retreat, Hit, Finished, HitThenAttack, EyeWarning, EyeFire, EyePain, LungeRetreat }
        [Serializable] private sealed class Battle
        {
            public Move move;
            public int health = 100, hole = -1, gratesOpened, dodges;
            public bool blind, deathBlow, struckDuringWarning, struckDuringLunge, hurtThenWarn;
            public Move dodgeReturn;
            public float time, duration, biteCooldown, spitTime, acidHitCooldown;
            public int watchTurn;
            public Quaternion watchFacing;
            public bool heardDuringEmerge, warningFeedback;
            public float heardTimeRemaining;
            public Vector3 heardPosition;
            public EyeAttack eye;
        }
        private Battle state = new Battle();
        private readonly System.Collections.Generic.HashSet<string> encounterTags = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly float[] grateYaw=new float[4];
        private readonly Transform[] grates=new Transform[4];
        private readonly Vector3[] holes = new Vector3[4];
        private readonly BossHealthDisplay display = new BossHealthDisplay();
        private Transform boss, harry, head, breast;
        private CharacterModel model;
        private ActorProperties actorData;
        private Func<string,bool> dispatch;
        private int difficulty;
        private float radius, height;
        private string gameData;
        private MapSavePoints playerHealth;
        private MapParticleEffects particles;
        private MapSoundEffects sounds;
        private AudioSource mouth;
        private SpellInteraction swordCaster;
        private StandardFollowCamera follow;
        private int lastDodgedSwordShot;
        private void Start()
        {
            particles=GetComponent<MapParticleEffects>(); sounds=GetComponent<MapSoundEffects>();
            mouth=(head?head:boss).gameObject.AddComponent<AudioSource>(); mouth.playOnAwake=false; mouth.spatialBlend=1;
            InitializeVenom();
            harryVisual = harry.GetComponent<PlayableHarryVisual>();
            SyncHoleObjects(state.move != Move.Hearing);
        }

        internal static BasiliskEncounter Install(UnrealPackage map, Transform root, MapLightSettings settings, Func<string,bool> dispatch)
        {
            if (!Path.GetFileNameWithoutExtension(map.Path).Equals("Adv12Chamber",StringComparison.OrdinalIgnoreCase)) return null;
            var actors = LevelActors.InLevel(map);
            foreach (var actor in actors)
            {
                if (map.ClassName(actor) != "Basilisk") continue;
                var boss = root.Find(actor.Name);
                var model = boss ? boss.GetComponentInChildren<CharacterModel>(true) : null;
                if (!model) { Debug.LogWarning("Basilisk encounter missing skeletal model"); return null; }
                var fight = root.gameObject.AddComponent<BasiliskEncounter>();
                fight.boss=boss; fight.model=model; fight.dispatch=dispatch;
                fight.actorData=settings.Read(actor);
                fight.eyeBeamOptIn = Array.Exists(Environment.GetCommandLineArgs(),
                    arg => arg.Equals("--boss-eye-beam", StringComparison.OrdinalIgnoreCase));
                fight.swordCaster = root.GetComponent<SpellInteraction>();
                fight.follow = root.GetComponentInChildren<StandardFollowCamera>(true);
                fight.gameData=Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
                fight.difficulty=PlayerSettings.Difficulty;
                fight.harryBody = root.GetComponentInChildren<CharacterController>(true);
                fight.harry = fight.harryBody.transform;
                fight.ectoplasmFeedback = EctoplasmContactAudio.GetOrAdd(fight.harryBody, root.GetComponent<MapSoundEffects>());
                fight.height=35f*Unit*fight.actorData.DrawScale;
                fight.radius=fight.height*.5f;
                fight.state.eye.enabled = fight.eyeBeamOptIn;
                foreach(var bone in model.Bones)
                {
                    if(bone.name.Equals("ani_Bone26",StringComparison.OrdinalIgnoreCase)) fight.head=bone;
                    if(bone.name.Equals("Bone17",StringComparison.OrdinalIgnoreCase)) fight.breast=bone;
                }
                foreach(var marker in actors)
                {
                    if(map.ClassName(marker)=="BossEncounterTrigger") { var link=settings.Read(marker); if(link.Event==fight.actorData.Tag) fight.encounterTags.Add(link.Tag); continue; }
                    if(map.ClassName(marker)!="PathNode") continue;
                    var data=settings.Read(marker);
                    for(int i=0;i<fight.holes.Length;i++) if(data.Tag=="BasiliskHoleMarker"+i) fight.holes[i]=data.Position;
                    if (string.Equals(data.Tag, "BasiliskFloorMarker", StringComparison.OrdinalIgnoreCase))
                        fight.venomFloor = root.TransformPoint(data.Position).y;
                }
                foreach(var grate in actors)
                {
                    if(map.ClassName(grate)!="CHGrate") continue;
                    var placed=root.Find(grate.Name);
                    if(!placed) continue;
                    for(int i=0;i<fight.holes.Length;i++)
                        if(Vector3.Distance(placed.position,fight.holes[i])<64*Unit)
                        {
                            fight.grates[i]=placed;
                            fight.grateYaw[i]=settings.Read(grate).GrateFlyOffYaw*(360f/65536f);
                            placed.GetComponentInChildren<CharacterModel>(true)?.SetIdle("Idle");
                        }
                }
                return fight;
            }
            return null;
        }
        private bool Active => state.move!=Move.Idle && state.move!=Move.Finished;
        private bool Exposed => Active && state.move!=Move.Hearing && state.move!=Move.Rattle;
        internal void ReplaySwordIfExposed()
        {
            Debug.Log($"MECH BASILISK move={state.move} hp={state.health} blind={state.blind} hole={state.hole}");
            if (Exposed && head) swordCaster.ReplaySwordShot(head.position);
        }
        internal bool Receive(string tag)
        {
            bool encounter=encounterTags.Contains(tag);
            if((!encounter && !string.Equals(tag,actorData.Tag,StringComparison.OrdinalIgnoreCase)) || state.move==Move.Finished) return false;
            if(encounter && Active) return true;
            if(Active)
            {
                state.blind = true;
                state.move = Move.Idle;
                SyncHoleObjects();
                ClearEyeSpell();
                swordCaster?.SetBasiliskSwordPhase(0);
                DisarmVenom();
                return true;
            }
            state.health=100;
            ResetEyeChaser();
            if(state.blind) Hide(); else Animate(Move.Birth,"birth");
            follow?.SetBasiliskAutoCenter(false);
            swordCaster?.SetBasiliskSwordPhase(state.blind ? 2 : 1);
            Debug.Log("Basilisk encounter started, phase "+(state.blind?2:1));
            return true;
        }
        private void Animate(Move move,string sequence,float rate=1, float tween=0f)
        {
            bool phaseOneWarning = move == Move.Warn && !state.blind;
            if (phaseOneWarning)
            {
                rate = Mathf.Lerp(.5f, 3f, state.health / 100f);
                state.warningFeedback = false;
            }
            state.move=move; state.time=0;
            state.duration=Mathf.Max(.1f,model.SequenceDuration(sequence)/rate);
            // CharacterModel holds frame zero while blending into the warning.
            if (phaseOneWarning) state.duration += tween;
            model.PlaySequence(sequence, playbackRate: rate, tween: tween, holdAtEnd: true);
            if (phaseOneWarning)
                TraceAttack($"warn clip={sequence} rate={rate:F3} range={ToHarry().magnitude / Unit:F2} duration={state.duration:F3}");
        }
        internal bool CutsceneHide(string name)
        {
            if(!name.Equals("Basilisk",StringComparison.OrdinalIgnoreCase)) return false;
            ClearEyeSpell();
            model.ApplyPlacedAnimation("birth", false, 0f, 0f);
            boss.position-=Vector3.up*(1000*Unit);
            model.Renderer.enabled=false;
            if (holeSmoke) holeSmoke.SetEmission(false);
            return true;
        }
        private void Hide()
        {
            state.move=Move.Hearing; state.time=0; state.duration=2;
            if (holeSmoke) holeSmoke.SetEmission(false);
            sounds?.PlaySpatial(harry.position, "Critters_sfx.BasilAttackWarning00", BasilSoundDistance, .7f, pitch: .75f);
            model.Renderer.enabled=false;
        }
        private void ChooseHole()
        {
            int next=1;
            if(!state.deathBlow)
            {
                float best=float.MaxValue;
                for(int i=0;i<holes.Length;i++)
                {
                    var d=holes[i]-harry.position; d.y=0;
                    if(i!=state.hole && d.sqrMagnitude<best) { next=i; best=d.sqrMagnitude; }
                }
            }
            state.dodges=0; state.hole=next; boss.position=holes[next]; FaceHarry();
            SyncHoleObjects(emitSmoke: true);
            TraceAttack($"hole={next} blocker={(holeBlocker && holeBlocker.enabled)} smoke={(holeSmoke && holeSmoke.Emitting)}");
            const float maximumBlindYaw = 9000f * (360f / 65536f);
            boss.Rotate(0f, UnityEngine.Random.Range(-maximumBlindYaw, maximumBlindYaw), 0f, Space.World);
            if(grates[next] && (state.gratesOpened & (1<<next))==0)
            {
                grates[next].GetComponentInChildren<CharacterModel>(true)?.PlaySequence("rattle");
                sounds?.PlaySpatial(grates[next].position, "Adv11_COS.floor_grate_warning_rattle", BasilSoundDistance, .7f, pitch: .9f);
                follow?.ShakeBasiliskHit(.5f, 50f);
                state.move=Move.Rattle; state.time=0; state.duration=1;
            }
            else Emerge();
        }
        private void Emerge()
        {
            bool burst = grates[state.hole] && (state.gratesOpened & (1 << state.hole)) == 0;
            if (burst)
            {
                state.gratesOpened |= 1<<state.hole;
                var grate=grates[state.hole]; grate.Rotate(0,grateYaw[state.hole],0,Space.World);
                foreach(var barrier in grate.GetComponentsInChildren<Collider>(true)) barrier.enabled=false;
                grate.GetComponentInChildren<CharacterModel>(true)?.PlaySequence("PopOut", holdAtEnd: true);
                sounds?.PlaySpatial(grate.position, "Adv11_COS.floor_grate_explode_open", BasilSoundDistance, .7f,
                    pitch: UnityEngine.Random.Range(.9f, 1.1f));
            }
            follow?.ShakeBasiliskHit(burst ? 1.5f : .75f, burst ? 150f : 50f);
            state.heardDuringEmerge = false;
            model.Renderer.enabled=true; Animate(Move.Emerge,"OutHole",.8f);
            PlayHeadCue("BAS_OutHole", .8f, 1f);
            TraceAttack($"emerge grate={burst}");
        }
        private Vector3 ToHarry() { var d=harry.position-boss.position; d.y=0; return d; }
        private void FaceHarry()
        {
            var dir=ToHarry();
            if(dir.sqrMagnitude>.001f) boss.rotation=Quaternion.LookRotation(dir);
        }
        private void Update()
        {
            float dt = Time.deltaTime;
            state.acidHitCooldown = Mathf.Max(0f, state.acidHitCooldown - dt);
            if(!Active) return;
            state.time+=dt; state.biteCooldown-=dt;
            if(!playerHealth) playerHealth=GetComponent<MapSavePoints>();
            var current = state;
            bool eyeAttack = TickEyeSpell(dt);
            if (state != current || !Active) return;
            TickBiteContact();
            if (state != current || !Active || eyeAttack) return;
            TickBlindHearing(dt);
            if (state.move == Move.Warn && !state.blind)
            {
                FaceHarry();
                if (!state.warningFeedback && state.time >= .2f)
                {
                    state.warningFeedback = true;
                    PlayHeadCue("Basilisk_roar", .9f, 1.1f);
                    follow?.ShakeBasiliskHit(1.5f, 50f);
                    TraceAttack($"roar time={state.time:F3}");
                }
            }
            if (state.move == Move.Watch)
            {
                TickPhaseOneWait(dt);
                return;
            }
            TickVenomAttack(dt);
            if(state.time<state.duration) return;
            float range=ToHarry().magnitude/Unit;
            switch(state.move)
            {
                case Move.Hearing: ChooseHole(); break;
                case Move.Rattle: Emerge(); break;
                case Move.Birth: BeginPhaseOneWait(opening: true); break;
                case Move.Emerge:
                    if (state.heardDuringEmerge) BeginBlindWarning("emergence noise");
                    else BeginSniff();
                    break;
                case Move.Sniff: BeginBlindRetreat(.2f); break;
                case Move.Lunge when state.blind: BeginBlindRetreat(.1f, afterLunge: true); break;
                case Move.Warn:
                case Move.HitThenAttack:
                    if (state.blind && (difficulty == 0 || range >= 340f)) BeginVenomSpray("Spray");
                    else BeginMeleeLunge(range);
                    break;
                case Move.Dodge:
                    if(++state.dodges>=UnityEngine.Random.Range(1,3)) Animate(Move.Retreat,"GoBack");
                    else if (state.dodgeReturn == Move.Emerge) Animate(Move.Emerge,"OutHole",.8f);
                    else BeginSniff();
                    break;
                case Move.Hit when state.hurtThenWarn:
                    state.hurtThenWarn = false;
                    BeginBlindWarning("hit while emerging or sniffing");
                    break;
                case Move.LungeRetreat:
                case Move.Retreat: Hide(); break;
                default:
                    if(state.blind) Animate(Move.Retreat,"GoBack");
                    else BeginPhaseOneWait(opening: false);
                    break;
            }
        }
        public bool TrySwordHit(Ray ray, float maxDistance, float padding, float damage, int shot, out float distance)
        {
            distance = maxDistance;
            if (!Exposed || !head || !breast) return false;
            TryDodgeSword(ray, shot);

            float nearest = maxDistance;
            bool found = false, chest = false;
            void Test(Vector3 center, bool isBreast)
            {
                if (!ActorCollision.IntersectsCylinder(ray, center, radius + padding, height + padding, nearest, out float hit)) return;
                found = true;
                nearest = hit;
                chest = isBreast;
            }
            Test(breast.position, true);
            Test(head.position, false);
            Test(ForwardHeadPosition, false);
            if (!found) return false;
            distance = nearest;
            ApplySwordDamage(chest ? damage * .33f : damage);
            return true;
        }

        private void TryDodgeSword(Ray ray, int shot)
        {
            if (!state.blind || shot == 0 || lastDodgedSwordShot == shot ||
                !(state.move == Move.Sniff || (state.move == Move.Emerge && state.time >= state.duration * 5 / 85)) ||
                ToHarry().magnitude <= 200 * Unit) return;

            Vector3 toShot = ray.origin - head.position;
            float distance = toShot.magnitude;
            if (distance <= 0f || distance >= 350 * Unit) return;
            Vector3 trajectory = Vector3.Cross(ray.direction, toShot / distance);
            float angle = Mathf.Atan(80f * Unit / distance);
            if (trajectory.magnitude >= Mathf.Sin(angle)) return;

            lastDodgedSwordShot = shot;
            state.dodgeReturn = state.move;
            Animate(Move.Dodge, trajectory.y > 0f ? "LeanLeft" : "LeanRight", tween: .5f);
        }

        private void ApplySwordDamage(float adjusted)
        {
            int damage = EnemyRules.SwordDamage(adjusted, state.blind, difficulty);
            state.health = Mathf.Max(0, state.health - damage);
            Debug.Log($"Basilisk sword impact, phase {(state.blind ? 2 : 1)}, hole {state.hole}, damage {damage}, regional {adjusted:F3}, health {state.health}");
            if (state.health == 0)
            {
                if (state.blind && state.hole != 1)
                {
                    state.health = 1;
                    state.deathBlow = true;
                }
                else
                {
                    string cue = state.blind ? actorData.BossSecondDefeatedEvent : actorData.BossDefeatedEvent;
                    Debug.Log($"Basilisk defeated phase={(state.blind ? 2 : 1)} event={cue}");
                    state.move = state.blind ? Move.Finished : Move.Idle;
                    state.blind = true;
                    SyncHoleObjects();
                    ClearEyeSpell();
                    swordCaster?.SetBasiliskSwordPhase(0);
                    dispatch(cue);
                    DisarmVenom();
                    follow?.SetBasiliskAutoCenter(true);
                    return;
                }
            }

            if (ReactToEyeSpellHit()) return;
            bool enoughToInterrupt = adjusted >= 3f;
            if (state.move == Move.Warn && enoughToInterrupt)
            {
                state.struckDuringWarning = true;
                // BasilAcksHit is false for the warning, before its separate reaction.
                if (!state.blind) PlaySwordOuch();
                Animate(Move.HitThenAttack, state.blind ? "Hiss" : "InPain", state.blind ? 2f : .75f, 1f);
                follow?.ShakeBasiliskHit(1.5f, state.blind ? 50f : 75f);
                if (!state.blind) PlaySwordHurtCue();
                return;
            }
            if (InBlindMelee && enoughToInterrupt)
                state.struckDuringLunge = true;

            bool reacts = state.blind
                ? state.move == Move.Emerge || state.move == Move.Sniff || state.move == Move.Spit
                : (state.move == Move.Watch && enoughToInterrupt) || state.move == Move.Spit;
            if (reacts)
                StartSwordHurt();
            else if (!state.blind)
                PlaySwordOuch();
        }

        private void PlaySwordOuch() => sounds?.PlaySpatial(boss.position,
            "Critters_sfx.Basilisk_ouch" + UnityEngine.Random.Range(1, 4), 1000000f * Unit, .7f);

        private void PlaySwordHurtCue() => sounds?.PlaySpatial(head.position,
            "Critters_sfx.Basilisk_scream_death", 1000000f * Unit, .7f, pitch: UnityEngine.Random.Range(.9f, 1.1f));

        private void StartSwordHurt()
        {
            state.hurtThenWarn = state.blind && (state.move == Move.Emerge || state.move == Move.Sniff);
            if (!state.blind)
            {
                PlaySwordHurtCue();
                Animate(Move.Hit, "InPain", .75f, 1f);
                follow?.ShakeBasiliskHit(1.5f, 50f);
                return;
            }

            sounds?.PlaySpatial(head.position, "Critters_sfx.imp_ouch_02", 1000000f * Unit, .7f, pitch: .3333f);
            sounds?.PlaySpatial(head.position, "Critters_sfx.SPI_medium_Hiss2", 1000000f * Unit, .7f);
            sounds?.PlaySpatial(head.position, "Critters_sfx.Basilisk_scream_death", 1000000f * Unit, .7f);
            Animate(Move.Hit, "React", tween: 2f);
            follow?.ShakeBasiliskHit(2f, 125f);
        }
        private void OnGUI() { if(Active) display.Draw(gameData,"HP2EnemyHealthBasilisk",state.health/100f); }
        private void OnDestroy()
        {
            ClearEyeSpell();
            display.Dispose();
        }
        public string CaptureCheckpoint() => JsonUtility.ToJson(state);
        public void RestoreCheckpoint(string json)
        {
            if(string.IsNullOrEmpty(json)) return;
            ClearEyeSpell();
            state=JsonUtility.FromJson<Battle>(json);
            harryMotionVersion = -1;
            harryWasGrounded = harryBody && harryBody.isGrounded;
            SyncHoleObjects(state.move != Move.Hearing);
            state.eye.enabled |= eyeBeamOptIn;
            InvalidateRestoredVenom();
            lastDodgedSwordShot = 0;
            swordCaster?.SetBasiliskSwordPhase(Active ? (state.blind ? 2 : 1) : 0);
            // Old camera snapshots do not carry the runtime setting. Both defeat paths leave zero health.
            if (Active) follow?.SetBasiliskAutoCenter(false);
            else if (state.blind && state.health == 0) follow?.SetBasiliskAutoCenter(true);
            if(state.blind && state.hole>=0 && Active) boss.position=holes[state.hole];
            if(Active) model.Renderer.enabled=Exposed;
            if(Active)
            {
                var visual=harry.GetComponent<PlayableHarryVisual>();
                if(visual && !visual.UsingSword) visual.ToggleSword();
            }
            for(int i=0;i<grates.Length;i++)
                if(grates[i] && (state.gratesOpened & (1<<i))!=0)
                    foreach(var barrier in grates[i].GetComponentsInChildren<Collider>(true)) barrier.enabled=false;
        }
    }
}
