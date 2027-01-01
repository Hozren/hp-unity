using System;
using System.Collections.Generic;
using System.Globalization;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Cutscenes
{
    internal sealed class CutsceneActorPaths
    {
        [Serializable]
        internal sealed class Motion
        {
            public int Id;
            public string ActorName;
            public string[] SplineArgs;
            public Vector3 From, To;
            public float Seconds, Elapsed;
            public bool EaseTo;
            public bool EaseBetween;
            [NonSerialized] public Transform Actor;
            [NonSerialized] public CutsceneSpline Path;
            [NonSerialized] public double Started;
        }

        [Serializable]
        internal sealed class Snapshot
        {
            public List<Motion> motions;
            public int lastId;
        }

        private readonly UnrealPackage map;
        private readonly List<Motion> active = new List<Motion>();
        private double currentTime;
        private int nextId;

        public CutsceneActorPaths(UnrealPackage map) { this.map = map; }

        internal void Stop(Transform actor) => active.RemoveAll(item => item.Actor == actor);

        internal bool IsActive(int id) => active.Exists(motion => motion.Id == id);

        public bool FlyTo(Transform actor, Vector3 destination, Quaternion rotation, string[] args, out int id)
        {
            id = 0;
            float seconds = 0f;
            bool easeTo = false;
            bool easeBetween = true;
            bool fixedOffset = false;
            Vector3 offset = Vector3.zero;
            for (int i = 3; i < args.Length; i++)
            {
                if (args[i].Equals("fixed", StringComparison.OrdinalIgnoreCase)) { fixedOffset = true; continue; }
                if (args[i].Equals("easeto", StringComparison.OrdinalIgnoreCase)) { easeTo = true; easeBetween = false; }
                else if (args[i].Equals("easebetween", StringComparison.OrdinalIgnoreCase)) { easeBetween = true; easeTo = false; }
                else if (args[i].Equals("linear", StringComparison.OrdinalIgnoreCase) ||
                         args[i].Equals("l", StringComparison.OrdinalIgnoreCase)) easeTo = easeBetween = false;
                else if (args[i].Length > 2 && args[i][1] == '=' &&
                    float.TryParse(args[i].Substring(2), NumberStyles.Float, CultureInfo.InvariantCulture, out float units))
                {
                    switch (char.ToLowerInvariant(args[i][0]))
                    {
                        case 'x': offset.z = units * .0254f; break;
                        case 'y': offset.x = units * .0254f; break;
                        case 'z': offset.y = units * .0254f; break;
                        default: return false;
                    }
                }
                else if (!args[i].StartsWith("time=", StringComparison.OrdinalIgnoreCase) ||
                    !float.TryParse(args[i].Substring(5), NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) ||
                    !(seconds > 0f) || float.IsInfinity(seconds)) return false;
            }
            if (seconds <= 0f) return false;
            Stop(actor);
            id = ++nextId;
            active.Add(new Motion { Id = id, ActorName = args[0], Actor = actor, From = actor.position,
                To = destination + (fixedOffset ? offset : rotation * offset), Seconds = seconds, Started = currentTime,
                EaseTo = easeTo, EaseBetween = easeBetween });
            return true;
        }

        public bool Start(CharacterModel model, string[] args, out int id, out bool waits)
        {
            id = 0;
            waits = false;
            if (!CutsceneSpline.TryCreate(map, args, 2, out var path, pawnMotion: true)) return false;
            var actor = model.transform.parent;
            Stop(actor);
            id = ++nextId;
            waits = path.HasDestination;
            var motion = new Motion { Id = id, ActorName = args[0], Actor = actor, Path = path,
                SplineArgs = args, Started = currentTime };
            active.Add(motion);
            if (!Array.Exists(args, arg => arg.Equals("NoAnimOverride", StringComparison.OrdinalIgnoreCase)))
            {
                foreach (var placed in LevelActors.InLevel(map))
                {
                    if (!placed.Name.Equals(actor.name, StringComparison.OrdinalIgnoreCase)) continue;
                    var properties = new MapLightSettings(map).Read(placed);
                    model.PlaySequence(properties.WalkAnimName, true, tween: .75f);
                    break;
                }
            }
            Apply(motion, 0);
            return true;
        }

        public void Advance(double time)
        {
            currentTime = time;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var motion = active[i];
                if (motion.Actor)
                {
                    motion.Elapsed = Mathf.Max(0, (float)(time - motion.Started));
                    Apply(motion, motion.Elapsed);
                    if (motion.Path != null ? motion.Path.Loop || motion.Elapsed < motion.Path.Duration :
                        motion.Elapsed < motion.Seconds) continue;
                }
                active.RemoveAt(i);
            }
        }

        internal Snapshot Capture() => new Snapshot { motions = new List<Motion>(active), lastId = nextId };

        internal void Restore(Snapshot saved, Func<string, Transform> findActor, double now)
        {
            active.Clear();
            currentTime = now;
            if (saved?.motions == null) return;
            nextId = Math.Max(nextId, saved.lastId);
            foreach (var motion in saved.motions)
            {
                if (motion == null || motion.Id <= 0) continue;
                nextId = Math.Max(nextId, motion.Id);
                if (string.IsNullOrEmpty(motion.ActorName)) continue;
                motion.Actor = findActor(motion.ActorName);
                if (!motion.Actor) continue;
                if (motion.SplineArgs is { Length: > 0 })
                {
                    if (!CutsceneSpline.TryCreate(map, motion.SplineArgs, 2, out motion.Path, pawnMotion: true)) continue;
                }
                else if (!(motion.Seconds > 0f) || float.IsInfinity(motion.Seconds)) continue;
                motion.Started = now - motion.Elapsed;
                active.Add(motion);
            }
        }

        private static void Apply(Motion motion, float seconds)
        {
            if (motion.Path == null)
            {
                float t = Mathf.Clamp01(seconds / motion.Seconds);
                if (motion.EaseTo) t = CutsceneCamera.EaseToProgress(t);
                else if (motion.EaseBetween) t = t < .5f ? 2f * t * t : 1f - 2f * (1f - t) * (1f - t);
                motion.Actor.position = Vector3.Lerp(motion.From, motion.To, t);
                return;
            }
            motion.Actor.position = motion.Path.Sample(seconds, out var direction);
            if (motion.Path.Align && direction.sqrMagnitude > .000001f)
                motion.Actor.rotation = Quaternion.LookRotation(direction);
        }
    }
}
