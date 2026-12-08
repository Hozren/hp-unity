using System;
using System.IO;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Cutscenes.Editor
{
    public static class CutsceneSplineCheck
    {
        public static void Run()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../GameData"));
            var map = UnrealPackage.Open(Path.Combine(root, "Maps/PrivetDr.unr"));
            var marks = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
            foreach (var actor in map.Exports)
            {
                if (map.ClassName(actor) != "InterpolationPoint") continue;
                var props = ActorProperties.Read(map, actor);
                if (!string.IsNullOrEmpty(props.CutName)) marks[props.CutName] = props.Position;
            }
            var intro = CutsceneScript.Load(Path.Combine(root, "System/cutscenes/00001PrivetIntro.int"));
            foreach (var item in new[] { (12, "Owlstart", "", 0f), (15, "StartCranePosition", "EndCranePosition", 18f),
                                         (17, "StartTargetPosition", "EndTargetPosition", 12f) })
            {
                var args = intro.Threads[0][item.Item1].Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                int pathIndex = Array.FindIndex(args, x => x.Equals("FollowSpline", StringComparison.OrdinalIgnoreCase)) + 1;
                if (!CutsceneSpline.TryCreate(map, args, pathIndex, out var path) ||
                    !marks.TryGetValue(item.Item2, out var start) || Vector3.Distance(start, path.Sample(0, out _)) > .001f)
                    throw new InvalidDataException("Invalid authored path " + args[pathIndex]);
                var middle = path.Sample(path.Duration * .5f, out var tangent);
                if ((middle - start).sqrMagnitude < .01f || tangent.sqrMagnitude == 0f)
                    throw new InvalidDataException("No motion on " + args[pathIndex]);
                if (item.Item4 > 0 && (!Mathf.Approximately(item.Item4, path.Duration) ||
                    !marks.TryGetValue(item.Item3, out var end) || Vector3.Distance(end, path.Sample(path.Duration, out _)) > .001f))
                    throw new InvalidDataException("Invalid destination or time for " + args[pathIndex]);
                Debug.Log($"Intro path verified: {args[pathIndex]}, duration {path.Duration:F2}s, midpoint {middle}.");
            }
        }
    }
}

