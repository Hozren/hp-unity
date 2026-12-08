using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class HedwigBehavior : MonoBehaviour
    {
        private const float Unit = .0254f;

        private sealed class Point
        {
            public string Name;
            public ActorProperties Data;
            public Point Next;
        }

        private ActorProperties data;
        private CharacterModel model;
        private CutsceneDirector director;
        private MapSoundEffects sounds;
        private readonly List<Point> pathStarts = new List<Point>();
        private Point from, to;
        private CutsceneSpline segment;
        private float elapsed;
        private bool started, held, ignoresCapture, reportedArrival;

        internal static void Install(UnrealPackage map, Transform root, MapLightSettings settings,
            CutsceneDirector director, string state)
        {
            List<Point> points = null;
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (!string.Equals(map.ClassName(actor), "Hedwig", StringComparison.OrdinalIgnoreCase)) continue;
                var data = settings.Read(actor);
                var placed = root.Find(actor.Name);
                if (!placed || !data.PresentIn(state)) continue;
                var model = placed.GetComponentInChildren<CharacterModel>(true);
                if (!model) continue;
                var hedwig = placed.gameObject.AddComponent<HedwigBehavior>();
                hedwig.data = data;
                hedwig.model = model;
                hedwig.director = director;
                hedwig.sounds = root.GetComponent<MapSoundEffects>();
                hedwig.ignoresCapture = string.Equals(data.CutName, "CreditsHedwig", StringComparison.OrdinalIgnoreCase);
                if (data.HedwigPaths == null || data.HedwigWaitForScript) continue;
                if (points == null) points = ReadPoints(map, settings);
                foreach (string path in data.HedwigPaths)
                {
                    if (string.IsNullOrEmpty(path) || string.Equals(path, "None", StringComparison.OrdinalIgnoreCase))
                        continue;
                    var point = points.Find(p => p.Data.PathIndex == 0 && p.Next != null &&
                        string.Equals(p.Data.Tag, path, StringComparison.OrdinalIgnoreCase));
                    if (point != null) hedwig.pathStarts.Add(point);
                }
            }
        }

        private static List<Point> ReadPoints(UnrealPackage map, MapLightSettings settings)
        {
            var points = new List<Point>();
            var byName = new Dictionary<string, Point>(StringComparer.OrdinalIgnoreCase);
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (map.ClassName(actor) != "InterpolationPoint") continue;
                var point = new Point { Name = actor.Name, Data = settings.Read(actor) };
                points.Add(point);
                byName.Add(point.Name, point);
            }
            foreach (var point in points)
            {
                if (point.Data.NextInterpolationPoint != null &&
                    byName.TryGetValue(point.Data.NextInterpolationPoint, out point.Next)) continue;

                // Engine.InterpolationPoint.BeginPlay links omitted Next by Position within the tag.
                Point ordered = null, first = null;
                foreach (var candidate in points)
                {
                    if (!string.Equals(point.Data.Tag, candidate.Data.Tag, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (first == null || candidate.Data.PathIndex < first.Data.PathIndex) first = candidate;
                    if (candidate.Data.PathIndex > point.Data.PathIndex &&
                        (ordered == null || candidate.Data.PathIndex < ordered.Data.PathIndex))
                        ordered = candidate;
                }
                point.Next = ordered ?? first;
            }
            return points;
        }

        private void Start()
        {
            model.SetIdle("Breathe");
            if (!sounds || data.AmbientSound >= 0) return;
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            sounds.PlayLoop(source, data.AmbientSound);
            if (source.clip) Debug.Log($"Hedwig {name} loop: {source.clip.name}");
        }

        private void Update()
        {
            if (!ignoresCapture && director && (director.HoldsActor(data.CutName) || director.HoldsActor(name)))
            {
                held = true;
                return;
            }
            if (held)
            {
                held = started = false;
                segment = null;
                elapsed = 0f;
                if (!data.HedwigWaitForScript) model.SetIdle("Breathe");
            }
            if (data.HedwigWaitForScript || Time.deltaTime <= 0f) return;

            elapsed += Time.deltaTime;
            if (!started)
            {
                if (elapsed < 2f) return;
                started = true;
                elapsed = 0f;
                if (pathStarts.Count == 0) return;
                from = pathStarts[UnityEngine.Random.Range(0, pathStarts.Count)];
                model.PlaySequence("takeoff", true);
                if (!string.IsNullOrEmpty(data.WalkAnimName))
                    model.PlaySequence(data.WalkAnimName, true, tween: .75f);
                BeginSegment();
                if (segment != null)
                    Debug.Log($"Hedwig {name} follows {from.Data.Tag}: {from.Name} -> {to.Name}");
            }
            if (segment == null) return;
            transform.position = segment.Sample(elapsed, out Vector3 direction);
            if (direction.sqrMagnitude > .0001f) transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
            if (elapsed < segment.Duration) return;
            elapsed -= segment.Duration;
            from = to;
            if (!reportedArrival)
            {
                Debug.Log($"Hedwig {name} reached {from.Name} at {transform.position:F2}");
                reportedArrival = true;
            }
            if (!string.IsNullOrEmpty(from.Data.SplinePatrolAnimation))
                model.PlaySequence(from.Data.SplinePatrolAnimation, true, tween: .75f);
            if (from.Data.EndOfPath)
            {
                segment = null;
                return;
            }
            BeginSegment();
        }

        private void BeginSegment()
        {
            to = from.Next;
            if (to == null || to == from)
            {
                segment = null;
                return;
            }
            float speed = data.PawnSplineSpeed > 0f ? data.PawnSplineSpeed : to.Data.SplinePointSpeed;
            segment = speed > 0f
                ? CutsceneSpline.Linear(new List<ActorProperties> { from.Data, to.Data }, speed * Unit)
                : null;
            if (segment != null && segment.Duration <= 0f) segment = null;
        }
    }
}
