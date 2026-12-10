using System.Globalization;
using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Packages;

// UV seam / density anomaly audit for world BSP and brush (mover) models.
// Finds texture sections on geometry where adjacent same-texture surfaces disagree in
// orientation (rotated ~90 degrees), scale (stretched) or phase, and surfaces whose
// texel density is an outlier for their texture. Read-only analysis tool.
var gameDir = args[0];
var outDir = args.Length > 1 ? args[1] : ".";
if (args.Length > 3 && args[2] == "texflags")
{
    var package = UnrealPackage.Open(args[3]);
    foreach (var export in package.Exports)
    {
        if (!export.Name.ToString().Equals(args.Length > 4 ? args[4] : "zzz", StringComparison.OrdinalIgnoreCase)) continue;
        using var r = new BinaryReader(new MemoryStream(package.ReadPayload(export), false));
        while (true)
        {
            string name = package.Names[UnrealPackage.Compact(r)];
            if (name == "None") break;
            byte info = r.ReadByte();
            int type = info & 15;
            if (type == 10) UnrealPackage.Compact(r);
            int size;
            switch ((info >> 4) & 7)
            {
                case 0: size = 1; break;
                case 1: size = 2; break;
                case 2: size = 4; break;
                case 3: size = 12; break;
                case 4: size = 16; break;
                case 5: size = r.ReadByte(); break;
                case 6: size = r.ReadUInt16(); break;
                default: size = r.ReadInt32(); break;
            }
            if (type == 3) { Console.WriteLine($"bool {name} = {(info & 128) != 0}"); continue; }
            Console.WriteLine($"prop {name} type={type} size={size} array={(info & 128) != 0}");
            if ((info & 128) != 0)
            {
                int index = r.ReadByte();
                if (index >= 128) r.ReadByte();
                if (index >= 192) r.ReadUInt16();
            }
            r.BaseStream.Position += size;
        }
    }
    return;
}
if (args.Length > 3 && args[2] == "dump")
{
    var package = UnrealPackage.Open(args[3]);
    foreach (var export in package.Exports)
    {
        if (package.ClassName(export) != "Model" || !export.Name.Contains(args.Length > 4 ? args[4] : "zzz", StringComparison.OrdinalIgnoreCase)) continue;
        var world = BspWorld.LoadModel(package, export, true);
        Console.WriteLine($"{export.Name}: surfaces={world.Surfaces.Length} lightmaps={world.LightMaps?.Length ?? 0} lightActors={world.LightActors?.Length ?? 0} lightBits={world.LightBits?.Length ?? 0}");
        if (world.LightMaps != null)
            for (int i = 0; i < Math.Min(world.LightMaps.Length, 8); i++)
            {
                var map = world.LightMaps[i];
                Console.WriteLine($"  lm[{i}] offset={map.Offset} {map.Width}x{map.Height} firstLight={map.FirstLight} pan={map.PanU:0.#},{map.PanV:0.#} scale={map.ScaleU:0.####},{map.ScaleV:0.####}");
            }
        foreach (var group in Triangles(world).GroupBy(t => t.Surface).OrderBy(g => g.Key))
        {
            var surface = world.Surfaces[group.Key];
            var c = Center(group.SelectMany(t => new[] { t.A, t.B, t.C }));
            Console.WriteLine($"  surf={group.Key} tex={package.ObjectName(surface.Texture)} lightMap={surface.LightMap} center=({c.X:0},{c.Y:0},{c.Z:0})");
        }
    }
    return;
}
Directory.CreateDirectory(outDir);
using var seams = new Csv(outDir, "uv_seam_flags.csv",
    "map,model,actor,texture,surface_a,surface_b,angle_deg,scale_ratio,phase_texels,edge_x,edge_y,edge_z," +
    "u_a,v_a,u_b,v_b,u_mag_a,v_mag_a,u_mag_b,v_mag_b");
using var density = new Csv(outDir, "uv_density_flags.csv",
    "map,model,actor,texture,surface,u_mag,v_mag,u_ratio,v_ratio,center_x,center_y,center_z");
