using Hp2.Geometry;
using Hp2.Packages;
using System.Numerics;

sealed record Seam(int Key, int MoverNode, int WallNode, string MoverTexture, string WallTexture, bool SameTexture,
    float Overlap, float LateralGap, float PlaneGap, int? WallLightmap, int MoverLightmap, int? Width, int? Height,
    float UGradient, float VGradient, float UOffset, float VOffset, string UvResult, Vector3 UnityPoint);

sealed record LeafSeam(Actor First, Actor Second, int FirstKey, int SecondKey, Seam Edge, Vector3 Normal);

sealed class SeamAudit
{
    private const float MaxPlaneGap = 4f;
    private const float MaxLateralGap = 4f;
    private const float MinEdgeOverlap = 8f;
    private const float MinNormalDot = .999f;
    private readonly UnrealPackage map;
    private readonly BspWorld world;
    private readonly SurfaceTextures textures;
    private readonly Face[] walls;
    private readonly Dictionary<int, (int Width, int Height)?> sizes = new();

    internal SeamAudit(UnrealPackage map, BspWorld world, bool horizontal = false)
    {
        this.map = map;
        this.world = world;
        textures = new SurfaceTextures(map);
        Horizontal = horizontal;
        walls = Faces(world, Quaternion.Identity, Vector3.Zero, horizontal).ToArray();
    }

    private bool Horizontal { get; }

    internal (Seam[] Matches, int FaceCount) Find(BspWorld brush, Actor mover, int[] keys)
    {
        var matches = new List<Seam>();
        int faceCount = 0;
        foreach (int key in keys)
        {
            var (position, rotation) = mover.Pose(key);
            var offset = position - Actor.Rotate(mover.PrePivot, rotation);
            foreach (var face in Faces(brush, rotation, offset, Horizontal))
            {
                faceCount++;
                foreach (var wall in walls)
                {
                    const float maxSeparation = MaxPlaneGap + MaxLateralGap;
                    var separation = Vector3.Max(face.Min - wall.Max, wall.Min - face.Max);
                    if (separation.X > maxSeparation || separation.Y > maxSeparation || separation.Z > maxSeparation) continue;
                    if (Vector3.Dot(face.Normal, wall.Normal) < MinNormalDot) continue;
                    if (Math.Abs(Vector3.Dot(face.Normal, wall.Center - face.Center)) > MaxPlaneGap) continue;
                    var contact = FindContact(face, wall);
                    if (contact == null) continue;
                    matches.Add(Describe(key, face, wall, contact.Value, world));
                }
            }
        }
        return (matches.ToArray(), faceCount);
    }

    internal IEnumerable<LeafSeam> FindLeafSeams(IEnumerable<(Actor Actor, BspWorld Brush)> movers)
    {
        var leaves = movers.Where(item => item.Actor.HasTravel && !item.Actor.Flag("bhidden"))
            .SelectMany(item => item.Actor.TestedKeys().Select(key =>
            {
                var (position, rotation) = item.Actor.Pose(key);
                var offset = position - Actor.Rotate(item.Actor.PrePivot, rotation);
                var faces = Faces(item.Brush, rotation, offset)
                    .Where(face => face.Max.Z - face.Min.Z >= 48f).ToArray();
                return (item.Actor, Key: key, Faces: faces);
            })).ToArray();

        for (int i = 0; i < leaves.Length; i++)
        for (int j = i + 1; j < leaves.Length; j++)
        {
            var first = leaves[i];
            var second = leaves[j];
            if (first.Actor.Reference == second.Actor.Reference) continue;
            var bestBySide = new List<LeafSeam>();
            foreach (var a in first.Faces)
            foreach (var b in second.Faces)
            {
                var gap = Vector3.Max(a.Min - b.Max, b.Min - a.Max);
                if (gap.X > 8f || gap.Y > 8f || gap.Z > 8f) continue;
                if (Vector3.Dot(a.Normal, b.Normal) < MinNormalDot) continue;
                if (Math.Abs(Vector3.Dot(a.Normal, b.Center - a.Center)) > MaxPlaneGap) continue;
                if (FindContact(a, b, verticalEdge: true) is not { } contact || contact.Overlap < 32f) continue;

                var normal = Actor.ToUnityAxes(a.Normal);
                var match = new LeafSeam(first.Actor, second.Actor, first.Key, second.Key,
                    Describe(first.Key, a, b, contact, null), normal);
                int side = bestBySide.FindIndex(seam => Vector3.Dot(seam.Normal, normal) >= MinNormalDot);
                if (side < 0) bestBySide.Add(match);
                else if (bestBySide[side].Edge.Overlap < match.Edge.Overlap) bestBySide[side] = match;
            }

            foreach (var seam in bestBySide) yield return seam;
        }
    }

