using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Hp2.Models;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Cutscenes
{
    internal sealed class CutsceneFacing
    {
        [Serializable]
        internal sealed class Turn
        {
            [NonSerialized] public Transform Actor, Target;
            [NonSerialized] public Hp2.Preview.PreviewMovement Player;
            public int Id;
            public string ActorName, TargetName;
            public Vector3 Point;
            public float Rate;
            public bool Snap, Follow, Permanent;
        }

        [Serializable]
        internal sealed class RotationRate
        {
            public string actor;
            public float speed;
        }

        [Serializable]
        internal sealed class Snapshot
        {
            public List<Turn> turns;
            public List<RotationRate> rates;
            public int lastId;
        }

        private readonly UnrealPackage map;
        private readonly CutsceneMarks marks;
        private readonly CutActorRegistry actors;
        private readonly List<Turn> turns = new List<Turn>();
        private readonly Dictionary<Transform, RotationRate> rates = new Dictionary<Transform, RotationRate>();
        private readonly Dictionary<string, UnrealPackage> packages =
            new Dictionary<string, UnrealPackage>(StringComparer.OrdinalIgnoreCase);
        private double lastTime = double.NaN;
        private int nextId;

        public CutsceneFacing(UnrealPackage map, CutsceneMarks marks, CutActorRegistry actors)
        {
            this.map = map;
            this.marks = marks;
            this.actors = actors;
        }

        internal void Stop(Transform actor) => turns.RemoveAll(turn => turn.Actor == actor);

        internal void BeginNpcWalk(Transform actor) => turns.RemoveAll(turn => turn.Actor == actor && !turn.Permanent);

        internal bool HasTurn(Transform actor) => turns.Exists(turn => turn.Actor == actor);

        internal bool IsActive(int id) => turns.Exists(turn => turn.Id == id);

        public bool Start(string[] args, out int id, out bool wait)
        {
            id = 0;
            wait = false;
            if (args.Length < 2 || !actors || !actors.TryFind(args[0], out var character)) return false;
            Transform actor = character.transform.parent;
            string verb = args[1].ToLowerInvariant();
            if (verb == "matchrot" && args.Length == 3)
            {
                Quaternion rotation;
                if (actors.TryFind(args[2], out var source)) rotation = source.transform.parent.rotation;
                else if (!marks.TryPose(args[2], out _, out rotation)) return false;
                turns.RemoveAll(t => t.Actor == actor);
                actor.rotation = rotation;
                return true;
            }
            if (verb == "stopturntofollowing")
            {
                turns.RemoveAll(t => t.Actor == actor && t.Permanent);
                return true;
            }
            if (args.Length < 3 || (verb != "face" && verb != "turnto" && verb != "setrotaterate")) return false;
            if (verb == "setrotaterate")
            {
                if (!Number(args[2], out var newRate)) return false;
                rates[actor] = new RotationRate { actor = args[0], speed = newRate };
                return true;
            }
            var turn = new Turn { Actor = actor, ActorName = args[0], Snap = verb == "face" };
            if (actors.IsPlayer(args[0]))
                turn.Player = actors.GetComponentInChildren<Hp2.Preview.PreviewMovement>(true);
            string targetName = args[2];
            int options = 3;
            // Some shipped scripts separate a numbered CutMark into two tokens.
            if (args.Length > 3 && targetName.Equals("CutMark", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                targetName += args[3];
                options++;
            }
            if (actors.TryFind(targetName, out var target)) turn.Target = target.transform.parent;
            else if (targetName.Equals("BaseCam", StringComparison.OrdinalIgnoreCase))
            {
                turn.Target = actors.transform.Find("BaseCam");
                if (!turn.Target) return false;
            }
            else if (!marks.TryPosition(targetName, out turn.Point)) return false;
            if (turn.Target)
            {
                turn.TargetName = targetName;
                turn.Point = turn.Target.position;
            }
            for (int i = options; i < args.Length; i++)
            {
                var arg = args[i].ToLowerInvariant();
                if (arg == "follow" || arg == "followpermanent")
                {
                    turn.Follow = true;
                    turn.Permanent = arg == "followpermanent";
                }
                else if (arg.StartsWith("rate=") && Number(arg.Substring(5), out var rate))
                    rates[actor] = new RotationRate { actor = args[0], speed = rate };
                // Pawn ignores unrecognized options, including the separate "rate .7" tokens in Tom's scene.
            }
            if (!turn.Snap)
            {
                if (rates.TryGetValue(actor, out var rate)) turn.Rate = rate.speed;
                else
                {
                    if (!FindRate(actor.name, out turn.Rate)) return false;
                    rates[actor] = new RotationRate { actor = args[0], speed = turn.Rate };
                }
            }
            turns.RemoveAll(t => t.Actor == actor);
            wait = !turn.Snap && !turn.Follow;
            if (turn.Snap) Step(turn, 0);
            if (wait || turn.Follow)
            {
                turn.Id = id = ++nextId;
                turns.Add(turn);
            }
            return true;
        }

        private static bool Number(string s, out float value)
        {
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                   value > 0 && !float.IsInfinity(value);
        }

        private bool FindRate(string actorName, out float rate)
        {
            rate = 0;
            var actor = Array.Find(map.Exports, e => e.Name.Equals(actorName, StringComparison.OrdinalIgnoreCase));
            if (actor == null || actor.ClassIndex >= 0) return false;
            var p = map;
            int index = actor.ClassIndex;
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (index != 0)
            {
                PackageExport cls;
                if (index < 0)
                {
                    var import = p.Imports[-index - 1];
                    string owner = p.ObjectName(import.OuterIndex);
                    if (!packages.TryGetValue(owner, out p))
                    {
                        if (owner != Path.GetFileName(owner)) return false;
                        string file = UnrealPackage.FindFile(Path.Combine(Path.GetDirectoryName(map.Path), "../System", owner + ".u"));
                        if (file == null) return false;
                        packages.Add(owner, p = UnrealPackage.Open(file));
                    }
                    cls = Array.Find(p.Exports, e => e.ClassIndex == 0 && e.Name.Equals(import.Name, StringComparison.OrdinalIgnoreCase));
                }
                else cls = p.Exports[index - 1];
                if (cls == null || !visited.Add(p.Path + "|" + cls.Name)) return false;
                if (TaggedDefaults.TryStruct(p, cls, "RotationRate", "Rotator", 0, out var bytes) && bytes.Length == 12)
                {
                    rate = Math.Abs((float)BitConverter.ToInt32(bytes, 4)) * 360f / 65536f;
                    return rate > 0;
                }
                index = cls.SuperIndex;
            }
            return false;
        }

        public void Advance(double now)
        {
            float delta = double.IsNaN(lastTime) ? 0f : Mathf.Max(0f, (float)(now - lastTime));
            lastTime = now;
            for (int i = turns.Count - 1; i >= 0; i--)
            {
                var turn = turns[i];
                if (turn.Actor && (!Step(turn, delta) || turn.Follow)) continue;
                turns.RemoveAt(i);
            }
        }

        internal Snapshot Capture() => new Snapshot {
            turns = new List<Turn>(turns), rates = new List<RotationRate>(rates.Values), lastId = nextId
        };

        internal void Restore(Snapshot saved, double now)
        {
            turns.Clear();
            rates.Clear();
            lastTime = now;
            if (saved == null || !actors) return;
            nextId = Math.Max(nextId, saved.lastId);
            if (saved.rates != null)
                foreach (var rate in saved.rates)
                    if (rate != null && !string.IsNullOrEmpty(rate.actor) && actors.TryFind(rate.actor, out var model) && model)
                        rates[model.transform.parent] = rate;
            if (saved.turns == null) return;
            foreach (var turn in saved.turns)
            {
                if (turn == null || turn.Id <= 0) continue;
                nextId = Math.Max(nextId, turn.Id);
                if (string.IsNullOrEmpty(turn.ActorName) || !actors.TryFind(turn.ActorName, out var model) || !model) continue;
                turn.Actor = model.transform.parent;
                if (actors.IsPlayer(turn.ActorName)) turn.Player = actors.GetComponentInChildren<Hp2.Preview.PreviewMovement>(true);
                if (!string.IsNullOrEmpty(turn.TargetName) && actors.TryFind(turn.TargetName, out var target) && target)
                    turn.Target = target.transform.parent;
                else if (string.Equals(turn.TargetName, "BaseCam", StringComparison.OrdinalIgnoreCase))
                    turn.Target = actors.transform.Find("BaseCam");
                turns.Add(turn);
            }
        }

        private static bool Step(Turn turn, float delta)
        {
            if (turn.Target) turn.Point = turn.Target.position;
            Vector3 offset = turn.Point - turn.Actor.position;
            if (offset.x * offset.x + offset.z * offset.z < 1e-8f) return true;
            var rotation = turn.Actor.eulerAngles;
            float desired = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
            rotation.y = turn.Snap ? desired : Mathf.MoveTowardsAngle(rotation.y, desired, turn.Rate * delta);
            turn.Actor.rotation = Quaternion.Euler(rotation);
            if (turn.Player && !turn.Player.enabled)
                turn.Player.transform.rotation = Quaternion.Euler(0f, rotation.y, 0f);
            return Mathf.Abs(Mathf.DeltaAngle(rotation.y, desired)) < .001f;
        }
    }
}
