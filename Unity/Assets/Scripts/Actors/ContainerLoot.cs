using System;
using System.IO;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Actors
{
    public sealed class ContainerLoot
    {
        public int Count;
        public bool Randomize;
        public string[] Classes = new string[8];
        public Vector3[] Points = new Vector3[8], Velocities = new Vector3[8];

        internal ContainerLoot Copy()
        {
            var copy = (ContainerLoot)MemberwiseClone();
            copy.Classes = (string[])Classes.Clone();
            copy.Points = (Vector3[])Points.Clone();
            copy.Velocities = (Vector3[])Velocities.Clone();
            return copy;
        }

        internal void ReadDefaults(UnrealPackage source, PackageExport cls)
        {
            if (TaggedDefaults.TryInt(source, cls, "iNumberOfBeans", out var count)) Count = count;
            if (TaggedDefaults.TryBool(source, cls, "bRandomBeans", out var random) ||
                TaggedDefaults.TryBool(source, cls, "bRandomBean", out random)) Randomize = random;
            for (int i = 0; i < Classes.Length; i++)
            {
                if (TaggedDefaults.TryObject(source, cls, "EjectedObjects", out var reference, i))
                    Classes[i] = source.ObjectName(reference);
                if (TaggedDefaults.TryStruct(source, cls, "ObjectStartPoint", "Vector", i, out var point)) Points[i] = Vector(point);
                if (TaggedDefaults.TryStruct(source, cls, "ObjectStartVelocity", "Vector", i, out var vel)) Velocities[i] = Vector(vel);
            }
        }

        internal static Vector3 Vector(byte[] bytes) => new Vector3(BitConverter.ToSingle(bytes, 4),
            BitConverter.ToSingle(bytes, 8), BitConverter.ToSingle(bytes, 0)) * .0254f;
    }
}
