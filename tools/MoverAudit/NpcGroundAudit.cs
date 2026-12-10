using System.Text;
using System.Text.RegularExpressions;
using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Packages;

internal static class NpcGroundAudit
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    private static readonly Regex Motion = new(
        @"^[ \t]*(?:line_\d+[ \t]*=[ \t]*)?(?<name>[^\s/;\[=]+)[ \t]+(?<verb>walkto|runto|leadactor|setonpatrolpointpath|teleport|flyto|followspline|pathwalkto|pathrunto)[ \t]+(?<target>[^\r\n]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline);

    private record struct Defaults(bool Character, bool SeparateMotion, byte Physics, bool Static, bool Collides,
        float Height, float Radius, float StepHeight);
    private record struct Floor(int Node, float Z);

    private sealed record Actor(string Name, string Type, int Export, Dictionary<(string, int), object> Properties,
        Defaults Effective)
    {
        internal object Get(string name) => Properties.GetValueOrDefault((name, 0));
        internal string Alias => Get("cutname") as string;
        internal Vec Location => Get("location") is Vec position ? position : default;
        internal Rot Rotation => Get("rotation") is Rot rotation ? rotation : default;
        internal bool GroundCandidate => Effective.Character && !Effective.SeparateMotion && Effective.Collides && !Effective.Static &&
            Effective.Physics is 1 or 2;
    }

    internal static int Run(string original, string output)
    {
        Directory.CreateDirectory(output);
        string system = Path.Combine(original, "System");
        string scripts = Path.Combine(system, "cutscenes");
        var external = Directory.EnumerateFiles(scripts, "*.int").ToDictionary(Path.GetFileName,
            path => File.ReadAllText(path, Encoding.Latin1), Names);
        var referenced = new HashSet<string>(Names);
        var packages = new Dictionary<string, UnrealPackage>(Names);
        foreach (string name in new[] { "Engine", "HGame", "HProps" })
            packages.Add(name, UnrealPackage.Open(Path.Combine(system, name + ".u")));
        var classes = packages.Values.SelectMany(package => package.Exports.Where(e => e.ClassIndex == 0)
            .Select(e => (package, e))).ToDictionary(pair =>
            (Path.GetFileNameWithoutExtension(pair.package.Path) + "." + pair.e.Name).ToLowerInvariant());
        var (engine, zoneInfo) = classes["engine.zoneinfo"];
        var (_, pawn) = classes["engine.pawn"];
        if (TaggedDefaults.TryVector(engine, zoneInfo, "ZoneGravity", out _, out _, out float gravity) &&
            TaggedDefaults.TryFloat(engine, pawn, "MaxStepHeight", out float step))
            Console.WriteLine($"Engine defaults: gravity {gravity} UU/s², pawn max step {step} UU");
        var defaults = new Dictionary<PackageExport, Defaults>();
        using var actors = new Csv(output, "actors.csv",
            "map,actor,export_index,class,cutname,group,physics,collide_world,static,collision_height_uu,collision_radius_uu,max_step_height_uu,location_x_uu,location_y_uu,location_z_uu,rotation_pitch_uu,rotation_yaw_uu,rotation_roll_uu,unity_x_m,unity_y_m,unity_z_m,ground_candidate,bsp_floor_below_z_uu,bsp_floor_below_node,bsp_floor_above_z_uu,bsp_floor_above_node");
        using var motions = new Csv(output, "motions.csv",
            "map,scene_actor,scene_export_index,scene_group,source,thread,source_line,actor_alias,actor_exports,command,arguments,argument_exports,ground_candidates");
        using var routes = new Csv(output, "ambient_routes.csv",
            "map,generator,generator_export_index,group,variants,first_point,order,point,point_export_index,next_point,x_uu,y_uu,z_uu,bsp_floor_below_z_uu,bsp_floor_below_node");

        foreach (string path in Directory.EnumerateFiles(Path.Combine(original, "Maps"), "*.unr").Order(Names))
        {
            string mapName = Path.GetFileNameWithoutExtension(path);
            var map = UnrealPackage.Open(path);
            var world = BspWorld.Load(map);
            var walkable = WalkablePolygons(world).ToArray();
            var indices = map.Exports.Select((e, i) => (e, i)).ToDictionary(pair => pair.e, pair => pair.i);
            var records = LevelActors.InLevel(map).Select(e =>
            {
                var properties = Properties.Read(map, e);
                var type = ReadDefaults(map, e.ClassIndex);
                var effective = new Defaults(type.Character, type.SeparateMotion,
                    properties.GetValueOrDefault(("physics", 0)) is byte physics ? physics : type.Physics,
                    properties.GetValueOrDefault(("bstatic", 0)) is bool isStatic ? isStatic : type.Static,
                    properties.GetValueOrDefault(("bcollideworld", 0)) is bool collides ? collides : type.Collides,
                    properties.GetValueOrDefault(("collisionheight", 0)) is float height ? height : type.Height,
                    properties.GetValueOrDefault(("collisionradius", 0)) is float radius ? radius : type.Radius,
                    properties.GetValueOrDefault(("maxstepheight", 0)) is float maxStep ? maxStep : type.StepHeight);
                return new Actor(e.Name, map.ClassName(e), indices[e], properties, effective);
            }).ToArray();
            var byName = records.ToLookup(actor => actor.Name, Names);
            var byAlias = records.Where(actor => !string.IsNullOrEmpty(actor.Alias)).ToLookup(actor => actor.Alias, Names);
            var relevant = new HashSet<int>();
            foreach (var scene in records.Where(actor => actor.Type.Equals("CutScene", StringComparison.OrdinalIgnoreCase)))
            {
                string file = scene.Get("filename") as string;
                if (!string.IsNullOrEmpty(file))
                {
                    if (!file.EndsWith(".int", StringComparison.OrdinalIgnoreCase)) file += ".int";
                    if (external.TryGetValue(file, out string script))
                    {
                        referenced.Add(file);
                        WriteExternal(mapName, scene, file, script, byAlias, byName, relevant);
                    }
                }
                else
                    foreach (var thread in scene.Properties.Where(p => p.Key.Item1 == "athreadscripts").OrderBy(p => p.Key.Item2))
                        if (thread.Value is string text)
                            WriteThread(mapName, scene, mapName + ".unr." + scene.Name, thread.Key.Item2, text,
                                byAlias, byName, relevant);
            }
            foreach (var actor in records.Where(actor => actor.Effective.Character || relevant.Contains(actor.Export)))
            {
                var location = actor.Location;
                var rotation = actor.Rotation;
                float referenceZ = actor.GroundCandidate ? location.Z - actor.Effective.Height - 2.5f : location.Z;
                var (below, above) = FindFloors(walkable, location, referenceZ);
                actors.Write(mapName, actor.Name, actor.Export, actor.Type, actor.Alias, actor.Get("group"),
                    actor.Effective.Physics, actor.Effective.Collides, actor.Effective.Static,
                    actor.Effective.Height, actor.Effective.Radius, actor.Effective.StepHeight, location.X, location.Y, location.Z,
                    rotation.Pitch, rotation.Yaw, rotation.Roll,
                    location.Y * .0254, location.Z * .0254, location.X * .0254, actor.GroundCandidate,
                    below?.Z, below?.Node, above?.Z, above?.Node);
            }
            foreach (var generator in records.Where(actor => actor.Type == "CreatureGenerator"))
            {
                string first = generator.Get("firstpatrolpoint_objectname") as string;
                string variants = string.Join(" | ", generator.Properties.Where(p => p.Key.Item1 == "basecreaturetospawn")
                    .OrderBy(p => p.Key.Item2).Select(p => p.Value));
                var visited = new HashSet<string>(Names);
                string point = first;
                int order = 0;
                do
                {
                    if (point != null) visited.Add(point);
                    var item = point == null ? null : byName[point].FirstOrDefault();
                    var next = item?.Get("nextpatrol_objectname") as string;
                    var floor = item == null ? null : FindFloors(walkable, item.Location, item.Location.Z).Below;
                    routes.Write(mapName, generator.Name, generator.Export, generator.Get("group"), variants, first,
                        order++, point, item?.Export, next, item?.Location.X, item?.Location.Y, item?.Location.Z,
                        floor?.Z, floor?.Node);
                    point = next;
                }
                while (!string.IsNullOrEmpty(point) && !Names.Equals(point, "None") && !visited.Contains(point));
            }
        }
        foreach (var (name, script) in external.OrderBy(p => p.Key, Names))
            if (!referenced.Contains(name)) WriteExternal(null, null, name, script, null, null, null);
        Console.WriteLine($"NPC map records {actors.Count}, motion bindings {motions.Count}, ambient route points {routes.Count}");
        return 0;

        Defaults ReadDefaults(UnrealPackage package, int index)
        {
            if (index == 0) return default;
            PackageExport type;
            if (index < 0)
            {
                var import = package.Imports[-index - 1];
                string owner = package.ObjectName(import.OuterIndex);
                if (!classes.TryGetValue((owner + "." + import.Name).ToLowerInvariant(), out var source))
                    return default;
                (package, type) = source;
            }
            else type = package.Exports[index - 1];
            if (defaults.TryGetValue(type, out var value)) return value;
            var parent = ReadDefaults(package, type.SuperIndex);
            byte physics = parent.Physics;
            TaggedDefaults.TryByte(package, type, "Physics", ref physics);
            bool separateMotion = parent.SeparateMotion || type.Name.ToLowerInvariant() is
                "orangesnail" or "duellist" or "ectoplasma" or "sleepinggoyle" or
                "fordflying" or "gryf_sword" or "perch" or "fawkesperch";
            value = new Defaults(parent.Character || Names.Equals(type.Name, "Characters"), separateMotion, physics,
                TaggedDefaults.TryBool(package, type, "bStatic", out bool isStatic) ? isStatic : parent.Static,
                TaggedDefaults.TryBool(package, type, "bCollideWorld", out bool collides) ? collides : parent.Collides,
                TaggedDefaults.TryFloat(package, type, "CollisionHeight", out float height) ? height : parent.Height,
                TaggedDefaults.TryFloat(package, type, "CollisionRadius", out float radius) ? radius : parent.Radius,
                TaggedDefaults.TryFloat(package, type, "MaxStepHeight", out float maxStep) ? maxStep : parent.StepHeight);
            defaults.Add(type, value);
            return value;
        }

        void WriteExternal(string map, Actor scene, string file, string script, ILookup<string, Actor> aliases,
            ILookup<string, Actor> names, HashSet<int> relevant)
        {
            var threads = Regex.Split(script, @"(?im)^\s*\[Thread_(\d+)\]\s*$");
            for (int i = 1; i + 1 < threads.Length; i += 2)
                WriteThread(map, scene, file, int.Parse(threads[i]), threads[i + 1], aliases, names, relevant);
        }

        void WriteThread(string map, Actor scene, string source, int thread, string text, ILookup<string, Actor> aliases,
            ILookup<string, Actor> names, HashSet<int> relevant)
        {
            foreach (Match match in Motion.Matches(text))
            {
                string alias = match.Groups["name"].Value;
                if (Names.Equals(alias, "Harry") || Names.Equals(alias, "BaseCam") || Names.Equals(alias, "Camera"))
                    continue;
                string verb = match.Groups["verb"].Value;
                string args = match.Groups["target"].Value.Trim();
                var subjects = Find(alias).ToArray();
                var destinations = args.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
                    .TakeWhile(word => !word.StartsWith('*') && !word.Contains('='))
                    .SelectMany(Find).DistinctBy(actor => actor.Export).ToArray();
                foreach (var actor in subjects) relevant?.Add(actor.Export);
                foreach (var actor in destinations) relevant?.Add(actor.Export);
                var declaredLine = Regex.Match(match.Value.TrimStart(), @"^line_(\d+)", RegexOptions.IgnoreCase);
                int line = declaredLine.Success ? int.Parse(declaredLine.Groups[1].Value) :
                    text.AsSpan(0, match.Index).Count('\n');
                motions.Write(map, scene?.Name, scene?.Export, scene?.Get("group"), source, thread, line, alias,
                    Exports(subjects), verb, args, Exports(destinations), Exports(subjects.Where(actor => actor.GroundCandidate)));
            }

            IEnumerable<Actor> Find(string alias) => aliases == null ? [] : aliases[alias].Concat(names[alias])
                .DistinctBy(actor => actor.Export);
        }
    }

    private static string Exports(IEnumerable<Actor> actors) => string.Join(" | ", actors.Select(a => $"{a.Name}#{a.Export}"));

    private static IEnumerable<(int Node, BspVector[] Vertices)> WalkablePolygons(BspWorld world)
    {
        for (int i = 0; i < world.Nodes.Length; i++)
        {
            var node = world.Nodes[i];
            var surface = world.Surfaces[node.Surface];
            if (node.VertexCount < 3 || !surface.IsSolid) continue;
            var normal = world.Vectors[surface.Normal];
            var plane = node.PlaneNormal;
            float side = normal.X * plane.X + normal.Y * plane.Y + normal.Z * plane.Z;
            if ((side >= 0 ? normal.Z : -normal.Z) < .7f) continue;
            var vertices = new BspVector[node.VertexCount];
            for (int vertex = 0; vertex < node.VertexCount; vertex++)
                vertices[vertex] = world.Points[world.VertexPool[node.FirstVertex + vertex]];
            yield return (i, vertices);
        }
    }

    private static (Floor? Below, Floor? Above) FindFloors((int Node, BspVector[] Vertices)[] polygons,
        Vec location, float referenceZ)
    {
        Floor? below = null, above = null;
        foreach (var (node, vertices) in polygons)
        {
            var a = vertices[0];
            for (int i = 1; i < vertices.Length - 1; i++)
            {
                var b = vertices[i];
                var c = vertices[i + 1];
                float ux = b.X - a.X, uy = b.Y - a.Y, vx = c.X - a.X, vy = c.Y - a.Y;
                float det = ux * vy - uy * vx;
                if (MathF.Abs(det) < .00001f) continue;
                float x = location.X - a.X, y = location.Y - a.Y;
                float u = (x * vy - y * vx) / det, v = (ux * y - uy * x) / det;
                if (u < -.00001f || v < -.00001f || u + v > 1.00001f) continue;
                float z = a.Z + u * (b.Z - a.Z) + v * (c.Z - a.Z);
                if (z <= referenceZ && (below == null || below.Value.Z < z)) below = new Floor(node, z);
                if (z >= referenceZ && (above == null || above.Value.Z > z)) above = new Floor(node, z);
                break;
            }
        }
        return (below, above);
    }
}
