using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Music;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class MapElevators : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private sealed class Switch
        {
            public ActorProperties Data;
            public MapTransitionRelay Volume;
            public bool Inside, Used;
        }

        private sealed class Platform
        {
            public Transform Root;
            public ActorProperties Data;
            public MeshCollider Surface;
            public Vector3 Origin, Orientation, From, FromRotation, ToRotation;
            public int Current, Next, Goal;
            public float UnitTime, Duration, Time;
            public bool Moving, Pending;
            public AudioSource Sound, Ambient;
        }

        private readonly List<Switch> switches = new List<Switch>();
        private readonly List<Platform> platforms = new List<Platform>();
        private CharacterController player;
        private MapSoundEffects sounds;
        private UnrealPackage package;
        private static readonly bool VerifySounds =
            Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
        private MapMoverTouches moverTouches;
        private MapMoverAttachments attachments;
        private MapMoverAttachments Attachments => attachments ??= GetComponent<MapMoverAttachments>();
        private Func<string,bool> send;
        [Serializable] private sealed class Saved
        {
            public List<PlatformSave> platforms=new List<PlatformSave>();
            public List<bool> inside=new List<bool>(), used=new List<bool>();
        }
        [Serializable] private sealed class PlatformSave
        {
            public string name;
            public Vector3 position, from, fromRotation, toRotation;
            public Quaternion rotation;
            public int current, next, goal;
            public float unit, duration, time;
            public bool moving, pending;
        }
        public string CaptureCheckpoint()
        {
            var saved=new Saved();
            foreach(var s in switches){saved.inside.Add(s.Inside);saved.used.Add(s.Used);}
            foreach(var p in platforms)
            {
                var pose = NativePose(p);
                saved.platforms.Add(new PlatformSave {name=p.Root.name,position=pose.position,
                    rotation=pose.rotation,from=p.From,fromRotation=p.FromRotation,toRotation=p.ToRotation,current=p.Current,
                    next=p.Next,goal=p.Goal,unit=p.UnitTime,duration=p.Duration,time=p.Time,moving=p.Moving,pending=p.Pending});
            }
            return JsonUtility.ToJson(saved);
        }
        public void RestoreCheckpoint(string data)
        {
            var saved=JsonUtility.FromJson<Saved>(data);
            for(int i=0;i<switches.Count && i<saved.used.Count;i++){switches[i].Inside=saved.inside[i];switches[i].Used=saved.used[i];}
            foreach(var row in saved.platforms)
            {
                var p=platforms.Find(item=>item.Root.name==row.name);
                if(p==null)continue;
                SetPose(p, row.position, row.rotation); p.From=row.from; p.FromRotation=row.fromRotation;
                p.ToRotation=row.toRotation; p.Current=row.current; p.Next=row.next; p.Goal=row.goal; p.UnitTime=row.unit;
                p.Duration=row.duration; p.Time=row.time; p.Moving=row.moving; p.Pending=row.pending;
                if (p.Ambient) p.Ambient.Stop();
                if (p.Moving && (!Attachments || !Attachments.IsPassive(p.Root)))
                    Sound(p, p.Data.Elevator.AmbientMove, "ambient-resume", loop: true);
            }
        }

        private Pose NativePose(Platform platform) => Attachments ? Attachments.NativePose(platform.Root)
            : new Pose(platform.Root.localPosition, platform.Root.localRotation);

        private void SetPose(Platform platform, Vector3 position, Quaternion rotation)
        {
            if (Attachments) Attachments.Move(platform.Root, position, rotation);
            else platform.Root.SetLocalPositionAndRotation(position, rotation);
        }

        internal static MapElevators Install(UnrealPackage map, Transform root, string state, Func<string,bool> send)
        {
            MapElevators result = null;
            var settings = new MapLightSettings(map);
            PackageExport mover = null, elevator = null, trigger = null;
            UnrealPackage engine = null;
            foreach (var e in LevelActors.InLevel(map))
            {
                string type = map.ClassName(e);
                if (type != "ElevatorMover" && type != "ElevatorTrigger") continue;
                var data = settings.Read(e);
                if (!data.PresentIn(state)) continue;
                if (!result)
                {
                    result = root.gameObject.AddComponent<MapElevators>();
                    result.player = root.GetComponentInChildren<CharacterController>(true);
                    result.sounds = root.GetComponent<MapSoundEffects>();
                    result.package = map;
                    result.send = send;
                    engine = UnrealPackage.Open(Path.Combine(Path.GetDirectoryName(map.Path),"../System/Engine.u"));
                    PackageExport Find(string name) => Array.Find(engine.Exports,c=>c.ClassIndex==0 && c.Name==name);
                    mover = Find("Mover"); elevator = Find("ElevatorMover"); trigger = Find("ElevatorTrigger");
                }
                var keys = data.Elevator;
                if (type == "ElevatorTrigger")
                {
                    if (!keys.AuthoredTime && TaggedDefaults.TryFloat(engine,trigger,"MoveTime",out float duration)) data.MoveTime = duration;
                    result.switches.Add(new Switch {Data=data, Volume=new MapTransitionRelay {Name=e.Name, Event=data.Event, TouchVolume=data}});
                    continue;
                }
                if (data.Brush <= 0 || (uint)data.KeyNum >= keys.Positions.Length) continue;
                bool Flag(PackageExport cls,string name) => TaggedDefaults.TryBool(engine, cls, name, out bool value) && value;
                keys.Straight ??= Flag(elevator,"bGoStraight");
                keys.TriggerTime ??= Flag(elevator,"bUseTriggerMoveTime");
                keys.KeepDirection ??= Flag(mover,"bKeepRotationDirection");
                byte glide=0;
                TaggedDefaults.TryByte(engine,mover,"MoverGlideType",ref glide);
                keys.Glide ??= glide;
                if (!keys.AuthoredTime && TaggedDefaults.TryFloat(engine,mover,"MoveTime",out float seconds)) data.MoveTime = seconds;
                var actor = new GameObject(e.Name).transform;
                actor.SetParent(root,false);
                var platform = new Platform {Root=actor,Data=data,Current=data.KeyNum,
                    Origin=keys.BasePosition ?? data.Position-keys.Positions[data.KeyNum],
                    Orientation=keys.BaseRotation ?? (keys.PlacedRotation ?? data.Rotation.eulerAngles)-keys.Rotations[data.KeyNum]};
                actor.localPosition=platform.Origin+keys.Positions[data.KeyNum];
                actor.localRotation=Quaternion.Euler(platform.Orientation+keys.Rotations[data.KeyNum]);
                var closed = new Pose(platform.Origin + keys.Positions[0], Quaternion.Euler(platform.Orientation + keys.Rotations[0]));
                platform.Surface=MoverBrush.Create(map,e,data,actor,closed);
                result.platforms.Add(platform);
            }
            return result;
        }

        internal void BindMoverContacts(UnrealPackage map, Transform root)
        {
            var volumes = switches.ConvertAll(item => item.Volume);
            moverTouches = new MapMoverTouches(map, root, volumes);
        }

        internal int CountPieces(string puzzle) =>
            platforms.FindAll(p => string.Equals(p.Data.PuzzleName,puzzle,StringComparison.OrdinalIgnoreCase)).Count;

        internal bool HasKey(string puzzle,string tag,int key)
        {
            foreach (var p in platforms)
                if (string.Equals(p.Data.PuzzleName,puzzle,StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(p.Data.Tag,tag,StringComparison.OrdinalIgnoreCase) && (p.Moving ? p.Next : p.Current)==key)
                    return true;
            return false;
        }

        internal bool Receive(string tag)
        {
            bool handled = false;
            foreach (var trigger in switches)
            {
                if (!string.Equals(tag,trigger.Data.Tag,StringComparison.OrdinalIgnoreCase)) continue;
                Activate(trigger.Data);
                handled = true;
            }
            return handled;
        }

        private void Activate(ActorProperties trigger)
        {
            foreach (var platform in platforms)
            {
                var keys=platform.Data.Elevator;
                int key=trigger.Elevator.GotoKey;
                if ((Attachments && Attachments.IsPassive(platform.Root)) ||
                    !string.Equals(trigger.Event,platform.Data.Tag,StringComparison.OrdinalIgnoreCase) ||
                    platform.Moving || key==platform.Current || (uint)key>=keys.Positions.Length) continue;
                platform.Goal=key;
                platform.UnitTime=keys.TriggerTime==true ? trigger.MoveTime / Mathf.Abs(key-platform.Current) : platform.Data.MoveTime;
                // Unreal enters ChangeFrame after synchronous Trigger calls have returned.
                platform.Pending=true;
            }
        }

        private void BeginSegment(Platform p)
        {
            var keys=p.Data.Elevator;
            int step=Math.Sign(p.Goal-p.Current);
            p.Next=keys.Straight==true ? p.Goal : p.Current+step;
            p.Time=0;
            p.Duration=Mathf.Max(.005f,p.UnitTime * (keys.KeepDirection==true ? 1 : Mathf.Abs(p.Next-p.Current)));
            p.From=NativePose(p).position;
            p.FromRotation=p.Orientation+keys.Rotations[p.Current];
            p.ToRotation=p.Orientation+keys.Rotations[p.Next];
            if (keys.KeepDirection==true && p.Next==0 && p.Current==p.Data.NumKeys-1)
                p.FromRotation=ElevatorData.WrapStartRotation(p.FromRotation,keys.Rotations[p.Current],keys.Rotations[0]);
            p.Moving=true;
            Sound(p, step > 0 ? p.Data.OpeningSound : keys.ClosingSound, step > 0 ? "opening" : "closing");
            Sound(p, keys.AmbientMove, "ambient-start", loop: true);
        }

        private void Sound(Platform p, int reference, string stage, bool loop = false)
        {
            if (!sounds || reference == 0) return;
            string key = MapSoundEffects.ImportedSoundKey(package, reference);
            if (key == null) return;
            var keys = p.Data.Elevator;
            float gain = keys.MoverVolume / 128f;
            float pitch = keys.MoverPitch / 64f;
            float radius = keys.MoverRadius * .0254f;
            ref AudioSource speaker = ref (loop ? ref p.Ambient : ref p.Sound);
            speaker ??= MapSoundEffects.CreateActorSoundSource(p.Root.gameObject);
            bool played = sounds.PlayMoverSound(speaker, key, gain, pitch, radius, loop);
            if (VerifySounds)
                Debug.Log(FormattableString.Invariant(
                    $"ELEVATOR AUDIO {p.Root.name} ({p.Data.Tag}) stage={stage} cue={key} played={played} requested={gain:F5} sourceGain={speaker.volume:F5} pitch={speaker.pitch:F5} radius={speaker.maxDistance:F4} reference={speaker.minDistance:F4} loop={loop} current={p.Current} next={p.Next}"));
        }

        private void Update()
        {
            if (moverTouches != null)
                foreach (var trigger in switches)
                {
                    var data = trigger.Data;
                    if (trigger.Used || data.TriggerType != 2 || !MapMoverTouches.MoverClass(data.ClassProximityType)) continue;
                    bool entered = false, touching = false;
                    moverTouches.Check(trigger.Volume, ref entered, ref touching);
                    if (entered && !trigger.Inside)
                    {
                        Activate(data);
                        trigger.Used = data.OnceOnly;
                    }
                    trigger.Inside = touching;
                }
            if (player && player.enabled)
            {
                Vector3 center=player.transform.TransformPoint(player.center);
                foreach (var trigger in switches)
                {
                    var data=trigger.Data;
                    if (trigger.Used || !data.CollideActors || data.TriggerType==4 ||
                        (data.TriggerType==2 && !string.Equals(data.ClassProximityType,"Harry",StringComparison.OrdinalIgnoreCase))) continue;
                    bool inside=TriggerVolume.Overlaps(data,center,player.radius,player.height*.5f);
                    if (inside && !trigger.Inside)
                    {
                        Activate(data);
                        trigger.Used=data.OnceOnly;
                    }
                    trigger.Inside=inside;
                }
            }
            foreach (var p in platforms)
            {
                if (Attachments && Attachments.IsPassive(p.Root)) continue;
                if (p.Pending)
                {
                    p.Pending=false;
                    BeginSegment(p);
                }
                if (p.Moving) Advance(p,Time.deltaTime);
            }
        }

        private void Advance(Platform p,float delta)
        {
            var keys=p.Data.Elevator;
            bool carry = Attachments ? Attachments.TryGetCarriedRider(p.Root, player, p.Surface, out var position)
                : PreviewMovement.TryGetPlatformContact(player, p.Surface, out position);
            Vector3 local = carry ? p.Root.InverseTransformPoint(position) : default;
            while (p.Moving && delta>0)
            {
                float elapsed=Mathf.Min(delta,p.Duration-p.Time);
                p.Time+=elapsed;
                delta-=elapsed;
                float t=Mathf.Min(p.Time/p.Duration,1f);
                if (keys.Glide==1) t=t*t*(3f-2f*t);
                SetPose(p, Vector3.LerpUnclamped(p.From,p.Origin+keys.Positions[p.Next],t),
                    Quaternion.Euler(Vector3.LerpUnclamped(p.FromRotation,p.ToRotation,t)));
                if (p.Time<p.Duration) break;
                bool descending=p.Next<p.Current;
                p.Current=p.Next;
                if (p.Ambient) p.Ambient.Stop();
                Sound(p, descending ? keys.OpenedSound : keys.ClosedSound, descending ? "opened" : "closed");
                if (descending && !string.IsNullOrEmpty(p.Data.Event) && p.Data.Event!="None") send(p.Data.Event);
                if (p.Current!=p.Goal) BeginSegment(p);
                else p.Moving=false;
            }
            // See ToggleMover: sync the moved MeshColliders into PhysX before the
            // rider's swept Move runs against them.
            Physics.SyncTransforms();
            if (carry) PreviewMovement.CarryOnPlatform(player, p.Root.TransformPoint(local)-player.transform.position);
        }
    }
}
