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
            public float previousYaw;
            public bool hasPreviousYaw;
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
            public Renderer sheetRenderer;
            public AudioSource speaker;
        }

        private readonly List<Pad> pads = new List<Pad>();
        private readonly List<Pad> contacts = new List<Pad>();
        private Pad queuedPad;
        private MapSoundEffects sounds;
        private MapParticleEffects effects;
        private CharacterController player;
        private AudioListener listener;
        private UnrealPackage models;
        private PackageExport mesh;
        private PlacedModelDefaults.Settings sheetDefaults;
        private ActorProperties sheetLighting;

        private const float UnitsToMetres = .0254f;
        private const float SoundRadius = 1600f * UnitsToMetres;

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
            var engine = UnrealPackage.Open(Path.Combine(system, "Engine.u"));
            new ClassModelCatalog(classes, host.models).TryFind("SpongifySheet", out host.mesh);
            host.sheetDefaults = new PlacedModelDefaults(classes, host.models, engine).Get("HGame", "SpongifySheet");
            int sheetClass = Array.FindIndex(classes.Exports, item => item.ClassIndex == 0 && item.Name == "SpongifySheet");
            host.sheetLighting = settings.Resolve(classes, sheetClass + 1);
            var scene = root.GetComponent<MapSceneContents>();
            host.player = scene.Player;
            host.sounds = root.GetComponent<MapSoundEffects>();
            host.effects = root.GetComponent<MapParticleEffects>();
            var targets = new Dictionary<string,Vector3>(StringComparer.OrdinalIgnoreCase);
            ActorProperties level = null;
            foreach (var a in actors)
            {
                var p = ActorProperties.Read(map,a);
                if (map.ClassName(a) == "LevelInfo") level = settings.Read(a);
                if (!string.IsNullOrEmpty(p.Tag) && !targets.ContainsKey(p.Tag)) targets[p.Tag] = p.Position;
            }
            var bsp = scene.Bsp;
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
            PlayPadSound(pad, "Magic_sfx.SPN_activate");
            BeginTurn(pad, Phase.TurningOn, pad.targetYaw);
            pad.state.raisedWhenDisabled=false;
            pad.state.remaining=pad.properties.PadEnabledTime;
            Show(pad);
            SetPose(pad);
            Debug.Log($"Spongify enabled {pad.name} for {pad.state.remaining:F2}s at {pad.properties.Position}");
            return true;
        }

        private void Show(Pad pad)
        {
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
                GetComponent<WorldCharacterModels>()?.DressModel(visual, sheetDefaults, sheetLighting);
                pad.sheetRenderer = visual.Renderer;
                GetComponent<WorldLights>()?.RegisterModel(visual, pad.sheet, sheetLighting);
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
                GetComponent<WorldLights>()?.UnregisterRenderer(pad.sheetRenderer);
                pad.sheet.gameObject.SetActive(false);
                Destroy(pad.sheet.gameObject);
            }
            if (pad.particles) pad.particles.GetComponent<OriginalParticleEmitter>().Shutdown();
            pad.sheet=pad.particles=null;
            pad.sheetRenderer=null;
            pad.state.remaining=pad.state.pulse=0;
            pad.state.hasPreviousYaw=false;
        }

        private void PlayPadSound(Pad pad, string cue)
        {
            if (!sounds || !player) return;
            if (!listener || !listener.isActiveAndEnabled)
                listener = Array.Find(GetComponentsInChildren<AudioListener>(true), item => item.isActiveAndEnabled);
            Vector3 listenerPosition = listener ? listener.transform.position : player.bounds.center;
            float distanceSquared = (listenerPosition - pad.view.position).sqrMagnitude;
            if (distanceSquared >= SoundRadius * SoundRadius / 1.3f) return;

            // PlayerPawn dispatches in-range sounds even across BSP. SLOT_None gives each cue its own voice.
            if (!pad.speaker) pad.speaker = MapSoundEffects.CreateActorSoundSource(pad.view.gameObject);
            sounds.PlayMixedOneShot(pad.speaker, cue, 2f);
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

        internal void UpdateContacts(CharacterController controller)
        {
            Vector3 center = controller.bounds.center;
            float radius = controller.radius;
            float halfHeight = controller.height * .5f;
            for (int i = contacts.Count - 1; i >= 0; i--)
            {
                if (!TriggerVolume.Overlaps(contacts[i].properties, center, radius, halfHeight)) contacts.RemoveAt(i);
            }
            foreach (var pad in pads)
                if (!contacts.Contains(pad) && TriggerVolume.Overlaps(pad.properties, center, radius, halfHeight))
                    contacts.Add(pad);
        }

        internal bool QueueLanding()
        {
            for (int i = contacts.Count - 1; i >= 0; i--)
            {
                var pad = contacts[i];
                if (pad.state.phase == Phase.Inactive) continue;
                queuedPad = pad;
                return true;
            }
            return false;
        }

        internal bool HasQueuedBounce => queuedPad != null;
        internal bool CanConsumeBounce => queuedPad != null && queuedPad.state.phase != Phase.Inactive;

        internal void ResetContacts()
        {
            contacts.Clear();
            queuedPad = null;
        }

        internal bool ConsumeBounce(out Vector3 velocity, out float gravity)
        {
            var pad = queuedPad;
            velocity = Vector3.zero;
            gravity = 0f;
            if (pad == null || pad.state.phase == Phase.Inactive) return false;
            queuedPad = null;
            var p = pad.properties;
            gravity = pad.gravity;
            float time = Mathf.Max(.0001f,p.PadTime);
            velocity = pad.destination.HasValue ? (pad.destination.Value-p.Position)/time-Vector3.up*(.5f*gravity*time) : p.PadDirection*p.PadSpeed;
            pad.state.pulse = 1f;
            ApplyPulse(pad);
            PlayPadSound(pad, "Magic_sfx.SPN_bounce_on");
            Debug.Log($"Spongify bounce {pad.name} toward {p.Event} in {time:F2}s, velocity={velocity:F3}, gravity={gravity:F3}");
            return true;
        }

        private void Update()
        {
            float delta = Time.deltaTime;
            if (delta <= 0f) return;
            foreach(var pad in pads)
            {
                var state = pad.state;
                if (state.phase == Phase.Inactive) continue;
                float oldYaw = state.yaw;
                var before = state.phase;
                if (before == Phase.TurningOn)
                {
                    bool settled = SampleSettledRotation(state, pad.targetYaw) && pad.sheet &&
                        pad.sheet.position.y == RaisedY(pad);
                    state.yaw=ActorProperties.StepYaw(state.yaw,pad.targetYaw,pad.properties.YawRate,delta);
                    if (settled) state.phase=Phase.Enabled;
                }
                else if (before == Phase.Enabled)
                {
                    state.remaining-=delta;
                    if (state.remaining<0f) state.phase=Phase.TurningOff;
                    else state.yaw=ActorProperties.StepYaw(state.yaw,pad.targetYaw,pad.properties.YawRate,delta);
                }
                else
                {
                    bool settled=SampleSettledRotation(state, 0f);
                    state.yaw=ActorProperties.StepYaw(state.yaw,0f,pad.properties.YawRate,delta);
                    if (settled)
                    {
                        Hide(pad);
                        continue;
                    }
                }
                if (before != Phase.Enabled || state.phase == Phase.TurningOff || oldYaw != state.yaw) SetPose(pad);
                state.pulse=StepPulse(state.pulse,sheetDefaults.DrawScale,delta);
                ApplyPulse(pad);
            }
        }

        private static void SetPose(Pad pad)
        {
            Vector3 position = pad.origin;
            if (pad.state.phase == Phase.TurningOn || pad.state.phase == Phase.Enabled || pad.state.raisedWhenDisabled)
                position.y = RaisedY(pad);
            var rotation = Quaternion.Euler(0f,pad.state.yaw,0f);
            pad.properties.Position=position;
            pad.properties.Rotation=rotation;
            pad.view.SetPositionAndRotation(position,rotation);
        }

        // Match the precision of Transform.position when Mono evaluates float expressions as doubles.
        private static float RaisedY(Pad pad) => (float)(pad.origin.y + pad.properties.PadRaise);

        private static void BeginTurn(Pad pad, Phase phase, float requestedYaw)
        {
            pad.state.phase = phase;
            pad.state.previousYaw = requestedYaw;
            pad.state.hasPreviousYaw = true;
        }

        private static bool SampleSettledRotation(State state, float requestedYaw)
        {
            float previous = state.hasPreviousYaw ? state.previousYaw : requestedYaw;
            state.previousYaw = state.yaw;
            state.hasPreviousYaw = true;
            // The native state remembers the 16-bit rotator sampled before physics.
            const float rotatorUnits = 65536f / 360f;
            return ((Mathf.RoundToInt(previous * rotatorUnits) - Mathf.RoundToInt(state.yaw * rotatorUnits)) & 65535) == 0;
        }

        internal static float StepPulse(float pulse, float baseScale, float delta) =>
            baseScale > 0f && pulse > 0f ? pulse - 4f * delta / baseScale : 0f;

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
                              $" y={pad.view.position.y:F3} sheet={pad.sheet != null}" +
                              $" previousYaw={pad.state.previousYaw:R} sheetY={(pad.sheet ? pad.sheet.position.y : float.NaN):R}" +
                              $" raisedY={RaisedY(pad):R}");
        }

        public string CaptureCheckpoint()=>JsonUtility.ToJson(new Snapshot{pads=pads.ConvertAll(p=>p.state).ToArray()});
        public void RestoreCheckpoint(string json)
        {
            var saved=JsonUtility.FromJson<Snapshot>(json);
            if(saved?.pads==null) return;
            ResetContacts();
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
