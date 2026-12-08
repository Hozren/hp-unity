using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Hp2.Packages;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hp2.Geometry
{
    public static class WorldGeometry
    {
        private static readonly ConditionalWeakTable<Mesh, bool[]> MountableTriangles =
            new ConditionalWeakTable<Mesh, bool[]>();

        internal static bool IsMountable(RaycastHit hit)
        {
            return hit.collider is MeshCollider collider && collider.sharedMesh &&
                MountableTriangles.TryGetValue(collider.sharedMesh, out var triangles) &&
                (uint)hit.triangleIndex < (uint)triangles.Length && triangles[hit.triangleIndex];
        }

        public static Mesh Load(UnrealPackage package)
        {
            return Load(BspWorld.Load(package), System.IO.Path.GetFileNameWithoutExtension(package.Path));
        }

        public static Mesh LoadCollision(UnrealPackage package)
        {
            return LoadCollision(BspWorld.Load(package), System.IO.Path.GetFileNameWithoutExtension(package.Path));
        }

        public static Mesh Load(BspWorld world, string name)
        {
            return Build(world, name, false);
        }

        public static Mesh LoadCollision(BspWorld world, string name)
        {
            return Build(world, name + " collision", true);
        }

        public static Mesh Load(BspWorld world, string name, WorldMaterials materials, BspLighting lighting = null, bool separateMirrors = false)
        {
            return Build(world, name, false, materials, lighting, separateMirrors);
        }

        internal static Mesh LoadMirror(BspWorld world, int surface) =>
            Build(world, "Mirror surface " + surface, false, mirrorSurface: surface);

        private static Mesh Build(BspWorld world, string name, bool collision, WorldMaterials materials = null,
            BspLighting lighting = null, bool separateMirrors = false, int mirrorSurface = -1)
        {
            if (lighting != null) materials.EnableBspLighting();
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var lightUv = new List<Vector2>();
            var groups = new List<List<int>>();
            var mountable = collision ? new List<bool>() : null;
            foreach (var node in world.Nodes)
            {
                if (node.VertexCount < 3) continue;
                var surface = world.Surfaces[node.Surface];
                if (collision ? !surface.IsSolid : !surface.IsVisible) continue;
                if ((separateMirrors && surface.IsMirror) || (mirrorSurface >= 0 && node.Surface != mirrorSurface)) continue;
                var normal = Axis(world.Vectors[surface.Normal]).normalized;
                // Coplanar BSP nodes can share a surface while facing opposite sides.
                if (Vector3.Dot(normal, Axis(node.PlaneNormal)) < 0f) normal = -normal;
                int slot = materials == null ? 0 : materials.Slot(surface);
                if (slot == groups.Count) groups.Add(new List<int>());
                var triangles = groups[slot];
                var size = materials == null ? Vector2.one : materials.Size(slot);
                int first = vertices.Count;
                for (int i = 0; i < node.VertexCount; i++)
                {
                    int point = world.VertexPool[node.FirstVertex + i];
                    vertices.Add(Axis(world.Points[point]) * 0.0254f);
                    if (!collision) normals.Add(normal);
                    if (materials != null)
                    {
                        var relative = Axis(world.Points[point]) - Axis(world.Points[surface.BasePoint]);
                        float u = Vector3.Dot(relative, Axis(world.Vectors[surface.U])) + surface.PanU;
                        float v = Vector3.Dot(relative, Axis(world.Vectors[surface.V])) + surface.PanV;
                        uv.Add(new Vector2(u / size.x, v / size.y));
                        if (lighting != null) lightUv.Add(lighting.Uv(surface.LightMap, u - surface.PanU, v - surface.PanV));
                    }
                }
                for (int i = first + 1; i < vertices.Count - 1; i++)
                {
                    var cross = Vector3.Cross(vertices[i] - vertices[first], vertices[i + 1] - vertices[first]);
                    float side = Vector3.Dot(cross, normal);
                    if (side == 0) continue;
                    triangles.Add(first);
                    triangles.Add(side > 0 ? i : i + 1);
                    triangles.Add(side > 0 ? i + 1 : i);
                    mountable?.Add(surface.IsMountable);
                }
            }
            var mesh = new Mesh { name = name };
            if (vertices.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            if (!collision) mesh.SetNormals(normals);
            if (materials != null) mesh.SetUVs(0, uv);
            if (lighting != null) mesh.SetUVs(1, lightUv);
            mesh.subMeshCount = groups.Count;
            for (int slot = 0; slot < groups.Count; slot++)
                mesh.SetTriangles(groups[slot], slot, false);
            mesh.RecalculateBounds();
            if (mountable != null) MountableTriangles.Add(mesh, mountable.ToArray());
            return mesh;
        }

        private static Vector3 Axis(BspVector value) { return new Vector3(value.Y, value.Z, value.X); }
    }
}


