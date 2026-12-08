using System;
using System.IO;
using Hp2.Packages;

namespace Hp2.Geometry
{
    // Serialized coordinates remain in Unreal units for projection and collision.
    public struct BspVector
    {
        public float X, Y, Z;
    }

    public struct BspNode
    {
        public BspVector PlaneNormal;
        public float PlaneW;
        public int FirstVertex, VertexCount, Surface, FrontZone, BackZone, Front, Back;
    }

    public struct BspSurface
    {
        public int Texture, BasePoint, Normal, U, V, PanU, PanV, LightMap, BrushPoly;
        public uint Flags;

        public bool IsMirror => (Flags & 0x08000000u) != 0;
        public bool IsMountable => (Flags & 0x00001000u) != 0;
        public bool IsVisible { get { return (Flags & 0x00000001u) == 0; } }
        public bool IsSolid { get { return (Flags & 0x00000008u) == 0; } }
    }

    public sealed class BspWorld
    {
        internal readonly struct TextureFrame
        {
            internal readonly BspVector Origin, U, V;

            internal TextureFrame(BspVector origin, BspVector u, BspVector v)
            {
                Origin = origin;
                U = u;
                V = v;
            }
        }

        public struct LightMapIndex
        {
            public int Offset, Width, Height, FirstLight;
            public float PanU, PanV, ScaleU, ScaleV;
        }

        public LightMapIndex[] LightMaps;
        public int[] LightActors, ZoneActors;
        public byte[] LightBits;
        public BspVector[] Points, Vectors;
        public int[] VertexPool;
        public BspNode[] Nodes;
        public BspSurface[] Surfaces;
        private TextureFrame[] brushTextureFrames;

        internal TextureFrame TextureProjection(BspSurface surface) =>
            brushTextureFrames != null && (uint)surface.BrushPoly < brushTextureFrames.Length
                ? brushTextureFrames[surface.BrushPoly]
                : new TextureFrame(Points[surface.BasePoint], Vectors[surface.U], Vectors[surface.V]);

        private static int Index(BinaryReader r) { return UnrealPackage.Compact(r); }

        private static void Skip(BinaryReader r, long bytes)
        {
            if (bytes < 0 || bytes > r.BaseStream.Length - r.BaseStream.Position)
                throw new InvalidDataException("BSP field exceeds payload");
            r.BaseStream.Position += bytes;
        }

        private static int Count(BinaryReader r, int minimum)
        {
            int count = Index(r);
            if (count < 0 || count > (r.BaseStream.Length - r.BaseStream.Position) / minimum)
                throw new InvalidDataException("Invalid BSP array count");
            return count;
        }

        private static BinaryReader NativeData(UnrealPackage p, PackageExport e)
        {
            var r = new BinaryReader(new MemoryStream(p.ReadPayload(e), false));
            if ((e.Flags & 0x02000000) != 0)
            {
                int stateNode = Index(r);
                Index(r);
                Skip(r, 12);
                if (stateNode != 0) Index(r);
            }
            if (p.Names[Index(r)] != "None")
                throw new InvalidDataException("Unexpected tagged world properties in " + e.Name);
            return r;
        }

        private static void SkipString(BinaryReader r)
        {
            int count = Index(r);
            Skip(r, count < 0 ? -2L * count : count);
        }

        public static BspWorld Load(UnrealPackage p)
        {
            var level = Array.Find(p.Exports, e => p.ClassName(e) == "Level");
            if (level == null) throw new InvalidDataException("Missing Level export");
            PackageExport model;
            using (var r = NativeData(p, level))
            {
                int actors = r.ReadInt32();
                int capacity = r.ReadInt32();
                if (actors < 0 || actors > capacity || actors > r.BaseStream.Length)
                    throw new InvalidDataException("Invalid actor array");
                for (int i = 0; i < actors; i++) Index(r);
                for (int i = 0; i < 4; i++) SkipString(r);
                int options = Count(r, 1);
                for (int i = 0; i < options; i++) SkipString(r);
                Skip(r, 8);
                int reference = Index(r);
                if (reference <= 0 || reference > p.Exports.Length)
                    throw new InvalidDataException("Invalid world model reference");
                model = p.Exports[reference - 1];
                if (p.ClassName(model) != "Model") throw new InvalidDataException("World model type mismatch");
            }
            return LoadModel(p, model, true);
        }

