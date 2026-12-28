using System;
using System.Collections.Generic;
using System.Globalization;
using Hp2.Actors;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Cutscenes
{
    public sealed class CutsceneSpline
    {
        private readonly List<ActorProperties> points;
        private readonly List<float> distances = new List<float> { 0 };
        private const int Steps = 48;
        private float rampUp, rampDown;
        public float Duration { get; private set; }
        public bool Loop { get; private set; }
        public bool Align { get; private set; }
        public bool HasDestination { get; private set; }

        private CutsceneSpline(List<ActorProperties> points)
        {
            this.points = points;
            var prev = points[0].Position;
            for (int i = 0; i < points.Count - 1; i++)
                for (int step = 1; step <= Steps; step++)
                {
                    var pos = Bezier(i, (float)step / Steps, out _);
                    distances.Add(distances[distances.Count - 1] + Vector3.Distance(prev, pos));
                    prev = pos;
                }
        }

        public static bool TryCreate(UnrealPackage map, string[] words, int pathIndex, out CutsceneSpline result, bool pawnMotion = false)
        {
            result = null;
            if (pathIndex >= words.Length) return false;
            string group = words[pathIndex], start = null, end = null;
            float speed = 0, time = 0, accel = 0;
            bool align = false, easeFrom = false, easeTo = false;
            for (int i = pathIndex + 1; i < words.Length; i++)
            {
                var arg = words[i].ToLowerInvariant();
                if (arg.StartsWith("*") || arg == "noanimoverride") continue;
                if (arg == "align") { align = true; continue; }
                if (arg == "easefrom" || arg == "easebetween") easeFrom = true;
                if (arg == "easeto" || arg == "easebetween") easeTo = true;
                if (arg == "easefrom" || arg == "easeto" || arg == "easebetween") continue;
                int eq = arg.IndexOf('=');
                if (eq < 0) return false;
                var key = arg.Substring(0, eq);
                var value = arg.Substring(eq + 1);
                if (key == "start") { start = value; continue; }
                if (key == "dest") { end = value; continue; }
                if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ||
                    float.IsNaN(n) || float.IsInfinity(n) || n < 0) return false;
                if (key == "time") time = n;
                else if (key == "speed") speed = n * .0254f;
                else if (key == "accel") accel = n * .0254f;
                else return false;
            }
            var nodes = new List<ActorProperties>();
            var knots = new List<ActorProperties>();
            var names = new Dictionary<ActorProperties, string>();
            foreach (var e in LevelActors.InLevel(map))
            {
                if (map.ClassName(e) != "InterpolationPoint") continue;
                var node = ActorProperties.Read(map, e);
                if (string.IsNullOrEmpty(node.CutName)) node.CutName = e.Name;
                knots.Add(node);
                names[node] = e.Name;
                if (string.Equals(node.Tag, group, StringComparison.OrdinalIgnoreCase)) nodes.Add(node);
            }
            // Repair a missing path tag only when both authored endpoints uniquely identify the same path.
            if (nodes.Count == 0 && start != null && end != null)
            {
                var starts = knots.FindAll(n => string.Equals(n.CutName, start, StringComparison.OrdinalIgnoreCase));
                var ends = knots.FindAll(n => string.Equals(n.CutName, end, StringComparison.OrdinalIgnoreCase));
                if (starts.Count == 1 && ends.Count == 1 && !string.IsNullOrEmpty(starts[0].Tag) &&
                    string.Equals(starts[0].Tag, ends[0].Tag, StringComparison.OrdinalIgnoreCase))
                    nodes = knots.FindAll(n => string.Equals(n.Tag, starts[0].Tag, StringComparison.OrdinalIgnoreCase));
            }
            nodes.Sort((a,b) => a.PathIndex.CompareTo(b.PathIndex));
            int first = start == null ? 0 : nodes.FindIndex(n => string.Equals(n.CutName, start, StringComparison.OrdinalIgnoreCase));
            if (nodes.Count < 2 || first < 0) return false;
            var selected = new List<ActorProperties>();
            bool finished = false, loop = false;
            for (int step = 0; step <= nodes.Count; step++)
            {
                var node = nodes[(first + step) % nodes.Count];
                selected.Add(node);
                if (end != null && string.Equals(node.CutName, end, StringComparison.OrdinalIgnoreCase))
                {
                    finished = true;
                    break;
                }
                // Pawn.FollowSplinePath enters interpolation at the start marker's Next.
                // The start marker may itself terminate travel arriving from another segment.
                if (node.EndOfPath && !(pawnMotion && step == 0 &&
                    string.Equals(node.NextInterpolationPoint, names[nodes[(first + 1) % nodes.Count]],
                        StringComparison.OrdinalIgnoreCase))) break;
                if (step == nodes.Count) loop = true;
            }
            if ((end != null && !finished) || selected.Count < 2) return false;
            var path = new CutsceneSpline(selected);
            float length = path.distances[path.distances.Count - 1];
            if (length <= 0 || (time <= 0 && speed <= 0)) return false;
            path.Duration = time > 0 ? time : length / speed;
            path.Align = align;
            path.Loop = loop && end == null;
            path.HasDestination = end != null;
            // Use an acceleration-limited distance profile for authored easing.
            // The path is sampled by arc length so speed is independent of knot density.
            int ramps = (easeFrom ? 1 : 0) + (easeTo ? 1 : 0);
            if (ramps > 0)
            {
                float t = path.Duration;
                float ramp = accel > 0 ? (t - Mathf.Sqrt(Mathf.Max(0, t * t - 2 * ramps * length / accel))) / ramps : t / ramps;
                path.rampUp = easeFrom ? ramp : 0;
                path.rampDown = easeTo ? ramp : 0;
            }
            result = path;
            return true;
        }

        internal static CutsceneSpline Linear(List<ActorProperties> knots, float metresPerSecond)
        {
            var spline = new CutsceneSpline(knots);
            spline.Duration = spline.distances[spline.distances.Count - 1] / metresPerSecond;
            return spline;
        }

        internal static CutsceneSpline Follow(IList<ActorProperties> knots, float metresPerSecond, bool loop)
        {
            if (knots == null || knots.Count < 2 || !(metresPerSecond > 0f)) return null;
            var ordered = new List<ActorProperties>(knots);
            if (loop && !ReferenceEquals(ordered[0], ordered[ordered.Count - 1]))
                ordered.Add(ordered[0]);
            var spline = new CutsceneSpline(ordered);
            float length = spline.distances[spline.distances.Count - 1];
            if (!(length > 0f)) return null;
            spline.Duration = length / metresPerSecond;
            spline.Loop = loop;
            return spline;
        }

        internal float KnotTime(int index) => Duration * distances[index * Steps] / distances[distances.Count - 1];

        public Vector3 Sample(float seconds, out Vector3 direction)
        {
            float t = Loop ? Mathf.Repeat(seconds, Duration) : Mathf.Clamp(seconds, 0, Duration);
            float area = Duration - .5f * (rampUp + rampDown);
            float integral = t - .5f * rampUp;
            if (t < rampUp) integral = .5f * t * t / rampUp;
            if (rampDown > 0 && t > Duration - rampDown)
                integral = area - .5f * (Duration - t) * (Duration - t) / rampDown;
            float target = Mathf.Clamp01(integral / area) * distances[distances.Count - 1];
            int sample = distances.BinarySearch(target);
            if (sample < 0) sample = ~sample;
            sample = Mathf.Clamp(sample, 1, distances.Count - 1);
            float step = Mathf.InverseLerp(distances[sample - 1], distances[sample], target);
            return Bezier((sample - 1) / Steps, ((sample - 1) % Steps + step) / Steps, out direction);
        }

        private Vector3 Bezier(int i, float t, out Vector3 direction)
        {
            var a = points[i].Position;
            var b = a + points[i].OutgoingControl;
            var d = points[i + 1].Position;
            var c = d + points[i + 1].IncomingControl;
            var ab = Vector3.Lerp(a,b,t);
            var bc = Vector3.Lerp(b,c,t);
            var cd = Vector3.Lerp(c,d,t);
            var left = Vector3.Lerp(ab,bc,t);
            var right = Vector3.Lerp(bc,cd,t);
            direction = right - left;
            return Vector3.Lerp(left,right,t);
        }
    }
}
