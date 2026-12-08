using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;
using Random=UnityEngine.Random;

namespace Hp2.Spells
{
    internal sealed class DiffindoObstacles : MonoBehaviour, IMapCheckpoint
    {
        [Serializable] private sealed class State
        {
            public string name;
            public bool cutting,removed;
            public float left,elapsed,interval;
            public Vector3 from,to;

            public float CutProgress => interval <= 0f ? 1f : Mathf.Clamp01(elapsed / interval);
        }

        [Serializable] private sealed class Snapshot { public List<State> objects = new List<State>(); }

        private sealed class Obstacle
        {
            public bool vines;
            public Transform model,cut,shimmer;
            public Collider block;
            public ActorProperties data;
            public State state;
            public AudioSource audio;
            public int startFrame=-1;
        }

        private readonly List<Obstacle> objects=new List<Obstacle>();
        private MapParticleEffects particles;
        private MapSoundEffects sounds;
        private Func<string,bool> dispatch;

        internal static DiffindoObstacles Install(UnrealPackage map,Transform root,SpellInteraction spells,
            Func<string,bool> dispatch,string group)
        {
            DiffindoObstacles node=null;
            var settings=new MapLightSettings(map);
            foreach(var actor in LevelActors.InLevel(map))
            {
                if(settings.Resolve(map,actor.ClassIndex).Diffindo==null) continue;
                var data=settings.Read(actor).CloneLighting();
                if(!data.PresentIn(group)) continue;
                var placement=root.Find(actor.Name);
                if(!placement) continue;
                if(!node)
                {
                    node=root.gameObject.AddComponent<DiffindoObstacles>();
                    node.particles=root.GetComponent<MapParticleEffects>();
                    node.sounds=root.GetComponent<MapSoundEffects>();
                    node.dispatch=dispatch;
                }
                // HDiffindo.PreBeginPlay calls SetCollision(true,true,true) for every subclass.
                data.CollideActors=data.BlocksPlayers=true;
                var blocker=MapBlockers.Create(root,actor.Name+" collision",data,false);
                blocker.transform.SetParent(placement,true);
                var item=new Obstacle {model=placement,block=blocker,data=data,
                    state=new State {name=actor.Name,interval=data.Diffindo.cutInterval}};
                node.objects.Add(item);
                item.vines = map.ClassName(actor).Equals("DiffindoVines", StringComparison.OrdinalIgnoreCase);
                spells.RegisterBrush(actor,data,blocker,_=>node.Begin(item));
            }
            return node;
        }

        private void Start()
        {
            foreach(var obj in objects) ApplyFx(obj);
            Debug.Log("Diffindo obstacles loaded: "+objects.Count);
        }

        internal bool Receive(string tag)
        {
            bool handled=false;
            foreach(var obj in objects)
                if(!obj.state.removed && string.Equals(obj.data.Tag,tag,StringComparison.OrdinalIgnoreCase))
                { Begin(obj);handled=true; }
            return handled;
        }

        internal void BumpVines(Vector3 position, float radius, float halfHeight)
        {
            foreach (var obj in objects)
                if (obj.vines && !obj.state.removed && !obj.state.cutting &&
                    TriggerVolume.Overlaps(obj.data, position, radius, halfHeight))
                    Begin(obj);
        }

        private void Begin(Obstacle obj)
        {
            var state=obj.state;
            if(state.removed||state.cutting)return;
            state.cutting=true;
            obj.startFrame=Time.frameCount;
            state.left=obj.data.Diffindo.duration;
            state.elapsed=0;
            PickEndpoints(obj);
            ApplyFx(obj);
            Play(obj,obj.data.Diffindo.hitSound);
            Debug.Log($"Diffindo hit {state.name}: cut {state.left:F2}s");
        }

