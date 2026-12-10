using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Spells;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class MapBoulderChase : MonoBehaviour, IMapCheckpoint
    {
        [Serializable] private class State
        {
            public int signals, point;
            public bool stopped;
            public Vector3 position;
        }

        private const float Unit = .0254f;
        private readonly List<Vector3> route = new List<Vector3>();
        private State state = new State();
        private ActorProperties source;
        private CharacterModel model;
        private CharacterController harry;
        private CapsuleCollider wreck;
        private AudioSource speaker;
        private MapSoundEffects sounds;
        private MapSavePoints health;
        private MapParticleEffects particles;
        private DiffindoObstacles obstacles;

        internal static MapBoulderChase Install(UnrealPackage map, Transform root, string group)
        {
            var actors = LevelActors.InLevel(map);
            foreach (var actor in actors)
            {
                if (map.ClassName(actor) != "BoulderChase") continue;
                var data = new MapLightSettings(map).Read(actor);
                var placed = root.Find(actor.Name);
                if (!placed || !data.PresentIn(group)) continue;
                var patrol = new Dictionary<string,ActorProperties>(StringComparer.OrdinalIgnoreCase);
                foreach (var mark in actors)
                    if (map.ClassName(mark) == "PatrolPoint") patrol[mark.Name] = ActorProperties.Read(map, mark);
                var chase = placed.gameObject.AddComponent<MapBoulderChase>();
                for (string name=data.FirstPatrolPoint; name!=null && patrol.TryGetValue(name,out var point); name=point.NextPatrolName)
                {
                    chase.route.Add(point.Position);
                    patrol.Remove(name);
                }
                chase.source=data;
                chase.model=placed.GetComponentInChildren<CharacterModel>(true);
                chase.harry=root.GetComponentInChildren<CharacterController>(true);
                chase.health=root.GetComponent<MapSavePoints>();
                chase.sounds=root.GetComponent<MapSoundEffects>();
                chase.particles=root.GetComponent<MapParticleEffects>();
                chase.obstacles=root.GetComponent<DiffindoObstacles>();
                chase.speaker=placed.gameObject.AddComponent<AudioSource>();
                chase.speaker.playOnAwake=false;
                chase.speaker.spatialBlend=1f;
                var collision = new GameObject("Boulder collision").transform;
                collision.SetParent(root, false);
                collision.position=placed.position;
                chase.wreck=collision.gameObject.AddComponent<CapsuleCollider>();
                chase.wreck.radius=data.CollisionRadius;
                chase.wreck.height=600f*Unit;
                chase.wreck.enabled=false;
                return chase;
            }
            return null;
        }

        internal bool Receive(string tag)
        {
            if (!string.Equals(tag,source.Tag,StringComparison.OrdinalIgnoreCase)) return false;
            if (state.signals>=2 || state.stopped) return true;
            state.signals++;
            if (state.signals==1) sounds?.PlayAt(speaker,"Adv11_COS.Adv11b_blockslide_slide");
            Animate();
            Debug.Log($"{name} received {tag}, patrol speed {Speed:F0}");
            return true;
        }

        private float Speed => (state.signals>=2 ? source.FinalGroundSpeed : source.GroundRunSpeed) ?? source.GroundSpeed ?? 0;

        private void Animate()
        {
            if (!model) return;
            model.enabled=!state.stopped;
            if (state.stopped || state.signals==0 || string.IsNullOrEmpty(source.RunAnimName)) return;
            float rate=(source.PatrolAnimRate ?? 1f)*Speed/Mathf.Max(.001f,source.GroundSpeed ?? Speed);
            model.PlaySequence(source.RunAnimName,true,rate);
        }

        private void Update()
        {
            if (state.signals==0 || state.stopped || state.point>=route.Count) return;
            var goal=route[state.point];
            var here=transform.position;
            float distance=new Vector2(goal.x-here.x,goal.z-here.z).magnitude;
            float fraction=distance>.001f ? Mathf.Min(1f, Speed*Unit*Time.deltaTime/distance) : 1f;
            var position=Vector3.Lerp(here,goal,fraction);
            bool hitVine = obstacles && obstacles.SweepVines(here, position, source.CollisionRadius,
                source.CollisionHeight, out position);
            transform.position=position;
            if (position != here && UnityEngine.Random.Range(0,20)==0)
                particles?.SpawnAt("DustCloud01_tiny",position+new Vector3(UnityEngine.Random.Range(-40f,40f),-100f,UnityEngine.Random.Range(-10f,10f))*Unit);
            if (harry && harry.enabled && health)
            {
                var delta=harry.bounds.center-position;
                float radius=harry.radius+source.CollisionRadius;
                if (Mathf.Abs(delta.y)<=harry.height*.5f+source.CollisionHeight && delta.x*delta.x+delta.z*delta.z<=radius*radius)
                {
                    Debug.Log($"{name} rolled over Harry at {position}");
                    health.Hurt(10000, ordinaryKnockBack: false);
                    return;
                }
            }
            if (hitVine || fraction<1f || ++state.point<route.Count) return;
            state.stopped=true;
            sounds?.PlayAt(speaker,"Adv11_COS.Adv11b_blockslide_crash");
            wreck.transform.position=position;
            wreck.enabled=true;
            Animate();
            Debug.Log($"{name} crashed at the last patrol point {position}");
        }

        public string CaptureCheckpoint()
        {
            state.position=transform.position;
            return JsonUtility.ToJson(state);
        }

        public void RestoreCheckpoint(string json)
        {
            state=JsonUtility.FromJson<State>(json);
            transform.position=state.position;
            wreck.transform.position=transform.position;
            wreck.enabled=state.stopped;
            Animate();
        }
    }
}
