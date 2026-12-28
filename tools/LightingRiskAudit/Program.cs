using System.Globalization;
using System.Numerics;
using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Packages;

// Static re-implementation of the Unity port's BSP lightmap bake for native mover lightmaps.
// It is an audit helper: it does not modify packages or game data.
if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: LightingRiskAudit <GameData/Maps> <output.csv>");
    return 2;
}

if (args[0] == "--dump")
{
    var dm = UnrealPackage.Open(args[1]);
    var dIdx = dm.Exports.Select((e, i) => (e, i)).ToDictionary(pair => pair.e, pair => pair.i + 1);
    var dActors = LevelActors.InLevel(dm).Select(e =>
        new Actor(e.Name, dm.ClassName(e), dIdx[e], e.ClassIndex, Properties.Read(dm, e))).ToArray();
    var dResolver = new Resolver(dm);
    foreach (var a in dActors)
    {
        var l = dResolver.ReadActor(a);
        if (l.LightType != 0 || l.Brightness != 0 || l.Radius != 0)
            Console.WriteLine($"{a.Name} class={a.Class} type={l.LightType} bright={l.Brightness} radius={l.Radius} src={l.LightSource} fx={l.LightEffect} pos={l.Position} zone={l.AmbientBrightness} level={l.LevelBrightness}");
    }
    if (args.Length >= 3)
    {
        var target = dActors.First(a => a.Name.Equals(args[2], StringComparison.OrdinalIgnoreCase));
        var bn = target.String("brush");
        var be = dm.Exports.First(e => dm.ClassName(e) == "Model" && e.Name.Equals(bn, StringComparison.OrdinalIgnoreCase));
        var bm = BspWorld.LoadModel(dm, be, true);
        var lb = BspWorld.Load(dm);
        var polys = bm.ReadLitMoverPolys(dm, lb);
        var lightDict = dActors.ToDictionary(a => a.Reference, a => dResolver.ReadActor(a));
        Console.WriteLine($"brush={bn} brushLightMaps={bm.LightMaps.Length} brushLightActors={bm.LightActors.Length} polys={(polys == null ? "null" : polys.Nodes.Length.ToString())} polysLightActors={(polys == null ? 0 : polys.LightActors.Length)}");
        if (polys != null)
        {
            foreach (var m in polys.LightMaps.Take(20))
            {
                Console.WriteLine($"  map first={m.FirstLight} offset={m.Offset} w={m.Width} h={m.Height}");
                for (int i = m.FirstLight; i >= 0 && i < polys.LightActors.Length && polys.LightActors[i] != 0; i++)
                {
                    int rr = polys.LightActors[i];
                    bool has = lightDict.TryGetValue(rr, out var ll);
                    Console.WriteLine($"    ref={rr} name={(rr > 0 && rr <= dm.Exports.Length ? dm.Exports[rr - 1].Name : "?")} inLevel={has} type={(has ? ll.LightType : (byte)0)} bright={(has ? ll.Brightness : (byte)0)} radius={(has ? ll.Radius : 0)}");
                }
            }
        }
    }
    return 0;
}

