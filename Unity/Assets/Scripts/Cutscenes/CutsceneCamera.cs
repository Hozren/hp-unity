using System;
using System.Globalization;
using System.Collections.Generic;
using Hp2.Models;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Cutscenes
{
    // BaseCam moves the crane and its look-at point independently.
    internal sealed class CutsceneCamera : MonoBehaviour
    {
        internal enum Ease { Between, From, To, Linear }

        internal static float EaseToProgress(float t)
        {
            return t < .70710678f ? 1.171573f * t : 1f - 2f * (1f - t) * (1f - t);
        }

        [Serializable]
        internal sealed class Move
        {
            public Vector3 Start, End, Offset;
            public string ActorName, MarkName, Cue;
            public string[] PathArgs;
            public int PathIndex, Track;
            public bool Relative, StayLocked, MarkRelativeOffset;
            public bool Present, HasCompletion;
            public float Seconds, Elapsed;
            public Ease Curve;
            [NonSerialized] public Transform Actor;
            [NonSerialized] public CutsceneSpline Path;
            [NonSerialized] public double StartTime;
            [NonSerialized] public Action Done;

            internal Move Snapshot(double now)
            {
                var saved = (Move)MemberwiseClone();
                saved.Present = true;
                saved.Elapsed = Mathf.Max(0f, (float)(now - StartTime));
                saved.HasCompletion = Done != null;
                return saved;
            }
        }

        private Camera gameplay, shot;
        private CutsceneMarks marks;
        internal void SetMarks(CutsceneMarks source) => marks = source;
        private bool zooming, zoomEase;
        private double zoomStart;
        private float zoomFrom, zoomTo, zoomSeconds;
        private readonly List<Signal> zoomCues = new List<Signal>();
        private AudioListener gameplayListener, shotListener;
        private bool wasCameraEnabled, wasListenerEnabled;
        private Vector3 lookAt;
        private Move craneMove, targetMove;
        private Transform orbitActor;
        private string orbitActorName;
        private Signal home;
        private float homeTightness;

        private float orbitYawStep, orbitPitchStep;
        private bool orbitStepping;
        private float orbitDistance, orbitYaw, orbitPitch, moveTightness, rotTightness;
        private Color fade, fadeFrom, fadeTo;
        private double fadeStart;
        private float fadeSeconds;
        private readonly List<FadeWait> fadeWaits = new List<FadeWait>();
        private int nextFade;
        private float shakeMagnitude, shakeSeconds;
        private double shakeStart;
        private Quaternion shakeRotation = Quaternion.identity, eventShakeRotation = Quaternion.identity;
        private Hp2.Preview.StandardFollowCamera standardCamera;
        private Signal shake;
        private double clock;
        private Color glow, glowFrom, glowTo;
        private double glowStart;
        private float glowTime;
        private bool glowActive, flashing;
        private Signal flash;

        internal void ViewEffect(Color tint, float seconds, bool flash)
        {
            var previous = this.flash;
            this.flash = null;
            previous?.done?.Invoke();
            glowFrom = glow;
            float intensity = Mathf.Max(tint.a, tint.maxColorComponent);
            glowTo = new Color(tint.r, tint.g, tint.b, intensity);
            glowTime = Mathf.Max(0, seconds);
            glowStart = clock;
            glowActive = true;
            flashing = flash;
        }

        internal bool Captured => shot && shot.enabled;
        internal Camera ActiveCamera => Captured ? shot : gameplay;
        internal Camera ReadyShot => Captured && fadeWaits.Count == 0 && fade.a <= .05f ? shot : null;

        [Serializable] internal sealed class Pose
        {
            public Vector3 position, target;
            public Quaternion rotation;
            public float fov;
            public Move crane, look;
            public Orbit orbit;
            public Zoom zoom;
            public Signal home;
            public float homeTightness;
            public Shake shake;
            public Glow glow;
        }

        [Serializable] internal sealed class Orbit
        {
            public string actor;
            public bool stepping;
            public float distance, yaw, pitch, yawStep, pitchStep, movement, rotation;
        }

        [Serializable] internal sealed class Zoom
        {
            public bool active, ease;
            public float from, to, seconds, elapsed;
            public List<Signal> cues;
        }

        [Serializable] internal sealed class Shake
        {
            public Signal signal;
            public float magnitude, seconds, elapsed;
            public Quaternion rotation;
        }

        [Serializable] internal sealed class Glow
        {
            public Signal signal;
            public Color color, from, to;
            public bool active, flashing;
            public float seconds, elapsed;
        }

        [Serializable] internal sealed class FadeState
        {
            public Color color, from, to;
            public float seconds, elapsed;
            public int lastId;
            public List<FadeWait> waits;
        }

        [Serializable] internal sealed class FadeWait
        {
            public int id;
            public float remaining;
            [NonSerialized] public double due;
        }

        internal FadeState CaptureFade() => new FadeState {
            color = fade, from = fadeFrom, to = fadeTo, seconds = fadeSeconds,
            elapsed = (float)(clock - fadeStart), lastId = nextFade,
            waits = fadeWaits.ConvertAll(wait => new FadeWait {
                id = wait.id, remaining = Mathf.Max(0f, (float)(wait.due - clock))
            })
        };

        internal void RestoreFade(FadeState saved, double now)
        {
            clock = now;
            fadeWaits.Clear();
            fade = saved?.color ?? Color.clear;
            if (saved == null) return;
            fadeFrom = saved.from;
            fadeTo = saved.to;
            fadeSeconds = saved.seconds;
            fadeStart = now - saved.elapsed;
            nextFade = Math.Max(nextFade, saved.lastId);
            if (saved.waits == null) return;
            foreach (var wait in saved.waits)
            {
                if (wait == null || wait.id <= 0) continue;
                nextFade = Math.Max(nextFade, wait.id);
                wait.due = now + wait.remaining;
                fadeWaits.Add(wait);
            }
        }

        internal bool IsFadeActive(int id) => fadeWaits.Exists(wait => wait.id == id);

        [Serializable] internal sealed class Signal
        {
            public bool present;
            public int track;
            public string cue;
            public float remaining;
            [NonSerialized] public double due;
            [NonSerialized] public Action done;

            internal Signal Snapshot(double now) => new Signal {
                present = true, track = track, cue = cue, remaining = Mathf.Max(0f, (float)(due - now))
            };
        }

        internal Pose SavePose() => Captured ? new Pose { position=shot.transform.position,
            rotation=shot.transform.rotation * Quaternion.Inverse(eventShakeRotation), target=lookAt, fov=shot.fieldOfView,
            crane=craneMove?.Snapshot(clock), look=targetMove?.Snapshot(clock),
            home=home?.Snapshot(clock), homeTightness=homeTightness,
            zoom=zooming || zoomCues.Count > 0 ? new Zoom {
                active=zooming, ease=zoomEase, from=zoomFrom, to=zoomTo, seconds=zoomSeconds,
                elapsed=(float)(clock - zoomStart), cues=zoomCues.ConvertAll(signal => signal.Snapshot(clock))
            } : null,
            shake=shake == null ? null : new Shake {
                signal=shake.Snapshot(clock), magnitude=shakeMagnitude, seconds=shakeSeconds,
                elapsed=(float)(clock - shakeStart), rotation=shakeRotation
            },
            glow=glowActive || glow.a > 0f ? new Glow {
                signal=flash?.Snapshot(clock), color=glow, from=glowFrom, to=glowTo, active=glowActive,
                flashing=flashing, seconds=glowTime, elapsed=(float)(clock - glowStart)
            } : null,
            orbit=orbitActor ? new Orbit {
                actor=orbitActorName, stepping=orbitStepping, distance=orbitDistance, yaw=orbitYaw, pitch=orbitPitch,
                yawStep=orbitYawStep, pitchStep=orbitPitchStep, movement=moveTightness, rotation=rotTightness
            } : null } : null;

        internal bool RestorePose(Pose pose, UnrealPackage map, CutActorRegistry models, double now,
            Func<int, string, Action> reconnect)
        {
            if (!Capture()) return false;
            clock = now;
            if (pose != null && pose.fov > 0f)
            {
                eventShakeRotation = Quaternion.identity;
                shot.transform.SetPositionAndRotation(pose.position, pose.rotation);
                shot.fieldOfView=pose.fov;
                lookAt=pose.target;
                craneMove = RestoreMove(pose.crane, map, models, reconnect);
                targetMove = RestoreMove(pose.look, map, models, reconnect);
                home = RestoreSignal(pose.home, reconnect);
                homeTightness = pose.homeTightness;
                if (home != null && gameplay.TryGetComponent<Hp2.Preview.StandardFollowCamera>(out var follow))
                    follow.Snap();
                RestoreZoom(pose.zoom, reconnect);
                RestoreEffects(pose.shake, pose.glow, reconnect);
                orbitActor = null;
                var orbit = pose.orbit;
                if (!string.IsNullOrEmpty(orbit?.actor) && models &&
                    models.TryFindCameraTarget(orbit.actor, out var model))
                {
                    orbitActor = model.transform.parent;
                    orbitActorName = orbit.actor;
                    orbitStepping = orbit.stepping;
                    orbitDistance = orbit.distance;
                    orbitYaw = orbit.yaw;
                    orbitPitch = orbit.pitch;
                    orbitYawStep = orbit.yawStep;
                    orbitPitchStep = orbit.pitchStep;
                    moveTightness = orbit.movement;
                    rotTightness = orbit.rotation;
                }
            }
            return true;
        }

        private Signal RestoreSignal(Signal signal, Func<int, string, Action> reconnect)
        {
            if (signal == null || !signal.present) return null;
            signal.due = clock + signal.remaining;
            signal.done = reconnect(signal.track, signal.cue);
            return signal;
        }

        private void RestoreZoom(Zoom zoom, Func<int, string, Action> reconnect)
        {
            zoomCues.Clear();
            zooming = zoom != null && zoom.active;
            if (zoom == null) return;
            zoomEase = zoom.ease;
            zoomFrom = zoom.from;
            zoomTo = zoom.to;
            zoomSeconds = zoom.seconds;
            zoomStart = clock - zoom.elapsed;
            if (zoom.cues == null) return;
            foreach (var saved in zoom.cues)
            {
                var cue = RestoreSignal(saved, reconnect);
                if (cue != null) zoomCues.Add(cue);
            }
        }

        private void RestoreEffects(Shake savedShake, Glow savedGlow, Func<int, string, Action> reconnect)
        {
            shake = RestoreSignal(savedShake?.signal, reconnect);
            shakeRotation = shake == null ? Quaternion.identity : savedShake.rotation;
            if (shake != null)
            {
                shakeMagnitude = savedShake.magnitude;
                shakeSeconds = savedShake.seconds;
                shakeStart = clock - savedShake.elapsed;
            }
            flash = RestoreSignal(savedGlow?.signal, reconnect);
            glow = savedGlow?.color ?? Color.clear;
            glowActive = savedGlow != null && savedGlow.active;
            if (!glowActive) return;
            glowFrom = savedGlow.from;
            glowTo = savedGlow.to;
            flashing = savedGlow.flashing;
            glowTime = savedGlow.seconds;
            glowStart = clock - savedGlow.elapsed;
        }

        private Move RestoreMove(Move move, UnrealPackage map, CutActorRegistry models, Func<int, string, Action> reconnect)
        {
            if (move == null || !move.Present) return null;
            move.Done = move.HasCompletion ? reconnect(move.Track, move.Cue) : null;
            if (move.PathArgs is { Length: > 0 } &&
                !CutsceneSpline.TryCreate(map, move.PathArgs, move.PathIndex, out move.Path))
            {
                move.Done?.Invoke();
                return null;
            }
            if (!string.IsNullOrEmpty(move.ActorName) && models &&
                models.TryFindCameraTarget(move.ActorName, out var model))
                move.Actor = model.transform.parent;
            move.StartTime = clock - move.Elapsed;
            return move;
        }

        internal bool Capture()
        {
            if (Captured) return true;
            var controller = GetComponentInChildren<CharacterController>(true);
            gameplay = controller ? controller.GetComponentInChildren<Camera>(true) : null;
            if (!gameplay) return false;
            if (!shot)
            {
                var rig = new GameObject("BaseCam");
                rig.transform.SetParent(transform, false);
                rig.SetActive(false);
                shot = rig.AddComponent<Camera>();
                Hp2.Rendering.Hp2PostEffect.Ensure(shot);
                shotListener = rig.AddComponent<AudioListener>();
            }
            shot.CopyFrom(gameplay);
            if (gameplay.TryGetComponent<Skybox>(out var sky))
            {
                if (!shot.TryGetComponent<Skybox>(out var background)) background = shot.gameObject.AddComponent<Skybox>();
                background.material = sky.material;
            }
            eventShakeRotation = Quaternion.identity;
            standardCamera = gameplay.GetComponent<Hp2.Preview.StandardFollowCamera>();
            var fromGameplay = standardCamera ? standardCamera.AppliedEventShake : Quaternion.identity;
            shot.transform.SetPositionAndRotation(gameplay.transform.position, gameplay.transform.rotation * Quaternion.Inverse(fromGameplay));
            lookAt = shot.transform.position + shot.transform.forward;
            wasCameraEnabled = gameplay.enabled;
            gameplayListener = gameplay.GetComponent<AudioListener>();
            wasListenerEnabled = gameplayListener && gameplayListener.enabled;
            gameplay.enabled = false;
            if (gameplayListener) gameplayListener.enabled = false;
            shotListener.enabled = wasListenerEnabled;
            shot.enabled = true;
            shot.gameObject.SetActive(true);
            return true;
        }

        internal void Release()
        {
            if (!Captured) return;
            shot.enabled = false;
            shot.gameObject.SetActive(false);
            if (gameplay)
            {
                if (wasCameraEnabled && gameplay.TryGetComponent<Hp2.Preview.StandardFollowCamera>(out var follow))
                    follow.Snap();
                gameplay.enabled = wasCameraEnabled;
            }
            if (gameplayListener) gameplayListener.enabled = wasListenerEnabled;
            var returning = home;
            home = null;
            returning?.done?.Invoke();
            zooming = false;
            foreach (var cue in zoomCues) cue.done?.Invoke();
            zoomCues.Clear();
            ReplaceMove(ref craneMove, null);
            ReplaceMove(ref targetMove, null);
            orbitActor = null;

            var shaking = shake;
            shake = null;
            shaking?.done?.Invoke();
            shakeRotation = eventShakeRotation = Quaternion.identity;

        }

        private void OnDisable() => Release();

        private static bool Number(string text, out float result)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out result)
                && !float.IsNaN(result) && !float.IsInfinity(result);
        }

        internal bool Command(UnrealPackage map, string[] words, CutsceneMarks marks, CutActorRegistry models, Action done,
            int track, string cue)
        {
            if (words.Length < 2) return false;
            if (!Captured) return false;
            bool target = words[1].Equals("Target", StringComparison.OrdinalIgnoreCase);
            int op = target ? 2 : 1;
            if (words.Length <= op) return false;
            string action = words[op].ToLowerInvariant();
            if (action == "flytounlocked" && words.Length == op + 1)
            {
                // HPawn disables the selected FlyTo controller at its current position.
                if (target) ReplaceMove(ref targetMove, null);
                else ReplaceMove(ref craneMove, null);
                done();
                return true;
            }
            if (!target && action == "gohome")
            {
                if (!gameplay.TryGetComponent<Hp2.Preview.StandardFollowCamera>(out var follow)) return false;
                follow.Snap();
                orbitActor = null;
                ReplaceMove(ref craneMove, null);
                ReplaceMove(ref targetMove,
                    new Move { Start = lookAt, End = follow.LookAt, Seconds = 1, StartTime = clock, Curve = Ease.To });
                zoomFrom = Camera.VerticalToHorizontalFieldOfView(shot.fieldOfView, shot.aspect);
                zoomTo = Camera.VerticalToHorizontalFieldOfView(gameplay.fieldOfView, gameplay.aspect);
                zoomStart = clock;
                zoomSeconds = 1;
                zoomEase = zooming = true;
                homeTightness = .1f;
                var previous = home;
                home = new Signal { track = track, cue = cue, done = done };
                previous?.done?.Invoke();
                return true;
            }
            if (!target && action == "fov")
            {
                float angle = 90, seconds = 0;
                bool ease = false;
                for (int i = op + 1; i < words.Length; i++)
                {
                    if (words[i].Equals("EaseTo", StringComparison.OrdinalIgnoreCase)) { ease = true; continue; }
                    string[] pair = words[i].Split('=');
                    if (pair.Length != 2 || !Number(pair[1], out float value)) return false;
                    if (pair[0].Equals("Angle", StringComparison.OrdinalIgnoreCase)) angle = value;
                    else if (pair[0].Equals("Time", StringComparison.OrdinalIgnoreCase)) seconds = value;
                    else return false;
                }
                zoomFrom = Camera.VerticalToHorizontalFieldOfView(shot.fieldOfView, shot.aspect);
                zoomTo = angle;
                zoomStart = clock;
                zoomSeconds = Mathf.Max(0, seconds);
                zoomEase = ease;
                zooming = true;
                zoomCues.Add(new Signal { track = track, cue = cue, done = done, due = clock + zoomSeconds });
                Advance(clock);
                return true;
            }
            if (!target && action == "flash")
            {
                Color color = Color.white;
                float seconds = .25f;
                for (int i = op + 1; i < words.Length; i++)
                {
                    string[] pair = words[i].Split('=');
                    if (pair.Length != 2) return false;
                    // The original Polyjuice scene supplies an empty blue channel.
                    float value = 0f;
                    if (pair[1].Length != 0 && !Number(pair[1], out value)) return false;
                    float channel = Mathf.Clamp01(value / 255f);
                    switch (pair[0].ToLowerInvariant())
                    {
                        case "a": color.a = channel; break;
                        case "r": color.r = channel; break;
                        case "g": color.g = channel; break;
                        case "b": color.b = channel; break;
                        case "time": seconds = value; break;
                        default: return false;
                    }
                }
                ViewEffect(color, seconds, true);
                glowTo.a = color.a;
                flash = new Signal { track = track, cue = cue, done = done };
                return true;
            }
            if (!target && action == "shake")
            {
                // BaseCam only interprets named arguments, including in "shake 2".
                float magnitude = 100, seconds = .5f;
                for (int i = op + 1; i < words.Length; i++)
                {
                    string[] pair = words[i].Split('=');
                    if (pair.Length != 2 || !Number(pair[1], out float value) || value < 0) continue;
                    if (pair[0].Equals("Magnitude", StringComparison.OrdinalIgnoreCase)) magnitude = value;
                    else if (pair[0].Equals("Time", StringComparison.OrdinalIgnoreCase)) seconds = value;
                }
                shakeMagnitude = magnitude * (360f / 65536f);
                shakeSeconds = seconds;
                shakeStart = clock;
                var previous = shake;
                shake = new Signal { track = track, cue = cue, done = done };
                previous?.done?.Invoke();
                Advance(clock);
                return true;
            }
            if (target && action.StartsWith("attachedto=", StringComparison.Ordinal))
            {
                string anchorName = words[op].Substring(11);
                var attachment = new Move { Relative = true, StayLocked = true, StartTime = clock, Done = done,
                    Track = track, Cue = cue };
                Quaternion anchorRotation = Quaternion.identity;
                if (models && models.TryFindCameraTarget(anchorName, out var subject))
                {
                    attachment.Actor = subject.transform.parent;
                    attachment.ActorName = anchorName;
                }
                else
                {
                    if (!marks.TryPose(anchorName, out attachment.End, out anchorRotation, out bool followsMover)) return false;
                    if (followsMover)
                    {
                        attachment.MarkName = anchorName;
                        attachment.MarkRelativeOffset = true;
                    }
                }
                for (int i = op + 1; i < words.Length; i++)
                {
                    var pair = words[i].Split('=');
                    if (pair.Length != 2 || !Number(pair[1], out float distance)) return false;
                    switch (pair[0].ToLowerInvariant())
                    {
                        case "x": attachment.Offset.z = distance * .0254f; break;
                        case "y": attachment.Offset.x = distance * .0254f; break;
                        case "z": attachment.Offset.y = distance * .0254f; break;
                        default: return false;
                    }
                }
                if (!attachment.Actor && !attachment.MarkRelativeOffset) attachment.Offset = anchorRotation * attachment.Offset;
                ReplaceMove(ref targetMove, attachment);
                Advance(clock);
                return true;
            }
            if (!target && action == "locked" && targetMove != null && targetMove.Actor)
            {
                float distance = Vector3.Distance(shot.transform.position, lookAt), yaw = 0, pitch = 0;
                float movement = 0, rotationRate = 0, yawStep = 0, pitchStep = 0;
                bool hasYaw = false, hasPitch = false, stepping = false;
                for (int i = op + 1; i < words.Length; i++)
                {
                    var pair = words[i].Split('=');
                    if (pair.Length != 2 || !Number(pair[1], out float value)) return false;
                    switch (pair[0].ToLowerInvariant())
                    {
                        case "distance": distance = value * .0254f; break;
                        case "yaw": yaw = value; hasYaw = true; break;
                        case "pitch": pitch = -value; hasPitch = true; break;
                        case "yawstep": yawStep = value; stepping = true; break;
                        case "pitchstep": pitchStep = -value; stepping = true; break;
                        case "movetightness": movement = value; break;
                        case "rottightness": rotationRate = value; break;
                        default: return false;
                    }
                }
                orbitActor = targetMove.Actor;
                orbitActorName = targetMove.ActorName;
                orbitDistance = distance;
                orbitStepping = stepping;
                orbitYawStep = yawStep;
                orbitPitchStep = pitchStep;
                orbitYaw = stepping && !hasYaw ? shot.transform.eulerAngles.y : yaw;
                orbitPitch = stepping && !hasPitch ? shot.transform.eulerAngles.x : pitch;
                moveTightness = movement;
                rotTightness = rotationRate;
                ReplaceMove(ref craneMove, null);
                done();
                return true;
            }
            if (action == "followspline")
            {
                if (!CutsceneSpline.TryCreate(map, words, op + 1, out var spline)) return false;
                var pathMove = new Move { Path = spline, PathArgs = words, PathIndex = op + 1, Seconds = spline.Duration,
                    StartTime = clock, Done = spline.HasDestination ? done : null, Track = track, Cue = cue };
                if (target) ReplaceMove(ref targetMove, pathMove);
                else { orbitActor = null; ReplaceMove(ref craneMove, pathMove); }
                if (!spline.HasDestination) done();
                Advance(clock);
                return true;
            }
            if ((action != "flyto" && action != "teleport") || words.Length <= op + 1) return false;

            string name = words[op + 1];
            Transform actor = null;
            Vector3 point;
            Quaternion rotation;
            bool followsMark = false;
            if (models && models.TryFindCameraTarget(name, out var character))
            {
                actor = character.transform.parent;
                point = actor.position;
                rotation = actor.rotation;
            }
            else if (!marks.TryPose(name, out point, out rotation, out followsMark))
            {
                if (action != "flyto") return false;
                // HPawn.CutCommand_FlyTo sends its completion cue even when the named actor is absent.
                if (target) ReplaceMove(ref targetMove, null);
                else { ReplaceMove(ref craneMove, null); orbitActor = null; }
                Debug.LogWarning("Camera FlyTo could not find " + name);
                done();
                return true;
            }

            var move = new Move { Start = target ? lookAt : shot.transform.position, End = point,
                Actor = actor, ActorName = actor ? name : null, StartTime = clock, Done = done, Track = track, Cue = cue };
            float speed = 0;
            bool snap = action == "teleport", fixedOffset = false;
            for (int i = op + 2; i < words.Length; i++)
            {
                string option = words[i].ToLowerInvariant();
                switch (option)
                {
                    case "snap": snap = true; continue;
                    case "l": case "linear": move.Curve = Ease.Linear; continue;
                    case "ef": case "easefrom": move.Curve = Ease.From; continue;
                    case "et": case "easeto": move.Curve = Ease.To; continue;
                    case "easebetween": move.Curve = Ease.Between; continue;
                    case "sl": case "staylocked": move.StayLocked = true; continue;
                    case "fixed": fixedOffset = true; continue;
                    case "rel": case "relative": move.Relative = true; continue;
                }
                string[] pair = option.Split('=');
                // HPawn.CutCommand_FlyTo ignores unknown options, including "easto" in DuelSnake.
                if (pair.Length != 2 || !(pair[0] == "time" || pair[0] == "speed" ||
                    pair[0] == "x" || pair[0] == "y" || pair[0] == "z")) continue;
                if (!Number(pair[1], out float value)) return false;
                switch (pair[0])
                {
                    case "time": move.Seconds = value; break;
                    case "speed": speed = value * .0254f; break;
                    case "x": move.Offset.z = value * .0254f; break;
                    case "y": move.Offset.x = value * .0254f; break;
                    case "z": move.Offset.y = value * .0254f; break;
                    default: return false;
                }
            }
            if (followsMark)
            {
                move.MarkName = name;
                move.MarkRelativeOffset = move.Relative && !fixedOffset;
                if (!fixedOffset && !move.MarkRelativeOffset) move.Offset = rotation * move.Offset;
            }
            else
            {
                if (!fixedOffset) move.Offset = rotation * move.Offset;
                if (!actor && move.Relative) move.Offset = rotation * move.Offset;
            }
            if (speed > 0) move.Seconds = Vector3.Distance(move.Start, point) / speed;
            if (snap) move.Seconds = 0;
            if (target) ReplaceMove(ref targetMove, move);
            else { orbitActor = null; ReplaceMove(ref craneMove, move); }
            Advance(clock);
            return true;
        }

        private static void ReplaceMove(ref Move current, Move next)
        {
            var done = current?.Done;
            current = next;
            done?.Invoke();
        }

        internal bool StartFade(string[] words, bool fadingOut, out int id)
        {
            id = 0;
            var end = fadingOut ? Color.black : Color.clear;
            float seconds = 1;
            for (int i = 2; i < words.Length; i++)
            {
                if (i == 2 && Number(words[i], out float positionalTime)) { seconds = positionalTime; continue; }
                string[] pair = words[i].ToLowerInvariant().Split('=');
                if (pair.Length != 2 || !Number(pair[1], out float value)) return false;
                if (pair[0] == "time") { seconds = value; continue; }
                // BaseCam accepts channel arguments on FadeIn but only uses them on FadeOut.
                if (!fadingOut && (pair[0] == "r" || pair[0] == "g" || pair[0] == "b" || pair[0] == "a")) continue;
                float channel = Mathf.Clamp01(value / 255f);
                switch (pair[0])
                {
                    case "r": end.r = channel; break;
                    case "g": end.g = channel; break;
                    case "b": end.b = channel; break;
                    case "a": end.a = channel; break;
                    default: return false;
                }
            }
            fadeFrom = fade;
            if (!fadingOut && !flashing && glow.a > 0f)
            {
                fadeFrom = Color.Lerp(fadeFrom, glow, glow.a);
                glow = Color.clear;
                glowActive = false;
            }
            fadeTo = end;
            fadeStart = clock;
            fadeSeconds = Mathf.Max(0, seconds);
            id = ++nextFade;
            fadeWaits.Add(new FadeWait { id = id, due = clock + fadeSeconds });
            Advance(clock);
            return true;
        }

        internal void Advance(double now)
        {
            float elapsed = Mathf.Max(0, (float)(now - clock));
            clock = now;
            if (zooming && Captured)
            {
                float t = zoomSeconds == 0 ? 1 : Mathf.Clamp01((float)(now - zoomStart) / zoomSeconds);
                float angle = Mathf.Lerp(zoomFrom, zoomTo, zoomEase ? EaseToProgress(t) : t);
                shot.fieldOfView = Camera.HorizontalToVerticalFieldOfView(Mathf.Clamp(angle, 1, 179), shot.aspect);
                zooming = t < 1;
            }
            for (int i = zoomCues.Count - 1; i >= 0; i--)
            {
                var cue = zoomCues[i];
                if (now < cue.due) continue;
                zoomCues.RemoveAt(i);
                cue.done?.Invoke();
            }
            if (glowActive)
            {
                float t = glowTime == 0 ? 1.5f : (float)(now - glowStart) / glowTime;
                float factor = flashing ? (t < .5f ? 2f * t : Mathf.Max(0, 1.5f - t)) : Mathf.Clamp01(t);
                glow = Color.Lerp(glowFrom, glowTo, factor);
                glowActive = flashing ? t < 1.5f : t < 1f;
                if (!glowActive && flash != null)
                {
                    var complete = flash;
                    flash = null;
                    complete.done?.Invoke();
                }
            }
            if (fadeWaits.Count > 0)
            {
                float progress = fadeSeconds == 0f ? 1f : Mathf.Clamp01((float)(now - fadeStart) / fadeSeconds);
                fade = Color.Lerp(fadeFrom, fadeTo, progress);
                fadeWaits.RemoveAll(wait => now >= wait.due);
            }
            if (!Captured) return;
            shot.transform.rotation *= Quaternion.Inverse(shakeRotation * eventShakeRotation);
            eventShakeRotation = Quaternion.identity;
            shakeRotation = Quaternion.identity;
            if (craneMove != null) shot.transform.position = Sample(ref craneMove, now);
            if (targetMove != null) lookAt = Sample(ref targetMove, now);
            if (home != null)
            {
                homeTightness += elapsed * 4;
                shot.transform.position = Vector3.Lerp(shot.transform.position, gameplay.transform.position, Mathf.Min(1, homeTightness * elapsed));
                if (Vector3.Distance(shot.transform.position, gameplay.transform.position) <= .01f * .0254f)
                {
                    var complete = home;
                    home = null;
                    complete.done?.Invoke();
                }
            }
            if (orbitActor)
            {
                orbitYaw += orbitYawStep * elapsed;
                orbitPitch += orbitPitchStep * elapsed;
                Quaternion orientation = Quaternion.Euler(orbitPitch, orbitStepping ? orbitYaw : orbitActor.eulerAngles.y + orbitYaw, 0);
                Vector3 point = lookAt - orientation * Vector3.forward * orbitDistance;
                float fraction = moveTightness > 0 ? 1f - Mathf.Exp(-moveTightness * elapsed) : 1f;
                shot.transform.position = Vector3.Lerp(shot.transform.position, point, fraction);
            }
            Vector3 forward = lookAt - shot.transform.position;
            if (forward.sqrMagnitude > .000001f)
                shot.transform.rotation = Quaternion.Slerp(shot.transform.rotation, Quaternion.LookRotation(forward),
                    orbitActor && rotTightness > 0 ? 1f - Mathf.Exp(-rotTightness * elapsed) : 1f);
            if (shake != null)
            {
                float t = (float)(now - shakeStart);
                if (t < shakeSeconds)
                {
                    float amplitude = shakeMagnitude * (1f - t / shakeSeconds);
                    shakeRotation = Quaternion.Euler(amplitude * Mathf.Sin(t * 43f), amplitude * Mathf.Sin(t * 57f), 0);
                    shot.transform.rotation *= shakeRotation;
                }
                else
                {
                    var complete = shake;
                    shake = null;
                    complete.done?.Invoke();
                }
            }
            if (Captured && standardCamera)
            {
                eventShakeRotation = standardCamera.SampleEventShake();
                shot.transform.rotation *= eventShakeRotation;
            }
        }

        private Vector3 Sample(ref Move move, double now)
        {
            if (move.Path != null)
            {
                float time = (float)(now - move.StartTime);
                var point = move.Path.Sample(time, out _);
                if (time >= move.Seconds && !move.Path.Loop)
                {
                    var complete = move.Done;
                    move = null;
                    complete?.Invoke();
                }
                return point;
            }
            float t = move.Seconds <= 0f ? 1f : Mathf.Clamp01((float)(now - move.StartTime) / move.Seconds);
            float blend = t;
            switch (move.Curve)
            {
                case Ease.Between:
                    blend = t < .5f ? 2f * t * t : 1f - 2f * (1f - t) * (1f - t);
                    break;
                case Ease.From:
                    blend = t < .29289322f ? 2f * t * t : 1.171573f * t - .171573f;
                    break;
                case Ease.To:
                    blend = EaseToProgress(t);
                    break;
            }
            Vector3 destination = move.Actor ? move.Actor.position : move.End;
            var offset = move.Actor && move.Relative ? move.Actor.rotation * move.Offset : move.Offset;
            if (marks != null && !string.IsNullOrEmpty(move.MarkName) &&
                marks.TryPose(move.MarkName, out var position, out var rotation))
            {
                destination = position;
                if (move.MarkRelativeOffset) offset = rotation * move.Offset;
            }
            destination += offset;
            Vector3 value = Vector3.Lerp(move.Start, destination, blend);
            if (t >= 1f)
            {
                var done = move.Done;
                move.Done = null;
                if (!move.StayLocked) move = null;
                done?.Invoke();
            }
            return value;
        }

        private void OnGUI()
        {
            if ((glow.a <= 0f && fade.a <= 0f) || Event.current.type != EventType.Repaint) return;
            Color previous = GUI.color;
            int depth = GUI.depth;
            GUI.depth = -1000;
            var screen = new Rect(0, 0, Screen.width, Screen.height);
            if (glow.a > 0f) { GUI.color = glow; GUI.DrawTexture(screen, Texture2D.whiteTexture); }
            if (fade.a > 0f) { GUI.color = fade; GUI.DrawTexture(screen, Texture2D.whiteTexture); }
            GUI.color = previous;
            GUI.depth = depth;
        }
    }
}
