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
    internal sealed class BasiliskEncounter : MonoBehaviour, ISwordTarget, IMapCheckpoint
    {
        private const float Unit = .0254f;
        private enum Move { Idle, Birth, Watch, Warn, Lunge, Spit, Hearing, Rattle, Emerge, Sniff, Dodge, Retreat, Hit, Finished }
        [Serializable] private sealed class Battle
        {
            public Move move;
            public int health = 100, hole = -1, gratesOpened, dodges;
            public bool blind, deathBlow, struckDuringWarning;
            public float time, duration, biteCooldown, spitTime;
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
        private UnrealPackage models;
        private PackageExport poolMesh;
        private void Start()
        {
            particles=GetComponent<MapParticleEffects>(); sounds=GetComponent<MapSoundEffects>();
            mouth=(head?head:boss).gameObject.AddComponent<AudioSource>(); mouth.playOnAwake=false; mouth.spatialBlend=1;
            models=UnrealPackage.Open(Path.Combine(gameData,"System","HPModels.u"));
            var game=UnrealPackage.Open(Path.Combine(gameData,"System","hgame.u"));
            new ClassModelCatalog(game,models).TryFind("AcidSpitPool",out poolMesh);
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
                fight.gameData=Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
                fight.difficulty=SpellLesson.ReadDifficulty(Path.Combine(fight.gameData,"System","DefUser.ini"));
                fight.harry=root.GetComponentInChildren<CharacterController>(true).transform;
                fight.height=35f*Unit*fight.actorData.DrawScale;
                fight.radius=fight.height*.5f;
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
        internal bool Receive(string tag)
        {
            bool encounter=encounterTags.Contains(tag);
            if((!encounter && !string.Equals(tag,actorData.Tag,StringComparison.OrdinalIgnoreCase)) || state.move==Move.Finished) return false;
            if(encounter && Active) return true;
            if(Active) { state.blind=true; state.move=Move.Idle; return true; }
            state.health=100;
            if(state.blind) Hide(); else Animate(Move.Birth,"birth");
            Debug.Log("Basilisk encounter started, phase "+(state.blind?2:1));
            return true;
        }
        private void Animate(Move move,string sequence,float rate=1)
        {
            state.move=move; state.time=0;
            state.duration=Mathf.Max(.1f,model.SequenceDuration(sequence)/rate);
            model.PlaySequence(sequence, playbackRate: rate, holdAtEnd: true);
        }
        internal bool CutsceneHide(string name)
        {
            if(!name.Equals("Basilisk",StringComparison.OrdinalIgnoreCase)) return false;
            model.ApplyPlacedAnimation("birth", false, 0f, 0f);
            boss.position-=Vector3.up*(1000*Unit);
            model.Renderer.enabled=false;
            return true;
        }
        private void Hide()
        {
            state.move=Move.Hearing; state.time=0; state.duration=2;
            sounds?.PlayAt(mouth,"BasilAttackWarning00");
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
            if(grates[next] && (state.gratesOpened & (1<<next))==0)
            {
                grates[next].GetComponentInChildren<CharacterModel>(true)?.PlaySequence("rattle");
                sounds?.PlayAt(mouth,"floor_grate_warning_rattle",1,.9f);
                state.move=Move.Rattle; state.time=0; state.duration=1;
            }
            else Emerge();
        }
        private void Emerge()
        {
            if(grates[state.hole] && (state.gratesOpened & (1<<state.hole))==0)
            {
                state.gratesOpened |= 1<<state.hole;
                var grate=grates[state.hole]; grate.Rotate(0,grateYaw[state.hole],0,Space.World);
                foreach(var barrier in grate.GetComponentsInChildren<Collider>(true)) barrier.enabled=false;
                grate.GetComponentInChildren<CharacterModel>(true)?.PlaySequence("PopOut", holdAtEnd: true);
                sounds?.PlayAt(mouth,"floor_grate_explode_open");
            }
            model.Renderer.enabled=true; Animate(Move.Emerge,"OutHole",.8f);
            sounds?.PlayAt(mouth,"BAS_OutHole");
        }
        private Vector3 ToHarry() { var d=harry.position-boss.position; d.y=0; return d; }
        private void FaceHarry()
        {
            var dir=ToHarry();
            if(dir.sqrMagnitude>.001f) boss.rotation=Quaternion.LookRotation(dir);
        }
        private void Update()
        {
            if(!Active) return;
            float dt=Time.deltaTime; state.time+=dt; state.biteCooldown-=dt;
            if(!playerHealth) playerHealth=GetComponent<MapSavePoints>();
            if(Exposed && head && state.biteCooldown<=0)
            {
                var p=harry.position-head.position;
                if(Mathf.Abs(p.y)<height+1 && new Vector2(p.x,p.z).magnitude<radius+.35f)
                { state.biteCooldown=1f/3; playerHealth?.Hurt(80); }
            }
            if(state.move==Move.Watch || state.move==Move.Warn) FaceHarry();
            if(state.move==Move.Spit && state.time>state.duration*(state.blind?18f/61:10f/46) && state.time<state.duration*(state.blind?53f/61:38f/46) && state.time>=state.spitTime)
            { state.spitTime=state.time+.05f; LaunchSpit(); }
            if(state.time<state.duration) return;
            float range=ToHarry().magnitude/Unit;
            switch(state.move)
            {
                case Move.Hearing: ChooseHole(); break;
                case Move.Rattle: Emerge(); break;
                case Move.Emerge: Animate(Move.Sniff,"sniff"); break;
                case Move.Sniff:
                case Move.Watch:
                    FaceHarry();
                    if(state.blind && range>350) Animate(Move.Retreat,"GoBack");
                    else if(range<(state.blind?350:532)) { state.struckDuringWarning=false; Animate(Move.Warn,state.blind?"Hiss":"Taunt"); }
                    else { Animate(Move.Spit,"spit",.75f);state.spitTime=0; }
                    break;
                case Move.Warn:
                    if(state.blind && (difficulty==0 || range>=340)) { Animate(Move.Spit,"Spray",.75f); state.spitTime=0; break; }
                    if(state.struckDuringWarning) boss.Rotate(0,UnityEngine.Random.value<.5f?-23:23,0,Space.World);
                    int index=Mathf.Clamp(Mathf.RoundToInt((range-(state.blind?128:192))/64)+1,1,state.blind?4:6);
                    Animate(Move.Lunge,(state.blind?"snap":"lunge_")+index,.7f);
                    break;
                case Move.Dodge:
                    if(++state.dodges>=UnityEngine.Random.Range(1,3)) Animate(Move.Retreat,"GoBack");
                    else Animate(Move.Sniff,"sniff");
                    break;
                case Move.Retreat: Hide(); break;
                default:
                    if(state.blind) Animate(Move.Retreat,"GoBack");
                    else { Animate(Move.Watch,"Idle",.6f); state.duration=1+.75f*state.health/100f; }
                    break;
            }
        }
        private void LaunchSpit()
        {
            if(!head) return;
            var origin=head.position;
            float flight=difficulty==2?.18f:difficulty==1?.5f:1.3f;
            var gravity=Vector3.down*(200*Unit);
            var velocity=(harry.position-origin)/flight-gravity*(flight*.5f)+Vector3.up*(40*Unit*Mathf.Cos(8*Time.time));
            sounds?.PlayAt(mouth,"Basilisk_spit_acid",.7f);
            StartCoroutine(Spit(origin,velocity,gravity));
        }
        private System.Collections.IEnumerator Spit(Vector3 from,Vector3 velocity,Vector3 gravity)
        {
            var emitter=particles?.CreateEmitter("SnakeVenomFX",transform,transform.InverseTransformPoint(from),false);
            float elapsed=0;
            while(Active && elapsed<5)
            {
                float dt=Time.deltaTime;
                var delta=velocity*dt+gravity*(.5f*dt*dt);
                velocity+=gravity*dt; elapsed+=dt;
                var ray=new Ray(from,delta.normalized);
                if(ActorCollision.IntersectsCylinder(ray,harry.position,.6f,1.05f,delta.magnitude,out _))
                { playerHealth?.Hurt(25); sounds?.PlayAt(mouth,"ss_COS_venom_hit_Harry"); break; }
                if(Physics.Raycast(ray,out var hit,delta.magnitude,~0,QueryTriggerInteraction.Ignore))
                {
                    if(hit.normal.y>.55f) { StartCoroutine(Pool(hit.point)); break; }
                    velocity=Vector3.Reflect(velocity,hit.normal)*.25f; from=hit.point+hit.normal*.04f;
                }
                else from+=delta;
                if(emitter) emitter.position=from;
                yield return null;
            }
            if(emitter) Destroy(emitter.gameObject);
        }
        private System.Collections.IEnumerator Pool(Vector3 point)
        {
            var root=new GameObject("AcidSpitPool").transform;
            root.SetParent(transform,false); root.position=point;
            if(poolMesh!=null) CharacterModel.Create(models,poolMesh,root).PlaySequence("idle1",true);
            float elapsed=0,nextDamage=.5f,shrink=17f*(state.blind?1:.2f)*UnityEngine.Random.Range(.8f,1.2f);
            while(Active && elapsed<.3f+shrink)
            {
                elapsed+=Time.deltaTime;
                float scale=elapsed<.3f?elapsed/.3f:Mathf.Clamp01(1-(elapsed-.3f)/shrink);
                root.localScale=Vector3.one*scale;
                if(elapsed>=nextDamage)
                {
                    nextDamage+=.5f; var offset=harry.position-point;
                    if(Mathf.Abs(offset.y)<1.18f && new Vector2(offset.x,offset.z).magnitude<.38f+44*Unit*scale) playerHealth?.Hurt(2);
                }
                yield return null;
            }
            Destroy(root.gameObject);
        }
        public bool TrySwordHit(Ray ray,float maxDistance,float padding,int damage,out float distance)
        {
            distance=maxDistance;
            if(!Exposed || !head || !breast) return false;
            if(state.blind && (state.move==Move.Sniff || (state.move==Move.Emerge && state.time>=state.duration*5/85)) && ToHarry().magnitude>200*Unit)
            {
                var toShot=ray.origin-head.position;
                if(toShot.magnitude<350*Unit && Vector3.Dot(toShot,ray.direction)<0 &&
                    Vector3.Cross(ray.direction,toShot).magnitude<80*Unit)
                    Animate(Move.Dodge,Vector3.Cross(ray.direction,toShot).y>0?"LeanLeft":"LeanRight");
            }
            float nearest=maxDistance;
            bool found=false, chest=false;
            void Test(Vector3 center,bool isBreast)
            {
                if(!ActorCollision.IntersectsCylinder(ray,center,radius+padding,height+padding,nearest,out float hit)) return;
                found=true; nearest=hit; chest=isBreast;
            }
            Test(breast.position,true); Test(head.position,false);
            Test(head.position+head.forward*(60*Unit),false);
            if(!found) return false;
            distance=nearest;
            if(chest) damage=(int)(damage*.33f);
            if(state.blind) damage=(int)(damage*.5f);
            damage=(int)(damage*(difficulty==2?.5f:difficulty==1?.75f:1));
            state.health=Mathf.Max(0,state.health-damage);
            if(state.move==Move.Warn && damage>=3) state.struckDuringWarning=true;
            Debug.Log("Basilisk sword impact, phase "+(state.blind?2:1)+", hole "+state.hole+", damage "+damage+", health "+state.health);
            if(state.health==0)
            {
                if(state.blind && state.hole!=1) { state.health=1; state.deathBlow=true; Animate(Move.Retreat,"GoBack"); }
                else
                {
                    string cue=state.blind?actorData.BossSecondDefeatedEvent:actorData.BossDefeatedEvent;
                    state.move=state.blind?Move.Finished:Move.Idle; state.blind=true; dispatch(cue);
                }
            }
            else if(damage>=3 && (state.move==Move.Watch || state.move==Move.Spit || state.move==Move.Sniff))
                Animate(Move.Hit,state.blind?"React":"InPain");
            return true;
        }
        private void OnGUI() { if(Active) display.Draw(gameData,"HP2EnemyHealthBasilisk",state.health/100f); }
        private void OnDestroy() { display.Dispose(); }
        public string CaptureCheckpoint() => JsonUtility.ToJson(state);
        public void RestoreCheckpoint(string json)
        {
            if(string.IsNullOrEmpty(json)) return;
            state=JsonUtility.FromJson<Battle>(json);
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
