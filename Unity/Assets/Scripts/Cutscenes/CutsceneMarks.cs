using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Cutscenes
{
    internal sealed class CutsceneMarks
    {
        private readonly UnrealPackage map;
        private Dictionary<string, ActorProperties> poses;
        private Dictionary<string, ActorProperties> actorNames;
        private readonly Dictionary<string, Vector3> movedMarks = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
        public void SetPosition(string name, Vector3 position) => movedMarks[name] = position;

        public CutsceneMarks(UnrealPackage map) { this.map = map; }

        public bool TryPosition(string name, out Vector3 position)
        {
            return TryPose(name, out position, out _);
        }

        public bool TryPose(string name, out Vector3 position, out Quaternion rotation)
        {
            if (poses == null)
            {
                poses = new Dictionary<string, ActorProperties>(StringComparer.OrdinalIgnoreCase);
                actorNames = new Dictionary<string, ActorProperties>(StringComparer.OrdinalIgnoreCase);
                foreach (var actor in LevelActors.InLevel(map))
                {
                    string type = map.ClassName(actor);
                    var properties = ActorProperties.Read(map, actor);
                    // Cutscenes also use named level actors such as SmartStart and ResolveHPointTies as marks.
                    if (string.IsNullOrEmpty(properties.CutName) && type != "CutMark" && type != "CutCameraPos" &&
                        type != "InterpolationPoint" && type != "PatrolPoint") continue;
                    string cutName = string.IsNullOrEmpty(properties.CutName) ? actor.Name : properties.CutName;
                    if (!poses.ContainsKey(cutName)) poses.Add(cutName, properties);
                    actorNames[actor.Name] = properties;
                }
            }
            if (poses.TryGetValue(name, out var pose) || actorNames.TryGetValue(name, out pose))
            {
                if (!movedMarks.TryGetValue(name, out position)) position = pose.Position;
                rotation = pose.Rotation;
                return true;
            }
            position = default;
            rotation = Quaternion.identity;
            return false;
        }
    }
}
