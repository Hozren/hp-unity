using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Packages;

namespace Hp2.Geometry
{
    public sealed partial class BspWorld
    {
        // The moving-brush tracker inserts FPolys into the level BSP. The serialized
        // brush BSP is a separate model for clipping and often has no lightmap indices.
        // The shadow masks in the brush UModel are indexed by FPoly.iBrushPoly.
        internal BspWorld ReadLitMoverPolys(UnrealPackage package, BspWorld level)
        {
            if ((uint)(editorPolys - 1) >= package.Exports.Length || LightMaps.Length == 0) return null;
            var export = package.Exports[editorPolys - 1];
            if (package.ClassName(export) != "Polys") return null;
            using var reader = NativeData(package, export);
            int count = reader.ReadInt32(), capacity = reader.ReadInt32();
            if (count == 0) return null;
            // A triangle uses at least 98 bytes with one-byte compact indices.
            if (count < 0 || count > capacity || count > (reader.BaseStream.Length - reader.BaseStream.Position) / 98)
                throw new InvalidDataException("Invalid polygon count in " + export.Name);
            var result = new BspWorld
            {
                Nodes = new BspNode[count], Surfaces = new BspSurface[count],
                LightMaps = LightMaps, LightActors = LightActors, LightBits = LightBits, ZoneActors = level.ZoneActors,
            };
            var points = new List<BspVector>();
            var vectors = new List<BspVector>();
            var vertexPool = new List<int>();
            bool hasMappedSurface = false;
            for (int i = 0; i < count; i++)
            {
                int vertices = Index(reader);
                if (vertices < 3 || vertices > 64) throw new InvalidDataException("Invalid mover polygon in " + export.Name);
                int basePoint = points.Count, normal = vectors.Count, firstVertex = vertexPool.Count;
                points.Add(ReadVector(reader));
                vectors.Add(ReadVector(reader));
                vectors.Add(ReadVector(reader));
                vectors.Add(ReadVector(reader));
                for (int v = 0; v < vertices; v++)
                {
                    vertexPool.Add(points.Count);
                    points.Add(ReadVector(reader));
                }
                uint flags = reader.ReadUInt32();
                Index(reader); // actor
                int texture = Index(reader);
                Index(reader); // item name
                Index(reader); // transient link into the level BSP
                int brushPoly = Index(reader);
                var surface = new BspSurface
                {
                    Flags = flags, Texture = texture, BasePoint = basePoint, Normal = normal, U = normal + 1, V = normal + 2,
                    BrushPoly = brushPoly, PanU = reader.ReadInt16(), PanV = reader.ReadInt16(), LightMap = -1,
                };
                if (surface.IsVisible && (surface.Flags & 0x00400000u) == 0 && (uint)brushPoly < LightMaps.Length)
                {
                    var map = LightMaps[brushPoly];
                    if (map.Width > 0 && map.Height > 0 && map.ScaleU > 0f && map.ScaleV > 0f)
                    {
                        surface.LightMap = brushPoly;
                        hasMappedSurface = true;
                    }
                }
                result.Surfaces[i] = surface;
                result.Nodes[i] = new BspNode
                {
                    PlaneNormal = vectors[normal], FirstVertex = firstVertex, VertexCount = vertices, Surface = i,
                };
            }
            // A brush lightmap without authored lights is valid native data: the
            // original renderer shows its surface with zone ambient only. Falling
            // back to dynamic mesh lighting multiplied that ambient and lit doors
            // in dark scenes far brighter than the walls around them.
            if (!hasMappedSurface) return null;
            result.Points = points.ToArray();
            result.Vectors = vectors.ToArray();
            result.VertexPool = vertexPool.ToArray();
            return result;
        }
    }
}
