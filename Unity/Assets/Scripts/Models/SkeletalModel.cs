using System;
using System.IO;
using Hp2.Packages;

namespace Hp2.Models
{
    public struct MeshPoint { public float X, Y, Z; }
    public struct MeshWedge { public int Point; public float U, V; }
    public struct MeshFace { public int A, B, C, Material; }
    public struct MeshMaterial { public uint Flags, ExtendedFlags; public int TextureSlot; }
    public struct MeshBone
    {
        public string Name;
        public MeshPoint Position;
        public float Qx, Qy, Qz, Qw;
        public int Parent, FirstWeight, WeightCount;
    }
    public struct MeshInfluence { public int Point; public ushort Weight; }

    public sealed class SkeletalModel
    {
        public MeshPoint[] Points, LocalPoints;
        public MeshPoint Scale, Origin, BoundsMin, BoundsMax;
        public int OriginPitch, OriginYaw, OriginRoll;
        public MeshWedge[] Wedges;
        public MeshFace[] Faces;
        public MeshMaterial[] Materials;
        public int[] Textures;
        public MeshBone[] Bones;
        public MeshInfluence[] Influences;
        public int Animation;
        internal int WeaponBone = -1;
        internal MeshPoint WeaponOrigin, WeaponForward, WeaponUp;

        private static int Count(BinaryReader r, int stride)
        {
            int n = UnrealPackage.Compact(r);
            if (n < 0 || n > (r.BaseStream.Length - r.BaseStream.Position) / stride)
                throw new InvalidDataException("Invalid mesh array length");
            return n;
        }

        private static void Skip(BinaryReader r, int size)
        {
            if (size < 0 || size > r.BaseStream.Length - r.BaseStream.Position)
                throw new InvalidDataException("Field exceeds mesh export");
            r.BaseStream.Position += size;
        }
        private static void SkipArray(BinaryReader r, int stride) { Skip(r, Count(r, stride) * stride); }

        private static MeshPoint Vector(BinaryReader r)
        {
            return new MeshPoint { X=r.ReadSingle(), Y=r.ReadSingle(), Z=r.ReadSingle() };
        }

        private static MeshPoint[] PointsArray(BinaryReader r)
        {
            var a = new MeshPoint[Count(r, 12)];
            for (int i=0; i<a.Length; i++) a[i] = Vector(r);
            return a;
        }

        // Each v115 lazy array stores an absolute end offset in the source package.
        private static void SkipLazy(BinaryReader r, PackageExport export)
        {
            int end = r.ReadInt32() - export.SerialOffset;
            if (end < r.BaseStream.Position || end > r.BaseStream.Length)
                throw new InvalidDataException("Invalid lazy mesh stream");
            r.BaseStream.Position = end;
        }

