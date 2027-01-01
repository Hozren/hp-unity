using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Hp2.Packages;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hp2.Geometry
{
    public static class WorldGeometry
    {
        private static readonly ConditionalWeakTable<Mesh, CollisionTriangle[]> CollisionSurfaces =
            new ConditionalWeakTable<Mesh, CollisionTriangle[]>();

        internal readonly struct CollisionTriangle
        {
            internal readonly int Texture;
            internal readonly bool Mountable;

            internal CollisionTriangle(BspSurface surface)
            {
                Texture = surface.Texture;
                Mountable = surface.IsMountable;
            }
        }

        internal static bool IsWorldCollision(Collider collider) =>
            collider is MeshCollider mesh && mesh.sharedMesh && CollisionSurfaces.TryGetValue(mesh.sharedMesh, out _);

        internal static bool IsMountable(RaycastHit hit) =>
            TryGetCollisionTriangle(hit, out var triangle) && triangle.Mountable;

        internal static bool TryGetCollisionTriangle(RaycastHit hit, out CollisionTriangle triangle)
        {
            if (hit.collider is MeshCollider collider && collider.sharedMesh &&
                CollisionSurfaces.TryGetValue(collider.sharedMesh, out var triangles) &&
                (uint)hit.triangleIndex < (uint)triangles.Length)
            {
                triangle = triangles[hit.triangleIndex];
                return true;
            }
            triangle = default;
            return false;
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

        public static Mesh Load(BspWorld world, string name, WorldMaterials materials, BspLighting lighting = null,
            bool separateMirrors = false, bool separateLumosPanels = false, bool allowHdOverrides = true)
        {
            return Build(world, name, false, materials, lighting, separateMirrors, separateLumosPanels: separateLumosPanels,
                allowHdOverrides: allowHdOverrides);
        }

        internal static Mesh LoadBrush(BspWorld brush, string name, WorldMaterials materials, BspBrushSeams.Projection projection, bool moving) =>
            Build(brush, name, false, materials, movingBrush: moving, projection: projection);

        internal static Mesh LoadMirror(BspWorld world, int surface) =>
            Build(world, "Mirror surface " + surface, false, mirrorSurface: surface);

        internal static Mesh LoadLumosNode(BspWorld world, int node, int materialSlot, WorldMaterials materials, BspLighting lighting) =>
            Build(world, "Lumos BSP node " + node, false, materials, lighting, onlyNode: node, onlyMaterialSlot: materialSlot);

        internal static IEnumerator LoadRoutine(BspWorld world, string name, WorldMaterials materials, BspLighting lighting,
            Action<Mesh> onComplete, bool separateMirrors = false, bool separateLumosPanels = false,
            bool allowHdOverrides = true, Action<float> progress = null, WorldVisibility visibility = null)
        {
            yield return BuildRoutine(world, name, false, materials, lighting, separateMirrors, -1, false, null,
                separateLumosPanels, -1, -1, allowHdOverrides, onComplete, progress, visibility);
        }

        private static Mesh Build(BspWorld world, string name, bool collision, WorldMaterials materials = null,
            BspLighting lighting = null, bool separateMirrors = false, int mirrorSurface = -1,
            bool movingBrush = false, BspBrushSeams.Projection projection = null,
            bool separateLumosPanels = false, int onlyNode = -1, int onlyMaterialSlot = -1, bool allowHdOverrides = true)
        {
            Mesh built = null;
            var routine = BuildRoutine(world, name, collision, materials, lighting, separateMirrors, mirrorSurface,
                movingBrush, projection, separateLumosPanels, onlyNode, onlyMaterialSlot, allowHdOverrides,
                mesh => built = mesh);
            while (routine.MoveNext()) { }
            return built;
        }

        private static IEnumerator BuildRoutine(BspWorld world, string name, bool collision, WorldMaterials materials = null,
            BspLighting lighting = null, bool separateMirrors = false, int mirrorSurface = -1,
            bool movingBrush = false, BspBrushSeams.Projection projection = null,
            bool separateLumosPanels = false, int onlyNode = -1, int onlyMaterialSlot = -1, bool allowHdOverrides = true,
            Action<Mesh> onComplete = null, Action<float> progress = null, WorldVisibility visibility = null)
        {
            if (lighting != null) materials.EnableBspLighting();
            bool uvProbe = Environment.GetEnvironmentVariable("HP2_UV_PROBE") != null;
            var parallel=world.Points.Length>=1024 && Hp2.Player.PlayerSettings.Enabled(Hp2.Player.PlayerSettings.Feature.GeometryJobs)
                ? ParallelGeometry.Get(world) : null;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var lightUv = new List<Vector2>();
            var lightGrid = lighting == null ? null : new List<Vector4>();
            var lightStepU = lighting == null ? null : new List<Vector4>();
            var lightStepV = lighting == null ? null : new List<Vector4>();
            var lightAmbientFront = lighting == null ? null : new List<Vector4>();
            var lightAmbientBack = lighting == null ? null : new List<Vector3>();
            var seamUv = projection == null ? null : new List<Vector2>();
            var seamBounds = projection == null ? null : new List<Vector4>();
            var groups = new List<List<int>>();
            var collisionSurfaces = collision ? new List<CollisionTriangle>() : null;
            int firstNode = onlyNode < 0 ? 0 : onlyNode;
            int endNode = onlyNode < 0 ? world.Nodes.Length : onlyNode + 1;
            var sliceClock = System.Diagnostics.Stopwatch.StartNew();
            for (int nodeIndex = firstNode; nodeIndex < endNode; nodeIndex++)
            {
                if (sliceClock.ElapsedMilliseconds >= 18)
                {
                    progress?.Invoke((nodeIndex - firstNode) / (float)Mathf.Max(1, endNode - firstNode));
                    yield return null;
                    sliceClock.Restart();
                }
                var node = world.Nodes[nodeIndex];
                if (node.VertexCount < 3) continue;
                var surface = world.Surfaces[node.Surface];
                if (collision ? !surface.IsSolid : !surface.IsVisible) continue;
                if ((separateMirrors && surface.IsMirror) || (mirrorSurface >= 0 && node.Surface != mirrorSurface)) continue;
                if (separateLumosPanels && surface.IsLumosPanel) continue;
                var normal = parallel!=null ? parallel.normals[surface.Normal] : Axis(world.Vectors[surface.Normal]).normalized;
                // Coplanar BSP nodes can share a surface while facing opposite sides.
                if (Vector3.Dot(normal, Axis(node.PlaneNormal)) < 0f) normal = -normal;
                bool hasSeam = projection != null && projection.HasMatch(nodeIndex);
                bool verticalWall = Mathf.Abs(normal.y) < 0.5f;
                int textureSlot = onlyMaterialSlot >= 0 ? onlyMaterialSlot : materials == null ? 0 : movingBrush || hasSeam
                    ? materials.MeshSlot(surface.Texture, surface.Flags, hasSeam, allowHdOverrides && !movingBrush && verticalWall)
                    : materials.Slot(surface, allowHdOverrides && verticalWall);
                int slot = onlyMaterialSlot >= 0 ? 0 : textureSlot;
                if (slot == groups.Count) groups.Add(new List<int>());
                visibility?.Include(slot,node);
                var triangles = groups[slot];
                var size = materials == null ? Vector2.one : materials.Size(textureSlot);
                var frame = materials == null ? default : world.TextureProjection(surface);
                var origin = Axis(frame.Origin);
                var textureU = Axis(frame.U);
                var textureV = Axis(frame.V);
                Vector4 sampleU = default, sampleV = default, lightBounds = default;
                BspWorld.LightMapIndex lightMap = default;
                bool wandSamples = lighting != null && (materials.SurfaceFlags(surface) & 0x00500080u) == 0 &&
                    lighting.TryGetProjection(surface.LightMap, out _, out lightBounds);
                if (wandSamples)
                {
                    lightMap = world.LightMaps[surface.LightMap];
                    var basisU = Vector3.Cross(textureV, normal);
                    var basisV = Vector3.Cross(normal, textureU);
                    float determinant = Vector3.Dot(textureU, basisU);
                    wandSamples = Mathf.Abs(determinant) > 1e-10f;
                    if (wandSamples)
                    {
                        basisU *= .0254f * lightMap.ScaleU / determinant;
                        basisV *= .0254f * lightMap.ScaleV / determinant;
                        sampleU = new Vector4(basisU.x, basisU.y, basisU.z, lightBounds.x);
                        sampleV = new Vector4(basisV.x, basisV.y, basisV.z, lightBounds.y);
                    }
                }
                Vector4 frontAmbient = default;
                Vector3 backAmbient = default;
                if (lighting != null && lighting.HasMappedTile(surface.LightMap))
                {
                    Color front = lighting.Ambient(node.FrontZone);
                    Color back = lighting.Ambient(node.BackZone);
                    frontAmbient = new Vector4(front.r, front.g, front.b, 1f);
                    backAmbient = new Vector3(back.r, back.g, back.b);
                }
                Vector2 uvMin = new Vector2(float.PositiveInfinity, float.PositiveInfinity), uvMax = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
                int first = vertices.Count;
                for (int i = 0; i < node.VertexCount; i++)
                {
                    int point = world.VertexPool[node.FirstVertex + i];
                    var position = Axis(world.Points[point]);
                    vertices.Add(parallel!=null ? parallel.positions[point] : position * 0.0254f);
                    if (!collision) normals.Add(normal);
                    if (materials != null)
                    {
                        var relative = position - origin;
                        float u = Vector3.Dot(relative, textureU) + surface.PanU;
                        float v = Vector3.Dot(relative, textureV) + surface.PanV;
                        var texUv = new Vector2(u / size.x, v / size.y);
                        uv.Add(texUv);
                        if (texUv.x < uvMin.x) uvMin.x = texUv.x;
                        if (texUv.y < uvMin.y) uvMin.y = texUv.y;
                        if (texUv.x > uvMax.x) uvMax.x = texUv.x;
                        if (texUv.y > uvMax.y) uvMax.y = texUv.y;
                        if (lighting != null)
                        {
                            float rawU = u - surface.PanU, rawV = v - surface.PanV;
                            lightUv.Add(lighting.Uv(surface.LightMap, rawU, rawV));
                            lightGrid.Add(wandSamples ? new Vector4((rawU - lightMap.PanU) / lightMap.ScaleU,
                                (rawV - lightMap.PanV) / lightMap.ScaleV, lightMap.Width - 1, lightMap.Height - 1) : default);
                            lightStepU.Add(sampleU);
                            lightStepV.Add(sampleV);
                            lightAmbientFront.Add(frontAmbient);
                            lightAmbientBack.Add(backAmbient);
                        }
                        if (projection != null)
                        {
                            Vector4 bounds = default;
                            seamUv.Add(hasSeam ? projection.ProjectLighting(nodeIndex, position, out bounds) : default);
                            seamBounds.Add(bounds);
                        }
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
                    collisionSurfaces?.Add(new CollisionTriangle(surface));
                }
                if (uvProbe && materials != null)
                    Debug.Log($"UVRANGE {name} surf={node.Surface} size={size.x}x{size.y} u=[{uvMin.x:F3}..{uvMax.x:F3}] v=[{uvMin.y:F3}..{uvMax.y:F3}]");
            }
            var mesh = new Mesh { name = name };
            if (vertices.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            if (!collision) mesh.SetNormals(normals);
            if (materials != null) mesh.SetUVs(0, uv);
            if (lighting != null)
            {
                mesh.SetUVs(1, lightUv);
                mesh.SetUVs(2, lightGrid);
                mesh.SetUVs(3, lightStepU);
                mesh.SetUVs(4, lightStepV);
                mesh.SetUVs(5, lightAmbientFront);
                mesh.SetUVs(6, lightAmbientBack);
            }
            if (projection != null)
            {
                mesh.SetUVs(2, seamUv);
                mesh.SetUVs(3, seamBounds);
            }
            mesh.subMeshCount = groups.Count;
            for (int slot = 0; slot < groups.Count; slot++)
                mesh.SetTriangles(groups[slot], slot, false);
            mesh.RecalculateBounds();
            if (collisionSurfaces != null) CollisionSurfaces.Add(mesh, collisionSurfaces.ToArray());
            progress?.Invoke(1f);
            onComplete?.Invoke(mesh);
        }

        private static Vector3 Axis(BspVector value) { return new Vector3(value.Y, value.Z, value.X); }
    }
}
