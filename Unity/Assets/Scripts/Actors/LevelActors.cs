using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Packages;

namespace Hp2.Actors
{
    internal static class LevelActors
    {
        // Unreal AllActors traverses the Level actor array in serialized order.
        internal static IEnumerable<PackageExport> InLevel(UnrealPackage package)
        {
            var level = Array.Find(package.Exports, e => package.ClassName(e) == "Level");
            if (level == null) throw new InvalidDataException("Missing Level export");
            using (var reader = new BinaryReader(new MemoryStream(package.ReadPayload(level))))
            {
                if (package.Names[UnrealPackage.Compact(reader)] != "None")
                    throw new InvalidDataException("Unsupported level properties");
                int count = reader.ReadInt32();
                int capacity = reader.ReadInt32();
                if (count < 0 || capacity < count || count > reader.BaseStream.Length)
                    throw new InvalidDataException("Invalid Level actor array");
                var seen = new HashSet<int>();
                for (int i = 0; i < count; i++)
                {
                    int index = UnrealPackage.Compact(reader);
                    if (index == 0) continue;
                    if (index < 1 || index > package.Exports.Length)
                        throw new InvalidDataException("Invalid Level actor index");
                    if (seen.Add(index)) yield return package.Exports[index - 1];
                }
            }
        }
    }
}