var seamTotals = new Dictionary<string, int>();
var flagTotals = new Dictionary<string, int>();
foreach (var path in Directory.EnumerateFiles(Path.Combine(gameDir, "Maps"), "*.unr").Order())
{
    var package = UnrealPackage.Open(path);
    var mapName = Path.GetFileNameWithoutExtension(path);
    var brushOwners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (var actor in LevelActors.InLevel(package))
    {
        var props = Properties.Read(package, actor);
        if (props.TryGetValue(("brush", 0), out var reference) && reference is string model && model.Length > 0)
            brushOwners[model] = actor.Name;
    }
    var models = new List<(string Name, BspWorld World)>();
    try { models.Add(("world", BspWorld.Load(package))); }
    catch (InvalidDataException) { }
    foreach (var export in package.Exports)
    {
        if (package.ClassName(export) != "Model") continue;
        try { models.Add((export.Name, BspWorld.LoadModel(package, export, false))); }
        catch (InvalidDataException) { }
    }
    foreach (var (name, world) in models)
    {
        brushOwners.TryGetValue(name, out string actor);
        actor ??= "";
        var triangles = Triangles(world);
        // texel density per texture on this model
        var magnitudes = new Dictionary<string, List<double>>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in triangles.GroupBy(t => t.Surface))
        {
            var surface = world.Surfaces[group.Key];
            if (!surface.IsVisible) continue;
            string texture = package.ObjectName(surface.Texture);
            double um = Magnitude(world.Vectors[surface.U]), vm = Magnitude(world.Vectors[surface.V]);
            if (!magnitudes.TryGetValue(texture, out var list)) magnitudes[texture] = list = new List<double>();
            list.Add(um); list.Add(vm);
        }
        var median = magnitudes.ToDictionary(pair => pair.Key,
            pair => Median(pair.Value), StringComparer.OrdinalIgnoreCase);
        foreach (var group in triangles.GroupBy(t => t.Surface))
        {
            var surface = world.Surfaces[group.Key];
            if (!surface.IsVisible) continue;
            string texture = package.ObjectName(surface.Texture);
            double um = Magnitude(world.Vectors[surface.U]), vm = Magnitude(world.Vectors[surface.V]);
            double uMed = median[texture] > 0 ? um / median[texture] : 1, vMed = median[texture] > 0 ? vm / median[texture] : 1;
            if (uMed is > 3 or < .333 || vMed is > 3 or < .333)
            {
                var c = Center(group.SelectMany(t => new[] { t.A, t.B, t.C }));
                density.Write(mapName, name, actor, texture, group.Key, Round(um), Round(vm),
                    Round(uMed), Round(vMed), Round(c.X), Round(c.Y), Round(c.Z));
            }
        }
        // shared-edge seam flags
        var edges = new Dictionary<(int, int, int, int, int, int), List<int>>();
        foreach (var triangle in triangles)
            foreach (var (a, b) in new[] { (triangle.A, triangle.B), (triangle.B, triangle.C), (triangle.C, triangle.A) })
            {
                var key = EdgeKey(a, b);
                if (!edges.TryGetValue(key, out var list)) edges[key] = list = new List<int>();
                if (!list.Contains(triangle.Surface)) list.Add(triangle.Surface);
            }
        foreach (var pair in edges)
        {
            if (pair.Value.Count < 2) continue;
            var a = new BspVector { X = pair.Key.Item1 * .5f, Y = pair.Key.Item2 * .5f, Z = pair.Key.Item3 * .5f };
            var b = new BspVector { X = pair.Key.Item4 * .5f, Y = pair.Key.Item5 * .5f, Z = pair.Key.Item6 * .5f };
            var edge = Subtract(b, a);
            double length = Magnitude(edge);
            if (length < 1) continue;
            edge = Scale(edge, 1 / length);
            for (int i = 0; i < pair.Value.Count; i++)
                for (int j = i + 1; j < pair.Value.Count; j++)
                {
                    int first = pair.Value[i], second = pair.Value[j];
                    var s1 = world.Surfaces[first]; var s2 = world.Surfaces[second];
                    if (!s1.IsVisible || !s2.IsVisible) continue;
                    string t1 = package.ObjectName(s1.Texture), t2 = package.ObjectName(s2.Texture);
                    if (!t1.Equals(t2, StringComparison.OrdinalIgnoreCase)) continue;
                    seamTotals[mapName] = seamTotals.TryGetValue(mapName, out var total) ? total + 1 : 1;
                    var d1 = Along(edge, s1, world); var d2 = Along(edge, s2, world);
                    double m1 = Math.Sqrt(d1.u * d1.u + d1.v * d1.v), m2 = Math.Sqrt(d2.u * d2.u + d2.v * d2.v);
                    double angle = m1 < 1e-9 || m2 < 1e-9 ? -1 :
                        Math.Acos(Math.Clamp((d1.u * d2.u + d1.v * d2.v) / (m1 * m2), -1, 1)) * 180 / Math.PI;
                    double ratio = m2 > 1e-9 ? m1 / m2 : -1;
                    double phase = Phase(a, s1, s2, world, d1, d2, angle);
                    bool rotated = angle >= 25 && angle <= 155;
                    bool stretched = ratio >= 1.4 || ratio > 0 && ratio <= 1 / 1.4;
                    bool jumped = phase >= 4;
                    if (!rotated && !stretched && !jumped) continue;
                    flagTotals[mapName] = flagTotals.TryGetValue(mapName, out var flags) ? flags + 1 : 1;
                    var mid = Scale(Add(a, b), .5);
                    seams.Write(mapName, name, actor, t1, first, second,
                        angle < 0 ? "" : Round(angle), ratio < 0 ? "" : Round(ratio), Round(phase),
                        Round(mid.X), Round(mid.Y), Round(mid.Z),
                        Round(d1.u), Round(d1.v), Round(d2.u), Round(d2.v),
                        Round(Magnitude(world.Vectors[s1.U])), Round(Magnitude(world.Vectors[s1.V])),
                        Round(Magnitude(world.Vectors[s2.U])), Round(Magnitude(world.Vectors[s2.V])));
                }
        }
    }
    Console.WriteLine($"{mapName}: {seamTotals.GetValueOrDefault(mapName)} same-texture seams, {flagTotals.GetValueOrDefault(mapName)} flagged");
}
Console.WriteLine($"TOTAL: {seamTotals.Values.Sum()} seams, {flagTotals.Values.Sum()} flagged");

