using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Geometry;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class AragogEncounter : MonoBehaviour, IMapCheckpoint
    {
        private const float Unit = .0254f;
        private enum Phase { Intro, Anchors, Falling, Hunt, Spit, Charge, Bite, Rear, Recover, Dying, Defeated }
        [Serializable] private sealed class Battle
        {
            public Phase phase;
            public int severed, vanishedWebs, health = 100;
            public float timer;
            public bool ranged, safeMoved, bigBite, onCenter, touchingBoss;
            public int shotPattern, deathStep;
            public Vector3 safePoint, bossPoint;
            public List<Shot> shots = new List<Shot>();
            public List<AragogAttendants.Spider> attendants;
            public List<AragogSmallSpiders.Small> small;
            public int extraSmall;
        }
        private sealed class Strand
        {
            public int bit;
            public Transform model;
            public Vector3 position;
        }
        private readonly Dictionary<string,Strand> webs = new Dictionary<string,Strand>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Strand> anchors = new List<Strand>();
        private Battle battle = new Battle();
        private Transform boss, harry, support;
        private Vector3 supportPoint;
        private float centerWebRadius;
        private readonly BossHealthDisplay display=new BossHealthDisplay();
        private string gameData, encounterTag;
        private SpellInteraction playerSpells;
        private CharacterModel skin;
        private CharacterController controller;
        private ActorProperties data;
        private Vector3 home;
        private Func<string,bool> dispatch;
        private CutsceneDirector director;
        private MapParticleEffects particles;
        private MapSavePoints health;
        private MapSoundEffects sounds;
        private AudioSource voice;
        private string anchorHitFx, anchorReactFx, webHitFx, webReactFx;
        private float rearStart, rearEnd, spellDamage, webLifetime, webDamageInterval;
        private int webDamage, spread, maxWebs;
        private float groundSpeed, lineStart, lineEnd;
        private int allAnchors;
        private AragogAttendants attendants;
        private AragogSmallSpiders small;

        internal static AragogEncounter Install(UnrealPackage map, Transform root, SpellInteraction spells,
            MapLightSettings settings, string group, Func<string,bool> dispatch)
        {
            var actors = LevelActors.InLevel(map);
            AragogEncounter fight = null;
            foreach (var actor in actors)
            {
                if (map.ClassName(actor) != "Aragog") continue;
                var data = settings.Read(actor);
                if (string.IsNullOrEmpty(data.BossDefeatedEvent) || !data.PresentIn(group)) continue;
                fight = root.gameObject.AddComponent<AragogEncounter>();
                fight.data = data; fight.gameData=Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName; fight.playerSpells=spells;
                fight.dispatch = dispatch;
                fight.boss = root.Find(actor.Name);
                if (!fight.boss) { var go = new GameObject(actor.Name); fight.boss = go.transform; fight.boss.SetParent(root,false); fight.boss.position = data.Position; }
                fight.skin = fight.boss.GetComponentInChildren<CharacterModel>(true);
                fight.controller = root.GetComponentInChildren<CharacterController>(true);
                fight.harry = fight.controller.transform;
                fight.voice = fight.boss.gameObject.AddComponent<AudioSource>();
                fight.voice.playOnAwake = false;
                fight.voice.spatialBlend = 1;
                fight.battle.bossPoint = fight.boss.position;
                data.CollideActors = data.ProjTarget = true;
                data.VulnerableToSpell = 22;
                spells.Register(actor,data,fight.Hit,() => fight.boss.position,() => fight.CanHit);
                break;
            }
            if (!fight) return null;
            var game = UnrealPackage.Open(Path.Combine(Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName,"System","hgame.u"));
            PackageExport Class(string name) => Array.Find(game.Exports,e => e.ClassIndex == 0 && e.Name == name);
            var defaults = Class("Aragog");
            float Number(string name) => TaggedDefaults.TryFloat(game,defaults,name,out var value) ? value : 0f;
            int Integer(string name) => TaggedDefaults.TryInt(game,defaults,name,out var value) ? value : 0;
            string Fx(string type,string name) => TaggedDefaults.TryObject(game,Class(type),name,out var reference) && reference != 0 ? game.ObjectName(reference) : null;
            fight.anchorHitFx = Fx("AragogWebAnchor","fxHitParticleEffectClass");
            fight.anchorReactFx = Fx("AragogWebAnchor","fxReactParticleEffectClass");
            fight.webHitFx = Fx("AragogWeb","fxHitParticleEffectClass");
            fight.webReactFx = Fx("AragogWeb","fxReactParticleEffectClass");
            fight.rearStart = Number("RearUpTimeStart"); fight.rearEnd = Number("RearUpTimeEnd");
            fight.spellDamage = Number("SpellDamage"); fight.webDamage = Integer("WebDamage");
            fight.webLifetime = fight.data.AragogWebLifetime>0?fight.data.AragogWebLifetime:Number("WebLifetime"); fight.webDamageInterval = Number("WebDamageTimer");
            fight.maxWebs = Mathf.Max(1,Integer("maxWebs"));
            fight.spread = Integer("SpellSpraySpreadAmount");
            fight.lineStart = Number("TimeBetweenSPELL_LINEShotsStart"); fight.lineEnd = Number("TimeBetweenSPELL_LINEShotsEnd");
            for (var cls=defaults; cls!=null; cls=cls.SuperIndex>0?game.Exports[cls.SuperIndex-1]:null)
                if (TaggedDefaults.TryFloat(game,cls,"GroundSpeed",out float speed)) { fight.groundSpeed=speed*Unit; break; }
            fight.spitFx = Fx("AragogSpellAttack","fxFlyParticleEffectClass");
            fight.webFx = Fx("AragogStickyWeb","fxReactClass");
            fight.models=UnrealPackage.Open(Path.Combine(Path.GetDirectoryName(game.Path),"HPModels.u"));
            new ClassModelCatalog(game,fight.models).TryFind("AragogStickyWeb",out fight.webMesh);
            fight.webTarget=new ActorProperties { CollideActors=true, ProjTarget=true, VulnerableToSpell=19,
                CollisionRadius=25*Unit, CollisionHeight=10*Unit };
            foreach (var actor in actors)
            {
                string type = map.ClassName(actor);
                if (type=="BossEncounterTrigger") { fight.encounterTag=settings.Read(actor).Tag; continue; }
                if (type != "AragogWebAnchor" && type != "AragogWeb" && type != "AragogHome" && type != "AragogHarrySafeZone") continue;
                var p = settings.Read(actor); if (!p.PresentIn(group)) continue;
                if (type == "AragogHome") { fight.home = p.Position; continue; }
                if (type == "AragogHarrySafeZone") { fight.battle.safePoint = p.Position; continue; }
                var strand = new Strand { model = root.Find(actor.Name), position = p.Position };
                if (type == "AragogWeb") { strand.bit = 1 << fight.webs.Count; fight.webs[p.Tag] = strand; continue; }
                strand.bit = 1 << p.AnchorIndex;
                fight.allAnchors |= strand.bit;
                fight.anchors.Add(strand);
                p.CollideActors = p.ProjTarget = true;
                p.VulnerableToSpell = 19;
                spells.Register(actor,p,t => fight.Cut(strand),null,() => fight.battle.phase == Phase.Anchors && (fight.battle.severed & strand.bit) == 0);
            }
            var centerClass=Class("AragogCenterWeb");
            if(TaggedDefaults.TryFloat(game,centerClass,"CollisionRadius",out float radius)) fight.centerWebRadius=radius*Unit;
            foreach (var actor in actors)
            {
                if(map.ClassName(actor)!="ElevatorMover") continue;
                var platform=root.Find(actor.Name);
                var surface=platform?platform.GetComponentInChildren<MeshCollider>():null;
                if(!surface || !surface.Raycast(new Ray(fight.boss.position,Vector3.down),out _,fight.data.CollisionHeight+Unit)) continue;
                fight.support=platform; fight.supportPoint=platform.InverseTransformPoint(fight.boss.position); break;
            }
            fight.small=new AragogSmallSpiders(map,game,root,fight.controller);
            fight.attendants = new AragogAttendants(map,game,root,fight.harry,spells,dispatch,Integer("maxAttendentsInLevel"),fight.home);
            Debug.Log("Aragog encounter loaded: "+fight.anchors.Count+" anchors, home "+fight.home);
            return fight;
        }

        private void Start()
        {
            director = GetComponent<CutsceneDirector>();
            if (director) director.ActorCaptureChanged += CutCapture;
            particles = GetComponent<MapParticleEffects>(); sounds = GetComponent<MapSoundEffects>(); health = GetComponent<MapSavePoints>();
        }
        private void OnGUI() { if(CanHit) display.Draw(gameData,"HP2EnemyHealthAragog",battle.health/100f); }
        private void OnDestroy() { display.Dispose(); if (director) director.ActorCaptureChanged -= CutCapture; }
        private bool CanHit => battle.phase >= Phase.Hunt && battle.phase <= Phase.Recover;
        private void CutCapture(string name,bool hold)
        {
            if (hold || !string.Equals(data.CutName,name,StringComparison.OrdinalIgnoreCase)) return;
            if (battle.phase == Phase.Intro) Set(Phase.Anchors,0,"Idle",true);
            else if (battle.phase == Phase.Falling)
            {
                Debug.Log("Aragog hunting at "+home+"; spell cylinder "+data.CollisionRadius+" x "+data.CollisionHeight); boss.position = home; Set(Phase.Hunt,data.AragogAttackInterval,"Idle",true);
                GetComponentInChildren<PreviewMovement>(true).AragogRunMultiplier = 1.25f;
            }
        }
        internal bool Receive(string tag)
        {
            if (tag == null) return false;
            if (string.Equals(tag,encounterTag,StringComparison.OrdinalIgnoreCase)) { playerSpells.ExtendedSight=true; return true; }
            if (webs.TryGetValue(tag,out var web)) { battle.vanishedWebs |= web.bit; Break(web,webHitFx,webReactFx); return true; }
            if (battle.phase != Phase.Falling || !string.Equals(tag,data.Tag,StringComparison.OrdinalIgnoreCase)) return false;
            Vector3 point = home+(harry.position-home).normalized*(650*Unit); point.y=harry.position.y;
            attendants.HideArenaSpiders(); small.Clear(); battle.safeMoved=true; battle.safePoint=point; director?.SetMarkPosition("AragogHarrySafeZone",point); return true;
        }
        private void Break(Strand strand,string hit,string react)
        {
            if (!string.IsNullOrEmpty(hit)) particles?.SpawnAt(hit,strand.position);
            if (!string.IsNullOrEmpty(react)) particles?.SpawnAt(react,strand.position);
            if (strand.model) strand.model.gameObject.SetActive(false);
        }
        private bool Cut(Strand strand)
        {
            if ((battle.severed & strand.bit) != 0 || battle.phase != Phase.Anchors) return false;
            battle.severed |= strand.bit;
            int cut=0; foreach(var anchor in anchors) if((battle.severed & anchor.bit)!=0) cut++;
            attendants.Spawn(strand.position,cut-1);
            Break(strand,anchorHitFx,anchorReactFx);
            sounds?.PlayAt(voice,"ss_ara_incendiohit_0005");
            Debug.Log("Aragog Diffindo anchor "+strand.bit+"; severed="+battle.severed);
            if (battle.severed == allAnchors) { battle.phase=Phase.Falling; battle.timer=.1f; }
            else
            {
                dispatch("WebAnchorHit");
                if(data.AragogAnchorRatio>0 && (anchors.Count-cut)%data.AragogAnchorRatio==0)
                { battle.extraSmall+=data.AragogSpiderIncrement; small.Increase(data.AragogSpiderIncrement); }
            }
            return true;
        }
        private void Set(Phase phase,float timer,string sequence,bool loop=false)
        {
            battle.phase=phase; battle.timer=timer;
            if (skin) skin.PlaySequence(sequence,loop,1f,.2f);
        }
        private bool Hit(double time)
        {
            if (!CanHit) return false;
            bool rear=battle.phase==Phase.Rear;
            battle.health = Mathf.Max(0,battle.health-(rear ? (int)data.AragogWeakDamage : 1));
            Debug.Log("Aragog Rictusempra: health "+battle.health+", rearing="+rear);
            if (battle.health==0) { Set(Phase.Dying,1f,"slump"); battle.deathStep=0; sounds?.PlayAt(voice,"SS_ARA_Hurtscream_0002"); }
            else if (rear) Set(Phase.Recover,2.5f,"KnockBack");
            return true;
        }

        private void Update()
        {
            if(battle.phase==Phase.Anchors) { attendants.Advance(health); small.Advance(); }
            AdvanceShots();
            battle.timer-=Time.deltaTime;
            if (battle.phase==Phase.Falling)
            {
                if(support) boss.position=support.TransformPoint(supportPoint);
                if (battle.timer<=0 && battle.timer>-100) { battle.timer=-1000; dispatch("AragogIsFalling"); }
                return;
            }
            if (battle.phase==Phase.Dying)
            {
                if (battle.timer>0) return;
                if (++battle.deathStep==1) Set(Phase.Dying,.5f,"RearsUpLoop",true);
                else if (battle.deathStep==2) { Set(Phase.Dying,43f/30f/.6f+2.5f,"slump"); sounds?.PlayAt(voice,"ss_ARG_BigDeathScream_05b"); }
                else { battle.phase=Phase.Defeated; playerSpells.ExtendedSight=false; GetComponentInChildren<PreviewMovement>(true).AragogRunMultiplier=1f; Debug.Log("Aragog defeated: "+data.BossDefeatedEvent); dispatch(data.BossDefeatedEvent); }
                return;
            }
            if (!CanHit) return;
            var delta=Vector3.ProjectOnPlane(harry.position-boss.position,Vector3.up);
            bool center=Vector3.ProjectOnPlane(harry.position-home,Vector3.up).magnitude<centerWebRadius+controller.radius;
            if(center && !battle.onCenter && (battle.phase==Phase.Hunt || battle.phase==Phase.Recover)) Set(Phase.Charge,0,"run",true);
            battle.onCenter=center;
            bool touching=delta.magnitude<data.CollisionRadius+controller.radius;
            if(touching&&!battle.touchingBoss)
            {
                battle.bigBite=true;
                boss.position+=delta.normalized*100*Unit;
                Set(Phase.Charge,0,"KnockBack");
            }
            battle.touchingBoss=touching;
            if (delta.sqrMagnitude>.01f) boss.rotation=Quaternion.RotateTowards(boss.rotation,Quaternion.LookRotation(delta),130f*Time.deltaTime);
            if (battle.phase==Phase.Charge)
            {
                boss.position += delta.normalized * groundSpeed * Time.deltaTime;
                if (delta.magnitude < 390*Unit + controller.radius)
                {
                    Set(Phase.Bite,15f/30f,"Bite"); sounds?.PlayAt(voice,"Arragog_attack01");
                }
                else if (Vector3.Distance(boss.position,home)>500*Unit) Set(Phase.Recover,0,"run",true);
                return;
            }
            if (battle.phase==Phase.Recover) boss.position=Vector3.MoveTowards(boss.position,home,groundSpeed*Time.deltaTime);
            if (battle.timer>0) return;
            switch(battle.phase)
            {
                case Phase.Hunt:
                    battle.ranged=!battle.ranged;
                    battle.shotPattern=UnityEngine.Random.Range(0,3);
                    Set(battle.ranged?Phase.Spit:Phase.Charge,battle.ranged?1.4f:0,battle.ranged?"PreAttack"+(1+battle.shotPattern):"run"); break;
                case Phase.Spit: Shoot(delta); Rear(); break;
                case Phase.Bite:
                    var mouth = boss.position+boss.forward*(390*Unit);
                    if(Vector3.ProjectOnPlane(harry.position-mouth,Vector3.up).magnitude<40*Unit && health)
                        health.Hurt((int)(battle.bigBite?data.AragogBigBiteDamage:data.AragogBiteDamage));
                    battle.bigBite=false;
                    Rear(); break;
                case Phase.Rear: Set(Phase.Recover,2f,"React"); break;
                case Phase.Recover:
                    if (Vector3.Distance(boss.position,home)>.1f) return;
                    Set(Phase.Hunt,data.AragogAttackInterval,"Idle",true); break;
            }
        }
        private void Rear() => Set(Phase.Rear,Mathf.Lerp(rearStart,rearEnd,1-battle.health/100f)*(battle.ranged?1f:.75f),"RearsUpLoop",true);
        [Serializable] private sealed class Shot
        {
            public Vector3 from,to,position;
            [NonSerialized] public Transform effect, web;
            [NonSerialized] public Action unregister;
            public string visual;
            public float life;
            public float elapsed,damageAt;
            public bool landed;
        }
        private string spitFx,webFx;
        private UnrealPackage models;
        private PackageExport webMesh;
        private ActorProperties webTarget;
        private List<Shot> shots => battle.shots;
        private void Shoot(Vector3 delta)
        {
            var from=boss.position+boss.forward*(155*Unit)+Vector3.up*(160*Unit);
            int volleys=battle.health<50?2:1;
            float unitAngle=360f/65536f;
            if (battle.shotPattern==2)
            {
                float spacing=Mathf.Lerp(lineStart,lineEnd,1-battle.health/100f);
                for(int i=0;i<4;i++)
                    for(int j=0;j<volleys;j++)
                    {
                        Vector3 target=harry.position+UnityEngine.Random.insideUnitSphere*(10*Unit);
                        if(i==3) target=boss.position+Quaternion.Euler(0,spread*.95f*unitAngle,0)*delta;
                        target.y=harry.position.y-controller.height*.5f;
                        shots.Add(new Shot{from=from,to=target,position=from,elapsed=-(i*spacing+j*.15f)});
                    }
            }
            else
            {
                int shift=battle.shotPattern==1?(UnityEngine.Random.value<.5f?-1:1):0;
                for(int w=0;w<volleys;w++)
                    for(int i=0;i<5;i++)
                    {
                        float angle=(i-2+shift*.5f)*spread*unitAngle;
                        var target=boss.position+Quaternion.Euler(0,angle,0)*delta;
                        target.y=harry.position.y-controller.height*.5f;
                        shots.Add(new Shot{from=from,to=target,position=from,elapsed=-w*1.4f});
                    }
            }
            sounds?.PlayAt(voice,"Basilisk_spit_acid2");
        }
        private void AdvanceShots()
        {
            for(int i=shots.Count-1;i>=0;i--)
            {
                var s=shots[i]; s.elapsed+=Time.deltaTime;
                if(s.elapsed<0) continue;
                if(!s.landed)
                {
                    if(!s.effect && !string.IsNullOrEmpty(spitFx)) s.effect=particles?.CreateEmitter(spitFx,transform,s.from,false);
                    float t=Mathf.Clamp01(s.elapsed/.75f);
                    s.position=Vector3.Lerp(s.from,s.to,t)+Vector3.up*(4f*t*(1-t));
                    if(s.effect) s.effect.position=s.position;
                    if(t<1) continue;
                    if(s.effect) Destroy(s.effect.gameObject);
                    s.effect=string.IsNullOrEmpty(webFx)?null:particles?.CreateEmitter(webFx,transform,s.to,false);
                    s.landed=true; s.elapsed=0; s.life=webLifetime*UnityEngine.Random.Range(.8f,1.2f);
                    ShowWeb(s);
                    int webs=0;
                    for(int j=shots.Count-1;j>=0;j--) if(shots[j].landed && ++webs>maxWebs && shots[j]!=s) shots[j].elapsed=shots[j].life;
                    if(health && Vector3.Distance(s.to,harry.position-Vector3.up*controller.height*.5f)<1.1f) health.Hurt((int)spellDamage);
                }
                if(s.landed && !s.effect && !string.IsNullOrEmpty(webFx)) s.effect=particles?.CreateEmitter(webFx,transform,s.to,false);
                if(s.elapsed>=s.damageAt && Vector3.Distance(s.to,harry.position-Vector3.up*controller.height*.5f)<1.1f)
                { s.damageAt=s.elapsed+Mathf.Max(.2f,webDamageInterval); health?.Hurt(webDamage); }
                if(s.elapsed>=s.life) { RemoveShot(s); shots.RemoveAt(i); }
            }
        }
        private void ShowWeb(Shot shot)
        {
            if (webMesh==null || shot.web) return;
            var web=new GameObject("AragogStickyWeb").transform; web.SetParent(transform,false); web.position=shot.to;
            var model=CharacterModel.Create(models,webMesh,web);
            if (string.IsNullOrEmpty(shot.visual)) model.PlaySequence("Idle",true);
            else model.RestoreCheckpoint(shot.visual);
            shot.web=web;
            shot.unregister=playerSpells.RegisterSpawned(web.name,webTarget,t=>{shot.elapsed=shot.life; return true;},
                ()=>shot.to,()=>shot.web && shot.elapsed>=.25f && shot.elapsed<shot.life);
        }
        private void RemoveShot(Shot shot)
        {
            shot.unregister?.Invoke();
            if(shot.effect) Destroy(shot.effect.gameObject);
            if(shot.web) Destroy(shot.web.gameObject);
        }
        public string CaptureCheckpoint()
        {
            battle.bossPoint=boss.position;
            battle.attendants=attendants.Capture();
            battle.small=small.Capture();
            foreach (var shot in shots)
                if (shot.web) shot.visual=shot.web.GetComponentInChildren<CharacterModel>(true)?.CaptureVisualState();
            return JsonUtility.ToJson(battle);
        }
        public void RestoreCheckpoint(string json)
        {
            foreach(var s in shots) RemoveShot(s);
            battle=JsonUtility.FromJson<Battle>(json);
            attendants.Restore(battle.attendants);
            StartCoroutine(ResumeAttendantAnimations());
            small.Restore(battle.small,battle.extraSmall);
            if(battle.safeMoved) attendants.HideArenaSpiders();
            foreach(var s in shots) if(s.landed) ShowWeb(s);
            playerSpells.ExtendedSight=CanHit;
            GetComponentInChildren<PreviewMovement>(true).AragogRunMultiplier=CanHit?1.25f:1f;
            boss.position=battle.bossPoint;
            if(battle.safeMoved) GetComponent<CutsceneDirector>()?.SetMarkPosition("AragogHarrySafeZone",battle.safePoint);
            foreach(var a in anchors) if(a.model) a.model.gameObject.SetActive((battle.severed&a.bit)==0);
            foreach(var web in webs.Values) if(web.model) web.model.gameObject.SetActive((battle.vanishedWebs&web.bit)==0);
        }

        private System.Collections.IEnumerator ResumeAttendantAnimations()
        {
            // Placed models restore their checkpoint after the encounter component.
            yield return null;
            attendants.ResumeVisualTransitions();
        }
    }
}

