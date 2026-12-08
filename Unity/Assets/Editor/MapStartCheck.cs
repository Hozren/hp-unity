using System;
using System.IO;
using Hp2.Actors;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Editor
{
    public static class MapStartCheck
    {
        public static void Run()
        {
            var paths = Directory.GetFiles(Path.Combine(Application.dataPath, "../../GameData/Maps"), "*.unr");
            int lights = 0;
            foreach (var path in paths)
            {
                var package = UnrealPackage.Open(path);
                if (!MapStart.TryFind(package, out var location, out var rotation) ||
                    float.IsNaN(location.sqrMagnitude) || float.IsInfinity(location.sqrMagnitude))
                    throw new InvalidDataException(path);
                foreach (var actor in package.Exports)
                    if (package.ClassName(actor) == "Light")
                    {
                        ActorProperties.Read(package, actor);
                        lights++;
                    }
                Debug.Log($"{Path.GetFileName(path)} start {location} rotation {rotation.eulerAngles}");
            }
            Debug.Log($"Spawn check passed: {paths.Length} maps, {lights} lights");
        }
    }
}

