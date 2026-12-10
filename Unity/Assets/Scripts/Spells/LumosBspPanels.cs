using System;
using System.Collections.Generic;
using Hp2.Geometry;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hp2.Spells
{
    // Activation is stored on the authored surface. Opacity and depth-write are draw state.
    internal sealed class LumosBspPanels : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private const float MarkRadius = 512f * .0254f;
        private const float FadeRadius = MarkRadius * .8f;
        private const int SidePlaneCount = 4;
        private static readonly int Alpha = Shader.PropertyToID("_LumosAlpha");

        private sealed class Surface
        {
            public bool Marked, InitiallyMarked, Appears;
            public Material Depth, Blend;
            public readonly List<Polygon> Polygons = new List<Polygon>();
        }

        private sealed class Polygon
        {
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public Vector3[] Vertices;
            public Bounds Bounds;
            public float Opacity = -1f;
        }

        [Serializable] private sealed class Saved
        {
            public List<int> marked = new List<int>();
        }

        private readonly Dictionary<int, Surface> surfaces = new Dictionary<int, Surface>();
        private readonly Plane[] planes = new Plane[6];
        private readonly List<Vector3> clipped = new List<Vector3>(24);
        private readonly List<Vector3> scratch = new List<Vector3>(24);
        private MaterialPropertyBlock properties;
        private SpellObjectLumos lumos;
        private Transform player;

        internal static void Install(BspWorld world, Transform geometry, WorldMaterials materials, BspLighting lighting)
        {
            LumosBspPanels panels = null;
            for (int index = 0; index < world.Nodes.Length; index++)
            {
                var node = world.Nodes[index];
                if (node.VertexCount < 3) continue;
                var surface = world.Surfaces[node.Surface];
                if (!surface.IsVisible || surface.IsMirror || !surface.IsLumosPanel) continue;
                if (!panels) panels = geometry.gameObject.AddComponent<LumosBspPanels>();

                var slots = materials.LumosSlots(surface);
                if (!panels.surfaces.TryGetValue(node.Surface, out var state))
                {
                    state = new Surface
                    {
                        Marked = surface.LumosInitiallyMarked,
                        InitiallyMarked = surface.LumosInitiallyMarked,
                        Appears = surface.LumosAppears,
                        Depth = materials.At(slots.depth),
                        Blend = materials.At(slots.blend)
                    };
                    panels.surfaces.Add(node.Surface, state);
                }
                var mesh = WorldGeometry.LoadLumosNode(world, index, slots.depth, materials, lighting);
                if (mesh.subMeshCount == 0 || mesh.GetIndexCount(0) == 0)
                {
                    Destroy(mesh);
                    continue;
                }
                var holder = new GameObject(mesh.name);
                holder.transform.SetParent(geometry, false);
                holder.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = holder.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                var points = mesh.vertices;
                for (int i = 0; i < points.Length; i++) points[i] = geometry.TransformPoint(points[i]);
                var polygon = new Polygon { Mesh = mesh, Renderer = renderer, Vertices = points, Bounds = renderer.bounds };
                state.Polygons.Add(polygon);
                panels.SetOpacity(state, polygon, state.Appears ? 0f : 1f);
            }
        }

        internal void Bind(SpellObjectLumos light, Transform actor)
        {
            lumos = light;
            player = actor;
        }

        public string CaptureCheckpoint()
        {
            var saved = new Saved();
            foreach (var pair in surfaces)
                if (pair.Value.Marked && !pair.Value.InitiallyMarked) saved.marked.Add(pair.Key);
            saved.marked.Sort();
            return JsonUtility.ToJson(saved);
        }

        public void RestoreCheckpoint(string data)
        {
            var saved = JsonUtility.FromJson<Saved>(data);
            var marked = new HashSet<int>(saved.marked);
            foreach (var pair in surfaces)
            {
                var state = pair.Value;
                state.Marked = state.InitiallyMarked || marked.Contains(pair.Key);
                if (state.Marked) continue;
                foreach (var polygon in state.Polygons) SetOpacity(state, polygon, state.Appears ? 0f : 1f);
            }
        }

        private void MarkNearbySurfaces()
        {
            if (!player || !lumos || !lumos.IsLit) return;
            Vector3 position = player.position;
            foreach (var surface in surfaces.Values)
            {
                if (surface.Marked) continue;
                foreach (var polygon in surface.Polygons)
                {
                    if (polygon.Bounds.SqrDistance(position) >= MarkRadius * MarkRadius) continue;
                    if (NearestVertex(polygon.Vertices, position) >= MarkRadius * MarkRadius) continue;
                    surface.Marked = true;
                    break;
                }
            }
        }

        private void OnEnable() => Camera.onPreCull += Draw;
        private void OnDisable() => Camera.onPreCull -= Draw;

        private void OnDestroy()
        {
            foreach (var surface in surfaces.Values)
                foreach (var polygon in surface.Polygons) Destroy(polygon.Mesh);
        }

        private void Draw(Camera camera)
        {
            // Overlay and mirror cameras share these renderers but must not change the world camera's material state.
            if (!player || camera.cameraType != CameraType.Game || !camera.transform.IsChildOf(transform.parent) ||
                (camera.cullingMask & (1 << gameObject.layer)) == 0) return;
            MarkNearbySurfaces();
            GeometryUtility.CalculateFrustumPlanes(camera, planes);
            Vector3 position = player.position;
            foreach (var surface in surfaces.Values)
            {
                if (!surface.Marked) continue;
                foreach (var polygon in surface.Polygons)
                {
                    if (!GeometryUtility.TestPlanesAABB(planes, polygon.Bounds)) continue;
                    float distanceSq = ClippedDistance(polygon.Vertices, position);
                    float fraction = Mathf.Clamp01(Mathf.Sqrt(distanceSq) / FadeRadius);
                    float opacity = surface.Appears ? 1f - fraction : Mathf.Max(.2f, fraction);
                    SetOpacity(surface, polygon, opacity);
                }
            }
        }

        private void SetOpacity(Surface surface, Polygon polygon, float opacity)
        {
            if (polygon.Opacity == opacity) return;
            polygon.Opacity = opacity;
            polygon.Renderer.enabled = opacity >= .01f;
            if (!polygon.Renderer.enabled) return;
            polygon.Renderer.sharedMaterial = opacity >= 1f ? surface.Depth : surface.Blend;
            if (properties == null) properties = new MaterialPropertyBlock();
            properties.SetFloat(Alpha, opacity);
            polygon.Renderer.SetPropertyBlock(properties);
        }

        private float ClippedDistance(Vector3[] vertices, Vector3 position)
        {
            var input = clipped;
            var output = scratch;
            input.Clear();
            input.AddRange(vertices);
            // The original master frame clips the opacity polygon to the four viewport sides.
            // Near and far planes still cull renderers and clip the rendered triangles.
            for (int i = 0; i < SidePlaneCount; i++)
            {
                var plane = planes[i];
                if (input.Count == 0) return float.PositiveInfinity;
                output.Clear();
                var previous = input[input.Count - 1];
                float previousDistance = plane.GetDistanceToPoint(previous);
                foreach (var current in input)
                {
                    float distance = plane.GetDistanceToPoint(current);
                    if ((previousDistance < 0f) != (distance < 0f))
                        output.Add(Vector3.LerpUnclamped(previous, current, previousDistance / (previousDistance - distance)));
                    if (distance >= 0f) output.Add(current);
                    previous = current;
                    previousDistance = distance;
                }
                var swap = input;
                input = output;
                output = swap;
            }
            return NearestVertex(input, position);
        }

        private static float NearestVertex(IReadOnlyList<Vector3> vertices, Vector3 position)
        {
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < vertices.Count; i++) nearest = Mathf.Min(nearest, (vertices[i] - position).sqrMagnitude);
            return nearest;
        }
    }
}