static double Round(double value) => Math.Round(value, 3);
static double Magnitude(BspVector v) => Math.Sqrt(v.X * (double)v.X + v.Y * v.Y + v.Z * v.Z);
static BspVector Subtract(BspVector a, BspVector b) => new() { X = a.X - b.X, Y = a.Y - b.Y, Z = a.Z - b.Z };
static BspVector Add(BspVector a, BspVector b) => new() { X = a.X + b.X, Y = a.Y + b.Y, Z = a.Z + b.Z };
static BspVector Scale(BspVector a, double s) => new() { X = (float)(a.X * s), Y = (float)(a.Y * s), Z = (float)(a.Z * s) };
static BspVector Center(IEnumerable<BspVector> points)
{
    double x = 0, y = 0, z = 0; int n = 0;
    foreach (var p in points) { x += p.X; y += p.Y; z += p.Z; n++; }
    return new BspVector { X = (float)(x / n), Y = (float)(y / n), Z = (float)(z / n) };
}
static double Median(List<double> values)
{
    var sorted = values.Order().ToArray();
    return sorted.Length == 0 ? 0 : sorted[sorted.Length / 2];
}
static (int, int, int, int, int, int) EdgeKey(BspVector a, BspVector b)
{
    static int Q(float v) => (int)Math.Round(v * 2);
    int ax = Q(a.X), ay = Q(a.Y), az = Q(a.Z), bx = Q(b.X), by = Q(b.Y), bz = Q(b.Z);
    if (ax > bx || (ax == bx && (ay > by || (ay == by && az > bz))))
        (ax, ay, az, bx, by, bz) = (bx, by, bz, ax, ay, az);
    return (ax, ay, az, bx, by, bz);
}
static (double u, double v) Along(BspVector edge, BspSurface surface, BspWorld world)
{
    var u = world.Vectors[surface.U]; var v = world.Vectors[surface.V];
    return (edge.X * u.X + edge.Y * u.Y + edge.Z * u.Z,
            edge.X * v.X + edge.Y * v.Y + edge.Z * v.Z);
}
static double Phase(BspVector point, BspSurface s1, BspSurface s2, BspWorld world,
    (double u, double v) d1, (double u, double v) d2, double angle)
{
    if (angle < 0 || angle > 25) return 0;
    static (double u, double v) At(BspVector p, BspSurface s, BspWorld w)
    {
        var basePoint = w.Points[s.BasePoint]; var u = w.Vectors[s.U]; var v = w.Vectors[s.V];
        double x = p.X - basePoint.X, y = p.Y - basePoint.Y, z = p.Z - basePoint.Z;
        return (x * u.X + y * u.Y + z * u.Z + s.PanU, x * v.X + y * v.Y + z * v.Z + s.PanV);
    }
    var p1 = At(point, s1, world); var p2 = At(point, s2, world);
    double du = p1.u - p2.u, dv = p1.v - p2.v;
    double m = Math.Sqrt(d1.u * d1.u + d1.v * d1.v);
    if (m < 1e-9) return Math.Sqrt(du * du + dv * dv);
    return Math.Abs(du * d1.u + dv * d1.v) / m;
}

static List<Triangle> Triangles(BspWorld world)
{
    var result = new List<Triangle>();
    foreach (var node in world.Nodes)
    {
        if (node.VertexCount < 3) continue;
        var first = world.Points[world.VertexPool[node.FirstVertex]];
        for (int i = 1; i < node.VertexCount - 1; i++)
            result.Add(new Triangle(first,
                world.Points[world.VertexPool[node.FirstVertex + i]],
                world.Points[world.VertexPool[node.FirstVertex + i + 1]], node.Surface));
    }
    return result;
}

readonly record struct Triangle(BspVector A, BspVector B, BspVector C, int Surface);