if (args[0] == "--plan")
{
    // --plan <map path> <comma-separated movers> <output directory> <game state>
    var pm = UnrealPackage.Open(args[1]);
    var pIdx = pm.Exports.Select((e, i) => (e, i)).ToDictionary(pair => pair.e, pair => pair.i + 1);
    var pActors = LevelActors.InLevel(pm).Select(e =>
        new Actor(e.Name, pm.ClassName(e), pIdx[e], e.ClassIndex, Properties.Read(pm, e))).ToArray();
    var pLevel = BspWorld.Load(pm);
    var pPlans = new List<object>();
    var names = args[2].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    bool singleSide = args.Length > 5 && args[5].Equals("single", StringComparison.OrdinalIgnoreCase);
    bool screenshots = args.Length <= 6 || !args[6].Equals("false", StringComparison.OrdinalIgnoreCase);
    foreach (var name in names)
    {
        var actor = pActors.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (actor == null) { Console.Error.WriteLine("Mover not found: " + name); continue; }
        var brushName = actor.String("brush");
        var brushExport = pm.Exports.First(e => pm.ClassName(e) == "Model" && e.Name.Equals(brushName, StringComparison.OrdinalIgnoreCase));
        var brush = BspWorld.LoadModel(pm, brushExport, false);
        var pose = actor.Pose(0);
        Vector3 posePos = Util.ToUnityMetres(Util.ToUnityAxes(pose.Position));
        Vector3 pivot = Util.ToUnityMetres(Util.ToUnityAxes(actor.PrePivot));
        var rot = pose.Rotation;
        Vector3 MapPoint(Vector3 p) => Vector3.Transform(p * .0254f - pivot, rot) + posePos;
        Vector3 MapDir(Vector3 d) => Vector3.Transform(d, rot);
        var sides = new List<(Vector3 Normal, Vector3 Center, float Area)>();
        for (int ni = 0; ni < brush.Nodes.Length; ni++)
        {
            var node = brush.Nodes[ni];
            if (node.VertexCount < 3) continue;
            var surface = brush.Surfaces[node.Surface];
            if (!surface.IsVisible || surface.IsMirror || surface.Texture == 0) continue;
            var normal = Vector3.Normalize(MapDir(Util.ToUnityAxes(brush.Vectors[surface.Normal])));
            var planeNormal = Vector3.Normalize(MapDir(Util.ToUnityAxes(node.PlaneNormal)));
            if (Vector3.Dot(normal, planeNormal) < 0) normal = -normal;
            if (MathF.Abs(normal.Y) > .3f) continue;
            Vector3 center = Vector3.Zero;
            var pts = new Vector3[node.VertexCount];
            for (int v = 0; v < node.VertexCount; v++)
            {
                pts[v] = MapPoint(Util.ToUnityAxes(brush.Points[brush.VertexPool[node.FirstVertex + v]]));
                center += pts[v];
            }
            center /= pts.Length;
            float area = 0;
            for (int v = 1; v + 1 < pts.Length; v++)
                area += Vector3.Cross(pts[v] - pts[0], pts[v + 1] - pts[0]).Length() * .5f;
            if (area <= 0.001f) continue;
            sides.Add((normal, center, area));
        }
        if (sides.Count == 0) sides.Add((new Vector3(0, 0, -1), posePos, 1f));
        var groups = sides.GroupBy(s => MathF.Round(s.Normal.X * 4) + "," + MathF.Round(s.Normal.Z * 4));
        if (singleSide) groups = new[] { groups.OrderByDescending(g => g.Max(s => s.Area)).First() };
        foreach (var group in groups)
        {
            var best = group.OrderByDescending(s => s.Area).First();
            int nodeIndex = -1; float bestDot = -2;
            for (int ni = 0; ni < pLevel.Nodes.Length; ni++)
            {
                var n = Vector3.Normalize(Util.ToUnityAxes(pLevel.Vectors[pLevel.Surfaces[pLevel.Nodes[ni].Surface].Normal]));
                float dot = Vector3.Dot(n, best.Normal);
                if (dot > bestDot) { bestDot = dot; nodeIndex = ni; }
            }
            if (nodeIndex < 0) continue;
            pPlans.Add(new {
                mover = actor.Name,
                mover_ref = actor.Reference,
                review = "door_leaf_contact",
                unity_brush_path = "toggle_mover",
                visibility = "check_game_state",
                best_wall_node = nodeIndex,
                point = new { x = best.Center.X, y = best.Center.Y, z = best.Center.Z },
                normal = new { x = best.Normal.X, y = best.Normal.Y, z = best.Normal.Z }
            });
        }
    }
    var plan = new {
        map = Path.GetFileNameWithoutExtension(args[1]),
        output = args[3],
        screenshots = screenshots,
        panels = pPlans,
        attachments = Array.Empty<object>(),
        unresolved = Array.Empty<object>()
    };
    Directory.CreateDirectory(args[3]);
    File.WriteAllText(Path.Combine(args[3], "plan.json"),
        System.Text.Json.JsonSerializer.Serialize(plan, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine($"wrote {pPlans.Count} panel viewpoints to {args[3]}");
    return 0;
}

var mapsDirectory = args[0];
var outputPath = args[1];
var rows = new List<string>();
var header = "map,mover,ref,class,tag,state,brush,raytrace_key,dynamic_light,polygons,mapped,mean_final,mean_direct,mean_ambient,min_final,max_final,clipped_fraction,lights,special_lit_lights,initially_off_lights,trigger_lights,unique_zones,zone_ambient,high_final_faces,faces";

foreach (var path in Directory.EnumerateFiles(mapsDirectory, "*.unr").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
{
    var map = UnrealPackage.Open(path);
    var mapName = Path.GetFileNameWithoutExtension(path);
    var indices = map.Exports.Select((e, i) => (e, i)).ToDictionary(pair => pair.e, pair => pair.i + 1);
    var actors = LevelActors.InLevel(map).Select(e =>
        new Actor(e.Name, map.ClassName(e), indices[e], e.ClassIndex, Properties.Read(map, e))).ToArray();
    var byName = actors.ToDictionary(a => a.Name, StringComparer.OrdinalIgnoreCase);
    var byRef = actors.ToDictionary(a => a.Reference);
    var resolver = new Resolver(map);
    var allLights = actors.ToDictionary(a => a.Reference, a => resolver.ReadActor(a));
    LightState levelLight = allLights.Values.FirstOrDefault(l => l.IsLevelInfo) ?? new LightState { LevelBrightness = 1f };
    float levelBrightness = levelLight.LevelBrightness;
    var levelBsp = BspWorld.Load(map);
    foreach (var mover in actors)
    {
        if (!mover.IsMover) continue;
        var brushName = mover.String("brush");
        if (string.IsNullOrEmpty(brushName)) continue;
        var brushExport = map.Exports.FirstOrDefault(e => map.ClassName(e) == "Model" && e.Name.Equals(brushName, StringComparison.OrdinalIgnoreCase));
        if (brushExport == null) continue;
        bool dynamic = mover.Properties.TryGetValue(("bdynamiclightmover", 0), out var dyn) && dyn is true;
        int raytraceKey = Number(mover, "brushraytracekey", 0);
        var brushModel = BspWorld.LoadModel(map, brushExport, true);
        var polys = brushModel.ReadLitMoverPolys(map, levelBsp);
        if (polys == null) continue;

        var pose = RaytracePose(mover, raytraceKey);
        Vector3 posePos = Util.ToUnityMetres(Util.ToUnityAxes(pose.position));
        Vector3 pivot = Util.ToUnityMetres(Util.ToUnityAxes(mover.PrePivot));
        var rot = pose.rotation;

        Vector3 MapPoint(Vector3 pUU)
        {
            var p = pUU * .0254f - pivot;
            p = Vector3.Transform(p, rot);
            p += posePos;
            return p / .0254f;
        }
        Vector3 MapDir(Vector3 dUU) => Vector3.Transform(dUU, rot);

        for (int nodeIndex = 0; nodeIndex < polys.Nodes.Length; nodeIndex++)
        {
            ref var node = ref polys.Nodes[nodeIndex];
            if (node.VertexCount < 3) continue;
            Vector3 center = Vector3.Zero;
            for (int v = 0; v < node.VertexCount; v++)
                center += MapPoint(Util.ToUnityAxes(polys.Points[polys.VertexPool[node.FirstVertex + v]]));
            center /= node.VertexCount;
            var normal = Vector3.Normalize(MapDir(Util.ToUnityAxes(node.PlaneNormal)));
            var front = center + 2f * normal;
            var back = center - 2f * normal;
            node.FrontZone = levelBsp.FindZone(front.Z, front.X, front.Y);
            node.BackZone = levelBsp.FindZone(back.Z, back.X, back.Y);
        }

        var collector = new Collector(polys, levelBsp, allLights, levelBrightness, MapPoint, MapDir);
        collector.Run();
        rows.Add(collector.Describe(mapName, mover, brushName, raytraceKey, dynamic));
    }
}

File.WriteAllLines(outputPath, new[] { header }.Concat(rows));
Console.WriteLine($"wrote {rows.Count} movers to {outputPath}");
return 0;

static byte Number(Actor actor, string key, byte fallback) => actor.Properties.GetValueOrDefault((key, 0)) switch
{
    byte b => b,
    int i => (byte)i,
    float f => (byte)f,
    _ => fallback
};

static (Vector3 position, Quaternion rotation) RaytracePose(Actor actor, int key)
{
    int keyNum = actor.InitialKey;
    int numKeys = actor.KeyCount;
    if (key == 0 || key >= numKeys) return actor.Pose(0);
    if (key == keyNum) return actor.Pose(key);
    return actor.Pose(key);
}

sealed class Resolver
{
    private readonly UnrealPackage map;
    private readonly Dictionary<string, UnrealPackage> packages = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PackageExport> types = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<PackageExport, LightState> classes = new();

    public Resolver(UnrealPackage map) { this.map = map; }

    private bool ResolveType(UnrealPackage owner, int reference, out UnrealPackage source, out PackageExport cls)
    {
        source = null; cls = null;
        if (reference == 0) return false;
        if (reference < 0)
        {
            var import = owner.Imports[-reference - 1];
            string packageName = owner.ObjectName(import.OuterIndex);
            if (!packages.TryGetValue(packageName, out source))
            {
                if (Path.GetFileName(packageName) != packageName) return false;
                string path = UnrealPackage.FindFile(Path.Combine(Path.GetDirectoryName(map.Path), "../System", packageName + ".u"));
                source = path == null ? null : UnrealPackage.Open(path);
                packages[packageName] = source;
                if (source != null)
                    foreach (var type in source.Exports)
                        if (type.ClassIndex == 0) types[packageName + "." + type.Name] = type;
            }
            return source != null && types.TryGetValue(packageName + "." + import.Name, out cls);
        }
        if (reference > owner.Exports.Length) return false;
        source = owner;
        cls = owner.Exports[reference - 1];
        return true;
    }

    private LightState ResolveClass(UnrealPackage owner, int reference)
    {
        if (!ResolveType(owner, reference, out var source, out var cls)) return new LightState();
        if (classes.TryGetValue(cls, out var existing)) return existing.Clone();
        var result = ResolveClass(source, cls.SuperIndex);
        ApplyDefaults(result, source, cls);
        classes[cls] = result;
        return result.Clone();
    }

    public LightState ReadActor(Actor actor)
    {
        var state = ResolveClass(map, actor.ClassReference);
        state.IsLevelInfo = actor.Class.Equals("LevelInfo", StringComparison.OrdinalIgnoreCase);
        state.ClassName = actor.Class;
        ApplyInstance(state, actor);
        return state;
    }

    private static void ApplyDefaults(LightState s, UnrealPackage p, PackageExport cls)
    {
        byte b = 0; float f = 0; bool flag = false;
        if (TaggedDefaults.TryByte(p, cls, "LightBrightness", ref b)) s.Brightness = b;
        if (TaggedDefaults.TryByte(p, cls, "LightHue", ref b)) s.Hue = b;
        if (TaggedDefaults.TryByte(p, cls, "LightSaturation", ref b)) s.Saturation = b;
        if (TaggedDefaults.TryByte(p, cls, "LightSource", ref b)) s.LightSource = b;
        if (TaggedDefaults.TryByte(p, cls, "LightType", ref b)) s.LightType = b;
        if (TaggedDefaults.TryByte(p, cls, "LightEffect", ref b)) s.LightEffect = b;
        if (TaggedDefaults.TryByte(p, cls, "LightCone", ref b)) s.LightCone = b;
        if (TaggedDefaults.TryFloat(p, cls, "LightRadius", out f)) s.Radius = f;
        if (TaggedDefaults.TryFloat(p, cls, "LightRadiusInner", out f)) s.LightRadiusInner = f;
        if (TaggedDefaults.TryFloat(p, cls, "Brightness", out f)) s.LevelBrightness = f;
        if (TaggedDefaults.TryByte(p, cls, "AmbientBrightness", ref b)) s.AmbientBrightness = b;
        if (TaggedDefaults.TryByte(p, cls, "AmbientHue", ref b)) s.AmbientHue = b;
        if (TaggedDefaults.TryByte(p, cls, "AmbientSaturation", ref b)) s.AmbientSaturation = b;
        if (TaggedDefaults.TryBool(p, cls, "bDarkLight", out flag)) s.DarkLight = flag;
        if (TaggedDefaults.TryBool(p, cls, "bSpecialLit", out flag)) s.SpecialLit = flag;
        if (TaggedDefaults.TryBool(p, cls, "bStatic", out flag)) s.Static = flag;
        if (TaggedDefaults.TryBool(p, cls, "bInitiallyOn", out flag)) s.InitiallyOn = flag;
    }

    private static void ApplyInstance(LightState s, Actor a)
    {
        s.Brightness = Util.NumByte(a, "lightbrightness", s.Brightness);
        s.Hue = Util.NumByte(a, "lighthue", s.Hue);
        s.Saturation = Util.NumByte(a, "lightsaturation", s.Saturation);
        s.LightSource = Util.NumByte(a, "lightsource", s.LightSource);
        s.LightType = Util.NumByte(a, "lighttype", s.LightType);
        s.LightEffect = Util.NumByte(a, "lighteffect", s.LightEffect);
        s.LightCone = Util.NumByte(a, "lightcone", s.LightCone);
        s.Radius = Util.NumFloat(a, "lightradius", s.Radius);
        s.LightRadiusInner = Util.NumFloat(a, "lightradiusinner", s.LightRadiusInner);
        s.LevelBrightness = Util.NumFloat(a, "brightness", s.LevelBrightness);
        s.AmbientBrightness = Util.NumByte(a, "ambientbrightness", s.AmbientBrightness);
        s.AmbientHue = Util.NumByte(a, "ambienthue", s.AmbientHue);
        s.AmbientSaturation = Util.NumByte(a, "ambientsaturation", s.AmbientSaturation);
        s.DarkLight = Util.NumBool(a, "bdarklight", s.DarkLight);
        s.SpecialLit = Util.NumBool(a, "bspeciallit", s.SpecialLit);
        s.Static = Util.NumBool(a, "bstatic", s.Static);
        s.InitiallyOn = Util.NumBool(a, "binitiallyon", s.InitiallyOn);
        s.Position = Util.ToUnityMetres(Util.ToUnityAxes(a.Position));
        if (a.Properties.TryGetValue(("rotation", 0), out var rot) && rot is Rot r)
            s.Rotation = Util.UnityEuler(r.UnityDegrees());
    }
}

sealed class LightState
{
    public string ClassName;
    public bool IsLevelInfo;
    public byte Brightness, Hue, Saturation, LightSource, LightType, LightEffect, LightCone;
    public byte AmbientBrightness, AmbientHue, AmbientSaturation;
    public float Radius, LightRadiusInner, LevelBrightness = 1f;
    public bool DarkLight, SpecialLit, Static, InitiallyOn;
    public Vector3 Position;
    public Quaternion Rotation = Quaternion.Identity;
    public LightState Clone() => (LightState)MemberwiseClone();
}

readonly record struct Color(float R, float G, float B)
{
    public static Color White => new(1, 1, 1);
    public static Color Lerp(Color a, Color b, float t) =>
        new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
    public static Color operator *(Color c, float s) => new(c.R * s, c.G * s, c.B * s);
    public static Color operator +(Color a, Color b) => new(a.R + b.R, a.G + b.G, a.B + b.B);
    public float Max => MathF.Max(R, MathF.Max(G, B));
    public float Lum => .2126f * R + .7152f * G + .0722f * B;
}

sealed class Collector
{
    private readonly BspWorld world;
    private readonly BspWorld level;
    private readonly Dictionary<int, LightState> lights;
    private readonly float levelBrightness;
    private readonly Func<Vector3, Vector3> mapPoint;
    private readonly Func<Vector3, Vector3> mapDir;
    private readonly Color[] zoneAmbient;
    public int Polygons, Mapped, SpecialLights, InitiallyOff, TriggerLights, HighFaces;
    public double SumFinal, SumDirect, SumAmbient, SumCount, MinFinal = double.PositiveInfinity, MaxFinal;
    public double Clipped;
    public readonly HashSet<int> Zones = new();
    public readonly List<string> FaceRows = new();

    public Collector(BspWorld world, BspWorld level, Dictionary<int, LightState> lights, float levelBrightness,
        Func<Vector3, Vector3> mapPoint, Func<Vector3, Vector3> mapDir)
    {
        this.world = world; this.level = level; this.lights = lights; this.levelBrightness = levelBrightness;
        this.mapPoint = mapPoint; this.mapDir = mapDir;
        var levelInfo = lights.Values.FirstOrDefault(l => l.IsLevelInfo) ?? new LightState { LevelBrightness = 1f };
        var levelColor = Util.Palette(levelInfo.AmbientHue, levelInfo.AmbientSaturation, levelInfo.AmbientBrightness);
        zoneAmbient = new Color[level.ZoneActors.Length];
        for (int i = 0; i < zoneAmbient.Length; i++)
        {
            if (level.ZoneActors[i] > 0 && lights.TryGetValue(level.ZoneActors[i], out var z))
                zoneAmbient[i] = Util.Palette(z.AmbientHue, z.AmbientSaturation, z.AmbientBrightness);
            else zoneAmbient[i] = levelColor;
        }
        foreach (var l in lights.Values)
        {
            if (l.ClassName.Equals("TriggerLight", StringComparison.OrdinalIgnoreCase)) TriggerLights++;
        }
    }

    public void Run()
    {
        for (int index = 0; index < world.Nodes.Length; index++)
        {
            var node = world.Nodes[index];
            if (node.VertexCount < 3) continue;
            var surface = world.Surfaces[node.Surface];
            if (!surface.IsVisible || (surface.Flags & 0x400000u) != 0) continue;
            if ((uint)surface.LightMap >= world.LightMaps.Length) continue;
            var map = world.LightMaps[surface.LightMap];
            if (map.Width <= 0 || map.Height <= 0) continue;
            Polygons++;
            Mapped++;
            int zone = node.FrontZone;
            Zones.Add(zone);
            var ambient = (zone >= 0 && zone < zoneAmbient.Length ? zoneAmbient[zone] : default) * .5f;

            var normal = Vector3.Normalize(mapDir(Util.ToUnityAxes(world.Vectors[surface.Normal])));
            var basePoint = mapPoint(Util.ToUnityAxes(world.Points[surface.BasePoint]));
            var u = mapDir(Util.ToUnityAxes(world.Vectors[surface.U]));
            var v = mapDir(Util.ToUnityAxes(world.Vectors[surface.V]));
            var du = Vector3.Cross(v, normal);
            var dv = Vector3.Cross(normal, u);
            float det = Vector3.Dot(u, du);
            if (MathF.Abs(det) > 1e-10f) { du /= det; dv /= det; }
            var origin = basePoint + du * map.PanU + dv * map.PanV;
            du *= map.ScaleU; dv *= map.ScaleV;

            int stride = (map.Width + 7) / 8;
            int count = map.Width * map.Height;
            var samples = new Color[count];
            for (int i = 0; i < count; i++) samples[i] = ambient;
            for (int i = map.FirstLight, offset = map.Offset; i >= 0 && i < world.LightActors.Length && world.LightActors[i] != 0;
                 i++, offset += stride * map.Height)
            {
                int reference = world.LightActors[i];
                if (!lights.TryGetValue(reference, out var light) || light.LightType == 0 || light.Radius == 0) continue;
                if (light.SpecialLit) SpecialLights++;
                if (!light.InitiallyOn) InitiallyOff++;
                if (light.Brightness == 0) continue;
                if (offset < 0 || offset + stride * map.Height > world.LightBits.Length) break;
                float radius = light.Radius * 25f;
                Vector3 pos = light.Position / .0254f;
                int source = light.LightEffect == 13 ? 2 : light.LightSource;
                float incidence = source == 0 ? MathF.Abs(Vector3.Dot(pos - basePoint, normal)) / radius
                    : source == 1 ? MathF.Max(0, -Vector3.Dot(Vector3.Transform(Vector3.UnitZ, light.Rotation), normal)) : 1f;
                float factor = incidence / MathF.Max(1f / 256f, 1f - light.LightRadiusInner / 256f);
                bool spot = light.LightEffect == 8 || light.LightEffect == 12;
                var direction = Vector3.Transform(Vector3.UnitZ, light.Rotation);
                var color = Util.Palette(light.Hue, light.Saturation, 255) * (light.Brightness / 255f * levelBrightness);
                for (int y = 0; y < map.Height; y++)
                {
                    Vector3 delta = origin + y * dv - pos;
                    for (int x = 0; x < map.Width; x++, delta += du)
                    {
                        float dsq = delta.LengthSquared() / (radius * radius);
                        if (dsq >= 1f) continue;
                        float distance = MathF.Sqrt(MathF.Max(dsq, 1f / 4096f));
                        float attenuation = (1f - distance) * (1f - distance) * (1f + 2f * distance);
                        if (source == 0) attenuation /= distance;
                        float amount = MathF.Min(1f, factor * attenuation);
                        if (spot)
                        {
                            float cosine = Vector3.Dot(delta, direction) / MathF.Max(.001f, MathF.Sqrt(delta.LengthSquared()));
                            float cone = Math.Clamp(1f - (1f - cosine) * 255f / MathF.Max(1, (int)light.LightCone), 0f, 1f);
                            amount *= cone * cone;
                        }
                        amount *= Shadow(offset, stride, map.Width, map.Height, x, y);
                        int sample = x + y * map.Width;
                        var contribution = color * (light.DarkLight ? -amount : amount);
                        samples[sample] = AddLight(samples[sample], contribution);
                    }
                }
            }

            double faceFinal = 0, faceCount = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                var c = samples[i];
                // Samples already contain ambient*.5 plus direct. The shader renders 2 * sample.
                float r = Math.Clamp(2f * c.R, 0f, 4f), g = Math.Clamp(2f * c.G, 0f, 4f), b = Math.Clamp(2f * c.B, 0f, 4f);
                float lum = .2126f * r + .7152f * g + .0722f * b;
                SumFinal += lum; SumCount++;
                MinFinal = Math.Min(MinFinal, lum); MaxFinal = Math.Max(MaxFinal, lum);
                if (r > 1f || g > 1f || b > 1f) Clipped++;
                faceFinal += lum; faceCount++;
            }
            double faceAvg = faceCount > 0 ? faceFinal / faceCount : 0;
            if (faceAvg > 1.25) HighFaces++;
            FaceRows.Add($"{surface.LightMap}:{zone}:{faceAvg:F3}");
        }
    }

    private Color AddLight(Color previous, Color contribution)
    {
        var t = previous + contribution;
        return new Color(Math.Clamp(t.R, 0f, 1f), Math.Clamp(t.G, 0f, 1f), Math.Clamp(t.B, 0f, 1f));
    }

    private float Shadow(int offset, int stride, int width, int height, int x, int y)
    {
        int sum = 0;
        for (int dy = -1; dy <= 1; dy++)
        {
            int row = offset + Math.Clamp(y + dy, 0, height - 1) * stride;
            int mask = 0;
            for (int dx = -1; dx <= 1; dx++)
            {
                int column = Math.Clamp(x + dx, 0, width - 1);
                mask += ((world.LightBits[row + (column >> 3)] >> (column & 7)) & 1) * (dx == 0 ? 2 : 1);
            }
            sum += mask * (dy == 0 ? 2 : 1);
        }
        return sum / 8f;
    }

    public string Describe(string mapName, Actor mover, string brushName, int raytraceKey, bool dynamic)
    {
        double mean = SumCount > 0 ? SumFinal / SumCount : 0;
        double clipped = SumCount > 0 ? Clipped / SumCount : 0;
        var inv = CultureInfo.InvariantCulture;
        string zones = string.Join("|", Zones.OrderBy(z => z));
        string amb = string.Join("|", Zones.OrderBy(z => z).Select(z =>
            z >= 0 && z < zoneAmbient.Length
                ? string.Format(inv, "{0:F3}/{1:F3}/{2:F3}", zoneAmbient[z].R * 2, zoneAmbient[z].G * 2, zoneAmbient[z].B * 2)
                : "-"));
        return string.Join(",", new object[]
        {
            mapName, mover.Name, mover.Reference, mover.Class, mover.Tag, mover.State, brushName, raytraceKey, dynamic,
            Polygons, Mapped, mean.ToString("F4", inv), (SumCount > 0 ? 0 : 0), "", MinFinal == double.PositiveInfinity ? 0 : MinFinal,
            MaxFinal, clipped.ToString("F3", inv), lights.Count, SpecialLights, InitiallyOff, TriggerLights, zones, amb,
            HighFaces, string.Join("|", FaceRows)
        });
    }
}

static class Util
{
    public static Vector3 ToUnityAxes(BspVector v) => new(v.Y, v.Z, v.X);
    public static Vector3 ToUnityAxes(Vector3 v) => new(v.Y, v.Z, v.X);
    public static Vector3 ToUnityMetres(Vector3 v) => v * .0254f;

    public static byte NumByte(Actor a, string key, byte fallback) => a.Properties.GetValueOrDefault((key, 0)) switch
    {
        byte b => b, int i => (byte)i, float f => (byte)f, _ => fallback
    };

    public static float NumFloat(Actor a, string key, float fallback) => a.Properties.GetValueOrDefault((key, 0)) switch
    {
        float f => f, byte b => b, int i => i, _ => fallback
    };

    public static bool NumBool(Actor a, string key, bool fallback) =>
        a.Properties.GetValueOrDefault((key, 0)) is bool b ? b : fallback;

    public static Quaternion UnityEuler(Vector3 degrees)
    {
        float x = degrees.X * MathF.PI / 180f, y = degrees.Y * MathF.PI / 180f, z = degrees.Z * MathF.PI / 180f;
        return Quaternion.CreateFromAxisAngle(Vector3.UnitY, y) *
               Quaternion.CreateFromAxisAngle(Vector3.UnitX, x) *
               Quaternion.CreateFromAxisAngle(Vector3.UnitZ, z);
    }

    public static Color Palette(byte hue, byte saturation, byte brightness)
    {
        float sector = hue / 85f;
        var wheel = hue <= 85 ? new Color(1f - sector, sector, 0f) :
                    hue <= 170 ? new Color(0f, 2f - sector, sector - 1f) :
                    new Color(sector - 2f, 0f, (255 - hue) / 84f);
        float value = brightness * (1.4f / 255f);
        float scale = Math.Clamp(.7f * value / (MathF.Sqrt(value) + .01f), 0f, 1f);
        var result = Color.Lerp(wheel, Color.White, saturation / 255f) * scale;
        return result;
    }
}
