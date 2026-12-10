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
        private enum Mode { Waiting, Patrol, Chase, Bite, Retreat, Stunned, Pickup, Carry, Throw, Flight, Gone }
        [Serializable] private sealed class ImpState
        {
            public string name;
            public string patrolPoint;
            public Mode mode;
            public Vector3 position, velocity, home;
            public float time, stun;
            public int hits;
            public bool struggle, running;
            public bool homeSet;
            public float breath;
        }
        [Serializable] private sealed class Save
        {
            public List<ImpState> imps = new List<ImpState>();
            public bool hasCarryAnimationState;
            public CutsceneBoneAnimation.SavedChannel carryAnimation;
        }
        private sealed class Imp
        {
            public ImpState state;
            public ActorProperties data;
            public Transform actor;
            public CharacterModel model;
            public AudioSource voice;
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
            string config = Path.Combine(Path.GetDirectoryName(map.Path),"../System/DefUser.ini");
            int difficulty = SpellLesson.ReadDifficulty(config);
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
                    hitsNeeded = difficulty == 2 ? 5 : 1,
                    breathSeconds = difficulty == 0 ? 3 : difficulty == 2 ? 10 : 5,
                    stunSeconds = Mathf.Max(7,(data.ImpStunSeconds ?? 20) + (difficulty == 0 ? 2 : difficulty == 2 ? -12 : 0)),
                    warningSeconds = Mathf.Max(2,(data.ImpCarryWarning ?? 5) + (difficulty == 0 ? 2 : difficulty == 2 ? -5 : 0)),
                    state = new ImpState { name=actor.Name, position=data.Position, mode=data.ImpWait ? Mode.Waiting : Mode.Patrol,
                        patrolPoint=data.FirstPatrolPoint, time=data.ImpWait ? 0f : UnityEngine.Random.Range(.5f, 1.5f) }
                };
                group.imps.Add(imp);
                imp.model?.SetIdle(data.ImpWait ? "Idle" : "Walk");
                imp.voice = body.gameObject.AddComponent<AudioSource>(); imp.voice.playOnAwake=false; imp.voice.spatialBlend=1;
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
            if (restoredCheckpoint) return;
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
        private static bool CanHit(Imp imp) => imp.state.mode<=Mode.Retreat;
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
            sounds?.PlayAt(imp.voice,$"Critters_sfx.imp_ouch_0{UnityEngine.Random.Range(1, 6)}");
            Play(imp,"KnockBack");
            if (++imp.state.hits < imp.hitsNeeded) { imp.state.mode=Mode.Retreat; imp.state.time=1; return true; }
            imp.state.hits=0;
            imp.state.stun=imp.stunSeconds;
            imp.state.mode=Mode.Stunned;
            imp.state.time=imp.model ? imp.model.SequenceDuration("KnockBack") : 0;
            Debug.Log("Flipendo stunned "+imp.state.name);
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
                        var home=Vector3.ProjectOnPlane((state.homeSet ? state.home : imp.data.Position)-imp.actor.position,Vector3.up);
                        Walk(imp,home,dt);
                        if(home.magnitude<18*Unit || state.time < -3) { state.mode=Mode.Patrol; state.time=UnityEngine.Random.Range(.5f,1.5f); Play(imp,"Walk",true); }
                        break;
                    case Mode.Stunned:
                        if (state.time<=0) { Play(imp,"Stunned",true); state.time=float.MaxValue; }
                        if ((state.stun-=dt)<=0) { state.mode=Mode.Retreat; state.time=1.2f; Play(imp,"wakingup2run"); }
                        else if (held==null && !spells.CarryingGnome && player.isGrounded && toward.magnitude<=player.radius+imp.data.CollisionRadius && height<player.height*.5f+imp.data.CollisionHeight)
                        {
                            held=imp; state.mode=Mode.Pickup; state.time=.2f;
                            PlayCarryAnimation("Pickup", false, 1f, .15f);
                        }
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
                        imp.actor.position=hand?hand.position:player.transform.position+player.transform.forward*.4f;
                        if(state.mode==Mode.Throw) { if(state.time<=0) Toss(imp); break; }
                        if((state.stun-=dt)<=0)
                        {
                            held=null; ClearCarryAnimation(); visual?.SetWeaponVisible(true); health?.Hurt((int)(imp.data.ImpDamage ?? 2));
                            state.mode=Mode.Flight; state.velocity=Vector3.up*3.175f;
                        }
                        else if(!state.struggle && state.stun<=imp.warningSeconds)
                        { state.struggle=true; Play(imp,"struggle",true); sounds?.PlayAt(imp.voice,"Critters_sfx.imp_attack_01"); }
                        break;
                    case Mode.Flight: Fly(imp,dt); break;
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
            var gravity=Vector3.down*(950*Unit);
            imp.state.velocity=nearest<float.MaxValue ? (target-origin)*2-gravity*.25f :
                (cameraView.transform.forward+Vector3.up*.5f).normalized*400*Unit;
            imp.state.mode=Mode.Flight; held=null; visual?.SetWeaponVisible(true);
            imp.model?.PlaySequence("thrown", holdAtEnd: true);
            sounds?.PlayAt(imp.voice,"Critters_sfx.imp_scream");
            Debug.Log("Harry threw "+imp.state.name+" from "+origin+" toward "+(nearest<float.MaxValue?target.ToString():"free aim"));
        }
        private void Fly(Imp imp,float dt)
        {
            if (imp.model && imp.model.IsPlayingSequence("thrown") && imp.model.ActiveOneShot == null)
                Play(imp, "thrownLoop", true);
            var state=imp.state;
            var from=imp.actor.position;
            var gravity=Vector3.down*(950*Unit);
            var delta=state.velocity*dt+gravity*(.5f*dt*dt);
            state.velocity+=gravity*dt;
            float distance=delta.magnitude;
            if(distance<=0) return;
            var ray=new Ray(from,delta/distance);
            float stop=Physics.Raycast(ray,out var hit,distance,~0,QueryTriggerInteraction.Ignore)?hit.distance:distance;
            foreach(var hole in holes)
            {
                int steps=Mathf.Max(1,Mathf.CeilToInt(stop/(5*Unit)));
                for(int i=0;i<=steps;i++)
                {
                    var point=ray.GetPoint(stop*i/steps);
                    if(!TriggerVolume.Overlaps(hole,point,5*Unit,13*Unit)) continue;
                    state.mode=Mode.Gone; imp.actor.position=point; imp.actor.gameObject.SetActive(false);
                    GetComponent<MapParticleEffects>()?.SpawnAt("DustCloud01_tiny",point);
                    Debug.Log(imp.state.name+" touched Despawner; event "+hole.DespawnEvent);
                    dispatch(hole.DespawnEvent); return;
                }
            }
            if(stop<distance)
            {
                Debug.Log("Thrown "+state.name+" landed at "+hit.point+" on "+hit.collider.name);
                imp.actor.position=hit.point+hit.normal*imp.data.CollisionHeight;
                state.stun=imp.stunSeconds;state.mode=Mode.Stunned;state.time=0;
            }
            else imp.actor.position=ray.GetPoint(distance);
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
                if(row.mode==Mode.Carry || row.mode==Mode.Throw || row.mode==Mode.Pickup) held=imp;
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
