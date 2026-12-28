using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    // HPawn patrol states for the placed ghosts. BloodyBaron/fatfriar use
    // patrolFollowSpline, while MoaningMyrtle is attached to her PatrolPoint.
    internal sealed class GhostBehavior : MonoBehaviour
    {
        private const float Unit = .0254f;
        private const float DefaultYawRate = 50000f * (360f / 65536f);
        private static readonly bool traceGhosts = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HP2_GHOST_TRACE"));
        private static readonly HashSet<string> GhostClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "BloodyBaron", "fatfriar", "NHNick", "NHNickPetrified", "MoaningMyrtle"
        };

        private enum Mode { None, Spline, Patrol, Idle }
        private sealed class Point
        {
            internal string Name;
            internal ActorProperties Data;
            internal Point Next;
        }

        private ActorProperties data;
        private CharacterModel model;
        private CutsceneDirector director;
        private string className, cutName;
        private Mode mode = Mode.None;
        private CutsceneSpline spline;
        private float elapsed, yawRate, splineSpeedUu;
        private string routeClip, idleClip;
        private bool wasHeld, patrolMoving, patrolLoop;
        private readonly List<Point> patrol = new List<Point>();
        private int patrolIndex;
        private float patrolSpeed;
        private float nextTrace;

        internal static void Install(UnrealPackage map, Transform root, MapLightSettings settings,
            CutsceneDirector director, string state)
        {
            List<Point> interpolation = null;
            Dictionary<string, Point> patrolPoints = null;
            foreach (var actor in LevelActors.InLevel(map))
            {
                string cls = map.ClassName(actor);
                if (!GhostClasses.Contains(cls)) continue;
                var data = settings.Read(actor);
                if (!data.PresentIn(state)) continue;
                var placed = root.Find(actor.Name);
                if (!placed) continue;
                var model = placed.GetComponentInChildren<CharacterModel>(true);
                if (!model) continue;
                var ghost = placed.gameObject.AddComponent<GhostBehavior>();
                ghost.data = data;
                ghost.model = model;
                ghost.director = director;
                ghost.className = cls;
                ghost.cutName = string.IsNullOrEmpty(data.CutName) ? actor.Name : data.CutName;
                ghost.yawRate = data.YawRate > 0 ? data.YawRate : DefaultYawRate;
                if (data.Opacity is float opacity && opacity >= 0f && opacity < 1f)
                    model.SetOpacity(opacity);

                if (!string.IsNullOrEmpty(data.SplinePathName))
                {
                    interpolation ??= ReadInterpolationPoints(map, settings);
                    var route = BuildSplineRoute(interpolation, data.SplinePathName, data.FirstSplinePoint,
                        out bool cyclic, out string startName, out ActorProperties start);
                    if (route.Count >= 2)
                    {
                        bool loop = cyclic || data.LoopPath;
                        float speedUu = data.PawnSplineSpeed > 0f ? data.PawnSplineSpeed :
                            start != null && start.SplinePointSpeed > 0f ? start.SplinePointSpeed : 150f;
                        ghost.spline = CutsceneSpline.Follow(route, speedUu * Unit, loop);
                        if (ghost.spline != null)
                        {
                            ghost.mode = Mode.Spline;
                            ghost.splineSpeedUu = speedUu;
                            ghost.routeClip = RouteClip(model, data);
                            ghost.idleClip = IdleClip(model, data);
                            Debug.Log($"Ghost {actor.Name} ({cls}) follows {data.SplinePathName} from {startName}: " +
                                      $"knots={route.Count} loop={loop} speed={speedUu:F1} clip={ghost.routeClip ?? "<none>"}");
                        }
                    }
                }

                if (ghost.mode == Mode.None && !string.IsNullOrEmpty(data.FirstPatrolPoint))
                {
                    patrolPoints ??= ReadPatrolPoints(map, settings);
                    var route = BuildPatrolRoute(patrolPoints, data.FirstPatrolPoint);
                    if (route.Count > 0)
                    {
                        ghost.patrol.AddRange(route);
                        ghost.mode = Mode.Patrol;
                        ghost.patrolLoop = data.LoopPath && route.Count > 1;
                        float groundSpeed = data.GroundSpeed.GetValueOrDefault(200f);
                        if (groundSpeed <= 0f) groundSpeed = 200f;
                        ghost.patrolSpeed = groundSpeed * Unit;
                        ghost.routeClip = RouteClip(model, data);
                        ghost.idleClip = IdleClip(model, data);
                        Debug.Log($"Ghost {actor.Name} ({cls}) patrol {data.FirstPatrolPoint}: points={route.Count} " +
                                  $"speed={groundSpeed:F1} clip={ghost.routeClip ?? "<none>"}");
                    }
                }
            }
        }

        private static string RouteClip(CharacterModel model, ActorProperties data)
        {
            var candidates = new[] { data.AnimSequence, data.WalkAnimName, data.RunAnimName, "Fly", "Idle" };
            foreach (string candidate in candidates)
                if (!string.IsNullOrEmpty(candidate) && model.HasSequence(candidate)) return candidate;
            return null;
        }

        private static string IdleClip(CharacterModel model, ActorProperties data)
        {
            if (!string.IsNullOrEmpty(data.IdleAnimName) && model.HasSequence(data.IdleAnimName))
                return data.IdleAnimName;
            return model.HasSequence("Idle") ? "Idle" : null;
        }

        private static List<Point> ReadInterpolationPoints(UnrealPackage map, MapLightSettings settings)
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
                if (point.Data.HasNextInterpolationPoint)
                {
                    if (!string.IsNullOrEmpty(point.Data.NextInterpolationPoint) &&
                        byName.TryGetValue(point.Data.NextInterpolationPoint, out point.Next)) continue;
                    continue;
                }
                // Match the engine's positional fallback when a map omits Next.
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

        private static List<ActorProperties> BuildSplineRoute(List<Point> points, string path, string firstPoint,
            out bool cyclic, out string startName, out ActorProperties start)
        {
            cyclic = false;
            startName = null;
            start = null;
            Point node = !string.IsNullOrEmpty(firstPoint) ? points.Find(p =>
                string.Equals(p.Name, firstPoint, StringComparison.OrdinalIgnoreCase)) : null;
            node ??= points.Find(p => string.Equals(p.Data.Tag, path, StringComparison.OrdinalIgnoreCase));
            if (node == null) return new List<ActorProperties>();
            startName = node.Name;
            start = node.Data;
            var route = new List<ActorProperties>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Point cursor = node;
            while (cursor != null && visited.Add(cursor.Name))
            {
                route.Add(cursor.Data);
                cursor = cursor.Next;
            }
            cyclic = cursor != null && string.Equals(cursor.Name, node.Name, StringComparison.OrdinalIgnoreCase);
            return route;
        }

        private static Dictionary<string, Point> ReadPatrolPoints(UnrealPackage map, MapLightSettings settings)
        {
            var points = new Dictionary<string, Point>(StringComparer.OrdinalIgnoreCase);
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (map.ClassName(actor) != "PatrolPoint") continue;
                points[actor.Name] = new Point { Name = actor.Name, Data = settings.Read(actor) };
            }
            foreach (var point in points.Values)
                if (!string.IsNullOrEmpty(point.Data.NextPatrolName) &&
                    points.TryGetValue(point.Data.NextPatrolName, out var next)) point.Next = next;
            return points;
        }

        private static List<Point> BuildPatrolRoute(Dictionary<string, Point> points, string firstPoint)
        {
            var route = new List<Point>();
            if (!points.TryGetValue(firstPoint, out var node)) return route;
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (node != null && visited.Add(node.Name))
            {
                route.Add(node);
                node = node.Next;
            }
            return route;
        }

        private void Start()
        {
            if (mode == Mode.Spline && spline != null)
            {
                if (routeClip != null) model.PlaySequence(routeClip, true, 1f, .25f);
                SetSplinePosition(0f, true);
                return;
            }
            if (mode == Mode.Patrol)
            {
                if (routeClip != null) model.PlaySequence(routeClip, true, 1f, .25f);
                patrolIndex = 0;
                patrolMoving = false;
            }
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f) return;
            bool held = director && (director.HoldsActor(name) ||
                (!string.IsNullOrEmpty(cutName) && director.HoldsActor(cutName)));
            if (held)
            {
                wasHeld = true;
                return;
            }
            if (wasHeld)
            {
                wasHeld = false;
                OnReleased();
            }
            if (mode == Mode.Spline && spline != null) UpdateSpline(Time.deltaTime);
            else if (mode == Mode.Patrol) UpdatePatrol(Time.deltaTime);
            if (traceGhosts && Time.time >= nextTrace)
            {
                nextTrace = Time.time + 1f;
                Debug.Log($"GHOSTTRACE {name} class={className} mode={mode} pos=" +
                          $"{transform.localPosition.x:F3},{transform.localPosition.y:F3},{transform.localPosition.z:F3} " +
                          $"elapsed={elapsed:F2} patrol={patrolIndex} held={wasHeld}");
            }
        }

        private void UpdateSpline(float dt)
        {
            if (!spline.Loop && elapsed >= spline.Duration)
            {
                SetSplinePosition(spline.Duration, false);
                EnterIdle();
                return;
            }
            elapsed += dt;
            SetSplinePosition(Mathf.Min(elapsed, spline.Duration), false);
            if (!spline.Loop && elapsed >= spline.Duration) EnterIdle();
        }

        private void SetSplinePosition(float time, bool snapRotation)
        {
            Vector3 position = spline.Sample(time, out Vector3 direction);
            transform.localPosition = position;
            if (direction.sqrMagnitude <= .000001f) return;
            Quaternion desired = Quaternion.LookRotation(direction, Vector3.up);
            transform.localRotation = snapRotation ? desired :
                Quaternion.RotateTowards(transform.localRotation, desired, yawRate * Time.deltaTime);
        }

        private void UpdatePatrol(float dt)
        {
            if (patrol.Count == 0 || patrolIndex >= patrol.Count)
            {
                EnterIdle();
                return;
            }
            Vector3 target = patrol[patrolIndex].Data.Position;
            Vector3 delta = target - transform.localPosition;
            float distance = delta.magnitude;
            if (distance <= .001f)
            {
                ArriveAtPatrolPoint();
                return;
            }
            if (!patrolMoving)
            {
                patrolMoving = true;
                if (routeClip != null) model.PlaySequence(routeClip, true, 1f, .25f);
            }
            float step = patrolSpeed * dt;
            transform.localPosition = step >= distance ? target :
                transform.localPosition + delta / distance * step;
            if (delta.sqrMagnitude > .000001f)
            {
                Quaternion desired = Quaternion.LookRotation(delta.normalized, Vector3.up);
                transform.localRotation = Quaternion.RotateTowards(transform.localRotation, desired, yawRate * dt);
            }
            if (step >= distance) ArriveAtPatrolPoint();
        }

        private void ArriveAtPatrolPoint()
        {
            patrolMoving = false;
            if (patrol.Count <= 1)
            {
                EnterIdle();
                return;
            }
            patrolIndex++;
            if (patrolIndex >= patrol.Count)
            {
                if (patrolLoop) patrolIndex = 0;
                else EnterIdle();
            }
        }

        internal void EnterIdle()
        {
            mode = Mode.Idle;
            patrolMoving = false;
            if (idleClip == null) idleClip = IdleClip(model, data);
            if (idleClip != null) model.SetIdle(idleClip);
        }

        private void OnReleased()
        {
            if (mode == Mode.Spline)
            {
                if (routeClip != null) model.PlaySequence(routeClip, true, 1f, .25f);
            }
            else if (mode == Mode.Patrol)
            {
                patrolMoving = false;
            }
            else if (mode == Mode.Idle && idleClip != null)
            {
                model.SetIdle(idleClip);
            }
        }
    }
}
