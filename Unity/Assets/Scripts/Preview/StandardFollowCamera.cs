using System;
using System.IO;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    public sealed class StandardFollowCamera : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private const float Metres = 0.0254f;
        private const float Degrees = 360f/65536f;
        private Transform player;
        private Collider world;
        private readonly System.Collections.Generic.List<(Transform actor, float radius, float height)> blockers =
            new System.Collections.Generic.List<(Transform, float, float)>();

        internal void RegisterActor(Transform actor, Hp2.Actors.ActorProperties properties)
        {
            if (properties.BlocksCamera && properties.CollideActors && properties.CollisionRadius > 0 && properties.CollisionHeight > 0)
                blockers.Add((actor, properties.CollisionRadius, properties.CollisionHeight));
        }
        private readonly System.Collections.Generic.List<Hp2.Models.WillowBark> trunks = new System.Collections.Generic.List<Hp2.Models.WillowBark>();
        internal void RegisterTrunk(Hp2.Models.WillowBark trunk) { if (trunk) trunks.Add(trunk); }
        private Camera view;
        private Vector3 offset;
        private float normalDistance, distance, rotTightness, rotSpeed, moveTightness, moveBack;
        private float minPitch, maxPitch, desiredPitch, yaw, pitch;
        private byte[] standardSettings, duelSettings;
        private bool positioned, dueling;
        public float OrbitYaw { get; private set; }
        public Vector3 LookAt { get; private set; }
        [Serializable] private sealed class Saved { public float orbit, yaw, pitch, desired, distance; public bool dueling; }
        public string CaptureCheckpoint() => JsonUtility.ToJson(new Saved {dueling=dueling,orbit=OrbitYaw,yaw=yaw,pitch=pitch,desired=desiredPitch,distance=distance});
        public void RestoreCheckpoint(string data)
        {
            var row=JsonUtility.FromJson<Saved>(data);
            SetDueling(row.dueling);
            positioned=false;
            OrbitYaw=row.orbit; yaw=row.yaw; pitch=row.pitch; desiredPitch=row.desired; distance=row.distance;
            if (enabled) MoveCamera(0);
        }
        public float StandardDistance => normalDistance;
        internal bool Dueling => dueling;

        public void Initialize(UnrealPackage game, Transform subject, Collider worldCollider)
        {
            var type = Array.Find(game.Exports,e => e.ClassIndex==0 && e.Name=="BaseCam");
            if (!TaggedDefaults.TryStruct(game,type,"CamSetStandard","CamSettings",0,out var raw) || raw.Length!=32 ||
                !TaggedDefaults.TryFloat(game,type,"fMoveBackTightness",out moveBack) ||
                !TaggedDefaults.TryFloat(game,type,"fCurrentMinPitch",out minPitch) ||
                !TaggedDefaults.TryFloat(game,type,"fCurrentMaxPitch",out maxPitch))
                throw new InvalidDataException("Missing BaseCam standard camera settings");
            standardSettings=raw;
            TaggedDefaults.TryStruct(game,type,"CamSetDueling","CamSettings",0,out duelSettings);
            ApplySettings(standardSettings);
            minPitch*=Degrees; maxPitch*=Degrees;
            Hp2.Player.PlayerSettings.Load(Path.GetDirectoryName(Path.GetDirectoryName(game.Path)));
            player=subject; world=worldCollider; view=GetComponent<Camera>();
            yaw=OrbitYaw=subject.eulerAngles.y;
            Snap();
        }

        private void ApplySettings(byte[] raw)
        {
            using(var r=new BinaryReader(new MemoryStream(raw)))
            {
                float x=r.ReadSingle(), y=r.ReadSingle(), z=r.ReadSingle();
                offset=new Vector3(y,z,x)*Metres;
                distance=normalDistance=r.ReadSingle()*Metres;
                rotTightness=r.ReadSingle(); rotSpeed=r.ReadSingle();
                moveTightness=r.ReadSingle();
            }
        }

        internal bool SetDueling(bool active)
        {
            if (active && (duelSettings == null || duelSettings.Length != 32)) return false;
            if (active == dueling) return true;
            dueling=active;
            var visual=player.GetComponent<Hp2.Models.PlayableHarryVisual>();
            if (visual) visual.SetDueling(active);
            ApplySettings(active ? duelSettings : standardSettings);
            if (active) player.rotation=Quaternion.identity;
            Snap();
            if (active)
            {
                Debug.Log("Duel camera started, horizontal FOV 50, distance " + normalDistance);
                pitch=desiredPitch=-3500f*Degrees;
                MoveCamera(0);
            }
            return true;
        }

        public void MouseLook(float dx,float dy)
        {
            // Unity supplies mouse displacement each frame. Convert to the local standard-camera gain.
            if (dueling) return;
            OrbitYaw=Mathf.Repeat(OrbitYaw+dx*rotSpeed*0.5f,360f);
            desiredPitch=Mathf.Clamp(desiredPitch+dy*rotSpeed*0.5f,minPitch,maxPitch);
        }

        internal void FaceMount(float heading) => OrbitYaw = heading;

        public void Snap()
        {
            positioned=false;
            if(!player) return;
            yaw=OrbitYaw=player.eulerAngles.y;
            pitch=desiredPitch=0f;
            distance=normalDistance;
            MoveCamera(0f);
        }

        internal void SpongifyPitch() => desiredPitch = Mathf.Clamp(-8000f * Degrees, minPitch, maxPitch);

        private void LateUpdate() { if(player && view.enabled) MoveCamera(Time.deltaTime); }

        public void MoveCamera(float delta)
        {
            float alpha=positioned && rotTightness>0 ? Mathf.Min(1f,rotTightness*delta):1f;
            yaw=Mathf.LerpAngle(yaw,OrbitYaw,alpha);
            pitch=Mathf.Lerp(pitch,desiredPitch,alpha);
            var rotation=Quaternion.Euler(-pitch,yaw,0f);
            var center=player.position;
            var target=center+player.rotation*offset;
            var up=target-center;
            if(up.sqrMagnitude>0 && world.Raycast(new Ray(center,up.normalized),out var ceiling,up.magnitude))
                target=ceiling.point-up.normalized*(5f*Metres)+ceiling.normal*Metres;
            LookAt=target;
            float maxDistance=normalDistance*(pitch>0 ? Mathf.Max(.15f,1f-pitch/(10000f*Degrees)):1f);
            distance=Mathf.Min(distance,maxDistance);
            distance=Mathf.Lerp(distance,maxDistance,!positioned || moveBack<=0 ? 1f : Mathf.Min(1f,moveBack*delta));
            var back=rotation*Vector3.back;
            var ray = new Ray(target, back);
            float clearance = 10f * Metres;
            float reach = distance + clearance;
            if (world.Raycast(ray, out var hit, reach)) reach = hit.distance;
            foreach (var trunk in trunks)
                if (trunk && trunk.gameObject.activeInHierarchy && trunk.Surface.Raycast(ray, out var barkHit, reach))
                    reach = barkHit.distance;
            foreach (var blocker in blockers)
            {
                if (blocker.actor && blocker.actor.gameObject.activeInHierarchy &&
                    Hp2.Actors.ActorCollision.IntersectsCylinder(ray, blocker.actor.position, blocker.radius, blocker.height, reach, out float entry))
                    reach = entry;
            }
            distance = Mathf.Max(0f, reach - clearance);
            var destination=target+back*distance;
            float follow=positioned && moveTightness>0 ? Mathf.Min(1f,moveTightness*delta):1f;
            var eye = Vector3.Lerp(transform.position,destination,follow);
            foreach (var trunk in trunks)
                if (trunk && trunk.gameObject.activeInHierarchy) eye = trunk.KeepEyeOutside(eye, back, clearance);
            transform.SetPositionAndRotation(eye,rotation);
            view.fieldOfView=Camera.HorizontalToVerticalFieldOfView(dueling ? 50f : Hp2.Player.PlayerSettings.FieldOfView,
                Mathf.Max(view.aspect,0.01f));
            positioned=true;
        }
    }
}



