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
        private CharacterController controller;
        private Hp2.Models.GroundHeight groundHeight;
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
        private bool celebrating;
        private float celebrateYaw;
        private int basiliskPhase;
        private enum AutoCenterMode { Unspecified, Preference, Suppressed, Forced }
        private AutoCenterMode autoCenterMode = AutoCenterMode.Preference;

        internal bool AutoCenterCamera => autoCenterMode == AutoCenterMode.Forced ||
            (autoCenterMode == AutoCenterMode.Preference && Hp2.Player.PlayerSettings.AutoCenterCamera);

        internal void SetBasiliskAutoCenter(bool? value) => autoCenterMode = value.HasValue
            ? (value.Value ? AutoCenterMode.Forced : AutoCenterMode.Suppressed)
            : AutoCenterMode.Preference;
        private float swordShakeSeconds, swordShakeRemaining, swordShakeMagnitude;
        private Vector3 swordShakeAngles;
        private double eventShakeUntil;
        private float eventShakeDuration, eventShakeRoll, eventShakeOther;
        private int eventShakeFrame = -1;
        private Quaternion eventShake = Quaternion.identity;
        internal Quaternion AppliedEventShake { get; private set; } = Quaternion.identity;

        internal void StartEventShake(float seconds, float roll, float vertical)
        {
            eventShakeUntil = Time.timeAsDouble + seconds;
            eventShakeDuration = seconds;
            eventShakeRoll = (int)roll;
            eventShakeOther = vertical;
            eventShakeFrame = -1;
        }

        internal Quaternion SampleEventShake()
        {
            if (eventShakeFrame == Time.frameCount) return eventShake;
            eventShakeFrame = Time.frameCount;
            float remaining = (float)(eventShakeUntil - Time.timeAsDouble);
            if (remaining <= 0f || eventShakeDuration <= 0f) return eventShake = Quaternion.identity;
            // Harry.PlayerTick adds PlayerPawn.ViewShake to BaseCam.rExtraRotation.
            float scale = remaining / eventShakeDuration;
            float pitch = (int)(UnityEngine.Random.Range(-eventShakeOther, eventShakeOther) * scale);
            float yaw = (int)(UnityEngine.Random.Range(-eventShakeOther, eventShakeOther) * scale);
            float roll = (int)(UnityEngine.Random.Range(-eventShakeRoll, eventShakeRoll) * scale);
            return eventShake = Quaternion.Euler(-pitch * Degrees, yaw * Degrees, -roll * Degrees);
        }
        private float MinimumPitch => basiliskPhase == 0 ? minPitch : (basiliskPhase == 1 ? -4000f : -7000f) * Degrees;
        private float MaximumPitch => basiliskPhase == 0 ? maxPitch : (basiliskPhase == 1 ? 10000f : 7000f) * Degrees;

        internal void SetBasiliskView(int phase)
        {
            basiliskPhase = phase;
            desiredPitch = Mathf.Clamp(desiredPitch, MinimumPitch, MaximumPitch);
            pitch = Mathf.Clamp(pitch, MinimumPitch, MaximumPitch);
            if (phase == 0)
            {
                swordShakeRemaining = 0f;
                swordShakeAngles = Vector3.zero;
            }
        }

        internal void ShakeBasiliskHit(float seconds, float magnitude)
        {
            swordShakeSeconds = swordShakeRemaining = seconds;
            swordShakeMagnitude = magnitude * Degrees;
        }
        public float OrbitYaw { get; private set; }
        public Vector3 LookAt { get; private set; }
        [Serializable] private sealed class Saved
        {
            public float orbit, yaw, pitch, desired, distance;
            public bool dueling;
            public AutoCenterMode autoCenter;
        }
        public string CaptureCheckpoint() => JsonUtility.ToJson(new Saved
        {
            dueling = dueling, orbit = OrbitYaw, yaw = yaw, pitch = pitch,
            desired = desiredPitch, distance = distance, autoCenter = autoCenterMode
        });
        public void RestoreCheckpoint(string data)
        {
            var row=JsonUtility.FromJson<Saved>(data);
            SetDueling(row.dueling);
            // Older snapshots leave the encounter's reconstructed value in place.
            if (row.autoCenter != AutoCenterMode.Unspecified) autoCenterMode = row.autoCenter;
            positioned=false;
            OrbitYaw=row.orbit; yaw=row.yaw; pitch=row.pitch; desiredPitch=row.desired; distance=row.distance;
            if (enabled) MoveCamera(0);
        }
        public float StandardDistance => normalDistance;
        internal bool Dueling => dueling;
        internal bool Celebrating => celebrating;

        // harry.CelebrateCardSet sets BaseCam to CM_CutScene with the target
        // attached to Harry, SyncPosWithTarget, no SyncRotWithTarget, ZOffset 25,
        // Pitch -6000, Distance 100 and RotStepYaw -12288.
        internal void BeginCelebration()
        {
            if (!player) return;
            celebrating = true;
            celebrateYaw = yaw;
        }

        internal void EndCelebration()
        {
            if (!celebrating) return;
            celebrating = false;
            OrbitYaw = player ? player.eulerAngles.y : OrbitYaw;
            desiredPitch = 0f;
            // yaw/pitch/distance keep the last cut-scene values, so MoveCamera
            // eases back to the standard follow settings (CM_Transition).
        }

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
            controller = player.GetComponent<CharacterController>();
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

        internal void RecenterWhileMoving()
        {
            if (AutoCenterCamera && !dueling && basiliskPhase == 0 &&
                isActiveAndEnabled && view && view.isActiveAndEnabled)
                desiredPitch = -1500f * Degrees;
        }

        public void MouseLook(float dx,float dy)
        {
            // Unity supplies mouse displacement each frame. Convert to the local standard-camera gain.
            if (dueling) return;
            OrbitYaw=Mathf.Repeat(OrbitYaw+dx*rotSpeed*0.5f,360f);
            desiredPitch=Mathf.Clamp(desiredPitch+dy*rotSpeed*0.5f,MinimumPitch,MaximumPitch);
        }

        internal void ApplyWandKeyboardPitch(float baseY, float delta)
        {
            if (dueling) return;
            float fovScale = Hp2.Player.PlayerSettings.FieldOfView * .01111f;
            float pitchDelta = Mathf.Clamp(.5f * baseY * fovScale * delta, -10000f, 10000f);
            if (Hp2.Player.PlayerSettings.InvertMouse) pitchDelta = -pitchDelta;
            desiredPitch = Mathf.Clamp(desiredPitch + pitchDelta * rotSpeed * Degrees, MinimumPitch, MaximumPitch);
        }

        internal void FaceMount(float heading) => OrbitYaw = heading;

        public void Snap()
        {
            positioned=false;
            if(!player) return;
            yaw=OrbitYaw=player.eulerAngles.y;
            pitch=desiredPitch=0f;
            distance=DollyZoomDistance(normalDistance);
            MoveCamera(0f);
        }

        private float DollyZoomDistance(float nominalDistance)
        {
            return !dueling && Hp2.Player.PlayerSettings.DollyZoomCamera
                ? nominalDistance / Mathf.Tan(Hp2.Player.PlayerSettings.FieldOfView * Mathf.Deg2Rad * .5f)
                : nominalDistance;
        }

        internal void SpongifyPitch() => desiredPitch = Mathf.Clamp(-8000f * Degrees, MinimumPitch, MaximumPitch);

        private void LateUpdate()
        {
            if (player && view.enabled) MoveCamera(Time.deltaTime, basiliskPhase == 1);
        }

        public void MoveCamera(float delta) => MoveCamera(delta, false);

        private void MoveCamera(float delta, bool usePreviousPitchForDistance)
        {
            if (celebrating)
            {
                if (delta > 0f) celebrateYaw = Mathf.Repeat(celebrateYaw - 12288f * Degrees * delta, 360f);
                float celebratePitch = -6000f * Degrees;
                var celebrateRotation = Quaternion.Euler(-celebratePitch, celebrateYaw, 0f);
                var celebrateTarget = player.position + Vector3.up * (25f * Metres);
                LookAt = celebrateTarget;
                yaw = OrbitYaw = celebrateYaw;
                pitch = desiredPitch = celebratePitch;
                distance = 100f * Metres;
                transform.SetPositionAndRotation(celebrateTarget + celebrateRotation * Vector3.back * distance, celebrateRotation);
                if (view) view.fieldOfView = Camera.HorizontalToVerticalFieldOfView(
                    Hp2.Player.PlayerSettings.FieldOfView, Mathf.Max(view.aspect, .01f));
                positioned = true;
                return;
            }
            float previousPitch = pitch;
            float alpha=positioned && rotTightness>0 ? Mathf.Min(1f,rotTightness*delta):1f;
            yaw=Mathf.LerpAngle(yaw,OrbitYaw,alpha);
            desiredPitch=Mathf.Clamp(desiredPitch,MinimumPitch,MaximumPitch);
            pitch=Mathf.Lerp(pitch,desiredPitch,alpha);
            var rotation=Quaternion.Euler(-pitch,yaw,0f);
            var center=player.position;
            center.y = groundHeight.Follow(center.y, delta, positioned && controller && controller.isGrounded);
            var target=center+player.rotation*offset;
            var up=target-center;
            if(up.sqrMagnitude>0 && world.Raycast(new Ray(center,up.normalized),out var ceiling,up.magnitude))
                target=ceiling.point-up.normalized*(5f*Metres)+ceiling.normal*Metres;
            LookAt=target;
            // BaseCam updates distance from the current pitch before applying the new rotation.
            float distancePitch = usePreviousPitchForDistance && positioned ? previousPitch : pitch;
            float minimumDistanceScale = basiliskPhase == 0 ? .15f : .05f;
            float distanceScale = distancePitch > 0f
                ? Mathf.Max(minimumDistanceScale, 1f - distancePitch / (10000f * Degrees))
                : 1f;
            float maxDistance = DollyZoomDistance(normalDistance * distanceScale);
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
            if (delta > 0f && swordShakeRemaining > 0f)
            {
                swordShakeRemaining = Mathf.Max(0f, swordShakeRemaining - delta);
                float amount = swordShakeMagnitude * (swordShakeRemaining / swordShakeSeconds);
                swordShakeAngles = new Vector3(UnityEngine.Random.Range(-amount, amount),
                    UnityEngine.Random.Range(-amount, amount), UnityEngine.Random.Range(-amount, amount));
            }
            AppliedEventShake = SampleEventShake();
            transform.SetPositionAndRotation(eye, rotation * Quaternion.Euler(swordShakeAngles) * AppliedEventShake);
            view.fieldOfView=Camera.HorizontalToVerticalFieldOfView(dueling ? 50f : Hp2.Player.PlayerSettings.FieldOfView,
                Mathf.Max(view.aspect,0.01f));
            positioned=true;
        }
    }
}
