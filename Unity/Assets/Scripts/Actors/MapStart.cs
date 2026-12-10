using System;
using System.IO;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Actors
{
    public static class MapStart
    {
        public static bool TryFind(UnrealPackage package, out Vector3 position, out Quaternion rotation)
        {
            return TryFind(package, null, out position, out rotation);
        }

        public static bool TryFind(UnrealPackage package, string incomingPortal, out Vector3 position, out Quaternion rotation)
        {
            return TryFind(package, incomingPortal, null, out position, out rotation);
        }

        public static bool TryFind(UnrealPackage package, string incomingPortal, string previousLevel,
            out Vector3 position, out Quaternion rotation, string selectedActor = null)
        {
            if (!string.IsNullOrEmpty(selectedActor))
            {
                foreach (var actor in LevelActors.InLevel(package))
                {
                    if (!IsDebugStart(package, actor) || !actor.Name.Equals(selectedActor, StringComparison.OrdinalIgnoreCase))
                        continue;
                    var start = ActorProperties.Read(package, actor);
                    position = start.Position;
                    rotation = start.Rotation;
                    return true;
                }
                throw new InvalidDataException("Player start not found: " + selectedActor);
            }
            if (!string.IsNullOrEmpty(previousLevel))
            {
                PackageExport selectedStart = null;
                foreach (var actor in LevelActors.InLevel(package))
                {
                    if (package.ClassName(actor) != "SmartStart") continue;
                    string source = ActorProperties.Read(package, actor).PreviousLevelName;
                    if (string.Equals(source, previousLevel, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedStart = actor;
                        break;
                    }
                    // Grounds_Night stores EntryHall_hub.unr, but Harry travels with EntryHall_hub.
                    if (selectedStart == null && string.Equals(source, previousLevel + ".unr", StringComparison.OrdinalIgnoreCase))
                        selectedStart = actor;
                }
                if (selectedStart != null)
                {
                    var smart = ActorProperties.Read(package, selectedStart);
                    position = smart.Position;
                    rotation = smart.Rotation;
                    Debug.Log($"SmartStart {selectedStart.Name} from {previousLevel} at {position}");
                    return true;
                }
            }
            ActorProperties first = null;
            ActorProperties enabled = null;
            position = Vector3.zero;
            rotation = Quaternion.identity;
            foreach (var actor in LevelActors.InLevel(package))
            {
                string type = package.ClassName(actor);
                if (type == "Teleporter" && !String.IsNullOrEmpty(incomingPortal))
                {
                    var teleporter = ActorProperties.Read(package, actor);
                    if (String.Equals(teleporter.Tag, incomingPortal, StringComparison.OrdinalIgnoreCase))
                    {
                        position = teleporter.Position;
                        rotation = teleporter.Rotation;
                        return true;
                    }
                }
                if (type != "PlayerStart") continue;
                var start = ActorProperties.Read(package, actor);
                if (!start.SinglePlayerStart) continue;
                if (first == null) first = start;
                if (enabled == null && start.Enabled) enabled = start;
            }
            var selected = enabled ?? first;
            if (selected == null) return false;
            position = selected.Position;
            rotation = selected.Rotation;
            return true;
        }

        internal static bool IsDebugStart(UnrealPackage package, PackageExport actor)
        {
            string type = package.ClassName(actor);
            return type == "SmartStart" || (type == "PlayerStart" && ActorProperties.Read(package, actor).SinglePlayerStart);
        }
    }
}


