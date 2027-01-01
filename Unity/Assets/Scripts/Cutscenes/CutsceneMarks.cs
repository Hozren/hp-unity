using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Cutscenes
{
    internal sealed class CutsceneMarks
    {
        private readonly UnrealPackage map;
        private readonly MapMoverAttachments attachments;
        private readonly struct Mark
        {
            internal readonly PackageExport Actor;
            internal readonly ActorProperties Properties;
            internal Mark(PackageExport actor, ActorProperties properties)
            {
                Actor = actor;
                Properties = properties;
            }
        }
        private Dictionary<string, Mark> poses;
        private Dictionary<string, Mark> actorNames;
        private Dictionary<string, Mark> cutMarks;
        private readonly Dictionary<string, Vector3> movedMarks = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> loggedAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public void SetPosition(string name, Vector3 position) => movedMarks[name] = position;

        public CutsceneMarks(UnrealPackage map, MapMoverAttachments attachments)
        {
            this.map = map;
            this.attachments = attachments;
        }

        public bool TryPosition(string name, out Vector3 position)
        {
            return TryPose(name, out position, out _);
        }

        public bool TryPose(string name, out Vector3 position, out Quaternion rotation)
            => TryPose(name, out position, out rotation, out _);

        internal bool TryPose(string name, out Vector3 position, out Quaternion rotation, out bool followsMover)
        {
            followsMover = false;
            if (poses == null)
            {
                poses = new Dictionary<string, Mark>(StringComparer.OrdinalIgnoreCase);
                actorNames = new Dictionary<string, Mark>(StringComparer.OrdinalIgnoreCase);
                cutMarks = new Dictionary<string, Mark>(StringComparer.OrdinalIgnoreCase);
                foreach (var actor in LevelActors.InLevel(map))
                {
                    string type = map.ClassName(actor);
                    var properties = ActorProperties.Read(map, actor);
                    // Cutscenes also use named level actors such as SmartStart and ResolveHPointTies as marks.
                    if (string.IsNullOrEmpty(properties.CutName) && type != "CutMark" && type != "CutCameraPos" &&
                        type != "InterpolationPoint" && type != "PatrolPoint") continue;
                    string cutName = string.IsNullOrEmpty(properties.CutName) ? actor.Name : properties.CutName;
                    var mark = new Mark(actor, properties);
                    if (!poses.ContainsKey(cutName)) poses.Add(cutName, mark);
                    actorNames[actor.Name] = mark;
                    if (type.Equals("CutMark", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!cutMarks.ContainsKey(cutName)) cutMarks.Add(cutName, mark);
                        if (!cutMarks.ContainsKey(actor.Name)) cutMarks.Add(actor.Name, mark);
                    }
                }
            }
            Mark pose;
            bool found = poses.TryGetValue(name, out pose) || actorNames.TryGetValue(name, out pose);
            // Some original maps tag a destination CutMark without the "_Loc" suffix
            // (Quidditch CutMark30 is tagged GFemSly4 while GiveMeKids.int runs
            // GFemSly4_Loc). Keep the strict lookup first and only fall back to a
            // CutMark with the base name, never to a character's live transform.
            if (!found && name.Length > 4 && name.EndsWith("_Loc", StringComparison.OrdinalIgnoreCase))
            {
                string baseName = name.Substring(0, name.Length - 4);
                Mark candidate;
                if (cutMarks.TryGetValue(baseName, out candidate))
                {
                    pose = candidate;
                    found = true;
                    if (loggedAliases.Add(name))
                        Debug.Log($"Cutscene mark alias {name} -> {pose.Actor.Name} ({map.ClassName(pose.Actor)})");
                }
            }
            if (found)
            {
                var authored = pose.Properties;
                position = authored.Position;
                rotation = authored.Rotation;
                if (attachments && attachments.TryGetPose(pose.Actor, position, rotation, out var movedPosition, out var movedRotation))
                {
                    followsMover = true;
                    position = movedPosition;
                    rotation = movedRotation;
                }
                if (movedMarks.TryGetValue(name, out var scriptPosition)) position = scriptPosition;
                return true;
            }
            position = default;
            rotation = Quaternion.identity;
            return false;
        }
    }
}