        public static SkeletalModel Read(UnrealPackage p, PackageExport export)
        {
            if (p.Version != 115 || p.ClassName(export) != "SkeletalMesh")
                throw new NotSupportedException("Expected a version-115 SkeletalMesh");
            using (var r = new BinaryReader(new MemoryStream(p.ReadPayload(export), false)))
            {
                var result = new SkeletalModel();
                if (p.Names[UnrealPackage.Compact(r)] != "None" || p.Names[UnrealPackage.Compact(r)] != "None")
                    throw new InvalidDataException("Unexpected mesh header");
                result.BoundsMin = Vector(r);
                result.BoundsMax = Vector(r);
                Skip(r, 17); // validity byte and UPrimitive sphere
                SkipLazy(r, export); // vertex frames
                SkipLazy(r, export); // triangles
                SkipLazy(r, export); // additional vertex stream
                int seqs = Count(r, 15);
                for (int i=0; i<seqs; i++)
                {
                    UnrealPackage.Compact(r); UnrealPackage.Compact(r);
                    Skip(r, 8);
                    int n = Count(r, 5);
                    for (int j=0; j<n; j++) { r.ReadSingle(); UnrealPackage.Compact(r); }
                    r.ReadSingle();
                }
                SkipLazy(r, export); // vertex connects
                Skip(r, 41);
                SkipLazy(r, export); // vertex links
                result.Textures = new int[Count(r, 1)];
                for (int i=0; i<result.Textures.Length; i++) result.Textures[i] = UnrealPackage.Compact(r);
                SkipArray(r,25); SkipArray(r,16); // per-frame bounds
                Skip(r,16);
                result.Scale = Vector(r);
                result.Origin = Vector(r);
                result.OriginPitch = r.ReadInt32(); result.OriginYaw = r.ReadInt32(); result.OriginRoll = r.ReadInt32();
                Skip(r,8); SkipArray(r,4); // current bounds frame and texture LOD
                SkipArray(r,2); SkipArray(r,2); // collapse point indices, face levels
                result.Faces = new MeshFace[Count(r,8)];
                for (int i=0; i<result.Faces.Length; i++)
                    result.Faces[i] = new MeshFace { A=r.ReadUInt16(), B=r.ReadUInt16(), C=r.ReadUInt16(), Material=r.ReadUInt16() };
                SkipArray(r,2); SkipArray(r,4); // collapse wedge indices and packed wedges
                result.Materials = new MeshMaterial[Count(r,12)];
                for (int i=0; i<result.Materials.Length; i++)
                    result.Materials[i] = new MeshMaterial { Flags=r.ReadUInt32(), ExtendedFlags=r.ReadUInt32(), TextureSlot=r.ReadInt32() };
                SkipArray(r,8); Skip(r,32); SkipArray(r,2); Skip(r,4);
                result.Wedges = new MeshWedge[Count(r,12)];
                for (int i=0; i<result.Wedges.Length; i++)
                {
                    int point = r.ReadUInt16();
                    r.ReadUInt16(); // alignment
                    result.Wedges[i] = new MeshWedge { Point=point, U=r.ReadSingle(), V=r.ReadSingle() };
                }
                result.Points = PointsArray(r);
                result.Bones = new MeshBone[Count(r,57)];
                for (int i=0; i<result.Bones.Length; i++)
                {
                    var b = new MeshBone { Name=p.Names[UnrealPackage.Compact(r)] };
                    r.ReadUInt32();
                    b.Qx=r.ReadSingle(); b.Qy=r.ReadSingle(); b.Qz=r.ReadSingle(); b.Qw=r.ReadSingle();
                    b.Position=Vector(r);
                    Skip(r,20); // length, dimensions, child count
                    b.Parent=r.ReadInt32();
                    result.Bones[i]=b;
                }
                if (Count(r,8) != result.Bones.Length) throw new InvalidDataException("Invalid bone influence table");
                for (int i=0; i<result.Bones.Length; i++)
                {
                    result.Bones[i].FirstWeight = r.ReadUInt16();
                    result.Bones[i].WeightCount = r.ReadUInt16();
                    Skip(r,4); // detail limits
                }
                result.Influences = new MeshInfluence[Count(r,4)];
                for (int i=0; i<result.Influences.Length; i++)
                    result.Influences[i]=new MeshInfluence { Point=r.ReadUInt16(), Weight=r.ReadUInt16() };
                result.LocalPoints = PointsArray(r);
                r.ReadInt32(); // skeletal depth
                result.Animation = UnrealPackage.Compact(r);
                // v115 stores a skeletal weapon attachment as a bone index and FCoords.
                if (r.BaseStream.Length - r.BaseStream.Position >= 52)
                {
                    result.WeaponBone = r.ReadInt32();
                    result.WeaponOrigin = Vector(r);
                    result.WeaponForward = Vector(r);
                    Vector(r); // The second axis follows from the forward and up axes.
                    result.WeaponUp = Vector(r);
                }
                result.Validate();
                return result;
            }
        }

        private void Validate()
        {
            foreach (var f in Faces)
                if (f.A >= Wedges.Length || f.B >= Wedges.Length || f.C >= Wedges.Length || f.Material >= Materials.Length)
                    throw new InvalidDataException("Invalid face index");
            foreach (var w in Wedges)
                if (w.Point >= Points.Length) throw new InvalidDataException("Invalid wedge point");
            for (int i=0; i<Bones.Length; i++)
                if (Bones[i].Parent < 0 || Bones[i].Parent > i || (i != 0 && Bones[i].Parent == i) ||
                    Bones[i].FirstWeight + Bones[i].WeightCount > Influences.Length)
                    throw new InvalidDataException("Invalid bone hierarchy or influence range");
            foreach (var inf in Influences)
                if (inf.Point >= Points.Length) throw new InvalidDataException("Invalid influence point");
        }
    }
}