        public static BspWorld LoadModel(UnrealPackage p, PackageExport model, bool readLighting = false)
        {
            using (var r = NativeData(p, model))
            {
                Skip(r, 41); // FBox and FSphere of UPrimitive
                var world = new BspWorld();
                world.Vectors = ReadVectors(r);
                world.Points = ReadVectors(r);
                world.Nodes = new BspNode[Count(r, 43)];
                for (int i = 0; i < world.Nodes.Length; i++)
                {
                    world.Nodes[i].PlaneNormal = new BspVector { X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle() };
                    world.Nodes[i].PlaneW = r.ReadSingle();
                    Skip(r, 9); // zone mask and flags
                    world.Nodes[i].FirstVertex = Index(r);
                    world.Nodes[i].Surface = Index(r);
                    world.Nodes[i].Back = Index(r);
                    world.Nodes[i].Front = Index(r);
                    Index(r); // coplanar node
                    Index(r); // collision bound
                    Index(r); // render bound
                    world.Nodes[i].BackZone = Index(r);
                    world.Nodes[i].FrontZone = Index(r);
                    world.Nodes[i].VertexCount = r.ReadByte();
                    Skip(r, 8); // leaves
                }
                world.Surfaces = new BspSurface[Count(r, 16)];
                for (int i = 0; i < world.Surfaces.Length; i++)
                {
                    var s = new BspSurface();
                    s.Texture = Index(r);
                    s.Flags = r.ReadUInt32();
                    s.BasePoint = Index(r);
                    s.Normal = Index(r);
                    s.U = Index(r);
                    s.V = Index(r);
                    s.LightMap = Index(r);
                    s.BrushPoly = Index(r);
                    s.PanU = r.ReadInt16();
                    s.PanV = r.ReadInt16();
                    Index(r); // brush actor
                    world.Surfaces[i] = s;
                }
                world.VertexPool = new int[Count(r, 2)];
                for (int i = 0; i < world.VertexPool.Length; i++)
                {
                    world.VertexPool[i] = Index(r);
                    Index(r); // shared side
                }
                if (readLighting) world.ReadLighting(r);
                else if (Array.Exists(world.Surfaces, surface => surface.BrushPoly >= 0))
                {
                    r.ReadInt32(); // shared sides
                    int zones = r.ReadInt32();
                    if (zones < 0 || zones > 64) throw new InvalidDataException("Invalid brush zone count");
                    for (int i = 0; i < zones; i++) { Index(r); Skip(r, 16); }
                    int polys = Index(r);
                    if (polys > 0) world.ReadBrushMaterials(p, p.Exports[polys - 1]);
                }
                return world;
            }
        }

        private void ReadBrushMaterials(UnrealPackage package, PackageExport polys)
        {
            // The source FPoly stores the complete authored texture projection. The collision
            // BSP can retain an older projection after an artist edits the polygon.
            using (var r = NativeData(package, polys))
            {
                int count = r.ReadInt32(), capacity = r.ReadInt32();
                if (count < 0 || capacity < count || count > r.BaseStream.Length / 60)
                    throw new InvalidDataException("Invalid moving brush polygon count");
                var materials = new (int texture, short panU, short panV)[count];
                brushTextureFrames = new TextureFrame[count];
                for (int i = 0; i < count; i++)
                {
                    int vertices = Count(r, 12);
                    var origin = ReadVector(r);
                    Skip(r, 12); // normal
                    brushTextureFrames[i] = new TextureFrame(origin, ReadVector(r), ReadVector(r));
                    Skip(r, 12L * vertices + 4); // vertices and flags
                    Index(r); // owner
                    int texture = Index(r);
                    Index(r); // item name
                    Index(r); // link
                    Index(r); // editor brush polygon
                    materials[i] = (texture, r.ReadInt16(), r.ReadInt16());
                }
                for (int i = 0; i < Surfaces.Length; i++)
                {
                    int poly = Surfaces[i].BrushPoly;
                    if ((uint)poly >= count) continue;
                    var material = materials[poly];
                    Surfaces[i].Texture = material.texture;
                    Surfaces[i].PanU = material.panU;
                    Surfaces[i].PanV = material.panV;
                }
            }
        }

        private void ReadLighting(BinaryReader r)
        {
            r.ReadInt32(); // shared BSP sides
            int zones = r.ReadInt32();
            if (zones < 0 || zones > 64) throw new InvalidDataException("Invalid BSP zone count");
            ZoneActors = new int[zones];
            for (int i = 0; i < zones; i++)
            {
                ZoneActors[i] = Index(r);
                Skip(r, 16); // connectivity and visibility masks
            }
            Index(r); // editor polygons
            LightMaps = new LightMapIndex[Count(r, 30)];
            for (int i = 0; i < LightMaps.Length; i++)
            {
                var m = new LightMapIndex { Offset = r.ReadInt32(), PanU = r.ReadSingle(), PanV = r.ReadSingle() };
                r.ReadSingle(); // third component of the map origin
                m.Width = Index(r);
                m.Height = Index(r);
                m.ScaleU = r.ReadSingle();
                m.ScaleV = r.ReadSingle();
                m.FirstLight = r.ReadInt32();
                LightMaps[i] = m;
            }
            LightBits = r.ReadBytes(Count(r, 1));
            Skip(r, Count(r, 25) * 25L); // bounds
            Skip(r, Count(r, 4) * 4L); // leaf collision hulls
            int leaves = Count(r, 11);
            for (int i = 0; i < leaves; i++)
            {
                Index(r);
                Index(r);
                Index(r);
                Skip(r, 8);
            }
            LightActors = new int[Count(r, 1)];
            for (int i = 0; i < LightActors.Length; i++) LightActors[i] = Index(r);
        }

        public int FindZone(float x, float y, float z)
        {
            int index = 0;
            for (int depth = 0; depth < Nodes.Length && (uint)index < Nodes.Length; depth++)
            {
                var node = Nodes[index];
                var n = node.PlaneNormal;
                bool front = x * n.X + y * n.Y + z * n.Z >= node.PlaneW;
                index = front ? node.Front : node.Back;
                if (index < 0) return front ? node.FrontZone : node.BackZone;
            }
            return 0;
        }

        private static BspVector[] ReadVectors(BinaryReader r)
        {
            var result = new BspVector[Count(r, 12)];
            for (int i = 0; i < result.Length; i++) result[i] = ReadVector(r);
            return result;
        }

        private static BspVector ReadVector(BinaryReader r) =>
            new BspVector { X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle() };
    }
}

