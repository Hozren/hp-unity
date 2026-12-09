using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hp2.Preview
{
    internal sealed class LiquidParticleEffect : MonoBehaviour
    {
        private struct Drop
        {
            internal Vector3 position, velocity;
            internal Vector2 size;
            internal float age, life, dripTime, chaosTimer;
            internal uint seed;
            internal Color32 color;

            internal bool Hanging => age < dripTime;
            internal Vector2 Dimensions => Hanging ? size * (age / dripTime) : size;
        }

        private sealed class CameraGeometry
        {
            internal Mesh mesh;
            internal CommandBuffer commands;
        }

        private const float Unit = .0254f;
        private static readonly Vector2[] Corners =
        {
            new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0)
        };
        private readonly List<Drop> drops = new List<Drop>();
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Color32> colors = new List<Color32>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<int> triangles = new List<int>();
        private readonly Dictionary<Camera, CameraGeometry> views = new Dictionary<Camera, CameraGeometry>();
        private readonly List<Camera> deadCameras = new List<Camera>();
        private Material material;
        private Func<uint, float, float, Color32> tint;
        private ParticleMotion motion;
        private int maxAlive;
        private int renderFrame = -1;

        internal int Count => drops.Count;
        internal void Clear() => drops.Clear();
        internal int VertexCount { get; private set; }
        internal int HangingCount
        {
            get
            {
                int count = 0;
                foreach (var drop in drops)
                    if (drop.Hanging) count++;
                return count;
            }
        }
        internal float TailRatio { get; private set; }

        internal void Configure(Material material, Func<uint, float, float, Color32> color,
            int capacity, ParticleMotion motion)
        {
            this.material = material;
            tint = color;
            maxAlive = capacity;
            this.motion = motion;
        }

        internal void Emit(Vector3 position, Vector3 velocity, float life, Vector2 size, float dripTime, uint seed)
        {
            if (life <= 0) return;
            if (maxAlive > 0 && drops.Count >= maxAlive) drops.RemoveAt(0);
            drops.Add(new Drop
            {
                position = position, velocity = velocity, life = life, size = size,
                dripTime = dripTime, seed = seed, color = tint(seed, 0, life)
            });
        }

        internal void Step(float elapsed, float realElapsed)
        {
            motion.BeginStep(transform.position);
            int kept = 0;
            for (int i = 0; i < drops.Count; i++)
            {
                var drop = drops[i];
                float travelling = Mathf.Max(0, drop.age + elapsed - Mathf.Max(drop.age, drop.dripTime));
                drop.age += elapsed;
                if (drop.age >= drop.life) continue;
                motion.Step(ref drop.position, ref drop.velocity, ref drop.chaosTimer, travelling, realElapsed);
                drop.color = tint(drop.seed, drop.age, drop.life);
                drops[kept++] = drop;
            }
            drops.RemoveRange(kept, drops.Count - kept);
        }

        internal int ReadParticles(ParticleSystem.Particle[] buffer)
        {
            int count = Mathf.Min(buffer.Length, drops.Count);
            for (int i = 0; i < count; i++)
            {
                var drop = drops[i];
                buffer[i] = new ParticleSystem.Particle
                {
                    position = drop.position, velocity = drop.Hanging ? Vector3.zero : drop.velocity,
                    startLifetime = drop.life, remainingLifetime = drop.life - drop.age,
                    startSize3D = drop.Dimensions, startColor = drop.color, randomSeed = drop.seed
                };
            }
            return count;
        }

        private void OnEnable() => Camera.onPreCull += RenderDrops;

        private void OnDisable()
        {
            Camera.onPreCull -= RenderDrops;
            foreach (var view in views) ReleaseView(view.Key, view.Value);
            views.Clear();
        }

        private static void ReleaseView(Camera camera, CameraGeometry view)
        {
            if (camera) camera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha, view.commands);
            view.commands.Release();
            Destroy(view.mesh);
        }

        private void RenderDrops(Camera camera)
        {
            if (renderFrame != Time.frameCount)
            {
                renderFrame = Time.frameCount;
                VertexCount = 0;
                TailRatio = 0;
                deadCameras.Clear();
                foreach (var candidate in views.Keys)
                    if (!candidate) deadCameras.Add(candidate);
                foreach (var dead in deadCameras)
                {
                    ReleaseView(dead, views[dead]);
                    views.Remove(dead);
                }
            }
            views.TryGetValue(camera, out var geometry);
            geometry?.commands.Clear();
            if (!material || drops.Count == 0 || (camera.cullingMask & (1 << gameObject.layer)) == 0) return;
            vertices.Clear();
            colors.Clear();
            uv.Clear();
            triangles.Clear();
            // Mirror cameras supply their reflected basis via the view matrix.
            Matrix4x4 cameraToWorld = camera.cameraToWorldMatrix;
            Vector3 right = cameraToWorld.GetColumn(0);
            Vector3 up = cameraToWorld.GetColumn(1);
            Vector3 forward = -cameraToWorld.GetColumn(2);
            Vector3 eye = cameraToWorld.GetColumn(3);
            foreach (var drop in drops)
            {
                Vector3 view = drop.position - eye;
                float depth = Vector3.Dot(view, forward);
                if (depth < camera.nearClipPlane) continue;
                Vector2 size = drop.Dimensions;
                if (size.x <= 0 || size.y <= 0) continue;
                if (drop.Hanging)
                {
                    // A drop hangs from its emission point and grows downward before release.
                    Vector3 shoulders = drop.position - up * (size.y * .75f);
                    AddQuad(shoulders - right * (.5f * size.x), drop.position,
                        shoulders + right * (.5f * size.x), drop.position - up * size.y, drop.color);
                    continue;
                }

                // Convert speed back to Unreal units for the original square-root stretch.
                Vector3 trail = -drop.velocity.normalized * (size.y * Mathf.Sqrt(drop.velocity.magnitude / Unit));
                float dx = Vector3.Dot(trail, right);
                float dy = Vector3.Dot(trail, up);
                float dz = Vector3.Dot(trail, forward);
                Vector2 projected = new Vector2(dx, dy);
                if (!camera.orthographic)
                {
                    projected -= new Vector2(Vector3.Dot(view, right), Vector3.Dot(view, up)) * (dz / depth);
                    if (depth + dz < 0) projected = -projected;
                }
                Vector2 along = projected.sqrMagnitude > 1e-10f ? projected.normalized : Vector2.down;
                Vector3 axis = right * along.x + up * along.y;
                Vector3 side = right * along.y - up * along.x;
                float radius = Mathf.Sqrt(size.x * size.x * size.x / (size.x + trail.magnitude));
                float lateral = Mathf.Sqrt(dx * dx + dy * dy);
                float rear = lateral > radius ? radius + (lateral - radius) * (lateral / trail.magnitude) : radius;
                TailRatio = Mathf.Max(TailRatio, rear / radius);
                AddQuad(drop.position + side * radius, drop.position - axis * radius,
                    drop.position - side * radius, drop.position + axis * rear, drop.color);
            }
            if (vertices.Count == 0) return;
            // Reflections render inside the main camera's frame and need their own queued geometry.
            if (geometry == null)
            {
                geometry = new CameraGeometry
                {
                    mesh = new Mesh { name = name + " drops", indexFormat = IndexFormat.UInt32 },
                    commands = new CommandBuffer { name = name + " drops" }
                };
                geometry.mesh.MarkDynamic();
                camera.AddCommandBuffer(CameraEvent.BeforeForwardAlpha, geometry.commands);
                views.Add(camera, geometry);
            }
            geometry.mesh.Clear(false);
            geometry.mesh.SetVertices(vertices);
            geometry.mesh.SetColors(colors);
            geometry.mesh.SetUVs(0, uv);
            geometry.mesh.SetTriangles(triangles, 0, false);
            geometry.commands.DrawMesh(geometry.mesh, Matrix4x4.identity, material, 0, 0);
            VertexCount = Mathf.Max(VertexCount, vertices.Count);
        }

        private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
        {
            int first = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            vertices.Add(d);
            for (int i = 0; i < 4; i++)
            {
                colors.Add(color);
                uv.Add(Corners[i]);
            }
            triangles.Add(first);
            triangles.Add(first + 1);
            triangles.Add(first + 2);
            triangles.Add(first);
            triangles.Add(first + 2);
            triangles.Add(first + 3);
        }
    }
}
