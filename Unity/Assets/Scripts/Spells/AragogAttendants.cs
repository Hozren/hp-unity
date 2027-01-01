using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class AragogAttendants
    {
        [Serializable] internal sealed class Spider
        {
            [NonSerialized] public Transform body;
            [NonSerialized] public Action unregister;
            public Vector3 position;
            public Quaternion facing;
            public float scale;
            [NonSerialized] public CharacterModel model;
            public float speed,damage,jumpDistance,stunned,attackAt,delay;
            public int hits;
            public string waypoint, placedName, visual;
            public bool outCold, biting, retreating;
            public float chaseUntil, reactionAnimation, terminalTime;
            [NonSerialized] public Transform webEffect, dustEffect;
            [NonSerialized] public bool terminalParticlesStarted;
        }
        private readonly List<Transform> placedSmall = new List<Transform>();
        private readonly List<Spider> spiders = new List<Spider>();
        private readonly List<ActorProperties> spawners = new List<ActorProperties>();
        private readonly Dictionary<string,ActorProperties> patrol = new Dictionary<string,ActorProperties>(StringComparer.OrdinalIgnoreCase);
        private const float Unit = .0254f;
        private readonly Transform root, harry;
        private readonly SpellInteraction spells;
        private readonly UnrealPackage models;
        private readonly ActorProperties target;
        private readonly PackageExport mesh;
        private readonly Func<string,bool> dispatch;
        private readonly int maxSpiders;
        private readonly float stunTime;
        private readonly Vector3 center;
        internal AragogAttendants(UnrealPackage map,UnrealPackage game,Transform root,Transform harry,
            SpellInteraction spells,Func<string,bool> dispatch,int maxSpiders,Vector3 center)
        {
            this.root=root; this.harry=harry; this.spells=spells; this.dispatch=dispatch; this.maxSpiders=maxSpiders; this.center=center;
            models=UnrealPackage.Open(Path.Combine(Path.GetDirectoryName(game.Path),"HPModels.u"));
            new ClassModelCatalog(game,models).TryFind("SpiderAttendent",out mesh);
            var cls=Array.Find(game.Exports,e=>e.ClassIndex==0 && e.Name=="SpiderAttendent");
            TaggedDefaults.TryFloat(game,cls,"timeStunnedWhenHit",out stunTime);
            target = new ActorProperties { CollideActors=true, ProjTarget=true, VulnerableToSpell=22 };
            TaggedDefaults.TryFloat(game,cls,"attackSpeed",out float speed);
            TaggedDefaults.TryFloat(game,cls,"fDamageAmount",out float damage);
            foreach(var actor in LevelActors.InLevel(map))
            {
                var type=map.ClassName(actor);
                if(type=="AragogAttendentSpawner") spawners.Add(ActorProperties.Read(map,actor));
                if(type=="SpiderSmall") {var body=root.Find(actor.Name); if(body) placedSmall.Add(body);}
                if(type=="SpiderAttendent" && mesh!=null)
                {
                    var body=root.Find(actor.Name);
                    if(body) Create(new Spider {placedName=actor.Name,position=body.position,facing=body.rotation,scale=body.localScale.x,
                        speed=speed*.0254f, damage=damage, hits=1, delay=UnityEngine.Random.value});
                }
                if(type=="PatrolPoint") patrol[actor.Name]=ActorProperties.Read(map,actor);
            }
        }
        internal void Spawn(Vector3 anchor,int index)
        {
            if(mesh==null || spiders.Count>=maxSpiders || spawners.Count==0) return;
            var source=spawners[0];
            foreach(var candidate in spawners)
                if((candidate.Position-anchor).sqrMagnitude<(source.Position-anchor).sqrMagnitude) source=candidate;
            var wave=source.AragogWaves?[index]; if(wave==null) return;
            int count=Mathf.Clamp(BitConverter.ToInt32(wave,144),0,4);
            float interval=BitConverter.ToSingle(wave,148);
            var dir=Vector3.ProjectOnPlane(harry.position-center,Vector3.up);
            var next=center+Quaternion.Euler(0,Vector3.Cross(dir,harry.forward).y<0?-27.47f:27.47f,0)*dir.normalized*(400*.0254f);
            string start=null; float best=float.PositiveInfinity;
            foreach(var node in patrol)
            {
                if(node.Value.Tag!="PP_StartPoint") continue;
                float distance=Vector3.ProjectOnPlane(node.Value.Position-next,Vector3.up).sqrMagnitude;
                if(distance<best) { start=node.Key;best=distance; }
            }
            for(int i=0;i<count;i++)
            {
                int offset=i*36;
                var spider=new Spider { speed=BitConverter.ToSingle(wave,offset)*.0254f, damage=BitConverter.ToSingle(wave,offset+12),
                    jumpDistance=BitConverter.ToSingle(wave,offset+28)*.0254f,hits=BitConverter.ToInt32(wave,offset+32),
                    delay=interval*i,waypoint=start };
                spider.position=start!=null?patrol[start].Position:source.Position;
                spider.scale=BitConverter.ToSingle(wave,offset+8);
                spider.facing=Quaternion.identity;
                Create(spider);

            }
        }
        private void Create(Spider spider)
        {
            var body=string.IsNullOrEmpty(spider.placedName)?new GameObject("SpiderAttendent").transform:root.Find(spider.placedName);
            if(!body) return;
            body.gameObject.SetActive(true);
            body.SetParent(root,false);
            body.SetPositionAndRotation(spider.position,spider.facing);
            body.localScale=Vector3.one*spider.scale;
            spider.body=body; spider.model=body.GetComponentInChildren<CharacterModel>(true);
            Debug.Log($"Aragog attendant appeared {body.name} pos={body.position:F3}");
            if(!spider.model) spider.model=CharacterModel.Create(models,mesh,body);
            if (string.IsNullOrEmpty(spider.visual)) spider.model.PlaySequence(spider.outCold?"idleOnBack":"Walk",true);
            else spider.model.RestoreCheckpoint(spider.visual);
            var p=target.CloneLighting();
            p.CollisionRadius=.65f*spider.scale; p.CollisionHeight=.4f*spider.scale;
            spider.unregister=spells.RegisterSpawned(body.name,p,t=>Strike(spider),()=>body.position,()=>body && !spider.outCold && spider.delay<=0);
            spiders.Add(spider);
        }
        internal List<Spider> Capture()
        {
            var snapshot=new List<Spider>(spiders.Count);
            foreach(var spider in spiders)
            {
                var copy=JsonUtility.FromJson<Spider>(JsonUtility.ToJson(spider));
                copy.position=spider.body.position; copy.facing=spider.body.rotation;
                copy.visual = string.IsNullOrEmpty(spider.placedName) ? spider.model.CaptureVisualState() : null;
                copy.attackAt-=Time.time;
                if(copy.chaseUntil!=0) copy.chaseUntil-=Time.time;
                snapshot.Add(copy);
            }
            return snapshot;
        }
        internal void Restore(List<Spider> snapshot)
        {
            Clear();
            if(mesh==null || snapshot==null) return;
            foreach(var spider in snapshot)
            {
                spider.attackAt+=Time.time;
                if(spider.chaseUntil!=0) spider.chaseUntil+=Time.time;
                Create(spider);
            }
        }

        internal void ResumeVisualTransitions()
        {
            foreach (var spider in spiders)
                if (spider.outCold && spider.model && spider.terminalTime >= 1.22f &&
                    !spider.model.IsPlayingSequence("idleOnBack"))
                    spider.model.PlaySequence("idleOnBack", true);
        }

        private bool Strike(Spider spider)
        {
            if (spider.outCold) return false;
            spider.biting = spider.retreating = false;
            bool repeated = spider.stunned > 0f;
            if (!repeated)
            {
                PlaySound(spider, "Critters_sfx.SPI_hit", 2000f);
                PlaySound(spider, UnityEngine.Random.value < .5f ? "Critters_sfx.SPI_large_ouch1" : "Critters_sfx.SPI_large_ouch2", 2000f);
            }
            if (repeated || --spider.hits <= 0)
            {
                spider.outCold = true;
                Debug.Log($"Aragog attendant knocked out {spider.body.name}");
                spider.terminalTime = 0f;
                dispatch("OutForTheCount");
                if (spider.body && spider.model)
                    spider.model.PlaySequence("flippedOver", false, 1.4f, holdAtEnd: true);
            }
            else
            {
                spider.stunned = stunTime;
                if (spider.model && spider.model.PlaySequence("lungeAttackStart", tween: .2f, holdAtEnd: true))
                    spider.reactionAnimation = spider.model.SequenceDuration("lungeAttackStart");
            }
            return true;
        }

        private void PlaySound(Spider spider, string key, float radius) =>
            root.GetComponent<MapSoundEffects>()?.PlaySpatial(spider.body.position, key, radius * Unit,
                UnityEngine.Random.Range(.9f, 1f), AudioRolloffMode.Logarithmic, UnityEngine.Random.Range(.8f, 1.2f));

        private bool AdvanceTerminal(Spider spider, float delta)
        {
            float before = spider.terminalTime;
            spider.terminalTime += delta;
            if (before < .72f && spider.terminalTime >= .72f)
                PlaySound(spider, "Critters_sfx.SPI_large_LandOnBack", 200000f);
            if (before < 1.22f && spider.terminalTime >= 1.22f && spider.model)
                spider.model.PlaySequence("idleOnBack", true);
            // Reloads can enter this interval with no live emitter.
            if (!spider.terminalParticlesStarted && before < 1.52f && spider.terminalTime >= 1.42f)
            {
                spider.terminalParticlesStarted = true;
                var effects = root.GetComponent<MapParticleEffects>();
                if (effects)
                {
                    var local = root.InverseTransformPoint(spider.body.position);
                    spider.webEffect = effects.CreateEmitter("WebFx", root, local, true);
                    spider.dustEffect = effects.CreateEmitter("WebDust", root, local, true);
                }
            }
            if (before < 1.52f && spider.terminalTime >= 1.52f) DrainEffects(spider);
            return spider.terminalTime >= 1.57f;
        }

        private static void DrainEffects(Spider spider)
        {
            if (spider.webEffect) spider.webEffect.GetComponent<OriginalParticleEmitter>()?.Shutdown();
            if (spider.dustEffect) spider.dustEffect.GetComponent<OriginalParticleEmitter>()?.Shutdown();
            spider.webEffect = spider.dustEffect = null;
        }

        internal void Advance(MapSavePoints health)
        {
            float delta = Time.deltaTime;
            if (delta <= 0f) return;
            foreach (var s in spiders)
            {
                if (!s.body) continue;
                if (s.outCold)
                {
                    if (AdvanceTerminal(s, delta))
                    {
                        Remove(s);
                        s.body = null;
                    }
                    continue;
                }
                s.delay -= delta;
                if (s.delay > 0f) continue;
                if (s.stunned > 0f)
                {
                    s.stunned -= delta;
                    if (s.reactionAnimation > 0f)
                    {
                        s.reactionAnimation -= delta;
                        if (s.reactionAnimation <= 0f) s.model.PlaySequence("Idle", true, tween: .5f);
                    }
                    if (s.stunned > 0f) continue;
                    s.model.PlaySequence("Walk", true);
                }
                var goal=harry.position;
                if(!string.IsNullOrEmpty(s.waypoint) && patrol.TryGetValue(s.waypoint,out var node))
                {
                    goal=node.Position;
                    if((s.body.position-goal).sqrMagnitude<.12f) s.waypoint=node.NextPatrolName;
                }
                else
                {
                    goal.y=harry.position.y-1.0f;
                    float distance=Vector3.Distance(s.body.position,goal);
                    if(s.biting)
                    {
                        if(Time.time<s.attackAt) continue;
                        if(distance<1.4f && health)
                        {
                            var applied = health.Hurt((int)s.damage);
                            Debug.Log($"Aragog attendant {s.body.name} bite damage={applied}");
                        }
                        s.biting=false; s.retreating=true; s.attackAt=Time.time+.65f;
                        s.model.PlaySequence("lungeAttackend",false,1.3f);
                    }
                    if(s.retreating)
                    {
                        if(Time.time<s.attackAt)
                        { s.body.position+=Vector3.ProjectOnPlane(s.body.position-goal,Vector3.up).normalized*s.speed*Time.deltaTime; continue; }
                        s.retreating=false; s.chaseUntil=Time.time+UnityEngine.Random.Range(6,11);
                        s.model.PlaySequence("Walk",true);
                    }
                    if(distance<1.15f)
                    {
                        s.biting=true; s.attackAt=Time.time+.34f; s.model.PlaySequence("Attack",false,2f);
                        continue;
                    }
                    if(s.chaseUntil==0) s.chaseUntil=Time.time+UnityEngine.Random.Range(6,11);
                    if(Time.time>=s.chaseUntil)
                    {
                        s.delay=UnityEngine.Random.Range(1,4); s.chaseUntil=Time.time+s.delay+UnityEngine.Random.Range(6,11);
                        s.model.PlaySequence("Idle",true); continue;
                    }
                }
                var gap=goal-s.body.position;var facing=Vector3.ProjectOnPlane(gap,Vector3.up);
                if(facing.sqrMagnitude>.01f) s.body.rotation=Quaternion.LookRotation(facing);
                s.body.position=Vector3.MoveTowards(s.body.position,goal,s.speed*Time.deltaTime);
            }
            spiders.RemoveAll(s => !s.body);
        }
        internal void HideArenaSpiders()
        {
            foreach(var body in placedSmall) if(body) body.gameObject.SetActive(false);
            Clear();
        }
        private static void Remove(Spider spider)
        {
            DrainEffects(spider);
            spider.unregister?.Invoke();
            if (!spider.body) return;
            if (string.IsNullOrEmpty(spider.placedName)) UnityEngine.Object.Destroy(spider.body.gameObject);
            else spider.body.gameObject.SetActive(false);
        }

        internal void Clear()
        {
            foreach (var spider in spiders) Remove(spider);
            spiders.Clear();
        }
    }
}
