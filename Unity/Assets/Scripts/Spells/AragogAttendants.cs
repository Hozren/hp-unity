using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Models;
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
            public float chaseUntil;
        }
        private readonly List<Transform> placedSmall = new List<Transform>();
        private readonly List<Spider> spiders = new List<Spider>();
        private readonly List<ActorProperties> spawners = new List<ActorProperties>();
        private readonly Dictionary<string,ActorProperties> patrol = new Dictionary<string,ActorProperties>(StringComparer.OrdinalIgnoreCase);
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
                if (spider.outCold && spider.model)
                    spider.model.OnSequenceFinished("flippedOver", () => PlayOnBack(spider), completeIfHeld: true);
        }

        private static void PlayOnBack(Spider spider) => spider.model.PlaySequence("idleOnBack", true);

        private bool Strike(Spider spider)
        {
            if(spider.stunned>0 || --spider.hits<=0)
            {
                spider.outCold=true;
                if (!spider.model.PlaySequence("flippedOver", false, 1.4f, .1f, () => PlayOnBack(spider), holdAtEnd: true))
                    PlayOnBack(spider);
                dispatch("OutForTheCount");
            }
            else {spider.stunned=stunTime;spider.model.PlaySequence("flippedOver");}
            return true;
        }
        internal void Advance(MapSavePoints health)
        {
            foreach(var s in spiders)
            {
                if(!s.body||s.outCold) continue;
                s.delay-=Time.deltaTime;if(s.delay>0) continue;
                s.stunned-=Time.deltaTime;if(s.stunned>0) continue;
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
                        if(distance<1.4f) health?.Hurt((int)s.damage);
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
                var delta=goal-s.body.position;var facing=Vector3.ProjectOnPlane(delta,Vector3.up);
                if(facing.sqrMagnitude>.01f) s.body.rotation=Quaternion.LookRotation(facing);
                s.body.position=Vector3.MoveTowards(s.body.position,goal,s.speed*Time.deltaTime);
            }
        }
        internal void HideArenaSpiders()
        {
            foreach(var body in placedSmall) if(body) body.gameObject.SetActive(false);
            Clear();
        }
        internal void Clear()
        {
            foreach(var spider in spiders) { spider.unregister?.Invoke(); if(spider.body) { if(string.IsNullOrEmpty(spider.placedName)) UnityEngine.Object.Destroy(spider.body.gameObject); else spider.body.gameObject.SetActive(false); } }
            spiders.Clear();
        }
    }
}
