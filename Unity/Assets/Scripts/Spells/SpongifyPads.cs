using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class SpongifyPads : MonoBehaviour, IMapCheckpoint
    {
        private enum Phase { Inactive, TurningOn, Enabled, TurningOff }

        [Serializable] private class State
        {
            public string name;
            public float remaining, pulse, yaw;
            public bool waiting, raisedWhenDisabled;
            public Phase phase;
        }
        [Serializable] private class Snapshot { public State[] pads; }
        private sealed class Pad
        {
            public string name;
            public ActorProperties properties;
            public Vector3 origin;
            public Vector3? destination;
            public float gravity, targetYaw, waitingYaw;
            public State state;
            public Transform view, sheet, particles;
            public AudioSource sound;
        }

        private readonly List<Pad> pads = new List<Pad>();
        private MapSoundEffects sounds;
        private MapParticleEffects effects;
        private UnrealPackage models;
        private PackageExport mesh;
        private PlacedModelDefaults.Settings sheetDefaults;

        internal static SpongifyPads Install(UnrealPackage map, Transform root, SpellInteraction spells, string state)
        {
            var actors = LevelActors.InLevel(map);
            var settings = new MapLightSettings(map);
            var pads = new List<PackageExport>();
            foreach (var actor in actors)
                if (map.ClassName(actor) == "SpongifyPad" && ActorProperties.Read(map, actor).PresentIn(state)) pads.Add(actor);
            if (pads.Count == 0) return null;
            var host = root.gameObject.AddComponent<SpongifyPads>();
            var system = Path.Combine(Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName, "System");
            host.models = UnrealPackage.Open(Path.Combine(system, "HPModels.u"));
            var classes = UnrealPackage.Open(Path.Combine(system, "hgame.u"));
            new ClassModelCatalog(classes, host.models).TryFind("SpongifySheet", out host.mesh);
            host.sheetDefaults = new PlacedModelDefaults(classes, host.models).Get("HGame", "SpongifySheet");
            var targets = new Dictionary<string,Vector3>(StringComparer.OrdinalIgnoreCase);
            ActorProperties level = null;
            foreach (var a in actors)
            {
                var p = ActorProperties.Read(map,a);
                if (map.ClassName(a) == "LevelInfo") level = settings.Read(a);
                if (!string.IsNullOrEmpty(p.Tag) && !targets.ContainsKey(p.Tag)) targets[p.Tag] = p.Position;
            }
            var bsp = root.GetComponent<MapSceneContents>().Bsp;
            foreach (var a in pads)
            {
                var p = settings.Read(a);
                int zone = bsp.FindZone(p.Position.z/.0254f,p.Position.x/.0254f,p.Position.y/.0254f);
                int zoneActor = zone >= 0 && zone < bsp.ZoneActors.Length ? bsp.ZoneActors[zone] : 0;
                float gravity = (zoneActor > 0 ? settings.Read(map.Exports[zoneActor-1]) : level)?.ZoneGravity.y ?? 0;
                float waitingYaw = p.Rotation.eulerAngles.y;
                var pad = new Pad { name=a.Name, origin=p.Position, properties=p, gravity=gravity, waitingYaw=waitingYaw,
                    state=new State { name=a.Name, waiting=p.PadWaitForEvent,
                        yaw=p.PadWaitForEvent ? waitingYaw : 0f } };
                if (!string.IsNullOrEmpty(p.Event) && targets.TryGetValue(p.Event, out var target)) pad.destination=target;
                var direction = pad.destination.HasValue ? pad.destination.Value - pad.origin : p.PadDirection;
                pad.targetYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                pad.view = new GameObject(a.Name).transform;
                pad.view.SetParent(root,false);
                SetPose(pad);
                pad.sound=pad.view.gameObject.AddComponent<AudioSource>();
                pad.sound.playOnAwake=false;
                pad.sound.spatialBlend=1;
                p.ProjTarget=true;
                p.CollideActors=true;
                p.VulnerableToSpell=21;
                spells.Register(a,p,now=>host.Enable(pad),()=>p.Position,()=>!pad.state.waiting && pad.state.phase==Phase.Inactive);
                host.pads.Add(pad);
            }
            root.GetComponentInChildren<PreviewMovement>(true).SpongifyPads=host;
            Debug.Log($"Spongify pads loaded: {host.pads.Count}, destinations {host.pads.FindAll(p=>p.destination.HasValue).Count}");
            return host;
        }

        private bool Enable(Pad pad)
        {
            if (pad.state.waiting || pad.state.phase != Phase.Inactive) return false;
            pad.state.phase=Phase.TurningOn;
            pad.state.raisedWhenDisabled=false;
            pad.state.remaining=pad.properties.PadEnabledTime;
            Show(pad);
            SetPose(pad);
            sounds?.PlayAt(pad.sound,"Magic_sfx.SPN_activate");
            Debug.Log($"Spongify enabled {pad.name} for {pad.state.remaining:F2}s at {pad.properties.Position}");
            return true;
        }

        private void Show(Pad pad)
        {
            if (!sounds) sounds=GetComponent<MapSoundEffects>();
            if (!effects) effects=GetComponent<MapParticleEffects>();
            var p=pad.properties;
            if (!pad.sheet && mesh!=null)
            {
                pad.sheet=new GameObject("SpongifySheet").transform;
                pad.sheet.SetParent(pad.view,false);
                pad.sheet.localRotation=Quaternion.Euler(0,16383f*(360f/65536f),0);
                var visual=CharacterModel.Create(models,mesh,pad.sheet);
                // The original spawned class calls LoopAnim(AnimSequence) when it enters its idle state.
                if (!visual.SetIdle(sheetDefaults.AnimSequence)) visual.SetIdle("Idle");
                visual.AuthoredPlacement = true;
                ApplyPulse(pad);
                GetComponent<WorldLights>()?.RegisterModel(visual,pad.sheet,p);
            }
            if (!pad.particles && effects)
            {
                pad.particles=effects.CreateEmitter("SpongifyFlash",pad.view,Vector3.zero,true);
                if (pad.particles)
                {
                    float width=p.CollideType<2 || p.CollisionWidth==0?p.CollisionRadius:p.CollisionWidth;
                    pad.particles.GetComponent<OriginalParticleEmitter>().SetSourceSize(width*2,p.CollisionHeight,p.CollisionRadius*2);
                }
            }
        }

        private void Hide(Pad pad)
        {
            pad.state.raisedWhenDisabled |= pad.state.phase == Phase.TurningOn || pad.state.phase == Phase.Enabled;
            pad.state.phase=Phase.Inactive;
            pad.state.yaw=0f;
            SetPose(pad);
            if (pad.sheet)
            {
                pad.sheet.gameObject.SetActive(false);
                pad.sheet.SetParent(null,true);
                Destroy(pad.sheet.gameObject);
            }
            if (pad.particles) pad.particles.GetComponent<OriginalParticleEmitter>().Shutdown();
            pad.sheet=pad.particles=null;
            pad.state.remaining=pad.state.pulse=0;
        }

        internal bool Trigger(string tag)
        {
            bool handled=false;
            foreach(var pad in pads)
                if(string.Equals(pad.properties.Tag,tag,StringComparison.OrdinalIgnoreCase))
                {
                    pad.state.waiting=false;
                    Hide(pad);
                    handled=true;
                }
            return handled;
        }

        internal bool TryBounce(CharacterController controller,out Vector3 velocity,out float gravity)
        {
            foreach(var pad in pads)
            {
                if(pad.state.phase==Phase.Inactive || !TriggerVolume.Overlaps(pad.properties,controller.bounds.center,controller.radius,controller.height*.5f)) continue;
                var p=pad.properties;
                gravity=pad.gravity;
                float time=Mathf.Max(.0001f,p.PadTime);
                velocity=pad.destination.HasValue ? (pad.destination.Value-p.Position)/time-Vector3.up*(.5f*gravity*time) : p.PadDirection*p.PadSpeed;
                pad.state.pulse=1;
                ApplyPulse(pad);
                sounds?.PlayAt(pad.sound,"Magic_sfx.SPN_bounce_on");
                Debug.Log($"Spongify bounce {pad.name} toward {p.Event} in {time:F2}s, velocity={velocity:F3}, gravity={gravity:F3}");
                return true;
            }
            velocity=Vector3.zero;
            gravity=0;
            return false;
        }

        private void Update()
        {
            foreach(var pad in pads)
            {
                var state = pad.state;
                if (state.phase == Phase.Inactive) continue;
                float delta = Time.deltaTime;
                var before = state.phase;
                if (before == Phase.TurningOn)
                {
                    bool settled=AtYaw(state.yaw,pad.targetYaw);
                    state.yaw=ActorProperties.StepYaw(state.yaw,pad.targetYaw,pad.properties.YawRate,delta);
                    if (settled) state.phase=Phase.Enabled;
                }
                else if (before == Phase.Enabled)
                {
                    state.remaining-=delta;
                    if (state.remaining<0f) state.phase=Phase.TurningOff;
                }
                else
                {
                    bool settled=AtYaw(state.yaw,0f);
                    state.yaw=ActorProperties.StepYaw(state.yaw,0f,pad.properties.YawRate,delta);
                    if (settled)
                    {
                        Hide(pad);
                        continue;
                    }
                }
                if (before != Phase.Enabled || state.phase == Phase.TurningOff) SetPose(pad);
                state.pulse=StepPulse(state.pulse,sheetDefaults.DrawScale,delta);
                ApplyPulse(pad);
            }
        }

        private static void SetPose(Pad pad)
        {
            Vector3 position = pad.origin;
            if (pad.state.phase == Phase.TurningOn || pad.state.phase == Phase.Enabled || pad.state.raisedWhenDisabled)
                position.y += pad.properties.PadRaise;
            var rotation = Quaternion.Euler(0f,pad.state.yaw,0f);
            pad.properties.Position=position;
            pad.properties.Rotation=rotation;
            pad.view.SetPositionAndRotation(position,rotation);
        }

        private static bool AtYaw(float from, float to) => Mathf.Abs(Mathf.DeltaAngle(from,to)) < .005f;

        internal static float StepPulse(float pulse, float baseScale, float delta) =>
            baseScale > 0 ? Mathf.Max(0f,pulse-4f*delta/baseScale) : 0f;

        private void ApplyPulse(Pad pad)
        {
            if (pad.sheet) pad.sheet.localScale=Vector3.one*(sheetDefaults.DrawScale*(1+pad.state.pulse));
        }

        internal void ReportForVerification(string prefix)
        {
            foreach (var pad in pads)
                if (pad.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    Debug.Log($"MECH SPONGIFY {pad.name} phase={pad.state.phase} waiting={pad.state.waiting}" +
                              $" yaw={pad.state.yaw:F3} target={pad.targetYaw:F3} remaining={pad.state.remaining:F3}" +
                              $" y={pad.view.position.y:F3} sheet={pad.sheet != null}");
        }

        public string CaptureCheckpoint()=>JsonUtility.ToJson(new Snapshot{pads=pads.ConvertAll(p=>p.state).ToArray()});
        public void RestoreCheckpoint(string json)
        {
            var saved=JsonUtility.FromJson<Snapshot>(json);
            if(saved?.pads==null) return;
            foreach(var state in saved.pads)
            {
                var pad=pads.Find(p=>p.name==state.name);
                if(pad==null) continue;
                Hide(pad);
                pad.state=state;
                if (state.phase==Phase.Inactive)
                {
                    if (state.remaining>0)
                    {
                        state.phase=Phase.Enabled;
                        state.yaw=pad.targetYaw;
                    }
                    else state.yaw=state.waiting ? pad.waitingYaw : 0f;
                }
                SetPose(pad);
                if (state.phase!=Phase.Inactive) Show(pad);
            }
        }
    }
}
