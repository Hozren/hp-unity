using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Music;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class ToggleMover : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        public string EventTag { get; private set; }
        private Vector3 basePosition;
        private Vector3 baseRotation;
        private bool smoothGlide, keepRotationDirection;
        private Vector3[] positions, rotations;
        private float[] moveTimes;
        private int lastKey, targetKey, closingFromKey;
        private MeshCollider surface;
        private CharacterController player;
        private MapPreview map;
        private MapMoverAttachments attachments;
        private string finishedEvent;
        private float delay, startAt;
        private float duration, progress;
        internal bool Moving => progress != targetKey;
        private bool opening;
        private bool timed, once, used, loop, loopCanToggle, bumpToOpen;
        private int lastPlayerBump = -2;
        private int bumpOpeningSound, bumpClosingSound, bumpOpenedSound, bumpClosedSound;
        private MapSoundEffects bumpSounds;
        private AudioSource bumpSpeaker;
        private EventAudio eventAudio;
        private static readonly bool VerifySounds =
            System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
        private HashSet<string> controlSources;
        private float closeAt = float.PositiveInfinity, stay;

        private sealed class EventAudio
        {
            internal string Open, Close, Opened, Closed, Ambient, Fail;
            internal float Gain, Pitch, Radius;
            internal AudioSource Cues, Movement;
            internal bool Pending, OpeningMoved;
        }

        [System.Serializable] private sealed class Saved
        {
            public Vector3 location;
            public Quaternion rotation;
            public int target, closingFromKey;
            public float progress, delay, close;
            public bool used, opening, playerTouching, eventSoundPending;
            public List<string> controlSources;
        }
        private MapMoverAttachments Attachments => attachments ??= transform.parent.GetComponent<MapMoverAttachments>();

        public string CaptureCheckpoint()
        {
            var pose = Attachments ? Attachments.NativePose(transform) : new Pose(transform.localPosition, transform.localRotation);
            return JsonUtility.ToJson(new Saved { location=pose.position, rotation=pose.rotation,
                target=targetKey, progress=progress, closingFromKey=closingFromKey, delay=Mathf.Max(0, startAt-Time.time),
                close=float.IsPositiveInfinity(closeAt) ? -1 : Mathf.Max(0,closeAt-Time.time), used=used, opening=opening,
                playerTouching=Time.frameCount - lastPlayerBump <= 1,
                eventSoundPending=eventAudio?.Pending == true,
                controlSources=controlSources == null ? null : new List<string>(controlSources) });
        }
        public void RestoreCheckpoint(string data)
        {
            var saved=JsonUtility.FromJson<Saved>(data);
            SetPose(saved.location, saved.rotation);
            targetKey=saved.target; progress=saved.progress; startAt=Time.time+saved.delay;
            closingFromKey=saved.closingFromKey > 0 ? saved.closingFromKey : Mathf.CeilToInt(saved.progress);
            closeAt=saved.close < 0 ? float.PositiveInfinity : Time.time+saved.close;
            used=saved.used; opening=saved.opening;
            lastPlayerBump = saved.playerTouching ? Time.frameCount : -2;
            controlSources?.Clear();
            if (saved.controlSources != null) controlSources?.UnionWith(saved.controlSources);
            if (eventAudio == null) return;
            StopEventMovementSound();
            eventAudio.Pending = saved.eventSoundPending || (Moving && saved.delay > 0f);
            if (Moving && !eventAudio.Pending && (!Attachments || !Attachments.IsPassive(transform)))
            {
                eventAudio.OpeningMoved = opening && OpeningChangesPose();
                StartEventMovementSound();
            }
        }


        public static ToggleMover Create(UnrealPackage map, PackageExport actor, ActorProperties props, Transform parent)
        {
            var mover = new GameObject(actor.Name).AddComponent<ToggleMover>();
            mover.transform.SetParent(parent, false);
            mover.EventTag = props.Tag;
            mover.finishedEvent = props.Event;
            mover.bumpToOpen = string.Equals(props.InitialState, "BumpOpenTimed", System.StringComparison.OrdinalIgnoreCase);
            mover.timed = mover.bumpToOpen || string.Equals(props.InitialState, "TriggerOpenTimed", System.StringComparison.OrdinalIgnoreCase);
            if (mover.bumpToOpen)
            {
                mover.bumpOpeningSound = props.OpeningSound;
                mover.bumpClosingSound = props.Elevator.ClosingSound;
                mover.bumpOpenedSound = props.Elevator.OpenedSound;
                mover.bumpClosedSound = props.Elevator.ClosedSound;
            }
            if (string.Equals(props.InitialState, "TriggerControl", System.StringComparison.OrdinalIgnoreCase))
                mover.controlSources = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            mover.loop = map.ClassName(actor) == "LoopMover";
            if (!mover.loop && !mover.bumpToOpen) mover.ConfigureEventAudio(map, props);
            mover.loopCanToggle = props.LoopCanToggle;
            mover.once = props.OnceOnly;
            mover.stay = props.StayOpenTime;
            mover.lastKey = props.NumKeys - 1;
            mover.positions = props.Elevator.Positions;
            mover.rotations = props.Elevator.Rotations;
            mover.moveTimes = props.Elevator.MoveTimes;
            mover.delay = props.DelayTime;
            mover.targetKey = mover.loop ? 0 : props.KeyNum;
            mover.progress = mover.targetKey;
            mover.opening = mover.targetKey == mover.lastKey;
            mover.basePosition = props.Elevator.BasePosition ?? props.Position - mover.positions[props.KeyNum];
            mover.baseRotation = props.Elevator.BaseRotation ??
                (props.Elevator.PlacedRotation ?? props.Rotation.eulerAngles) - mover.rotations[props.KeyNum];
            mover.smoothGlide = (props.Elevator.Glide ?? 1) == 1;
            mover.keepRotationDirection = props.Elevator.KeepDirection == true;
            mover.duration = props.MoveTime;
            mover.transform.localPosition = mover.loop ? mover.basePosition + mover.positions[0] : props.Position;
            mover.transform.localRotation = mover.loop ? Quaternion.Euler(mover.baseRotation + mover.rotations[0]) : props.Rotation;
            if (mover.loop && props.LoopStartsMoving) mover.Trigger();
            var closed = !mover.loop && props.KeyNum == 0
                ? new Pose(props.Position, props.Rotation)
                : new Pose(mover.basePosition + mover.positions[0], Quaternion.Euler(mover.baseRotation + mover.rotations[0]));
            mover.surface = MoverBrush.Create(map, actor, props, mover.transform, closed);
            return mover;
        }

        private void Start()
        {
            player = transform.parent.GetComponentInChildren<CharacterController>();
            map = GetComponentInParent<MapPreview>();
        }

        private void SetPose(Vector3 position, Quaternion rotation)
        {
            if (Attachments) Attachments.Move(transform, position, rotation);
            else transform.SetLocalPositionAndRotation(position, rotation);
        }

        internal void PlayerBumped()
        {
            if (!bumpToOpen) return;
            int lastFrame = lastPlayerBump;
            lastPlayerBump = Time.frameCount;
            if (progress == 0f && Time.frameCount - lastFrame > 1) Trigger();
        }

        private void BumpSound(int reference)
        {
            bumpSounds ??= transform.parent.GetComponent<MapSoundEffects>();
            if (!bumpSounds || reference >= 0) return;
            if (!bumpSpeaker)
            {
                bumpSpeaker = gameObject.AddComponent<AudioSource>();
                bumpSpeaker.playOnAwake = false;
                bumpSpeaker.spatialBlend = 1f;
            }
            bumpSounds.PlayAt(bumpSpeaker, reference);
        }

        private void ConfigureEventAudio(UnrealPackage package, ActorProperties props)
        {
            string Key(int reference) => MapSoundEffects.ImportedSoundKey(package, reference);
            var mover = props.Elevator;
            var audio = new EventAudio
            {
                Open = Key(props.OpeningSound),
                Close = Key(mover.ClosingSound),
                Opened = Key(mover.OpenedSound),
                Closed = Key(mover.ClosedSound),
                Ambient = Key(mover.AmbientMove),
                Fail = Key(mover.FailSound),
                Gain = mover.MoverVolume / 128f,
                Pitch = mover.MoverPitch / 64f,
                Radius = mover.MoverRadius * .0254f,
            };
            if (audio.Open != null || audio.Close != null || audio.Opened != null ||
                audio.Closed != null || audio.Ambient != null || audio.Fail != null)
                eventAudio = audio;
        }

        private bool OpeningChangesPose()
        {
            // InterpolateEnd chains the remaining keys. The final interpolation owns OldPos/OldRot.
            int previous = lastKey - 1;
            var start = progress <= previous
                ? new Pose(basePosition + positions[previous], Quaternion.Euler(baseRotation + rotations[previous]))
                : Attachments ? Attachments.NativePose(transform) : new Pose(transform.localPosition, transform.localRotation);
            return start.position != basePosition + positions[lastKey] ||
                start.rotation != Quaternion.Euler(baseRotation + rotations[lastKey]);
        }

        private void StartEventMovementSound()
        {
            if (eventAudio.Ambient == null) return;
            var sounds = transform.parent.GetComponent<MapSoundEffects>();
            if (!sounds) return;
            eventAudio.Movement ??= MapSoundEffects.CreateActorSoundSource(gameObject);
            bool played = sounds.PlayMoverSound(eventAudio.Movement, eventAudio.Ambient, eventAudio.Gain,
                eventAudio.Pitch, eventAudio.Radius, loop: true);
            TraceEventSound("ambient-start", eventAudio.Ambient, played);
        }

        private void StopEventMovementSound()
        {
            if (!eventAudio.Movement || !eventAudio.Movement.clip) return;
            eventAudio.Movement.Stop();
            eventAudio.Movement.clip = null;
            TraceEventSound("ambient-stop", eventAudio.Ambient, true);
        }

        private void EventCue(string stage, string key)
        {
            if (key == null) return;
            var sounds = transform.parent.GetComponent<MapSoundEffects>();
            if (!sounds) return;
            eventAudio.Cues ??= MapSoundEffects.CreateActorSoundSource(gameObject);
            bool played = sounds.PlayMoverSound(eventAudio.Cues, key, eventAudio.Gain, eventAudio.Pitch,
                eventAudio.Radius, loop: false);
            TraceEventSound(stage, key, played);
        }

        private void TraceEventSound(string stage, string key, bool played)
        {
            if (VerifySounds)
                Debug.Log(System.FormattableString.Invariant(
                    $"MOVER AUDIO {name} ({EventTag}) stage={stage} cue={key} played={played} gain={eventAudio.Gain:F4} pitch={eventAudio.Pitch:F4} radius={eventAudio.Radius:F4} time={Time.time:F4}"));
        }

        private void FinishEventSounds()
        {
            StopEventMovementSound();
            if (!opening) EventCue("closed", eventAudio.Closed);
            else if (eventAudio.OpeningMoved) EventCue("opened", eventAudio.Opened);
            else EventCue("fail", eventAudio.Fail);
        }

        public void Trigger(string touchSource = null)
        {
            if (Attachments && Attachments.IsPassive(transform)) return;
            if (controlSources != null)
            {
                if (once && used && progress == lastKey) return;
                if (!controlSources.Add(touchSource ?? string.Empty) || opening) return;
                used = true;
                BeginMove(true, delay);
                return;
            }
            if (loop)
            {
                if (used && !loopCanToggle) return;
                used = true;
                opening = !opening;
                if (opening && progress == targetKey) targetKey++;
                return;
            }
            // TriggerOpenTimed disables its trigger until closing interpolation completes.
            if ((once && used) || (timed && (opening || (!bumpToOpen && Moving)))) return;
            used = true;
            BeginMove(!opening, delay);
        }

        public void Release(string touchSource)
        {
            if (Attachments && Attachments.IsPassive(transform)) return;
            if (controlSources == null || !controlSources.Remove(touchSource) || controlSources.Count != 0) return;
            if (once && used && progress == lastKey) return;
            BeginMove(false, 0f);
        }

        private void BeginMove(bool open, float wait)
        {
            opening = open;
            targetKey = opening ? lastKey : 0;
            if (!opening) closingFromKey = Mathf.CeilToInt(progress);
            startAt = Time.time + wait;
            if (bumpToOpen) BumpSound(opening ? bumpOpeningSound : bumpClosingSound);
            if (eventAudio != null) eventAudio.Pending = true;
        }

        private void Update()
        {
            if (Attachments && Attachments.IsPassive(transform)) return;
            if (Time.time >= closeAt)
            {
                opening = false;
                targetKey = 0;
                closingFromKey = Mathf.CeilToInt(progress);
                closeAt = float.PositiveInfinity;
                if (bumpToOpen) BumpSound(bumpClosingSound);
                if (eventAudio != null) eventAudio.Pending = true;
            }
            if (Time.time < startAt) return;
            float target = targetKey;
            if (eventAudio?.Pending == true)
            {
                eventAudio.Pending = false;
                eventAudio.OpeningMoved = opening && OpeningChangesPose();
                EventCue(opening ? "opening" : "closing", opening ? eventAudio.Open : eventAudio.Close);
                StartEventMovementSound();
                if (progress == target) FinishEventSounds();
            }
            if (progress == target) return;
            bool carry = Attachments ? Attachments.TryGetCarriedRider(transform, player, surface, out var position)
                : PreviewMovement.TryGetPlatformContact(player, surface, out position);
            Vector3 riderPoint = carry ? transform.InverseTransformPoint(position) : Vector3.zero;
            progress = loop
                ? Mathf.MoveTowards(progress, target, Time.deltaTime / Mathf.Max(.005f, duration))
                : AdvanceAcrossKeys(progress, targetKey, Time.deltaTime, duration, moveTimes, closingFromKey);
            int low = Mathf.FloorToInt(progress), high = Mathf.CeilToInt(progress);
            float t = progress-low;
            if (loop)
            {
                low %= lastKey + 1;
                high %= lastKey + 1;
            }
            if (smoothGlide) t = t*t*(3f-2f*t);
            Vector3 positionAtKey = basePosition + Vector3.Lerp(positions[low],positions[high],t);
            Vector3 fromRotation = baseRotation + rotations[low];
            if (keepRotationDirection && low == lastKey && high == 0)
                fromRotation = ElevatorData.WrapStartRotation(fromRotation, rotations[low], rotations[high]);
            SetPose(positionAtKey, Quaternion.Euler(Vector3.Lerp(fromRotation, baseRotation + rotations[high], t)));
            // The MeshCollider only reaches PhysX on the next fixed step unless
            // synced here; the rider's Move and contact ray would otherwise run
            // against last step's pose while the carry target uses this frame's
            // transform - the beat between the two is the standing jitter.
            Physics.SyncTransforms();
            if (carry) PreviewMovement.CarryOnPlatform(player, transform.TransformPoint(riderPoint)-player.transform.position);
            if (loop)
            {
                if (progress == target)
                {
                    if (targetKey > lastKey) progress = targetKey = 0;
                    if (opening) targetKey++;
                    if (map && !string.IsNullOrEmpty(finishedEvent)) map.SendTrigger(finishedEvent);
                }
                return;
            }
            if (eventAudio != null && progress == target) FinishEventSounds();
            if (progress == lastKey)
            {
                if (timed && !once) closeAt = Time.time + stay;
                if (map && !string.IsNullOrEmpty(finishedEvent)) map.SendTrigger(finishedEvent);
            }
            if (bumpToOpen && progress == target) BumpSound(opening ? bumpOpenedSound : bumpClosedSound);
            if (progress == target) Debug.Log($"Mover {name} ({EventTag}) reached key {target} at {transform.localPosition}");
        }

        internal static float AdvanceAcrossKeys(float from, int target, float delta, float defaultTime,
            float[] times, int closingFrom)
        {
            bool forward = target > from;
            while (from != target && delta > 0)
            {
                int edge = forward ? Mathf.FloorToInt(from) + 1 : Mathf.CeilToInt(from) - 1;
                // DoClose uses the starting key's time for its first segment. Subsequent segments use the lower key.
                int index = forward ? edge - 1 : edge == closingFrom - 1 ? closingFrom : edge;
                float interval = times[index] > 0 ? times[index] : defaultTime;
                interval = Mathf.Max(.005f, interval);
                float toEdge = Mathf.Abs(edge - from) * interval;
                if (delta < toEdge) return Mathf.MoveTowards(from, edge, delta / interval);
                from = edge;
                delta -= toEdge;
            }
            return from;
        }
    }
}
