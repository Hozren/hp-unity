using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Models;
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
            public Vector3 ropeSpan;
            public Transform model,cut,shimmer;
            public Collider block;
            public ActorProperties data;
            public State state;
            public Bounds cutBounds;
            public int startFrame=-1;
        }

        private readonly List<Obstacle> objects=new List<Obstacle>();
        private MapParticleEffects particles;
        private MapSoundEffects sounds;
        private Func<string,bool> dispatchWithoutInstigator;

        internal static DiffindoObstacles Install(UnrealPackage map,Transform root,SpellInteraction spells,
            Func<string,bool> dispatchWithoutInstigator,string group)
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
                    node.dispatchWithoutInstigator=dispatchWithoutInstigator;
                }
                // HDiffindo.PreBeginPlay calls SetCollision(true,true,true) for every subclass.
                data.CollideActors=data.BlocksPlayers=true;
                var blocker=MapBlockers.Create(root,actor.Name+" collision",data,false);
                blocker.transform.SetParent(placement,true);
                var mesh = placement.GetComponentInChildren<CharacterModel>(true);
                var item=new Obstacle {model=placement,block=blocker,data=data,
                    cutBounds=mesh ? mesh.WorldPrimitiveBounds() : blocker.bounds,
                    state=new State {name=actor.Name,interval=data.Diffindo.cutInterval}};
                node.objects.Add(item);
                if (mesh && mesh.Renderer && map.ClassName(actor).StartsWith("DiffindoRope",StringComparison.OrdinalIgnoreCase))
                {
                    var size = mesh.Renderer.localBounds.size;
                    var axis = size.x >= Mathf.Max(size.y,size.z) ? Vector3.right * size.x :
                        size.y >= size.z ? Vector3.up * size.y : Vector3.forward * size.z;
                    item.ropeSpan = mesh.Renderer.transform.TransformVector(axis);
                }
                item.vines = map.ClassName(actor).Equals("DiffindoVines", StringComparison.OrdinalIgnoreCase);
                spells.RegisterBrush(actor, data, blocker, _ => node.Begin(item),
                    acceptsHit: () => !item.state.cutting && !item.state.removed);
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

        internal bool SweepVines(Vector3 from, Vector3 to, float radius, float halfHeight, out Vector3 destination)
        {
            destination = to;
            Obstacle first = null;
            float travel = 1f;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / (8f * .0254f)));
            foreach (var obj in objects)
            {
                if (!obj.vines || obj.state.removed || !obj.block.enabled) continue;
                if (TriggerVolume.Overlaps(obj.data, from, radius, halfHeight))
                {
                    first = obj;
                    travel = 0f;
                    break;
                }
                float clear = 0f;
                for (int i = 1; i <= steps && clear < travel; i++)
                {
                    float next = Mathf.Min((float)i / steps, travel);
                    if (TriggerVolume.Overlaps(obj.data, Vector3.Lerp(from, to, next), radius, halfHeight))
                    {
                        for (int sample = 0; sample < 10; sample++)
                        {
                            float mid = (clear + next) * .5f;
                            if (TriggerVolume.Overlaps(obj.data, Vector3.Lerp(from, to, mid), radius, halfHeight))
                                next = mid;
                            else
                                clear = mid;
                        }
                        first = obj;
                        travel = clear;
                        break;
                    }
                    clear = next;
                }
            }
            if (first == null) return false;
            Begin(first);
            destination = Vector3.Lerp(from, to, travel);
            return true;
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
            Play(obj, obj.data.Diffindo.hitSound, 2000f, 1f);
            Debug.Log($"Diffindo hit {state.name}: cut {state.left:F2}s");
        }

        private void ApplyFx(Obstacle obj)
        {
            if(obj.state.removed)return;
            var spec=obj.data.Diffindo;
            if(!obj.shimmer && !string.IsNullOrEmpty(spec.shimmer))
            {
                obj.shimmer=particles.CreateEmitter(spec.shimmer,transform,obj.data.Position,true);
                if (obj.shimmer && obj.ropeSpan.sqrMagnitude > .01f)
                {
                    obj.shimmer.SetPositionAndRotation(obj.cutBounds.center,
                        Quaternion.FromToRotation(Vector3.right,obj.ropeSpan.normalized));
                    obj.shimmer.GetComponent<OriginalParticleEmitter>().SetSourceSize(.94f*obj.ropeSpan.magnitude,.035f,.035f);
                }
                else if(obj.shimmer) obj.shimmer.GetComponent<OriginalParticleEmitter>().SetSourceSize(
                    obj.data.CollisionWidth*1.4f,obj.data.CollisionHeight*1.4f,obj.data.CollisionRadius*1.4f);
            }
            if (!obj.state.cutting) return;
            var position = Vector3.Lerp(obj.state.from, obj.state.to, obj.state.CutProgress);
            if (obj.cut) obj.cut.position = position;
            else if (!string.IsNullOrEmpty(spec.movingFx))
                obj.cut = particles.CreateEmitter(spec.movingFx, transform, position, true);
        }

        private void Play(Obstacle obj, string sound, float radius, float gain)
        {
            if (sounds && !string.IsNullOrEmpty(sound))
                sounds.PlaySpatial(obj.model.position, sound, radius * .0254f, gain);
        }

        private static void PickEndpoints(Obstacle obj)
        {
            var bounds=obj.cutBounds;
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
                Play(obj, obj.data.Diffindo.cutSound, 1600f, 2f);
                // HDiffindo sends both actor arguments as None when the cut finishes.
                if(!string.IsNullOrEmpty(obj.data.Event)&&obj.data.Event!="None") dispatchWithoutInstigator(obj.data.Event);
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
