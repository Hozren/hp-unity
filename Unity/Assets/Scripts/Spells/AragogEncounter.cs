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
        private const float ArenaWebBreakTime = .2f;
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
            public List<StickyWeb> sticky = new List<StickyWeb>();
            public int spitStage, spitGroup, spitInGroup, spitWave, spitGroupSize;
            public Vector3 previousLineTarget;
            public bool webAffectsSpeed;
            public List<AragogAttendants.Spider> attendants;
            public List<AragogSmallSpiders.Small> small;
            public float[] anchorBreaks, arenaWebBreaks;
            public int extraSmall;
        }
        private sealed class Strand
        {
            public int bit, index;
            public Transform model;
            public Vector3 position;
            public float hideAt;
            public Transform hitEffect, reactEffect;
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
        private float webGrowTime, webShrinkTime;
        private string webShrinkSound;
        private int webDamage, spread, maxWebs;
        private float stompRateStart, stompRateEnd, spitRateStart, spitRateEnd;
        private float webScale, webSpeed;
        private MeshCollider arenaWorld;
        private CharacterModel harryModel;
        private AudioSource webFootVoice;
        private float previousFootPhase;
        private readonly List<(Transform Actor, ActorProperties Data)> spitContacts = new();
        private PreviewMovement movement;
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
                fight.particles = root.GetComponent<MapParticleEffects>();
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
            fight.stompRateStart = Number("StompAnimRateStart");
            fight.stompRateEnd = Number("StompAnimRateEnd");
            fight.spitRateStart = Number("SpitAnimRateStart");
            fight.spitRateEnd = Number("SpitAnimRateEnd");
            TaggedDefaults.TryFloat(game, Class("harry"), "fWebSpeed", out fight.webSpeed);
            fight.webSpeed *= Unit;
            var geometry = root.Find("Map geometry");
            if (geometry) fight.arenaWorld = geometry.GetComponent<MeshCollider>();
            var webDefaults = Class("AragogStickyWeb");
            TaggedDefaults.TryFloat(game, webDefaults, "fGrowTime", out fight.webGrowTime);
            TaggedDefaults.TryFloat(game, webDefaults, "fShrinkTime", out fight.webShrinkTime);
            TaggedDefaults.TryFloat(game, webDefaults, "grownDrawScale", out fight.webScale);
            if (TaggedDefaults.TryObject(game, webDefaults, "ShrinkSound", out var shrinkSound) && shrinkSound < 0)
            {
                var sound = game.Imports[-shrinkSound - 1];
                fight.webShrinkSound = game.ObjectName(sound.OuterIndex) + "." + sound.Name;
            }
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
                if (type == "AragogWeb")
                {
                    strand.index = fight.webs.Count;
                    strand.bit = 1 << strand.index;
                    fight.webs[p.Tag] = strand;
                    continue;
                }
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
            foreach (var actor in actors)
            {
                if (settings.IsSubclassOf(map, actor.ClassIndex, "SpiderMarker") ||
                    settings.IsSubclassOf(map, actor.ClassIndex, "largeSpider") ||
                    settings.IsSubclassOf(map, actor.ClassIndex, "spellWeb") ||
                    settings.IsSubclassOf(map, actor.ClassIndex, "Mover") ||
                    settings.IsSubclassOf(map, actor.ClassIndex, "BlockPlayer")) continue;
                var target = root.Find(actor.Name);
                if (!target || target == fight.harry || target == fight.boss ||
                    target.TryGetComponent<PlayerOnlyBlocker>(out _)) continue;
                var props = settings.Read(actor);
                if (props.CollideActors && props.CollisionRadius > 0f && props.CollisionHeight > 0f)
                    fight.spitContacts.Add((target, props));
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
            sounds = GetComponent<MapSoundEffects>(); health = GetComponent<MapSavePoints>();
            movement = controller.GetComponent<PreviewMovement>();
            var visual = controller.GetComponent<PlayableHarryVisual>();
            harryModel = visual ? visual.Model : null;
            RestoreStickyVisuals();
        }
        private void OnGUI() { if(CanHit) display.Draw(gameData,"HP2EnemyHealthAragog",battle.health/100f); }
        private void OnDestroy()
        {
            display.Dispose();
            if (director) director.ActorCaptureChanged -= CutCapture;
        }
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
            if (webs.TryGetValue(tag,out var web))
            {
                BeginStrandBreak(web, webHitFx, webReactFx, ArenaWebBreakTime);
                return true;
            }
            if (battle.phase != Phase.Falling || !string.Equals(tag,data.Tag,StringComparison.OrdinalIgnoreCase)) return false;
            Vector3 point = home+(harry.position-home).normalized*(650*Unit); point.y=harry.position.y;
            attendants.HideArenaSpiders(); small.Clear(); battle.safeMoved=true; battle.safePoint=point; director?.SetMarkPosition("AragogHarrySafeZone",point); return true;
        }
        private bool Cut(Strand strand)
        {
            if ((battle.severed & strand.bit) != 0 || battle.phase != Phase.Anchors) return false;
            battle.severed |= strand.bit;
            int cut=0; foreach(var anchor in anchors) if((battle.severed & anchor.bit)!=0) cut++;
            attendants.Spawn(strand.position,cut-1);
            sounds?.PlaySpatial(strand.position, "Adv9Aragog.ss_ara_incendiohit_0005", 150000f * Unit,
                UnityEngine.Random.Range(.7f, 1f), pitch: UnityEngine.Random.Range(.8f, 1f));
            BeginStrandBreak(strand, anchorHitFx, anchorReactFx, .1f);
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

        private void BeginStrandBreak(Strand strand, string hit, string react, float wait)
        {
            Vector3 local = transform.InverseTransformPoint(strand.position);
            if (!string.IsNullOrEmpty(hit)) strand.hitEffect = particles?.CreateEmitter(hit, transform, local, true);
            if (!string.IsNullOrEmpty(react)) strand.reactEffect = particles?.CreateEmitter(react, transform, local, true);
            strand.hideAt = Time.time + wait;
        }

        private void FinishStrandBreak(Strand strand, bool stopAttached)
        {
            if (strand.hitEffect) strand.hitEffect.GetComponent<OriginalParticleEmitter>().Shutdown();
            if (strand.reactEffect) strand.reactEffect.GetComponent<OriginalParticleEmitter>().Shutdown();
            strand.hideAt = 0f;
            if (!strand.model) return;
            if (stopAttached && particles)
                foreach (var emitter in particles.GetComponentsInChildren<OriginalParticleEmitter>(true))
                    if (emitter.Pawn == strand.model || (emitter.Pawn && emitter.Pawn.IsChildOf(strand.model)))
                        emitter.Shutdown();
            strand.model.gameObject.SetActive(false);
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
            foreach (var anchor in anchors)
                if (anchor.hideAt > 0f && Time.time >= anchor.hideAt)
                    FinishStrandBreak(anchor, stopAttached: true);
            foreach (var web in webs.Values)
                if (web.hideAt > 0f && Time.time >= web.hideAt)
                {
                    battle.vanishedWebs |= web.bit;
                    FinishStrandBreak(web, stopAttached: false);
                }
            if(battle.phase==Phase.Anchors) { attendants.Advance(health); small.Advance(); }
            var tickBattle = battle;
            if (director && director.PlayerCaptured) ClearAirborneShots();
            else AdvanceShots();
            if (battle != tickBattle) return;
            AdvanceStickyWebs();
            if (battle != tickBattle) return;
            TickWebFootstep();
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
            if (!CanHit || (director && director.PlayerCaptured)) return;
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
                    battle.shotPattern=EnemyVerification.Pattern ?? UnityEngine.Random.Range(0,3);
                    if (battle.ranged) BeginSpitWindup();
                    else Set(Phase.Charge,0,"run");
                    break;
                case Phase.Spit: AdvanceSpitSequence(); break;
                case Phase.Bite:
                    var mouth = boss.position+boss.forward*(390*Unit);
                    if(Vector3.ProjectOnPlane(harry.position-mouth,Vector3.up).magnitude<40*Unit && health)
                        health.Hurt((int)(battle.bigBite?data.AragogBigBiteDamage:data.AragogBiteDamage));
                    battle.bigBite=false;
                    Rear(); break;
                case Phase.Rear:
                    if (battle.ranged) Set(Phase.Hunt,data.AragogAttackInterval,"Idle",true);
                    else Set(Phase.Recover,2f,"React");
                    break;
                case Phase.Recover:
                    if (Vector3.Distance(boss.position,home)>.1f) return;
                    Set(Phase.Hunt,data.AragogAttackInterval,"Idle",true); break;
            }
        }
        private void Rear() => Set(Phase.Rear,Mathf.Lerp(rearStart,rearEnd,1-battle.health/100f)*(battle.ranged?1f:.75f),"RearsUpLoop",true);
        private const float ShotGravity = -512f * Unit;
        private const float ShotTime = .75f;
        private const float ShotLifetime = 8f;
        private const float RotatorDegrees = 360f / 65536f;
        private readonly RaycastHit[] spellWalls = new RaycastHit[16];

        [Serializable] private sealed class Shot
        {
            // The old checkpoint also used this type for webs. Those rows are migrated
            // into the fixed pool; old flying interpolations are seeded with a new arc.
            public Vector3 from, to, position, velocity;
            public float elapsed, life, growth, shrink, damageAt, traveled;
            public bool landed, hiding, ballistic;
            public string visual;
            [NonSerialized] public Transform effect;
        }

        private enum StickyPhase { Hidden, Growing, Grown, Shrinking }
        [Serializable] private sealed class StickyWeb
        {
            public Vector3 position;
            public StickyPhase phase;
            public float scale, time, growSeconds, shrinkSeconds, lifetime, damageTimer, fallSpeed;
            public bool timerSet, touching, falling;
            public string visual;
            [NonSerialized] public CharacterModel model;
            [NonSerialized] public Transform actor;
            [NonSerialized] public Action unregister;
        }

        private string spitFx;
        private UnrealPackage models;
        private PackageExport webMesh;
        private ActorProperties webTarget;
        private List<Shot> shots => battle.shots;
        private float HealthLost => 1f - battle.health / 100f;
        private float StompRate => Mathf.Lerp(stompRateStart, stompRateEnd, HealthLost);
        private float SpitRate => Mathf.Lerp(spitRateStart, spitRateEnd, HealthLost);

        private void BeginSpitWindup()
        {
            string clip = "PreAttack" + (battle.shotPattern + 1);
            battle.phase = Phase.Spit;
            battle.spitStage = 1;
            battle.spitWave = battle.spitGroup = battle.spitInGroup = 0;
            battle.timer = (battle.shotPattern == 0 ? 15f : battle.shotPattern == 1 ? 31f : 21f) / 30f / StompRate;
            if (skin) skin.PlaySequence(clip, playbackRate: StompRate, tween: .2f, holdAtEnd: true);
            PlayAttackCue(battle.shotPattern == 0 ? "Critters_sfx.Arragog_attack03" :
                battle.shotPattern == 1 ? "Critters_sfx.Arragog_attack04" : "Critters_sfx.Arragog_attack06",
                1f, StompRate * (battle.shotPattern == 0 ? 1f : battle.shotPattern == 1 ? 1.5f : .75f));
        }

        private void AdvanceSpitSequence()
        {
            switch (battle.spitStage)
            {
                case 1:
                    if (battle.shotPattern == 0)
                    {
                        Stomp();
                        PlayAttackCue("Critters_sfx.Arragog_attack03", 1f, StompRate);
                    }
                    else Whoomp(StompRate);
                    battle.spitStage++;
                    battle.timer = (battle.shotPattern == 0 ? 20f : 4f) / 30f / StompRate;
                    break;
                case 2:
                    Stomp();
                    if (battle.shotPattern == 1) PlayAttackCue("Critters_sfx.Arragog_attack04", 1f, StompRate);
                    battle.spitStage++;
                    battle.timer = battle.shotPattern == 2 ? 12f / 30f / StompRate : 0f;
                    break;
                case 3:
                    if (battle.shotPattern == 2) Stomp();
                    battle.spitStage++;
                    break;
                case 4:
                    if (!skin || skin.ActiveOneShot == null) BeginUpToSpit();
                    break;
                case 5:
                    Whoomp(SpitRate);
                    battle.spitStage++;
                    battle.timer = 4f / 30f / SpitRate;
                    break;
                case 6:
                    Stomp();
                    battle.spitStage++;
                    battle.timer = .3f / SpitRate;
                    break;
                case 7:
                    if (battle.shotPattern == 2) FireLineShot();
                    else
                    {
                        FireFan();
                        battle.spitStage++;
                        battle.timer = .5f;
                    }
                    break;
                case 8:
                    if (battle.health < 50 && battle.shotPattern != 2 && battle.spitWave++ == 0)
                    {
                        BeginUpToSpit();
                        break;
                    }
                    battle.spitStage = 9;
                    if (!skin || !skin.PlaySequence("RearsUp", tween: 1f, holdAtEnd: true)) BeginSpitRear();
                    else PlayAttackCue("Critters_sfx.Arragog_attack04", .4f, .5f);
                    break;
                case 9:
                    if (!skin || skin.ActiveOneShot == null) BeginSpitRear();
                    break;
                default:
                    // Old checkpoints stored a single fixed windup stage.
                    BeginSpitWindup();
                    break;
            }
        }

        private void BeginUpToSpit()
        {
            battle.spitStage = 5;
            battle.timer = 11f / 30f / SpitRate;
            if (skin) skin.PlaySequence("UpToSpit", playbackRate: SpitRate, tween: .2f, holdAtEnd: true);
        }

        private void BeginSpitRear()
        {
            Rear();
            PlayAttackCue("Critters_sfx.Arragog_attack04", 1f, .5f);
        }

        private void Stomp() => PlayAttackCue(UnityEngine.Random.value < .5f
            ? "Adv1Willow.Big_whomp4" : "Ch2Skurge.big_block_fall", 1f, UnityEngine.Random.Range(.5f, .8f));
        private void Whoomp(float rate) => PlayAttackCue("Adv1Willow.whomp01", UnityEngine.Random.Range(.8f, 1f),
            UnityEngine.Random.Range(.8f, 1.2f) * rate);

        private void PlayAttackCue(string cue, float gain, float pitch) =>
            sounds?.PlaySpatial(boss.position, cue, 1000000f * Unit, gain, pitch: pitch);

        private void FireFan()
        {
            var delta = harry.position - boss.position;
            float yaw = battle.shotPattern == 1 ? (UnityEngine.Random.value < .5f ? -.5f : .5f) * spread : 0f;
            for (int i = 0; i < 5; i++)
                FireSpit(boss.position + Quaternion.AngleAxis((yaw + (i - 2) * spread) * RotatorDegrees, Vector3.up) * delta
                    - Vector3.up * (5f * Unit));
        }

        private void FireLineShot()
        {
            if (battle.spitGroup >= 4)
            {
                battle.spitStage = 8;
                battle.timer = .5f;
                return;
            }
            if (battle.spitInGroup == 0)
                battle.spitGroupSize = battle.health < 50 ? 2 : 1;
            Vector3 target;
            var delta = harry.position - boss.position;
            if (battle.spitGroup < 3)
            {
                target = harry.position - Vector3.up * (5f * Unit) + UnityEngine.Random.onUnitSphere * (10f * Unit);
                battle.previousLineTarget = target;
            }
            else
            {
                // UE maps X/Y to Unity Z/X respectively, so original Cross(...).Z is Unity .y.
                var side = Vector3.Cross(battle.previousLineTarget - boss.position, battle.previousLineTarget - harry.position).y;
                target = boss.position + Quaternion.AngleAxis((side < 0f ? .95f : -.95f) * spread * RotatorDegrees, Vector3.up) * delta
                    - Vector3.up * (5f * Unit);
            }
            FireSpit(target);
            if (++battle.spitInGroup < battle.spitGroupSize)
            {
                battle.timer = .15f;
                return;
            }
            battle.spitInGroup = 0;
            battle.spitGroup++;
            battle.timer = Mathf.Lerp(lineStart, lineEnd, HealthLost);
        }

        private void FireSpit(Vector3 target)
        {
            var origin = boss.position + boss.forward * (155f * Unit) + Vector3.up * (160f * Unit);
            var shot = new Shot { from = origin, to = target, position = origin, ballistic = true, life = ShotLifetime };
            shot.velocity = BallisticVelocity(origin, target, ShotTime);
            shot.effect = CreateSpitEmitter(origin);
            shots.Add(shot);
            sounds?.PlaySpatial(origin, "Critters_sfx.Basilisk_spit_acid2", 1600f * Unit, 1f, pitch: .75f);
            Debug.Log($"Aragog attack spit pattern={battle.shotPattern} from={origin:F3} target={target:F3} velocity={shot.velocity:F3}");
        }

        private static Vector3 BallisticVelocity(Vector3 origin, Vector3 target, float seconds) =>
            (target - origin) / seconds - Vector3.up * (ShotGravity * seconds * .5f);

        private Transform CreateSpitEmitter(Vector3 point) => !string.IsNullOrEmpty(spitFx)
            ? particles?.CreateEmitter(spitFx, transform, transform.InverseTransformPoint(point), true, inheritRotation: true) : null;

        private void ClearAirborneShots()
        {
            // AragogSpellAttack.PlayerCutCapture destroys active shots and drains their detached FX.
            foreach (var shot in shots) RemoveAirborneShot(shot, drain: true);
            shots.Clear();
        }

        private void AdvanceShots()
        {
            var tickBattle = battle;
            float delta = Time.deltaTime;
            for (int i = shots.Count - 1; i >= 0; i--)
            {
                var shot = shots[i];
                if (shot.elapsed < 0f) { shot.elapsed += delta; continue; }
                if (!shot.ballistic)
                {
                    shot.ballistic = true;
                    shot.velocity = BallisticVelocity(shot.position, shot.to, Mathf.Max(.1f, ShotTime - shot.elapsed));
                    shot.life = ShotLifetime - shot.elapsed;
                }
                shot.life -= delta;
                if (shot.life < 0f)
                {
                    RemoveAirborneShot(shot, drain: true);
                    shots.RemoveAt(i);
                    continue;
                }
                shot.elapsed += delta;
                if (!shot.effect) shot.effect = CreateSpitEmitter(shot.position);
                if (shot.effect) shot.effect.position = shot.position;
                float remaining = delta;
                bool flying = true;
                for (int iter = 0; iter < 8 && remaining > 0f && flying; iter++)
                {
                    float step = remaining > .1f ? Mathf.Min(.1f, remaining * .5f) : remaining;
                    remaining -= step;
                    flying = StepSpit(shot, step);
                    if (battle != tickBattle) return;
                }
                if (!flying)
                {
                    RemoveAirborneShot(shot, drain: true);
                    shots.RemoveAt(i);
                }
            }
        }

        private bool StepSpit(Shot shot, float delta)
        {
            var from = shot.position;
            var before = shot.velocity;
            shot.velocity.y = Mathf.Max(shot.velocity.y + ShotGravity * delta, -2500f * Unit);
            var move = (before + shot.velocity) * (delta * .5f);
            float distance = move.magnitude;
            if (distance <= 0f) return true;
            var ray = new Ray(from, move / distance);
            float extent = (shot.elapsed >= .25f ? 20f : 2f) * Unit;
            bool blocked = TraceSpellWorld(ray, extent, distance, out var wall);
            float limit = blocked ? wall.distance : distance;
            var harryCenter = controller.transform.TransformPoint(controller.center);
            bool touchesHarry = ActorCollision.IntersectsCylinder(ray, harryCenter, controller.radius + extent,
                controller.height * .5f + extent, limit, out float harryDistance);
            float closestActor = touchesHarry ? harryDistance : limit;
            string contactName = null;
            Vector3 contactCenter = default;
            foreach (var (actor, data) in spitContacts)
            {
                if (!actor || !actor.gameObject.activeInHierarchy ||
                    !ActorCollision.IntersectsCylinder(ray, actor.position, data.CollisionRadius + extent,
                        data.CollisionHeight + extent, closestActor, out float position) ||
                    (touchesHarry && position >= harryDistance)) continue;
                closestActor = position;
                contactName = actor.name;
                contactCenter = actor.position;
            }
            foreach (var web in battle.sticky)
            {
                if ((web.phase != StickyPhase.Growing && web.phase != StickyPhase.Grown) ||
                    !ActorCollision.IntersectsCylinder(ray, web.position, webTarget.CollisionRadius + extent,
                        webTarget.CollisionHeight + extent, closestActor, out float position) ||
                    (touchesHarry && position >= harryDistance)) continue;
                closestActor = position;
                contactName = web.actor ? web.actor.name : "AragogStickyWeb";
                contactCenter = web.position;
            }
            if (contactName != null || touchesHarry)
            {
                shot.traveled += closestActor;
                if (contactName != null)
                    Debug.Log($"Aragog spit touched {contactName}: center={contactCenter:F3} oldLocation={from:F3} " +
                        $"contact={ray.GetPoint(closestActor):F3} traveled={shot.traveled:F3} time={shot.elapsed:F3}");
                CreateStickyWeb(from);
                if (contactName == null)
                {
                    health?.Hurt((int)spellDamage);
                    Debug.Log($"Aragog spit touched Harry: oldLocation={from:F3} raw={(int)spellDamage} " +
                        $"traveled={shot.traveled:F3} time={shot.elapsed:F3}");
                }
                return false;
            }
            shot.traveled += limit;
            shot.position = ray.GetPoint(limit);
            if (!blocked) return true;
            if (wall.normal.y >= .7f && shot.velocity.y <= 0f)
            {
                CreateStickyWeb(from);
                Debug.Log($"Aragog spit landed: oldLocation={from:F3} wall={wall.collider.name} " +
                    $"traveled={shot.traveled:F3} time={shot.elapsed:F3}");
            }
            else
            {
                particles?.SpawnAt("DustCloud02_small", shot.position);
                Debug.Log($"Aragog spit hit wall: position={shot.position:F3} wall={wall.collider.name} " +
                    $"traveled={shot.traveled:F3} time={shot.elapsed:F3}");
            }
            return false;
        }

        private bool TraceSpellWorld(Ray ray, float extent, float length, out RaycastHit nearest)
        {
            nearest = default;
            var half = Vector3.one * extent;
            var hits = spellWalls;
            int count = Physics.BoxCastNonAlloc(ray.origin, half, ray.direction, hits, Quaternion.identity, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.BoxCastAll(ray.origin, half, ray.direction, Quaternion.identity, length,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.distance > length || (hit.collider != arenaWorld &&
                    (!hit.collider.TryGetComponent<MoverBrush>(out _) || !hit.transform.IsChildOf(transform)))) continue;
                length = hit.distance;
                nearest = hit;
            }
            return nearest.collider;
        }

        private void RemoveAirborneShot(Shot shot, bool drain)
        {
            if (!shot.effect) return;
            if (drain) shot.effect.GetComponent<OriginalParticleEmitter>().Shutdown();
            else Destroy(shot.effect.gameObject);
        }

        private void EnsureStickyPool()
        {
            while (battle.sticky.Count < maxWebs)
                battle.sticky.Add(new StickyWeb { growSeconds = webGrowTime, shrinkSeconds = webShrinkTime });
        }

        private void CreateStickyWeb(Vector3 position)
        {
            EnsureStickyPool();
            int index = 0;
            for (int i = 0; i < battle.sticky.Count; i++)
                if (battle.sticky[i].phase == StickyPhase.Hidden) index = i;
            var slot = battle.sticky[index];
            bool reusing = slot.phase != StickyPhase.Hidden;
            slot.phase = StickyPhase.Growing;
            slot.position = position;
            slot.time = 0f;
            slot.growSeconds *= UnityEngine.Random.Range(.2f, .3f);
            slot.falling = !TraceSpellWorld(new Ray(position, Vector3.down), .001f, 45f * Unit, out _);
            slot.fallSpeed = 0f;
            EnsureWebVisual(slot, index);
            PresentWeb(slot);
            PlayWebTransition(slot);
            Debug.Log($"Aragog sticky web slot={index} reused={reusing} at={position:F3}");
        }

        private void AdvanceStickyWebs()
        {
            var tickBattle = battle;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            bool hadContact = HasWebContact();
            foreach (var slot in battle.sticky)
            {
                if (slot.phase == StickyPhase.Hidden) continue;
                if (slot.timerSet)
                {
                    slot.lifetime -= dt;
                    if (slot.lifetime <= 0f) BeginWebShrink(slot);
                }
                slot.time += dt;
                if (slot.phase == StickyPhase.Shrinking)
                {
                    slot.scale = Mathf.Max(0f, webScale - slot.time / Mathf.Max(.0001f, slot.shrinkSeconds));
                    if (slot.scale <= 0f) slot.phase = StickyPhase.Hidden;
                    PresentWeb(slot);
                    continue;
                }
                if (slot.falling)
                {
                    var previous = slot.fallSpeed;
                    slot.fallSpeed = Mathf.Max(-2500f * Unit, slot.fallSpeed + ShotGravity * dt);
                    float travel = -.5f * (previous + slot.fallSpeed) * dt;
                    if (TraceSpellWorld(new Ray(slot.position, Vector3.down), .001f, travel + 10f * Unit, out var floor))
                    {
                        slot.position.y -= Mathf.Max(0f, floor.distance - 10f * Unit);
                        slot.falling = false;
                    }
                    else slot.position.y -= travel;
                }
                var offset = controller.transform.TransformPoint(controller.center) - slot.position;
                float radius = webTarget.CollisionRadius + controller.radius;
                slot.touching = offset.x * offset.x + offset.z * offset.z <= radius * radius &&
                    Mathf.Abs(offset.y) <= webTarget.CollisionHeight + controller.height * .5f;
                slot.damageTimer -= (slot.phase == StickyPhase.Grown ? 2f : 1f) * dt;
                if (slot.touching && slot.damageTimer <= 0f)
                {
                    slot.damageTimer = webDamageInterval;
                    health?.Hurt(webDamage);
                    if (battle != tickBattle) return;
                }
                if (slot.phase == StickyPhase.Growing && slot.scale < webScale)
                {
                    slot.scale = Mathf.Min(webScale, slot.time / Mathf.Max(.0001f, slot.growSeconds));
                    if (slot.scale >= webScale)
                    {
                        slot.phase = StickyPhase.Grown;
                        slot.timerSet = true;
                        slot.lifetime = webLifetime * UnityEngine.Random.Range(.8f, 1.2f);
                        if (slot.model && slot.model.PlaySequence("Idle", loop: true))
                            slot.model.SeekNormalizedPhase(UnityEngine.Random.Range(0f, .95f));
                    }
                }
                PresentWeb(slot);
            }
            bool hasContact = HasWebContact();
            if (!hadContact && hasContact) battle.webAffectsSpeed = true;
            if (!hasContact) battle.webAffectsSpeed = false;
            UpdateWebGroundSpeed();
        }

        private bool HasWebContact() => battle.sticky.Exists(w => w.touching &&
            (w.phase == StickyPhase.Growing || w.phase == StickyPhase.Grown));

        internal void ReleaseWebSlowdown()
        {
            battle.webAffectsSpeed = false;
            UpdateWebGroundSpeed();
        }

        private void UpdateWebGroundSpeed()
        {
            if (movement) movement.AragogStickyGroundSpeed = battle.webAffectsSpeed ? webSpeed : 0f;
        }

        private static readonly HashSet<string> WebFootClips = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "run", "runback", "StrafeLeft", "StrafeRight", "Walk", "ectowalk", "EctoWalkback",
            "ectostraferight", "ectostrafeleft", "SwordRun", "SwordRunback", "SwordStrafeRight",
            "SwordStrafeLeft", "duel_run", "duel_runback", "duel_strafe_right", "duel_strafe_left"
        };

        private void TickWebFootstep()
        {
            if (!harryModel) return;
            string clip = harryModel.PlayingSequence;
            float phase = harryModel.PlayingNormalizedPhase;
            float previous = previousFootPhase;
            previousFootPhase = phase;
            if (!WebFootClips.Contains(clip) || !HasWebContact() || !sounds) return;

            // Harry.PlayerTick detects normalized frame crossings; the clips
            // themselves have no footstep notification in HPModels.
            int steps = clip.Equals("run", StringComparison.OrdinalIgnoreCase) ? 4 : 2;
            if (phase >= previous && Mathf.FloorToInt(phase * steps) <= Mathf.FloorToInt(previous * steps)) return;

            float choice = UnityEngine.Random.value;
            int step = choice < .34f ? 1 : choice < .67f ? 2 : 3;
            if (!webFootVoice)
            {
                webFootVoice = MapSoundEffects.CreateActorSoundSource(harry.gameObject);
                webFootVoice.maxDistance = 1000f * Unit;
                webFootVoice.minDistance = webFootVoice.maxDistance * .25f;
            }
            sounds.PlayAt(webFootVoice, "FootSteps.HAR_foot_ecto" + step, pitch: .9f);
        }

        private bool BeginWebShrink(StickyWeb slot)
        {
            if (slot.phase == StickyPhase.Hidden || slot.phase == StickyPhase.Shrinking) return false;
            slot.phase = StickyPhase.Shrinking;
            slot.time = 0f;
            slot.shrinkSeconds *= UnityEngine.Random.Range(.8f, 1.2f);
            slot.timerSet = slot.touching = slot.falling = false;
            if (!HasWebContact()) ReleaseWebSlowdown();
            PlayWebTransition(slot);
            return true;
        }

        private void PlayWebTransition(StickyWeb slot)
        {
            if (!string.IsNullOrEmpty(webShrinkSound)) sounds?.PlaySpatial(slot.position, webShrinkSound, 1600f * Unit, .25f);
        }

        private void EnsureWebVisual(StickyWeb slot, int index)
        {
            if (slot.actor || webMesh == null) return;
            var web = new GameObject("AragogStickyWeb" + index).transform;
            web.SetParent(transform, false);
            slot.actor = web;
            slot.model = CharacterModel.Create(models, webMesh, web);
            if (!string.IsNullOrEmpty(slot.visual)) slot.model.RestoreCheckpoint(slot.visual);
            slot.unregister = playerSpells.RegisterSpawned(web.name, webTarget, _ => BeginWebShrink(slot),
                () => slot.position, () => slot.actor && slot.phase == StickyPhase.Grown);
        }

        private static void PresentWeb(StickyWeb slot)
        {
            if (!slot.actor) return;
            slot.actor.position = slot.position;
            slot.actor.localScale = Vector3.one * slot.scale;
            slot.actor.gameObject.SetActive(slot.phase != StickyPhase.Hidden);
        }

        private void ReleaseWebVisual(StickyWeb slot)
        {
            slot.unregister?.Invoke();
            if (slot.actor) Destroy(slot.actor.gameObject);
        }

        private void MigrateLegacyWebs()
        {
            EnsureStickyPool();
            // The legacy list may also contain retiring webs beyond the cap.
            // Prefer the newest entries and preserve any slots already restored.
            for (int i = shots.Count - 1; i >= 0; i--)
            {
                var old = shots[i];
                if (!old.landed) continue;
                int index = battle.sticky.FindLastIndex(web => web.phase == StickyPhase.Hidden);
                if (index < 0) break;
                var slot = battle.sticky[index];
                slot.position = old.to;
                slot.phase = old.hiding ? StickyPhase.Shrinking :
                    old.elapsed >= old.growth ? StickyPhase.Grown : StickyPhase.Growing;
                slot.growSeconds = old.growth > 0f ? old.growth : webGrowTime;
                slot.shrinkSeconds = old.shrink > 0f ? old.shrink : webShrinkTime;
                slot.scale = old.hiding ? Mathf.Clamp01(1f - old.elapsed / slot.shrinkSeconds) :
                    Mathf.Clamp01(old.elapsed / slot.growSeconds);
                slot.time = old.elapsed;
                slot.timerSet = slot.phase == StickyPhase.Grown;
                slot.lifetime = Mathf.Max(0f, old.life - old.elapsed);
                slot.damageTimer = old.damageAt - old.elapsed;
                slot.visual = old.visual;
            }
            shots.RemoveAll(old => old.landed);
        }

        private void RestoreStickyVisuals()
        {
            EnsureStickyPool();
            for (int i = 0; i < battle.sticky.Count; i++)
            {
                EnsureWebVisual(battle.sticky[i], i);
                PresentWeb(battle.sticky[i]);
            }
            UpdateWebGroundSpeed();
        }

        public string CaptureCheckpoint()
        {
            battle.bossPoint=boss.position;
            battle.attendants=attendants.Capture();
            battle.small=small.Capture();
            foreach (var slot in battle.sticky)
                if (slot.model) slot.visual = slot.model.CaptureVisualState();
            battle.anchorBreaks = new float[anchors.Count];
            for (int i = 0; i < anchors.Count; i++)
                battle.anchorBreaks[i] = Mathf.Max(0f, anchors[i].hideAt - Time.time);
            battle.arenaWebBreaks = new float[webs.Count];
            foreach (var web in webs.Values)
                if (web.hideAt > 0f)
                    battle.arenaWebBreaks[web.index] = Mathf.Max(.00001f, web.hideAt - Time.time);
            return JsonUtility.ToJson(battle);
        }
        public void RestoreCheckpoint(string json)
        {
            foreach (var s in shots) RemoveAirborneShot(s, drain: false);
            foreach (var slot in battle.sticky) ReleaseWebVisual(slot);
            battle = JsonUtility.FromJson<Battle>(json);
            battle.sticky ??= new List<StickyWeb>();
            battle.shots ??= new List<Shot>();
            MigrateLegacyWebs();
            RestoreStickyVisuals();
            attendants.Restore(battle.attendants);
            StartCoroutine(ResumeAttendantAnimations());
            small.Restore(battle.small,battle.extraSmall);
            if(battle.safeMoved) attendants.HideArenaSpiders();
            playerSpells.ExtendedSight=CanHit;
            GetComponentInChildren<PreviewMovement>(true).AragogRunMultiplier=CanHit?1.25f:1f;
            boss.position=battle.bossPoint;
            if(battle.safeMoved) GetComponent<CutsceneDirector>()?.SetMarkPosition("AragogHarrySafeZone",battle.safePoint);
            for (int i = 0; i < anchors.Count; i++)
            {
                var anchor = anchors[i];
                if (anchor.hitEffect) Destroy(anchor.hitEffect.gameObject);
                if (anchor.reactEffect) Destroy(anchor.reactEffect.gameObject);
                anchor.hitEffect = anchor.reactEffect = null;
                anchor.hideAt = 0f;
                float wait = battle.anchorBreaks != null && i < battle.anchorBreaks.Length ? battle.anchorBreaks[i] : 0f;
                bool cut = (battle.severed & anchor.bit) != 0;
                if (anchor.model) anchor.model.gameObject.SetActive(!cut || wait > 0f);
                if (cut && wait > 0f) BeginStrandBreak(anchor, anchorHitFx, anchorReactFx, wait);
            }
            foreach (var web in webs.Values)
            {
                if (web.hitEffect) Destroy(web.hitEffect.gameObject);
                if (web.reactEffect) Destroy(web.reactEffect.gameObject);
                web.hitEffect = web.reactEffect = null;
                web.hideAt = 0f;
                float wait = battle.arenaWebBreaks != null && web.index < battle.arenaWebBreaks.Length
                    ? battle.arenaWebBreaks[web.index] : 0f;
                if (web.model) web.model.gameObject.SetActive((battle.vanishedWebs & web.bit) == 0);
                if (wait > 0f) BeginStrandBreak(web, webHitFx, webReactFx, wait);
            }
        }

        private System.Collections.IEnumerator ResumeAttendantAnimations()
        {
            // Placed models restore their checkpoint after the encounter component.
            yield return null;
            attendants.ResumeVisualTransitions();
        }
    }
}

