using System;
using System.Collections.Generic;
using System.IO;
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
    internal sealed class ImpEncounters : MonoBehaviour, IMapCheckpoint
    {
        private const float Unit = .0254f;
        private enum Mode { Waiting, Patrol, Chase, Bite, Retreat, Stunned, Pickup, Carry, Throw, Flight, Gone,
            HitReaction, Recovering, EscapeBite, EscapeFlight, EscapeRest }
        private enum HitAnimation { KnockBack, StunnedBeat, WakeUp }
        [Serializable] private sealed class ImpState
        {
            public string name;
            public string patrolPoint;
            public Mode mode;
            public Vector3 position, velocity, home;
            public float time, stun;
            public int hits;
            public bool struggle, running, airborne, despawned;
            public HitAnimation hitAnimation;
            public bool homeSet;
            public float breath;
        }
        [Serializable] private sealed class Save
        {
            public List<ImpState> imps = new List<ImpState>();
            public bool hasCarryAnimationState;
            public CutsceneBoneAnimation.SavedChannel carryAnimation;
        }
        private sealed class ReactionVoice
        {
            public AudioSource source;
            public int lastFrame = -1;
        }
        private sealed class Imp
        {
            public ImpState state;
            public ActorProperties data;
            public Transform actor;
            public CharacterModel model;
            public AudioSource voice, carryVoice, throwVoice;
            public readonly List<ReactionVoice> reactionVoices = new List<ReactionVoice>();
            public int hitsNeeded;
            public float stunSeconds, warningSeconds, breathSeconds;
        }
        private readonly List<Imp> imps = new List<Imp>();
        private readonly List<ActorProperties> holes = new List<ActorProperties>();
        private readonly List<Vector3> targets = new List<Vector3>();
        private readonly Dictionary<string, ActorProperties> patrolPoints = new Dictionary<string, ActorProperties>(StringComparer.OrdinalIgnoreCase);
        private CharacterController player;
        private CutsceneDirector cutscenes;
        private Camera cameraView;
        private PlayableHarryVisual visual;
        private const string CarryBone = "bip01 Spine1";
        private string carrySequence;
        private Transform hand;
        private Func<string,bool> dispatch;
        private MapSoundEffects sounds;
        private MapSavePoints health;
        private Imp held;
        private SpellInteraction spells;
        internal bool IsCarrying => held != null;
        private bool restoredCheckpoint;

        internal static ImpEncounters Install(UnrealPackage map, Transform root, SpellInteraction spells,
            MapLightSettings settings, string stateAtLoad, Func<string,bool> dispatch)
        {
            var mapActors = LevelActors.InLevel(map);
            bool hasImps = false;
            foreach (var actor in mapActors)
            {
                if (map.ClassName(actor) != "Imp" || !settings.Read(actor).PresentIn(stateAtLoad)) continue;
                hasImps = true;
                break;
            }
            if (!hasImps) return null;
            var group = root.gameObject.AddComponent<ImpEncounters>();
            group.spells = spells;
            group.dispatch = dispatch;
            group.player = root.GetComponentInChildren<CharacterController>(true);
            group.cameraView = group.player.GetComponentInChildren<Camera>(true);
            group.visual = group.player.GetComponent<PlayableHarryVisual>();
            // Imp.SetDifficulty uses Level.Game.Difficulty. The campaign's
            // Engine.GameInfo retains its class default without a travel option.
            var engine = UnrealPackage.Open(Path.Combine(Path.GetDirectoryName(map.Path), "../System/Engine.u"));
            var gameInfo = Array.Find(engine.Exports, e => e.ClassIndex == 0 && e.Name.Equals("GameInfo", StringComparison.OrdinalIgnoreCase));
            byte difficulty = 0;
            if (gameInfo != null) TaggedDefaults.TryByte(engine, gameInfo, "Difficulty", ref difficulty);
            foreach (var actor in mapActors)
            {
                string type = map.ClassName(actor);
                if (type != "TargetPoint" && type != "Despawner" && type != "PatrolPoint" && type != "Imp") continue;
                var data = settings.Read(actor);
                if (!data.PresentIn(stateAtLoad)) continue;
                if (type == "TargetPoint") { group.targets.Add(data.Position); continue; }
                if (type == "Despawner") { group.holes.Add(data); continue; }
                if (type == "PatrolPoint") { group.patrolPoints[actor.Name] = data; continue; }
                var body = root.Find(actor.Name);
                if (!body) continue;
                var imp = new Imp {
                    data = data, actor = body, model = body.GetComponentInChildren<CharacterModel>(true),
                    hitsNeeded = difficulty >= 2 ? 3 : 1,
                    breathSeconds = difficulty == 0 ? 3 : difficulty == 2 ? 10 : 5,
                    stunSeconds = Mathf.Max(7,(data.ImpStunSeconds ?? 20) + (difficulty == 0 ? 2 : difficulty == 2 ? -12 : 0)),
                    warningSeconds = Mathf.Max(2,(data.ImpCarryWarning ?? 5) + (difficulty == 0 ? 2 : difficulty == 2 ? -5 : 0)),
                    state = new ImpState { name=actor.Name, position=data.Position, mode=data.ImpWait ? Mode.Waiting : Mode.Patrol,
                        patrolPoint=data.FirstPatrolPoint, time=data.ImpWait ? 0f : UnityEngine.Random.Range(.5f, 1.5f) }
                };
                group.imps.Add(imp);
                imp.model?.SetIdle(data.ImpWait ? "Idle" : "Walk");
                imp.voice = CreateVoice(body, nativeRange: false);
                imp.carryVoice = CreateVoice(body);
                imp.throwVoice = CreateVoice(body);
                data.VulnerableToSpell=13; data.CollideActors=data.ProjTarget=true;
                spells.Register(actor,data,_=>group.Hit(imp),()=>imp.actor.position,()=>group.CanTarget(imp));
            }
            Debug.Log($"Imps loaded: {group.imps.Count}");
            return group;
        }
        private void Start()
        {
            sounds=GetComponent<MapSoundEffects>(); health=GetComponent<MapSavePoints>();
            cutscenes=GetComponent<CutsceneDirector>();
            if (visual && visual.Model) hand=PlayableHarryVisual.FindWeaponSocket(visual.Model);
            if (restoredCheckpoint)
            {
                foreach (var imp in imps) RestoreVoice(imp);
                return;
            }
            var preview=GetComponentInParent<MapPreview>();
            foreach (var imp in imps)
            {
                if (imp.state.mode!=Mode.Waiting || string.IsNullOrEmpty(imp.data.Tag)) continue;
                // The tutorial sends Imps1 near the end of its one-shot embedded script.
                bool passedTutorial=string.Equals(imp.data.Tag,"Imps1",StringComparison.OrdinalIgnoreCase) &&
                    cutscenes && cutscenes.HasFinishedScript("Ch4Spongify.unr.CutScene10");
                if (passedTutorial || (preview && preview.HasConsumedTriggerEvent(imp.data.Tag)))
                    Wake(imp);
            }
        }
        private static AudioSource CreateVoice(Transform actor, bool nativeRange = true)
        {
            var source = actor.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            if (nativeRange)
            {
                source.rolloffMode = AudioRolloffMode.Linear;
                source.maxDistance = 95000f * Unit;
            }
            return source;
        }

        private void PlayReactionVoice(Imp imp, string cue)
        {
            if (!sounds) return;
            int frame = Time.frameCount;
            // SLOT_None gives each request its own pitch, even for hit and stun voices in the same frame.
            bool paused = AudioListener.pause;
            var voice = imp.reactionVoices.Find(channel => channel.lastFrame != frame &&
                !channel.source.isPlaying && (!paused || !channel.source.clip));
            if (voice == null)
            {
                voice = new ReactionVoice { source = CreateVoice(imp.actor) };
                imp.reactionVoices.Add(voice);
            }

            float gain = UnityEngine.Random.Range(.6f, 1f);
            float pitch = UnityEngine.Random.Range(.8f, 1.2f);
            if (!sounds.PlayControlled(voice.source, cue, gain, pitch, false)) return;
            voice.lastFrame = frame;
            if (spells.ReplayInput)
                Debug.Log($"Imp {imp.state.name} reaction {cue} voice={voice.source.GetInstanceID()} gain={gain:F3} pitch={pitch:F3}");
        }

        private void PlayControlled(AudioSource voice, string cue, bool loop) =>
            sounds?.PlayControlled(voice, cue, UnityEngine.Random.Range(.6f, 1f), UnityEngine.Random.Range(.8f, 1.2f), loop);

        private void RestoreVoice(Imp imp)
        {
            imp.carryVoice.Stop();
            imp.throwVoice.Stop();
            if (imp.state.mode == Mode.Flight) PlayControlled(imp.throwVoice, "Critters_sfx.imp_scream", false);
            if (imp.state.struggle && (imp.state.mode == Mode.Carry || imp.state.mode == Mode.EscapeBite))
                PlayControlled(imp.carryVoice, "Critters_sfx.imp_attack_01", true);
        }

        private void PlayHitSound(Imp imp) =>
            PlayReactionVoice(imp, $"Critters_sfx.imp_ouch_0{UnityEngine.Random.Range(1, 6)}");

        private static bool CanHit(Imp imp) => imp.state.mode <= Mode.Stunned ||
            imp.state.mode == Mode.HitReaction || imp.state.mode == Mode.Recovering || imp.state.mode == Mode.EscapeRest;
        private bool IsScripted(Imp imp) => cutscenes &&
            (cutscenes.HoldsActor(imp.data.CutName) || cutscenes.HoldsActor(imp.state.name));
        private bool CanTarget(Imp imp) => CanHit(imp) && !IsScripted(imp);
        private static void Play(Imp imp,string clip,bool loop=false,float rate=1) => imp.model?.PlaySequence(clip,loop,rate);
        internal bool Receive(string tag)
        {
            if (!cutscenes) cutscenes=GetComponent<CutsceneDirector>();
            bool matched=false;
            foreach (var imp in imps)
            {
                if (!string.Equals(imp.data.Tag,tag,StringComparison.OrdinalIgnoreCase)) continue;
                matched=true;
                if (imp.state.mode==Mode.Waiting) Wake(imp);
            }
            return matched;
        }
        private void Wake(Imp imp)
        {
            imp.state.mode=Mode.Patrol;
            imp.state.time=UnityEngine.Random.Range(.5f, 1.5f);
            if (!IsScripted(imp)) imp.model?.SetIdle("Walk");
            Debug.Log($"Imp {imp.state.name} woke ({imp.data.Tag})");
        }
        private bool Hit(Imp imp)
        {
            if (!CanTarget(imp)) return false;
            PlayHitSound(imp);
            var state = imp.state;
            Vector3 playerCenter = player.transform.TransformPoint(player.center);
            state.velocity = (imp.actor.position - playerCenter).normalized * (imp.data.FlipPushXY * Unit);
            state.velocity.y = imp.data.FlipPushZ * Unit;
            state.airborne = true;
            imp.model?.SetSurfaceContact(false);
            state.hitAnimation = HitAnimation.KnockBack;
            state.mode = Mode.HitReaction;
            if (++state.hits >= imp.hitsNeeded)
            {
                state.hits = 0;
                state.stun = imp.stunSeconds;
                state.mode = Mode.Stunned;
                string cue = UnityEngine.Random.Range(0, 3) switch
                {
                    1 => "Critters_sfx.imp_die_04",
                    2 => "Critters_sfx.imp_die_05",
                    _ => "Critters_sfx.imp_die_01"
                };
                PlayReactionVoice(imp, cue);
                Debug.Log("Flipendo stunned " + state.name);
            }
            imp.model?.PlaySequence("KnockBack", holdAtEnd: true);
            state.time = Duration(imp, "KnockBack");
            return true;
        }
        private static float Duration(Imp imp, string clip) => imp.model ? imp.model.SequenceDuration(clip) : 0f;

        private void StartRecovery(Imp imp)
        {
            imp.state.mode = Mode.Recovering;
            imp.state.stun = 0f;
            imp.state.hits = 0;
            Play(imp, "wakingup2run");
            imp.state.time = Duration(imp, "wakingup2run");
        }

        private static void StartRetreat(Imp imp)
        {
            imp.state.mode = Mode.Retreat;
            imp.state.time = 1.2f;
            Play(imp, "run", true, 1.5f);
        }

        private void UpdateHitReaction(Imp imp)
        {
            var state = imp.state;
            if (state.time > 0f) return;
            switch (state.hitAnimation)
            {
                case HitAnimation.KnockBack:
                    Play(imp, "Stunned", true);
                    state.hitAnimation = HitAnimation.StunnedBeat;
                    state.time = .1f;
                    break;
                case HitAnimation.StunnedBeat:
                    Play(imp, "wakingup2run");
                    state.hitAnimation = HitAnimation.WakeUp;
                    state.time = Duration(imp, "wakingup2run");
                    break;
                default:
                    StartRetreat(imp);
                    break;
            }
        }

        private bool ResolveStun(Imp imp, float dt)
        {
            var state = imp.state;
            if (!CanHit(imp) || (state.mode != Mode.Stunned && state.stun <= 0f)) return false;
            if ((state.stun -= dt) <= 0f)
            {
                StartRecovery(imp);
                return true;
            }

            // Another partial hit can start its own animation while the first stun is still active.
            if (held != null || spells.CarryingGnome || spells.CarryingHorklump || !spells.AllowsPickupAnimation ||
                !player.enabled || !player.isGrounded) return false;
            var offset = imp.actor.position - player.transform.TransformPoint(player.center);
            float reach = player.radius + imp.data.CollisionRadius;
            if (Mathf.Abs(offset.y) >= player.height * .5f + imp.data.CollisionHeight ||
                offset.x * offset.x + offset.z * offset.z > reach * reach) return false;

            held = imp;
            state.mode = Mode.Pickup;
            state.airborne = false;
            state.time = .2f;
            PlayCarryAnimation("Pickup", false, 1f, .15f);
            return true;
        }

        private void Update()
        {
            float dt=Time.deltaTime;
            bool playerCaptured=cutscenes && cutscenes.PlayerCaptured;
            foreach (var imp in imps)
            {
                var state=imp.state;
                if (state.mode==Mode.Gone || state.mode==Mode.Waiting || IsScripted(imp)) continue;
                if (playerCaptured && (state.mode==Mode.Chase || state.mode==Mode.Bite)) continue;
                state.time-=dt;
                if (state.airborne && state.mode != Mode.Flight && state.mode != Mode.EscapeFlight)
                    StepFlight(imp, dt, false);
                if (ResolveStun(imp, dt)) continue;
                Vector3 toward=player.transform.position-imp.actor.position;
                float height=Mathf.Abs(toward.y); toward.y=0;
                switch(state.mode)
                {
                    case Mode.Patrol:
                        if (state.time>0) break;
                        if (toward.magnitude<600*Unit && height<3 && !playerCaptured)
                        {
                            state.home=imp.actor.position; state.homeSet=true;
                            state.mode=Mode.Chase; state.time=1; state.breath=imp.breathSeconds; state.running=false;
                            Play(imp,"fidget_1");
                        }
                        else AdvancePatrol(imp,dt);
                        break;
                    case Mode.Chase:
                        if (toward.magnitude<player.radius+imp.data.CollisionRadius+5*Unit && height<player.height)
                        {
                            if (toward.sqrMagnitude>.00001f) imp.actor.rotation=Quaternion.LookRotation(toward);
                            state.mode=Mode.Bite; state.time=.4f; Play(imp,"Attack",false,2);
                        }
                        else if (state.time<=0)
                        {
                            if(!state.running)
                            {
                                state.running=true;
                                sounds?.PlayAt(imp.voice,$"Critters_sfx.imp_attack_0{UnityEngine.Random.Range(1, 6)}");
                                Play(imp,"run",true,1.5f);
                            }
                            Walk(imp,toward,dt);
                            if((state.breath-=dt)<=0) { state.mode=Mode.Patrol; state.time=UnityEngine.Random.Range(2.5f,3.5f); Play(imp,"fidget_1",true); }
                        }
                        break;
                    case Mode.Bite:
                        if (state.time<=0)
                        {
                            sounds?.PlayAt(imp.voice,UnityEngine.Random.value<.5f ? "Critters_sfx.imp_bite_01" : "Critters_sfx.imp_bite_02",
                                UnityEngine.Random.Range(.6f,1f),UnityEngine.Random.Range(.8f,1.2f));
                            if (toward.magnitude<player.radius+imp.data.CollisionRadius+17*Unit && height<player.height)
                            {
                                int damage=(int)(imp.data.ImpDamage ?? 2);
                                health?.Hurt(damage);
                                Debug.Log($"Imp {state.name} bit Harry for {damage}");
                            }
                            state.mode=Mode.Retreat; state.time=1.2f; Play(imp,"run",true);
                        }
                        break;
                    case Mode.Retreat:
                        if (state.airborne) break;
                        var home=Vector3.ProjectOnPlane((state.homeSet ? state.home : imp.data.Position)-imp.actor.position,Vector3.up);
                        Walk(imp,home,dt);
                        if(home.magnitude<18*Unit || state.time < -3) { state.mode=Mode.Patrol; state.time=UnityEngine.Random.Range(.5f,1.5f); Play(imp,"Walk",true); }
                        break;
                    case Mode.HitReaction:
                        UpdateHitReaction(imp);
                        break;
                    case Mode.Recovering:
                    case Mode.EscapeRest:
                        if (state.time <= 0f) StartRetreat(imp);
                        break;
                    case Mode.Pickup:
                        if(state.time<=0)
                        {
                            state.mode=Mode.Carry; state.struggle=false; visual?.SetWeaponVisible(false);
                            Play(imp,"Carried",true); PlayCarryAnimation("throwhold", true, 1f, .1f);
                            Debug.Log("Harry picked up "+state.name);
                        }
                        break;
                    case Mode.Carry:
                    case Mode.Throw:
                    case Mode.EscapeBite:
                        imp.actor.position = hand ? hand.position : player.transform.position + player.transform.forward * .4f;
                        if (state.mode == Mode.Throw) { if (state.time <= 0f) Toss(imp); break; }
                        if (state.mode == Mode.EscapeBite) { if (state.time <= 0f) FinishEscapeBite(imp); break; }
                        state.stun -= dt;
                        if (!state.struggle && state.stun <= imp.warningSeconds)
                        {
                            state.struggle = true;
                            Play(imp, "struggle", true);
                            PlayControlled(imp.carryVoice, "Critters_sfx.imp_attack_01", true);
                        }
                        if (state.stun <= 0f)
                        {
                            state.mode = Mode.EscapeBite;
                            state.time = .4f;
                            Play(imp, "Attack", false, 2f);
                        }
                        break;
                    case Mode.Flight:
                        if (imp.model && imp.model.IsPlayingSequence("thrown") && imp.model.ActiveOneShot == null)
                            Play(imp, "thrownLoop", true);
                        StepFlight(imp, dt, true);
                        break;
                    case Mode.EscapeFlight:
                        StepFlight(imp, dt, false);
                        break;
                }
                state.position=imp.actor.position;
            }
        }

        private void AdvancePatrol(Imp imp, float dt)
        {
            var state=imp.state;
            if (string.IsNullOrEmpty(state.patrolPoint) || !patrolPoints.TryGetValue(state.patrolPoint,out var point)) return;
            var toward=Vector3.ProjectOnPlane(point.Position-imp.actor.position,Vector3.up);
            if (toward.sqrMagnitude<.12f)
            {
                state.patrolPoint=point.NextPatrolName ?? string.Empty;
                state.time=point.PatrolPause;
                return;
            }
            if (imp.model && !imp.model.IsPlayingSequence("Walk")) Play(imp,"Walk",true);
            Walk(imp,toward,dt,imp.data.GroundWalkSpeed ?? imp.data.GroundSpeed ?? 70f);
        }

        private void Walk(Imp imp, Vector3 direction,float dt, float? speed = null)
        {
            if(direction.sqrMagnitude<.00001f) return;
            var forward=direction.normalized;
            var delta=forward*Mathf.Min(direction.magnitude,(speed ?? imp.data.GroundRunSpeed ?? 150)*Unit*dt);
            var pos=imp.actor.position;
            if(Physics.Raycast(pos+Vector3.up*.2f,forward,delta.magnitude+imp.data.CollisionRadius,~0,QueryTriggerInteraction.Ignore)) return;
            var dest=pos+delta;
            if(!Physics.Raycast(dest+Vector3.up*.4f,Vector3.down,out var floor,1.3f,~0,QueryTriggerInteraction.Ignore) || floor.normal.y<.65f) return;
            dest.y=floor.point.y+imp.data.CollisionHeight;
            imp.actor.SetPositionAndRotation(dest,Quaternion.LookRotation(forward));
        }
        internal bool CarryInput(bool press)
        {
            if(held==null) return false;
            if(press && held.state.mode==Mode.Carry)
            {
                held.state.mode=Mode.Throw; held.state.time=.225f;
                PlayCarryAnimation("throw", false, 1.5f, 0f, ClearCarryAnimation);
            }
            return true;
        }

        internal bool DropFromHarryDamage()
        {
            if (held == null || held.state.mode == Mode.Pickup) return false;
            var imp = held;
            held = null;
            ClearCarryAnimation();
            visual?.SetWeaponVisible(true);
            imp.state.mode = Mode.EscapeFlight;
            imp.state.airborne = true;
            imp.state.velocity = Vector3.up * (125f * Unit);
            return true;
        }

        internal void CancelPickupForProjectileImpact()
        {
            if (held == null || held.state.mode != Mode.Pickup) return;
            held.state.mode = Mode.Stunned;
            held = null;
            ClearCarryAnimation();
        }

        private void PlayCarryAnimation(string clip, bool loop, float rate, float tween, Action done = null)
        {
            if (visual && visual.Model && visual.Model.PlayBoneSequence(CarryBone, clip, loop, rate, tween, done))
                carrySequence = clip;
        }

        private void ClearCarryAnimation()
        {
            if (carrySequence != null && visual && visual.Model)
                visual.Model.GetComponent<CutsceneBoneAnimation>()?.StopOwnedChannel(CarryBone, carrySequence);
            carrySequence = null;
        }

        private void FinishEscapeBite(Imp imp)
        {
            held = null;
            ClearCarryAnimation();
            visual?.SetWeaponVisible(true);
            health?.Hurt((int)(imp.data.ImpDamage ?? 2));
            imp.state.mode = Mode.EscapeFlight;
            imp.state.airborne = true;
            imp.state.velocity = Vector3.up * 3.175f;
        }

        private Vector3 GravityAt(Vector3 position) =>
            GetComponent<MapParticleEffects>()?.MotionWorld?.GravityAt(position) ?? Vector3.down * (512f * Unit);

        private void Toss(Imp imp)
        {
            var origin=imp.actor.position;
            var forward=Vector3.ProjectOnPlane(cameraView.transform.forward,Vector3.up).normalized;
            float nearest=float.MaxValue;
            Vector3 target=default;
            foreach (var point in targets)
            {
                var delta=point-player.transform.position;
                if(delta.magnitude>512*Unit || Mathf.Abs(delta.y)>128*Unit || delta.sqrMagnitude>=nearest) continue;
                var flat=Vector3.ProjectOnPlane(delta,Vector3.up).normalized;
                if(Vector3.Dot(forward,flat)<=.5f) continue;
                nearest=delta.sqrMagnitude;target=point;
            }
            var gravity = GravityAt(player.transform.TransformPoint(player.center));
            imp.state.velocity=nearest<float.MaxValue ? (target-origin)*2-gravity*.25f :
                (cameraView.transform.forward+Vector3.up*.5f).normalized*400*Unit;
            imp.state.mode=Mode.Flight; held=null; visual?.SetWeaponVisible(true);
            imp.model?.PlaySequence("thrown", holdAtEnd: true);
            imp.state.airborne = true;
            imp.state.despawned = false;
            imp.carryVoice.Stop();
            PlayControlled(imp.throwVoice, "Critters_sfx.imp_scream", false);
            Debug.Log("Harry threw "+imp.state.name+" from "+origin+" toward "+(nearest<float.MaxValue?target.ToString():"free aim"));
        }
        private void StepFlight(Imp imp, float dt, bool thrown)
        {
            if (dt <= 0f) return;
            var state = imp.state;
            Vector3 from = imp.actor.position;
            Vector3 gravity = GravityAt(from);
            Vector3 delta = state.velocity * dt + gravity * (.5f * dt * dt);
            state.velocity += gravity * dt;
            float radius = thrown ? 5f * Unit : Mathf.Max(Unit, imp.data.CollisionRadius);
            float height = thrown ? 13f * Unit : Mathf.Max(13f * Unit, imp.data.CollisionHeight);
            for (int attempt = 0; attempt < 2 && delta.sqrMagnitude > 1e-8f; attempt++)
            {
                float distance = delta.magnitude;
                Vector3 direction = delta / distance;
                Vector3 ends = Vector3.up * (height - Mathf.Min(radius, height));
                RaycastHit hit = default;
                foreach (var contact in Physics.CapsuleCastAll(from - ends, from + ends, Mathf.Min(radius, height),
                    direction, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (contact.collider.transform.IsChildOf(imp.actor) || contact.collider == player ||
                        !contact.collider.transform.IsChildOf(transform) || (hit.collider && hit.distance <= contact.distance))
                        continue;
                    hit = contact;
                }
                float travel = hit.collider ? Mathf.Max(0f, hit.distance - .005f) : distance;
                Vector3 to = from + direction * travel;
                if (thrown && !state.despawned) SendDespawnTouch(imp, from, to, radius, height);
                imp.actor.position = to;
                if (!hit.collider) return;
                if (direction.y < 0f && hit.normal.y >= .65f)
                {
                    Land(imp, thrown, hit.point);
                    return;
                }

                delta = Vector3.ProjectOnPlane(direction * (distance - travel), hit.normal);
                if (Vector3.Dot(state.velocity, hit.normal) < 0f)
                    state.velocity = Vector3.ProjectOnPlane(state.velocity, hit.normal);
                from = to;
            }
        }

        private void SendDespawnTouch(Imp imp, Vector3 from, Vector3 to, float radius, float height)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / (5f * Unit)));
            for (int i = 0; i <= steps; i++)
            {
                Vector3 point = Vector3.Lerp(from, to, (float)i / steps);
                foreach (var hole in holes)
                {
                    if (!TriggerVolume.Overlaps(hole, point, radius, height)) continue;
                    imp.state.despawned = true;
                    imp.actor.position = point;
                    Debug.Log(imp.state.name + " touched Despawner; event " + hole.DespawnEvent);
                    dispatch(hole.DespawnEvent);
                    return;
                }
            }
        }

        private void Land(Imp imp, bool thrown, Vector3 floorContact)
        {
            var state = imp.state;
            state.airborne = false;
            state.velocity = Vector3.zero;
            imp.model?.SetSurfaceContact(true);
            imp.carryVoice.Stop();
            if (thrown)
            {
                imp.throwVoice.Stop();
                Vector3 position = imp.actor.position;
                position.y = floorContact.y + Mathf.Max(13f * Unit, imp.data.CollisionHeight);
                imp.actor.position = position;
                if (state.despawned)
                {
                    state.mode = Mode.Gone;
                    sounds?.PlaySpatial(position, "General.horklump_mushroom_head_explode", 70000f * Unit,
                        UnityEngine.Random.Range(.6f, 1f), pitch: UnityEngine.Random.Range(.8f, 1.2f));
                    string effect = UnityEngine.Random.value < .5f ? "DustCloud01_tiny" : "DustCloud02_small";
                    GetComponent<MapParticleEffects>()?.SpawnAt(effect, position);
                    imp.actor.gameObject.SetActive(false);
                    return;
                }
                state.stun = imp.stunSeconds;
                state.mode = Mode.Stunned;
                PlayHitSound(imp);
                Play(imp, "Stunned", true);
                Debug.Log("Thrown " + state.name + " landed at " + floorContact);
            }
            else if (state.mode == Mode.EscapeFlight)
            {
                state.mode = Mode.EscapeRest;
                state.time = 1.5f;
                Play(imp, "fidget_1", true);
            }
        }

        public string CaptureCheckpoint()
        {
            var save=new Save { hasCarryAnimationState = true };
            if (carrySequence != null && visual && visual.Model)
                save.carryAnimation = visual.Model.GetComponent<CutsceneBoneAnimation>()?.CaptureOwnedChannel(CarryBone, carrySequence);
            foreach(var imp in imps) { imp.state.position=imp.actor.position; save.imps.Add(imp.state); }
            return JsonUtility.ToJson(save);
        }
        public void RestoreCheckpoint(string json)
        {
            if(string.IsNullOrEmpty(json)) return;
            var save = JsonUtility.FromJson<Save>(json);
            if (save==null) return;
            restoredCheckpoint=true;
            ClearCarryAnimation();
            held=null;
            foreach(var row in save.imps)
            {
                var imp=imps.Find(i=>i.state.name==row.name);
                if(imp==null) continue;
                if (row.patrolPoint==null) row.patrolPoint=imp.data.FirstPatrolPoint;
                imp.state=row; imp.actor.position=row.position; imp.actor.gameObject.SetActive(row.mode!=Mode.Gone);
                if(row.mode==Mode.Carry || row.mode==Mode.Throw || row.mode==Mode.Pickup || row.mode==Mode.EscapeBite) held=imp;
                if (sounds) RestoreVoice(imp);
            }
            visual?.SetWeaponVisible(held==null || held.state.mode==Mode.Pickup);
            if (!string.IsNullOrEmpty(save.carryAnimation?.sequence) && visual && visual.Model)
            {
                carrySequence = save.carryAnimation.sequence;
                Action done = string.Equals(carrySequence, "throw", StringComparison.OrdinalIgnoreCase)
                    ? (Action)ClearCarryAnimation : null;
                if (!visual.Model.RestoreOwnedBoneSequence(save.carryAnimation, done)) carrySequence = null;
            }
            else if (!save.hasCarryAnimationState && held != null)
            {
                switch (held.state.mode)
                {
                    case Mode.Pickup: PlayCarryAnimation("Pickup", false, 1f, 0f); break;
                    case Mode.Carry: PlayCarryAnimation("throwhold", true, 1f, 0f); break;
                    case Mode.Throw: PlayCarryAnimation("throw", false, 1.5f, 0f, ClearCarryAnimation); break;
                }
            }
        }
    }
}