        private void ApplyFx(Obstacle obj)
        {
            if(obj.state.removed)return;
            var spec=obj.data.Diffindo;
            if(!obj.shimmer && !string.IsNullOrEmpty(spec.shimmer))
            {
                obj.shimmer=particles.CreateEmitter(spec.shimmer,transform,obj.data.Position,true);
                if(obj.shimmer) obj.shimmer.GetComponent<OriginalParticleEmitter>().SetSourceSize(
                    obj.data.CollisionWidth*1.4f,obj.data.CollisionHeight*1.4f,obj.data.CollisionRadius*1.4f);
            }
            if (!obj.state.cutting) return;
            var position = Vector3.Lerp(obj.state.from, obj.state.to, obj.state.CutProgress);
            if (obj.cut) obj.cut.position = position;
            else if (!string.IsNullOrEmpty(spec.movingFx))
                obj.cut = particles.CreateEmitter(spec.movingFx, transform, position, true);
        }

        private void Play(Obstacle obj,string sound)
        {
            if(string.IsNullOrEmpty(sound)||!sounds)return;
            if(!obj.audio)
            {
                var speaker=new GameObject(obj.state.name+" audio");
                speaker.transform.SetParent(transform,false);
                speaker.transform.position=obj.model.position;
                obj.audio=speaker.AddComponent<AudioSource>();
                obj.audio.spatialBlend=1;
                obj.audio.playOnAwake=false;
            }
            sounds.PlayAt(obj.audio,sound);
        }

        private static void PickEndpoints(Obstacle obj)
        {
            var bounds=obj.block.bounds;
            Vector3 Point()=>new Vector3(Random.Range(bounds.min.x,bounds.max.x),Random.Range(bounds.min.y,bounds.max.y),Random.Range(bounds.min.z,bounds.max.z));
            var from=Point();
            var to=Point();
            int pair=Random.Range(0,6), axis=pair%3;
            from[axis]=pair<3 ? bounds.min[axis] : bounds.max[axis];
            to[axis]=pair<3 ? bounds.max[axis] : bounds.min[axis];
            obj.state.from=from;
            obj.state.to=to;
        }

        private void Update()
        {
            foreach(var obj in objects)
            {
                var state=obj.state;
                if(!state.cutting || state.removed || obj.startFrame==Time.frameCount)continue;
                state.left-=Time.deltaTime;
                state.elapsed+=Time.deltaTime;
                float t=state.CutProgress;
                if(obj.cut) obj.cut.position=Vector3.Lerp(state.from,state.to,t);
                if(t>=1)
                {
                    PickEndpoints(obj);
                    state.elapsed=0;
                    state.interval*=.9f;
                }
                if(state.left>=0) continue;
                state.removed=true;
                state.cutting=false;
                foreach(string effect in obj.data.Diffindo.burst)
                    if(!string.IsNullOrEmpty(effect)&&effect!="None") particles.SpawnAt(effect,obj.model.position);
                Play(obj,obj.data.Diffindo.cutSound);
                if(!string.IsNullOrEmpty(obj.data.Event)&&obj.data.Event!="None") dispatch(obj.data.Event);
                Hide(obj);
                Debug.Log($"Diffindo removed {state.name}: event={obj.data.Event}");
            }
        }

        private static void EndFx(ref Transform fx)
        {
            if(fx){fx.GetComponent<OriginalParticleEmitter>().Shutdown();fx=null;}
        }

        private static void Hide(Obstacle obj)
        {
            EndFx(ref obj.cut); EndFx(ref obj.shimmer);
            obj.block.enabled=false;
            obj.model.gameObject.SetActive(false);
        }

        public string CaptureCheckpoint()
        {
            var snapshot=new Snapshot();
            foreach(var obj in objects) snapshot.objects.Add(obj.state);
            return JsonUtility.ToJson(snapshot);
        }

        public void RestoreCheckpoint(string json)
        {
            var saved=JsonUtility.FromJson<Snapshot>(json);
            foreach(var state in saved.objects)
            {
                var obj=objects.Find(x=>x.state.name==state.name);
                if(obj==null)continue;
                obj.state=state;
                obj.startFrame = Time.frameCount;
                if (state.removed)
                {
                    Hide(obj);
                    continue;
                }
                if (!state.cutting) EndFx(ref obj.cut);
                obj.model.gameObject.SetActive(true);
                obj.block.enabled = true;
                ApplyFx(obj);
            }
        }
    }
}
