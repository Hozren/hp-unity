using System;
using System.IO;
using System.Collections.Generic;
using Vector3 = System.Numerics.Vector3;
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
        internal int CollisionBound, BackLeaf, FrontLeaf;
        internal byte NodeFlags;
        internal bool IsCsg => VertexCount > 0 && (NodeFlags & 0x21) == 0;
    }

    public struct BspSurface
    {
        public int Texture, BasePoint, Normal, U, V, PanU, PanV, LightMap, BrushPoly;
        public uint Flags;

        public bool IsMirror => (Flags & 0x08000000u) != 0;
        public bool IsMountable => (Flags & 0x00001000u) != 0;
        internal bool IsLumosPanel => (Flags & 0x00800040u) == 0x00800040u;
        internal bool LumosAppears => (Flags & 0x00200000u) != 0;
        internal bool LumosInitiallyMarked => (Flags & 0x00040000u) != 0;
        public bool IsVisible { get { return (Flags & 0x00000001u) == 0; } }
        public bool IsSolid { get { return (Flags & 0x00000008u) == 0; } }
    }

    public sealed partial class BspWorld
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
        private int editorPolys;
        public ulong[] Visibility, Connectivity;
        public int[] LightActors, ZoneActors;
        private int[] leafLightStarts;
        public byte[] LightBits;
        public BspVector[] Points, Vectors;
        public int[] VertexPool;
        public BspNode[] Nodes;
        public BspSurface[] Surfaces;
        private bool rootOutside;
        private int[] leafHulls;

        // Level and cached brush BSP use the FBspSurf texture frame. Moving brushes built
        // from native FPolys populate the same fields with their authored projection.
        internal TextureFrame TextureProjection(BspSurface surface) =>
            new TextureFrame(Points[surface.BasePoint], Vectors[surface.U], Vectors[surface.V]);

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
            int name = Index(r);
            if ((uint)name >= p.Names.Length || p.Names[name] != "None")
                throw new InvalidDataException("Unexpected tagged world properties in " + e.Name);
            return r;
        }

        private static void SkipString(BinaryReader r)
        {
            int count = Index(r);
            Skip(r, count < 0 ? -2L * count : count);
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UnrealPackage, BspWorld>
            prepared = new System.Runtime.CompilerServices.ConditionalWeakTable<UnrealPackage, BspWorld>();

#if !UNITY_5_3_OR_NEWER && !HP2_COMPILED
        static BspWorld Resolve(UnrealPackage p)=>prepared.GetValue(p,Load);
#endif
        internal static void Prepare(UnrealPackage p) => Resolve(p);

        internal static BspWorld LoadScene(UnrealPackage p)
        {
            var source = Resolve(p);
            var scene = (BspWorld)source.MemberwiseClone();
            // Portrait overrides rewrite surface flags and textures per scene.
            scene.Surfaces = (BspSurface[])source.Surfaces.Clone();
            return scene;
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
                    Skip(r, 8); // zone mask
                    world.Nodes[i].NodeFlags = r.ReadByte();
                    world.Nodes[i].FirstVertex = Index(r);
                    world.Nodes[i].Surface = Index(r);
                    world.Nodes[i].Back = Index(r);
                    world.Nodes[i].Front = Index(r);
                    Index(r); // coplanar node
                    world.Nodes[i].CollisionBound = Index(r);
                    Index(r); // render bound
                    world.Nodes[i].BackZone = Index(r);
                    world.Nodes[i].FrontZone = Index(r);
                    world.Nodes[i].VertexCount = r.ReadByte();
                    world.Nodes[i].BackLeaf = r.ReadInt32();
                    world.Nodes[i].FrontLeaf = r.ReadInt32();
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
                // Cached BSP rendering and collision only need the arrays above.
                return world;
            }
        }

        private void ReadLighting(BinaryReader r)
        {
            r.ReadInt32(); // shared BSP sides
            int zones = r.ReadInt32();
            if (zones < 0 || zones > 64) throw new InvalidDataException("Invalid BSP zone count");
            Visibility = new ulong[zones];
            Connectivity = new ulong[zones];
            ZoneActors = new int[zones];
            for (int i = 0; i < zones; i++)
            {
                ZoneActors[i] = Index(r);
                Connectivity[i] = r.ReadUInt64();
                Visibility[i] = r.ReadUInt64();
            }
            editorPolys = Index(r);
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
            leafHulls = new int[Count(r, 4)];
            for (int i = 0; i < leafHulls.Length; i++) leafHulls[i] = r.ReadInt32();
            leafLightStarts = new int[Count(r, 11)];
            for (int i = 0; i < leafLightStarts.Length; i++)
            {
                Index(r); // zone
                leafLightStarts[i] = Index(r);
                Index(r); // permeating light list
                Skip(r, 8); // visible zones
            }
            LightActors = new int[Count(r, 1)];
            for (int i = 0; i < LightActors.Length; i++) LightActors[i] = Index(r);
            rootOutside = r.ReadInt32() != 0;
        }

        // ULevel::FindSpot checks the BSP with the actor extent, then tries six axial and
        // eight corner point traces. Actor bounds never enter this spawn point check.
        internal bool TryFindSpawnSpot(Vector3 requested, Vector3 extent,
            Func<Vector3, Vector3, (float time, Vector3 normal)> traceMover, out Vector3 adjusted)
        {
            Vector3 point = requested;
            if (!SpawnBoxIsClear(point, extent))
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Adjust(new Vector3(sign * extent.X, 0f, 0f), extent.X);
                    Adjust(new Vector3(0f, sign * extent.Y, 0f), extent.Y);
                    Adjust(new Vector3(0f, 0f, sign * extent.Z), extent.Z);
                }
                if (!SpawnBoxIsClear(point, extent))
                {
                    float extentSquared = extent.LengthSquared();
                    float diagonal = MathF.Sqrt(extentSquared) + 2f;
                    for (int x = -1; x <= 1; x += 2)
                    for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                        Adjust(new Vector3(x * extent.X, y * extent.Y, z * extent.Z), diagonal);

                    if (Vector3.DistanceSquared(point, requested) > 1.5f * extentSquared ||
                        !SpawnBoxIsClear(point, extent))
                    {
                        adjusted = requested;
                        return false;
                    }
                }
            }
            adjusted = point;
            return true;

            void Adjust(Vector3 offset, float scale)
            {
                float length = offset.Length();
                if (length <= 0f) return;
                var world = TraceSpawnPoint(point, offset);
                var mover = traceMover(point, offset);
                var hit = mover.time < world.time ? mover : world;
                if (hit.time >= 1f) return;
                // UModel::LineCheck pulls the point hit half an Unreal unit toward the start.
                float time = MathF.Max(0f, hit.time - .5f / length);
                point += hit.normal * ((1.05f - time) * scale);
            }
        }

        private static Vector3 Normal(BspNode node) =>
            new Vector3(node.PlaneNormal.X, node.PlaneNormal.Y, node.PlaneNormal.Z);

        private static float ProjectExtent(Vector3 normal, Vector3 extent) =>
            Vector3.Dot(Vector3.Abs(normal), extent);

        private bool SpawnBoxIsClear(Vector3 point, Vector3 extent)
        {
            return Visit(0, rootOutside, -1);

            bool Visit(int index, bool outside, int bound)
            {
                if (index < 0) return outside || bound < 0 || SeparatedFromLeafHull(bound, point, extent);
                if ((uint)index >= Nodes.Length) return true;
                var node = Nodes[index];
                var normal = Normal(node);
                float distance = Vector3.Dot(normal, point) - node.PlaneW;
                float support = ProjectExtent(normal, extent);
                bool csg = node.IsCsg;
                return (distance <= -support || Visit(node.Front, outside || csg, node.CollisionBound)) &&
                    (distance > support || Visit(node.Back, outside && !csg, node.CollisionBound));
            }
        }

        private bool SeparatedFromLeafHull(int bound, Vector3 point, Vector3 extent)
        {
            const int flipped = 0x40000000;
            var planes = new List<(Vector3 normal, float distance)>();
            int index = bound;
            while (leafHulls[index] != -1)
            {
                int entry = leafHulls[index++];
                var plane = Nodes[entry & ~flipped];
                float sign = (entry & flipped) == 0 ? 1f : -1f;
                var normal = Normal(plane) * sign;
                float distance = plane.PlaneW * sign;
                if (Vector3.Dot(normal, point) - distance >= ProjectExtent(normal, extent)) return true;
                planes.Add((normal, distance));
            }

            index++;
            var min = new Vector3(FloatAt(index), FloatAt(index + 1), FloatAt(index + 2));
            var max = new Vector3(FloatAt(index + 3), FloatAt(index + 4), FloatAt(index + 5));
            if (point.X + extent.X <= min.X - .1f || point.X - extent.X >= max.X - .1f ||
                point.Y + extent.Y <= min.Y - .1f || point.Y - extent.Y >= max.Y - .1f ||
                point.Z + extent.Z <= min.Z - .1f || point.Z - extent.Z >= max.Z + .1f) return true;

            // Box edges also separate a box from a convex BSP hull along the cross products
            // of both shapes' edges. Adjacent outward normals give each bevel's support plane.
            for (int i = 0; i < planes.Count; i++)
            for (int j = i + 1; j < planes.Count; j++)
            {
                var first = planes[i];
                var second = planes[j];
                var edge = Vector3.Cross(first.normal, second.normal);
                float inner = Vector3.Dot(first.normal, second.normal);
                float determinant = 1f - inner * inner;
                if (determinant < .000001f) continue;
                if (Separates(Vector3.Cross(edge, Vector3.UnitX)) ||
                    Separates(Vector3.Cross(edge, Vector3.UnitY)) ||
                    Separates(Vector3.Cross(edge, Vector3.UnitZ))) return true;

                bool Separates(Vector3 bevel)
                {
                    float length = bevel.Length();
                    if (length < .001f) return false;
                    bevel /= length;
                    float dotFirst = Vector3.Dot(bevel, first.normal);
                    float dotSecond = Vector3.Dot(bevel, second.normal);
                    float a = (dotFirst - inner * dotSecond) / determinant;
                    float b = (dotSecond - inner * dotFirst) / determinant;
                    if (a <= 0f && b <= 0f)
                    {
                        a = -a;
                        b = -b;
                        bevel = -bevel;
                    }
                    return a >= 0f && b >= 0f && Vector3.Dot(bevel, point) -
                        (a * first.distance + b * second.distance) >= ProjectExtent(bevel, extent);
                }
            }
            return false;

            float FloatAt(int at) => BitConverter.Int32BitsToSingle(leafHulls[at]);
        }

        private (float time, Vector3 normal) TraceSpawnPoint(Vector3 start, Vector3 delta)
        {
            float time = 1f;
            Vector3 normal = default;
            bool crossedOpenSpace = false;
            Visit(0, rootOutside, 0f, 1f, default);
            return (time, normal);

            void Visit(int index, bool outside, float begin, float end, Vector3 entering)
            {
                if (begin >= time) return;
                if (index < 0)
                {
                    if (outside) crossedOpenSpace = true;
                    else if (crossedOpenSpace)
                    {
                        time = begin;
                        normal = entering;
                    }
                    return;
                }
                if ((uint)index >= Nodes.Length) return;
                var node = Nodes[index];
                var planeNormal = Normal(node);
                float originDistance = Vector3.Dot(planeNormal, start) - node.PlaneW;
                float directionDistance = Vector3.Dot(planeNormal, delta);
                float a = originDistance + directionDistance * begin;
                float b = originDistance + directionDistance * end;
                bool frontOutside = outside || node.IsCsg;
                bool backOutside = outside && !node.IsCsg;
                if (a >= 0f && b >= 0f)
                    Visit(node.Front, frontOutside, begin, end, entering);
                else if (a < 0f && b < 0f)
                    Visit(node.Back, backOutside, begin, end, entering);
                else
                {
                    float mid = begin + (end - begin) * a / (a - b);
                    if (a >= 0f)
                    {
                        Visit(node.Front, frontOutside, begin, mid, entering);
                        Visit(node.Back, backOutside, mid, end, planeNormal);
                    }
                    else
                    {
                        Visit(node.Back, backOutside, begin, mid, entering);
                        Visit(node.Front, frontOutside, mid, end, -planeNormal);
                    }
                }
            }
        }


        public int FindZone(float x, float y, float z) => FindRegion(x, y, z, out _);

        internal int FindMeshLightStart(float x, float y, float z)
        {
            FindRegion(x, y, z, out int leaf);
            return leafLightStarts != null && (uint)leaf < leafLightStarts.Length ? leafLightStarts[leaf] : -1;
        }

        private int FindRegion(float x, float y, float z, out int leaf)
        {
            leaf = -1;
            int index = 0;
            for (int depth = 0; depth < Nodes.Length && (uint)index < Nodes.Length; depth++)
            {
                var node = Nodes[index];
                var n = node.PlaneNormal;
                bool front = x * n.X + y * n.Y + z * n.Z >= node.PlaneW;
                index = front ? node.Front : node.Back;
                if (index >= 0) continue;
                leaf = front ? node.FrontLeaf : node.BackLeaf;
                return front ? node.FrontZone : node.BackZone;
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
