using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Cutscenes
{
    internal sealed class CutsceneWalking
    {
        [Serializable]
        internal sealed class Motion
        {
            [NonSerialized] public CharacterModel Model;
            [NonSerialized] public Transform Actor;
            [NonSerialized] public CharacterController Player;
            public string ActorName;
            public int Id;
            public List<Vector3> Waypoints = new List<Vector3>();
            public float Speed, SegmentTime, PendingDistance, LandingWait;
            public int Next;
            public string Idle;
            public bool WalkFacingInitialized;
        }

        [Serializable]
        internal sealed class Snapshot
        {
            public List<Motion> motions;
            public int lastId;
        }

        private readonly UnrealPackage map;
        private readonly CutsceneMarks marks;
        private readonly CutActorRegistry actors;
        private readonly CutsceneActorPaths actorPaths;
        private readonly CutsceneFacing facing;
        private readonly Transform root;
        private readonly List<Motion> moving = new List<Motion>();
        private readonly Dictionary<string, UnrealPackage> packages = new Dictionary<string, UnrealPackage>(StringComparer.OrdinalIgnoreCase);
        private double previous = double.NaN;
        private int nextId;

        public CutsceneWalking(UnrealPackage map, CutsceneMarks marks, CutActorRegistry actors,
            CutsceneActorPaths actorPaths, CutsceneFacing facing, Transform root)
        {
            this.map = map;
            this.marks = marks;
            this.actors = actors;
            this.actorPaths = actorPaths;
            this.facing = facing;
            this.root = root;
        }

        public void Stop(CharacterModel model, bool resumeIdle = true)
        {
            if (resumeIdle)
                foreach (var motion in moving)
                    if (motion.Model == model && !string.IsNullOrEmpty(motion.Idle))
                        model.PlaySequence(motion.Idle,true);
            moving.RemoveAll(m => m.Model == model);
        }

        internal bool IsActive(int id) => moving.Exists(move => move.Id == id);

        public bool Start(string[] words, out int id)
        {
            id = 0;
            if (words.Length < 3) return false;
            bool run = words[1].Equals("RunTo", StringComparison.OrdinalIgnoreCase);
            if (!run && !words[1].Equals("WalkTo", StringComparison.OrdinalIgnoreCase)) return false;
            if (!actors || !actors.TryFind(words[0], out var model)) return false;
            var move = new Motion { Model = model, Actor = model.transform.parent, ActorName = words[0] };
            bool playerActor = actors.IsPlayer(words[0]);
            if (playerActor)
                move.Player = root.GetComponentInChildren<CharacterController>();
            float requestedSpeed = 0f;
            for (int i = 2; i < words.Length; i++)
            {
                if (words[i].StartsWith("speed=", StringComparison.OrdinalIgnoreCase))
                {
                    if (!float.TryParse(words[i].Substring(6), NumberStyles.Float, CultureInfo.InvariantCulture,
                        out requestedSpeed) || float.IsNaN(requestedSpeed) || float.IsInfinity(requestedSpeed) ||
                        requestedSpeed < 0f) return false;
                    continue;
                }
                if (move.Waypoints.Count == 5) return false;
                if (actors.TryFind(words[i], out var target)) move.Waypoints.Add(target.transform.parent.position);
                else if (marks.TryPosition(words[i], out var point)) move.Waypoints.Add(point);
                else return false;
            }
            if (move.Waypoints.Count == 0 || !ReadSettings(move, run, requestedSpeed, out var clip, out float rate))
                return false;
            moving.RemoveAll(old => old.Actor == move.Actor);
            // Pawn.DoMoveTo replaces stateTurningTo. A permanent turn uses a separate controller.
            if (!playerActor) facing.BeginNpcWalk(move.Actor);
            move.WalkFacingInitialized = true;
            if (model.UsesGroundMotion) actorPaths.Stop(move.Actor);
            model.SetSurfaceContact(true);
            if (!string.IsNullOrEmpty(clip)) model.PlaySequence(clip, true, rate, 1f);
            if (move.Player)
            {
                move.Actor.position = move.Player.transform.position;
                model.UseWalkingPlayerCylinder(move.Player.height * .5f);
            }
            StartSegment(move);
            move.Id = id = ++nextId;
            moving.Add(move);
            return true;
        }

        private bool ReadSettings(Motion move, bool run, float requested, out string clip, out float rate)
        {
            clip = null;
            rate = 1f;
            var actor = Array.Find(map.Exports, e => e.Name.Equals(move.Actor.name, StringComparison.OrdinalIgnoreCase));
            if (actor == null) return false;
            var props = ActorProperties.Read(map, actor);
            float? modeSpeed = run ? props.GroundRunSpeed : props.GroundWalkSpeed;
            float? ground = props.GroundSpeed;
            clip = run ? props.RunAnimName : props.WalkAnimName;
            move.Idle = props.IdleAnimName;
            var p = map;
            int index = actor.ClassIndex;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (index != 0)
            {
                PackageExport cls;
                if (index > 0) cls = p.Exports[index - 1];
                else
                {
                    var import = p.Imports[-index - 1];
                    string owner = p.ObjectName(import.OuterIndex);
                    if (Path.GetFileName(owner) != owner) return false;
                    if (!packages.TryGetValue(owner, out p))
                    {
                        string path = UnrealPackage.FindFile(Path.Combine(Path.GetDirectoryName(map.Path), "../System", owner + ".u"));
                        if (path == null) break;
                        packages.Add(owner, p = UnrealPackage.Open(path));
                    }
                    cls = Array.Find(p.Exports, e => e.ClassIndex == 0 && e.Name.Equals(import.Name, StringComparison.OrdinalIgnoreCase));
                }
                if (cls == null || !seen.Add(p.Path + "|" + cls.Name)) break;
                if (!modeSpeed.HasValue && TaggedDefaults.TryFloat(p, cls, run ? "GroundRunSpeed" : "GroundWalkSpeed", out float value))
                    modeSpeed = value;
                if (!ground.HasValue && TaggedDefaults.TryFloat(p, cls, "GroundSpeed", out float speed)) ground = speed;
                if (clip == null) TaggedDefaults.TryName(p, cls, run ? "RunAnimName" : "WalkAnimName", out clip);
                if (move.Idle == null) TaggedDefaults.TryName(p, cls, "IdleAnimName", out move.Idle);
                index = cls.SuperIndex;
            }
            float normalSpeed = modeSpeed.GetValueOrDefault() > 0f ? modeSpeed.Value : ground.GetValueOrDefault();
            move.Speed = (requested > 0 ? requested : normalSpeed) * .0254f;
            if (requested > 0 && modeSpeed.GetValueOrDefault() > 0) rate = requested / modeSpeed.Value;
            return move.Speed > 0;
        }

        private static readonly bool traceDetail =
            System.Environment.GetEnvironmentVariable("HP2_PAWN_DETAIL") != null;
        // Player RunTo/WalkTo previously kept the raw mark height. The controller moves with
        // no gravity during a cutscene, so the playable Harry could run a metre above the
        // floor. Resolve the mark against the map just like WalkingDestination does for NPCs.
        private static bool ResolveFloor(Vector3 mark, out float floorY)
        {
            var origin = new Vector3(mark.x, mark.y + 2f, mark.z);
            if (CharacterModel.TryNearestFloor(origin, 8f, out var floor))
            {
                floorY = origin.y - floor.distance;
                return true;
            }
            floorY = 0f;
            return false;
        }

        private static void StartSegment(Motion move)
        {
            Vector3 raw = move.Waypoints[move.Next];
            if (!move.Player && !move.Model.UsesGroundMotion)
                move.Waypoints[move.Next] = move.Model.WalkingDestination(move.Waypoints[move.Next]);
            else if (move.Player && ResolveFloor(raw, out float floorY))
            {
                float standing = move.Model.StandingHeight;
                if (standing <= .01f) standing = move.Player.height * .5f + 2.5f * .0254f;
                move.Model.CancelSettle();
                move.Waypoints[move.Next] = new Vector3(raw.x, floorY + standing, raw.z);
            }
            if (traceDetail)
                Debug.Log($"WALKMARK {move.Actor.name} raw={raw.ToString("F3")} " +
                    $"adjusted={move.Waypoints[move.Next].ToString("F3")} from={move.Actor.position.ToString("F3")}");
            var displacement = move.Waypoints[move.Next] - move.Actor.position;
            if (!move.Player && move.Model.UsesGroundMotion) displacement.y = 0f;
            move.SegmentTime = displacement.magnitude / move.Speed;
            move.PendingDistance = 0;
            move.LandingWait = 0;
        }

        public void Advance(double now)
        {
            float delta = double.IsNaN(previous) ? 0 : Mathf.Max(0, (float)(now - previous));
            previous = now;
            for (int i = moving.Count - 1; i >= 0; i--)
            {
                var move = moving[i];
                if (move.Actor && !Step(move, delta)) continue;
                moving.RemoveAt(i);
                if (move.Model && !string.IsNullOrEmpty(move.Idle)) move.Model.PlaySequence(move.Idle, true, 1f, 1f);
            }
        }

        internal Snapshot Capture() => new Snapshot { motions = new List<Motion>(moving), lastId = nextId };

        internal void Restore(Snapshot saved, double now)
        {
            moving.Clear();
            previous = now;
            if (saved?.motions == null) return;
            nextId = Math.Max(nextId, saved.lastId);
            foreach (var move in saved.motions)
            {
                if (move == null || move.Id <= 0) continue;
                nextId = Math.Max(nextId, move.Id);
                if (!(move.Speed > 0f) || move.Waypoints == null || (uint)move.Next >= move.Waypoints.Count ||
                    string.IsNullOrEmpty(move.ActorName) || !actors ||
                    !actors.TryFind(move.ActorName, out var model) || !model) continue;
                move.Model = model;
                move.Actor = model.transform.parent;
                if (actors.IsPlayer(move.ActorName))
                {
                    move.Player = root.GetComponentInChildren<CharacterController>();
                    if (move.Player) model.UseWalkingPlayerCylinder(move.Player.height * .5f);
                }
                else if (!move.WalkFacingInitialized)
                {
                    // Checkpoints written before the walking handoff may retain the old turn.
                    facing.BeginNpcWalk(move.Actor);
                    move.WalkFacingInitialized = true;
                }
                moving.Add(move);
            }
        }

        private bool Step(Motion move, float remaining)
        {
            bool faceTravel = move.Player || !facing.HasTurn(move.Actor);
            while (move.Next < move.Waypoints.Count)
            {
                Vector3 point = move.Waypoints[move.Next];
                Vector3 offset = point - move.Actor.position;
                float elapsed = Mathf.Min(remaining, move.SegmentTime);
                move.PendingDistance += elapsed * move.Speed;
                Vector3 step = Vector3.ClampMagnitude(offset, move.PendingDistance);
                var direction = Vector3.ProjectOnPlane(offset, Vector3.up);
                if (faceTravel && (move.Player || !move.Model.UsesGroundMotion) && direction.sqrMagnitude > .000001f)
                    move.Actor.rotation = Quaternion.LookRotation(direction);
                if (move.Player)
                {
                    move.Player.transform.rotation = move.Actor.rotation;
                    // Unity discards sub-millimetre moves at high frame rates. Accumulate
                    // them before submission so the original MoveTo speed is maintained.
                    if (step.magnitude >= move.Player.minMoveDistance)
                    {
                        // A high destination beyond a wall must not lift the cylinder
                        // while horizontal movement is blocked. Follow local treads.
                        var sole = move.Player.transform.position - Vector3.up * move.Model.StandingHeight;
                        const float tread = 24f * .0254f;
                        if (CharacterModel.TryNearestFloor(sole + Vector3.up * tread, tread * 2, out var floor))
                            step.y = Mathf.Min(0f, floor.point.y - sole.y);
                        var before = move.Player.transform.position;
                        move.Player.Move(step);
                        Vector3 travel = Vector3.ProjectOnPlane(move.Player.transform.position - before, Vector3.up);
                        if (travel.sqrMagnitude > .000001f)
                            move.Player.transform.rotation = move.Actor.rotation = Quaternion.LookRotation(travel);
                        move.PendingDistance = 0;
                    }
                    move.Actor.position = move.Player.transform.position;
                }
                else if (move.Model.UsesGroundMotion)
                {
                    move.Model.AdvanceNpcOnGround(point, move.PendingDistance, faceTravel);
                    move.PendingDistance = 0;
                }
                else
                {
                    move.Actor.position += step;
                    move.PendingDistance = 0;
                }
                move.SegmentTime -= elapsed;
                if (move.SegmentTime > .00001f) return false;
                // Pawn.stateMovingToLoc corrects a missed waypoint when the planar gap exceeds 16 UU.
                float planarGap = Vector3.ProjectOnPlane(point - move.Actor.position, Vector3.up).magnitude;
                if (planarGap > 16f * .0254f)
                {
                    if (!move.Player && move.Model.UsesGroundMotion)
                    {
                        bool resolved = move.Model.FinishNpcGroundMove(point);
                        move.Model.ReportNpcGround(resolved ? "waypoint-snap" : "waypoint-unresolved");
                    }
                    else
                        move.Actor.position = point;
                    if (move.Player)
                    {
                        move.Player.enabled = false;
                        move.Player.transform.position = point;
                        move.Player.enabled = true;
                    }
                }
                else if (!move.Player && move.Model.NpcFalling)
                {
                    move.LandingWait += remaining - elapsed;
                    if (move.LandingWait < 3f) return false;
                    move.Model.FinishNpcGroundMove(point);
                }
                if (!move.Player && move.Model.UsesGroundMotion) move.Model.ReportNpcGround("waypoint");
                remaining -= elapsed;
                if (++move.Next == move.Waypoints.Count)
                {
                    if (move.Player)
                    {
                        var p = move.Player.transform.position;
                        var target = new Vector3(p.x, point.y, p.z);
                        bool enabled = move.Player.enabled;
                        move.Player.enabled = false;
                        move.Player.transform.position = target;
                        move.Player.enabled = enabled;
                        move.Actor.position = target;
                    }
                    return true;
                }
                StartSegment(move);
                if (remaining <= 0) return false;
            }
            return true;
        }
    }
}
