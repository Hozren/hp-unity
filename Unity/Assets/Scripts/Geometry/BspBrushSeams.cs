using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hp2.Geometry
{
    internal sealed class BspBrushSeams
    {
        private const float MetresPerUnit = .0254f;
        private const float MinimumContact = 8f;
        private const float SearchGap = 4.01f;
        private const float FlushTolerance = .1f;
        private const float MaxRecess = 8f + FlushTolerance;
        private const float Parallel = .999f;
        private const uint NonOpaqueOrUnlit = 0x204000C6u;
        private readonly List<Face> walls = new List<Face>();
        private readonly BspLighting lighting;

        internal BspBrushSeams(BspWorld world, WorldMaterials materials, BspLighting lighting)
        {
            this.lighting = lighting;
            for (int i = 0; i < world.Nodes.Length; i++)
            {
                if (!TryFace(world, i, Matrix4x4.identity, out var face)) continue;
                face.Opaque = (materials.SurfaceFlags(face.Surface) & NonOpaqueOrUnlit) == 0;
                face.HasLightmap = lighting.TryGetProjection(face.Surface.LightMap, out face.LightMapping, out face.LightBounds);
                walls.Add(face);
            }
        }

        internal Texture2D Atlas => lighting.Atlas;

        internal sealed class Projection
        {
            private readonly Matrix4x4 brushToMap;
            private readonly Dictionary<int, Match> matches;

            internal Projection(Matrix4x4 brushToMap, Dictionary<int, Match> matches)
            {
                this.brushToMap = brushToMap;
                this.matches = matches;
            }

            internal bool HasMatch(int node) => matches.ContainsKey(node);

            internal Vector4 Project(int node, Vector3 point, Vector2 authoredTexel, Vector2 size, out Vector4 bounds)
            {
                var match = matches[node];
                var wall = match.Wall;
                var mapPoint = MapPoint(brushToMap, point);
                var relative = mapPoint - wall.Origin;
                float u = Vector3.Dot(relative, wall.U), v = Vector3.Dot(relative, wall.V);
                Vector2 texel = match.AlignTexture ? new Vector2(u + wall.Surface.PanU, v + wall.Surface.PanV) : authoredTexel;
                var light = wall.LightMapping;
                bounds = wall.LightBounds;
                return new Vector4(texel.x / size.x, texel.y / size.y, light.x + u * light.z, light.y + v * light.w);
            }
        }

        internal Projection Find(BspWorld brush, WorldMaterials materials, Matrix4x4 brushToMap, string trace)
        {
            var groups = new Dictionary<(int Surface, bool Flipped), Panel>();
            for (int i = 0; i < brush.Nodes.Length; i++)
            {
                if (!TryFace(brush, i, brushToMap, out var panel)) continue;
                panel.Opaque = (materials.SurfaceFlags(panel.Surface) & NonOpaqueOrUnlit) == 0;
                if (!panel.Opaque && trace == null) continue;
                var node = brush.Nodes[i];
                bool flipped = Vector3.Dot(Axis(node.PlaneNormal), Axis(brush.Vectors[panel.Surface.Normal])) < 0f;
                var key = (node.Surface, flipped);
                if (!groups.TryGetValue(key, out var group)) groups.Add(key, group = new Panel());
                group.Faces.Add(panel);
                foreach (var wall in walls)
                {
                    if ((!wall.Opaque || !wall.HasLightmap) && trace == null) continue;
                    var gap = Vector3.Max(panel.Min - wall.Max, wall.Min - panel.Max);
                    const float maxSeparation = MaxRecess + SearchGap;
                    if (gap.x > maxSeparation || gap.y > maxSeparation || gap.z > maxSeparation) continue;
                    if (Vector3.Dot(panel.Normal, wall.Normal) < Parallel) continue;
                    float depth = Vector3.Dot(panel.Normal, wall.Center - panel.Center);
                    if (depth > FlushTolerance && depth <= MaxRecess && panel.Opaque && wall.Opaque && wall.HasLightmap &&
                        panel.Surface.Texture == wall.Surface.Texture && TryContact(panel, wall, true, out var recess))
                        (group.Recessed ??= new List<Contact>()).Add(recess);
                    if (Mathf.Abs(depth) > SearchGap || !TryContact(panel, wall, false, out var edge)) continue;
                    bool flush = edge.Lateral <= FlushTolerance && edge.Plane <= FlushTolerance;
                    if (trace != null)
                    {
                        string treatment = !panel.Opaque || !wall.Opaque ? "preserve_render_flags"
                            : !flush ? "preserve_offset" : wall.HasLightmap ? "eligible_contact" : "no_wall_lightmap";
                        Log(trace, panel, edge, i, treatment);
                    }
                    if (!panel.Opaque || !wall.Opaque || !flush || !wall.HasLightmap) continue;
                    if (edge.Length > group.Best.Length) group.Best = edge;
                    if (panel.Surface.Texture == wall.Surface.Texture && edge.Length > group.Same.Length) group.Same = edge;
                }
            }
            var matches = new Dictionary<int, Match>();
            foreach (var group in groups.Values)
            {
                // BSP can split one FPoly into several draw nodes. Use the same projection on
                // all slices, including interior ones that lack a direct edge with the wall.
                bool recessed = group.Best.Wall == null;
                bool alignTexture = !recessed && group.Same.Length >= .5f * group.Best.Length;
                var chosen = alignTexture ? group.Same : group.Best;
                if (recessed && !TryRecessedProjection(group, out chosen)) continue;
                string treatment = recessed ? "recessed_preserve_texture_project_light"
                    : alignTexture ? "project_uv_light" : "preserve_texture_project_light";
                foreach (var face in group.Faces)
                {
                    matches.Add(face.Index, new Match(chosen.Wall, alignTexture));
                    if (trace != null) Log(trace, face, chosen, chosen.PanelNode, treatment);
                }
            }
            if (trace != null) Debug.Log($"MOVERSEAM {trace} projected_faces={matches.Count}");
            return matches.Count == 0 ? null : new Projection(brushToMap, matches);
        }

        private static void Log(string trace, Face panel, Contact contact, int anchor, string treatment)
        {
            var wall = contact.Wall;
            Debug.Log(FormattableString.Invariant($"MOVERSEAM {trace} mover_node={panel.Index} source_node={anchor} wall_node={wall.Index} mover_texture={panel.Surface.Texture} wall_texture={wall.Surface.Texture} overlap_uu={contact.Length:0.###} normal_gap_uu={contact.Plane:0.###} lateral_gap_uu={contact.Lateral:0.###} wall_lightmap={wall.Surface.LightMap} treatment={treatment}"));
        }

        private static bool TryRecessedProjection(Panel group, out Contact match)
        {
            match = default;
            if (group.Recessed == null || group.Recessed.Count < 2) return false;
            float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
            foreach (var face in group.Faces)
            {
                bottom = Mathf.Min(bottom, face.Min.y);
                top = Mathf.Max(top, face.Max.y);
            }
            // A shallow, rectangular reveal is eligible only when both full-height wall strips
            // agree on the material, resting depth and lightmap. Preserve the panel's own UVs.
            for (int i = 0; i < group.Recessed.Count; i++)
            {
                var a = group.Recessed[i];
                if (!a.Covers(bottom, top)) continue;
                for (int j = i + 1; j < group.Recessed.Count; j++)
                {
                    var b = group.Recessed[j];
                    if (!b.Covers(bottom, top) || b.Wall.Surface.LightMap != a.Wall.Surface.LightMap ||
                        Mathf.Abs(a.Plane - b.Plane) > FlushTolerance || Vector3.Dot(a.Inward, b.Inward) > -Parallel) continue;
                    match = a;
                    return true;
                }
            }
            return false;
        }

        private static bool TryContact(Face panel, Face wall, bool recessed, out Contact best)
        {
            best = default;
            for (int i = 0; i < panel.Points.Length; i++)
            {
                Vector3 a = panel.Points[i], along = panel.Points[(i + 1) % panel.Points.Length] - a;
                float length = along.magnitude;
                if (length < MinimumContact) continue;
                along /= length;
                if (recessed && Mathf.Abs(along.y) < Parallel) continue;
                Vector3 inward = Vector3.Cross(panel.Normal, along).normalized;
                if (Vector3.Dot(panel.Center - a, inward) < 0f) inward = -inward;
                for (int j = 0; j < wall.Points.Length; j++)
                {
                    Vector3 b = wall.Points[j], edge = wall.Points[(j + 1) % wall.Points.Length] - b;
                    float projected = Vector3.Dot(edge, along);
                    if (Mathf.Abs(projected) < MinimumContact || Mathf.Abs(projected) < Parallel * edge.magnitude) continue;
                    if (Vector3.Dot(wall.Center - b, inward) >= -.01f) continue;
                    float start = Vector3.Dot(b - a, along), end = start + projected;
                    float low = Mathf.Max(0f, Mathf.Min(start, end)), high = Mathf.Min(length, Mathf.Max(start, end));
                    float overlap = high - low;
                    if (overlap < MinimumContact) continue;
                    Vector3 from = b + edge * ((low - start) / projected) - (a + along * low);
                    Vector3 to = b + edge * ((high - start) / projected) - (a + along * high);
                    float lateral = Mathf.Max(Mathf.Abs(Vector3.Dot(from, inward)), Mathf.Abs(Vector3.Dot(to, inward)));
                    float fromPlane = Vector3.Dot(from, panel.Normal), toPlane = Vector3.Dot(to, panel.Normal);
                    float plane = Mathf.Max(Mathf.Abs(fromPlane), Mathf.Abs(toPlane));
                    if (recessed)
                    {
                        if (lateral > FlushTolerance || plane > MaxRecess ||
                            Mathf.Min(fromPlane, toPlane) <= FlushTolerance || Mathf.Abs(fromPlane - toPlane) > FlushTolerance ||
                            overlap <= best.Length) continue;
                        best = new Contact(wall, panel.Index, overlap, lateral, plane, inward, a + along * low, a + along * high);
                        continue;
                    }
                    float separation = Mathf.Max(lateral, plane), bestSeparation = Mathf.Max(best.Lateral, best.Plane);
                    if (separation > SearchGap || (best.Wall != null &&
                        ((bestSeparation <= FlushTolerance && separation > FlushTolerance) ||
                         ((bestSeparation <= FlushTolerance) == (separation <= FlushTolerance) && overlap <= best.Length))))
                        continue;
                    best = new Contact(wall, panel.Index, overlap, lateral, plane, inward, a + along * low, a + along * high);
                }
            }
            return best.Wall != null;
        }

        private static bool TryFace(BspWorld world, int index, Matrix4x4 matrix, out Face face)
        {
            face = null;
            var node = world.Nodes[index];
            if (node.VertexCount < 3) return false;
            var surface = world.Surfaces[node.Surface];
            if (!surface.IsVisible || surface.IsMirror || surface.Texture == 0) return false;
            var normal = matrix.MultiplyVector(Axis(node.PlaneNormal)).normalized;
            if (!(normal.sqrMagnitude > .99f) || Mathf.Abs(normal.y) > .2f) return false;
            var points = new Vector3[node.VertexCount];
            Vector3 center = Vector3.zero, min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            for (int i = 0; i < points.Length; i++)
            {
                var point = MapPoint(matrix, Axis(world.Points[world.VertexPool[node.FirstVertex + i]]));
                points[i] = point;
                center += point;
                min = Vector3.Min(min, point);
                max = Vector3.Max(max, point);
            }
            var frame = world.TextureProjection(surface);
            face = new Face
            {
                Index = index, Surface = surface, Points = points, Normal = normal,
                Center = center / points.Length, Min = min, Max = max,
                Origin = MapPoint(matrix, Axis(frame.Origin)), U = matrix.MultiplyVector(Axis(frame.U)), V = matrix.MultiplyVector(Axis(frame.V))
            };
            return true;
        }

        private static Vector3 MapPoint(Matrix4x4 brushToMap, Vector3 point) =>
            brushToMap.MultiplyPoint3x4(point * MetresPerUnit) / MetresPerUnit;

        internal static Vector3 Axis(BspVector value) => new Vector3(value.Y, value.Z, value.X);

        internal sealed class Face
        {
            internal int Index;
            internal BspSurface Surface;
            internal Vector3[] Points;
            internal Vector3 Normal, Center, Min, Max, Origin, U, V;
            internal Vector4 LightMapping, LightBounds;
            internal bool Opaque, HasLightmap;
        }

        private sealed class Panel
        {
            internal readonly List<Face> Faces = new List<Face>();
            internal List<Contact> Recessed;
            internal Contact Best, Same;
        }

        internal readonly struct Match
        {
            internal readonly Face Wall;
            internal readonly bool AlignTexture;

            internal Match(Face wall, bool alignTexture)
            {
                Wall = wall;
                AlignTexture = alignTexture;
            }
        }

        private readonly struct Contact
        {
            internal readonly Face Wall;
            internal readonly int PanelNode;
            internal readonly float Length, Lateral, Plane;
            internal readonly Vector3 Inward;
            private readonly Vector3 start, end;

            internal Contact(Face wall, int panelNode, float length, float lateral, float plane,
                Vector3 inward, Vector3 start, Vector3 end)
            {
                Wall = wall;
                PanelNode = panelNode;
                Length = length;
                Lateral = lateral;
                Plane = plane;
                Inward = inward;
                this.start = start;
                this.end = end;
            }

            internal bool Covers(float bottom, float top) =>
                Mathf.Min(start.y, end.y) <= bottom + FlushTolerance && Mathf.Max(start.y, end.y) >= top - FlushTolerance;
        }
    }
}