    private Seam Describe(int key, Face face, Face wall, Contact contact, BspWorld lightingWorld)
    {
        var a = face.Surface;
        var b = wall.Surface;
        bool same = a.Texture == b.Texture;
        int? lightmap = null;
        if (lightingWorld != null && ((b.Flags | textures.Flags(b.Texture)) & 0x00400000) == 0 &&
            (uint)b.LightMap < lightingWorld.LightMaps.Length && lightingWorld.LightMaps[b.LightMap].Width > 0 &&
            lightingWorld.LightMaps[b.LightMap].Height > 0)
            lightmap = b.LightMap;
        float du = Vector3.Dot(contact.Point - face.Origin, face.U) + a.PanU -
            Vector3.Dot(contact.Point - wall.Origin, wall.U) - b.PanU;
        float dv = Vector3.Dot(contact.Point - face.Origin, face.V) + a.PanV -
            Vector3.Dot(contact.Point - wall.Origin, wall.V) - b.PanV;
        float gu = Tangential(face.U - wall.U, face.Normal).Length();
        float gv = Tangential(face.V - wall.V, face.Normal).Length();
        var size = same ? Size(a.Texture) : null;
        string uv = "different_texture";
        if (same)
        {
            if (gu > .001f || gv > .001f) uv = "gradient";
            else if (size is { } d)
                uv = Math.Abs(Math.IEEERemainder(du, d.Width)) > .25 || Math.Abs(Math.IEEERemainder(dv, d.Height)) > .25
                    ? "phase" : "aligned_modulo_texture";
            else uv = Math.Abs(du) <= .25f && Math.Abs(dv) <= .25f ? "aligned_raw" : "unknown_texture_size";
        }
        return new Seam(key, face.Index, wall.Index, map.ObjectName(a.Texture), map.ObjectName(b.Texture), same,
            contact.Overlap, contact.LateralGap, contact.PlaneGap, lightmap, a.LightMap, size?.Width, size?.Height,
            gu, gv, du, dv, uv, Actor.ToUnityMetres(contact.Point));
    }

    private (int Width, int Height)? Size(int reference)
    {
        if (sizes.TryGetValue(reference, out var size)) return size;
        try
        {
            var image = textures.Read(reference, false);
            size = image == null ? null : (image.Width, image.Height);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException)
        {
            size = null;
        }
        sizes.Add(reference, size);
        return size;
    }

    private static Contact? FindContact(Face face, Face wall, bool verticalEdge = false)
    {
        Contact? best = null;
        for (int i = 0; i < face.Points.Length; i++)
        {
            Vector3 a = face.Points[i], v = face.Points[(i + 1) % face.Points.Length] - a;
            float length = v.Length();
            if (length < MinEdgeOverlap) continue;
            v /= length;
            if (verticalEdge && Math.Abs(v.Z) < .95f) continue;
            var side = Vector3.Normalize(Vector3.Cross(face.Normal, v));
            if (Vector3.Dot(face.Center - a, side) < 0f) side = -side;
            for (int j = 0; j < wall.Points.Length; j++)
            {
                Vector3 b = wall.Points[j], w = wall.Points[(j + 1) % wall.Points.Length] - b;
                float signedLength = Vector3.Dot(w, v);
                if (Math.Abs(signedLength) < MinEdgeOverlap ||
                    Math.Abs(signedLength) < w.Length() * MinNormalDot) continue;
                // Adjacent faces have their interiors on opposite sides of the shared edge.
                if (Vector3.Dot(wall.Center - b, side) >= -.01f) continue;
                float start = Vector3.Dot(b - a, v), end = start + signedLength;
                float lo = Math.Max(0f, Math.Min(start, end)), hi = Math.Min(length, Math.Max(start, end));
                float overlap = hi - lo;
                if (overlap < MinEdgeOverlap || (best != null && overlap <= best.Value.Overlap)) continue;
                Vector3 diffLo = b + w * ((lo - start) / signedLength) - (a + v * lo);
                Vector3 diffHi = b + w * ((hi - start) / signedLength) - (a + v * hi);
                float lateral = Math.Max(Math.Abs(Vector3.Dot(diffLo, side)), Math.Abs(Vector3.Dot(diffHi, side)));
                float plane = Math.Max(Math.Abs(Vector3.Dot(diffLo, face.Normal)), Math.Abs(Vector3.Dot(diffHi, face.Normal)));
                if (lateral > MaxLateralGap || plane > MaxPlaneGap) continue;
                best = new Contact(overlap, lateral, plane, a + v * ((lo + hi) * .5f));
            }
        }
        return best;
    }

    private static Vector3 Tangential(Vector3 value, Vector3 normal) => value - Vector3.Dot(value, normal) * normal;
    private static Vector3 V(BspVector value) => new(value.X, value.Y, value.Z);

    private static IEnumerable<Face> Faces(BspWorld bsp, Quaternion rotation, Vector3 offset, bool horizontal = false)
    {
        Vector3 Direction(BspVector value) => Actor.Rotate(V(value), rotation);
        Vector3 Point(int index) => Direction(bsp.Points[index]) + offset;
        for (int index = 0; index < bsp.Nodes.Length; index++)
        {
            var node = bsp.Nodes[index];
            if (node.VertexCount < 3) continue;
            var surface = bsp.Surfaces[node.Surface];
            if (!surface.IsVisible || surface.IsMirror || surface.Texture == 0) continue;
            var normal = Vector3.Normalize(Direction(node.PlaneNormal));
            if (!float.IsFinite(normal.Z) || (horizontal ? Math.Abs(normal.Z) < .95f : Math.Abs(normal.Z) > .2f)) continue;
            var points = new Vector3[node.VertexCount];
            for (int i = 0; i < points.Length; i++) points[i] = Point(bsp.VertexPool[node.FirstVertex + i]);
            var center = points.Aggregate(Vector3.Zero, (sum, point) => sum + point) / points.Length;
            yield return new Face(index, surface, points, center, points.Aggregate(Vector3.Min), points.Aggregate(Vector3.Max),
                normal, Point(surface.BasePoint), Direction(bsp.Vectors[surface.U]), Direction(bsp.Vectors[surface.V]));
        }
    }

    private sealed record Face(int Index, BspSurface Surface, Vector3[] Points, Vector3 Center, Vector3 Min,
        Vector3 Max, Vector3 Normal, Vector3 Origin, Vector3 U, Vector3 V);
    private readonly record struct Contact(float Overlap, float LateralGap, float PlaneGap, Vector3 Point);
}
