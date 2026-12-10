using System.Numerics;
using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Models;
using Hp2.Packages;

// Placement audit for static prop pawns (HProps: lamps, torches, candles, other HProp decorations).
// Compares the port's placement rule (bottom alignment forced for every Engine.Pawn descendant,
// WorldCharacterModels.Create) against the original rule (bAlignBottom / bAlignBottomAlways only),
// and reports the introduced vertical displacement per actor. Read-only analysis tool.
var gameDir = args[0];
var outDir = args[1];
Directory.CreateDirectory(outDir);
var packages = Directory.EnumerateFiles(Path.Combine(gameDir, "System"), "*.u")
    .ToDictionary(path => Path.GetFileNameWithoutExtension(path), UnrealPackage.Open, StringComparer.OrdinalIgnoreCase);
var classes = new ClassCatalog(packages);
var modelNames = packages.Values.SelectMany(p => p.Exports.Where(e => p.ClassName(e) == "SkeletalMesh").Select(e => (p, e)))
    .ToDictionary(row => row.e.Name, StringComparer.OrdinalIgnoreCase);
var models = modelNames.ToDictionary(pair => pair.Key, pair => SkeletalModel.Read(pair.Value.p, pair.Value.e), StringComparer.OrdinalIgnoreCase);
using var evidence = new Csv(outDir, "prop_mesh_evidence.csv",
    "package,mesh,scale_x,scale_y,scale_z,origin_x,origin_y,origin_z,origin_pitch,origin_yaw,origin_roll,declared_bounds_min_z,point_min_z,point_max_z,faces");
foreach (var (name, model) in models)
{
    if (!MeshOfInterest(name)) continue;
    var (p, e) = modelNames[name];
    evidence.Write(Path.GetFileName(p.Path), name, model.Scale.X, model.Scale.Y, model.Scale.Z,
        model.Origin.X, model.Origin.Y, model.Origin.Z, model.OriginPitch, model.OriginYaw, model.OriginRoll,
        model.BoundsMin.Z, model.Points.Min(v => v.Z), model.Points.Max(v => v.Z), model.Faces.Length);
}
using var placements = new Csv(outDir, "prop_placements.csv",
    "map,actor,export_index,class,class_package,family,mesh,hidden,draw_scale,collision_radius_uu,collision_half_height_uu," +
    "ue_x,ue_y,ue_z,pitch,yaw,roll,prepivot_x,prepivot_y,prepivot_z,saved_prepivot_z_uu,physics,collide_type," +
    "align_bottom,align_bottom_always,b_collide_world,is_pawn," +
    "mesh_origin_z,mesh_bounds_min_z,mesh_scale_z,mesh_sole_below_location_uu," +
    "align_original,align_port,sole_shift_original_uu,sole_shift_port_uu,displacement_uu,displacement_m," +
    "floor_ue_z,floor_texture,sole_above_floor_original_m,sole_above_floor_port_m");
foreach (var path in Directory.EnumerateFiles(Path.Combine(gameDir, "Maps"), "*.unr").Order())
{
    var map = UnrealPackage.Open(path);
    var mapName = Path.GetFileNameWithoutExtension(path);
    var indices = map.Exports.Select((e, i) => (e, i)).ToDictionary(pair => pair.e, pair => pair.i);
    BspWorld world = null;
    foreach (var actor in LevelActors.InLevel(map))
    {
        var cls = classes.Resolve(map, actor.ClassIndex);
        if (cls == null || !classes.IsA(cls, "Pawn")) continue;
        var props = Properties.Read(map, actor);
        var data = new ActorData(props, classes, cls);
        string mesh = data.Get<string>("Mesh");
        var asset = models.GetValueOrDefault(mesh ?? "");
        var pos = data.Get<Vec>("Location");
        var rot = data.Get<Rot>("Rotation");
        float scale = data.Find("DrawScale").Value is float s ? s : 1f;
        var prePivot = data.Get<Vec>("PrePivot");
        float savedPivot = data.Get<float>("SavedPrePivotZ");
        float halfHeight = data.Get<float>("CollisionHeight");
        byte physics = data.Get<byte>("Physics");
        byte collideType = data.Get<byte>("CollideType");
        bool align = data.Get<bool>("bAlignBottom");
        bool always = data.Get<bool>("bAlignBottomAlways");
        bool collideWorld = data.Get<bool>("bCollideWorld");
        bool isPawn = classes.IsA(cls, "Pawn");
        bool ruleOriginal = always || align && collideWorld && physics != 0 && collideType != 3;
        bool rulePort = ruleOriginal || isPawn;
        double soleBelow = asset == null ? 0 : (asset.Origin.Z - asset.BoundsMin.Z) * asset.Scale.Z * scale;
        double shiftOriginal = ruleOriginal ? soleBelow - halfHeight - 2.5 : 0;
        double shiftPort = rulePort ? soleBelow - halfHeight - 2.5 : 0;
        world ??= BspWorld.Load(map);
        var floor = FindFloor(world, pos);
        double soleOriginal = pos.Z - soleBelow + Along(rot, shiftOriginal);
        double solePort = pos.Z - soleBelow + Along(rot, shiftPort);
        placements.Write(mapName, actor.Name, indices[actor], cls.Export.Name, cls.PackageName,
            classes.IsA(cls, "HProp") ? "HProp" : classes.IsA(cls, "Characters") ? "Characters" : "OtherPawn",
            mesh,
            data.Get<bool>("bHidden"), scale, data.Get<float>("CollisionRadius"), halfHeight,
            pos.X, pos.Y, pos.Z, rot.Pitch, rot.Yaw, rot.Roll,
            prePivot.X, prePivot.Y, prePivot.Z, savedPivot, physics, collideType,
            align, always, collideWorld, isPawn,
            asset == null ? null : asset.Origin.Z, asset == null ? null : asset.BoundsMin.Z,
            asset == null ? null : asset.Scale.Z, asset == null ? null : soleBelow,
            ruleOriginal, rulePort, shiftOriginal, shiftPort,
            shiftPort - shiftOriginal, (shiftPort - shiftOriginal) * .0254,
            floor?.height, floor == null ? null : map.ObjectName(floor.Value.texture),
            floor == null ? null : (soleOriginal - floor.Value.height) * .0254,
            floor == null ? null : (solePort - floor.Value.height) * .0254);
    }
}
Console.WriteLine($"Prop placements: {placements.Count}. Mesh evidence: {evidence.Count}");
static double Along(Rot rot, double alongLocalUp)
{
    if (alongLocalUp == 0) return 0;
    return Vector3.Transform(new Vector3(0, (float)alongLocalUp, 0), MeshRotation(rot.Pitch, rot.Yaw, rot.Roll)).Y;
}
static Quaternion MeshRotation(int pitch, int yaw, int roll) =>
    Quaternion.CreateFromYawPitchRoll(yaw * MathF.Tau / 65536, -pitch * MathF.Tau / 65536, -roll * MathF.Tau / 65536);
static bool MeshOfInterest(string s) =>
    s?.IndexOf("lamp", StringComparison.OrdinalIgnoreCase) >= 0 ||
    s?.IndexOf("torch", StringComparison.OrdinalIgnoreCase) >= 0 ||
    s?.IndexOf("candle", StringComparison.OrdinalIgnoreCase) >= 0 ||
    s?.IndexOf("sconce", StringComparison.OrdinalIgnoreCase) >= 0 ||
    s?.IndexOf("lantern", StringComparison.OrdinalIgnoreCase) >= 0;

static (double height, int texture)? FindFloor(BspWorld w, Vec pos)
{
    (double height, int texture)? result = null;
    foreach (var n in w.Nodes)
    {
        if (n.VertexCount < 3 || n.PlaneNormal.Z < .7f || !w.Surfaces[n.Surface].IsSolid) continue;
        var a = w.Points[w.VertexPool[n.FirstVertex]];
        for (int i = 1; i < n.VertexCount - 1; i++)
        {
            var b = w.Points[w.VertexPool[n.FirstVertex + i]];
            var c = w.Points[w.VertexPool[n.FirstVertex + i + 1]];
            var det = (b.Y - c.Y) * (a.X - c.X) + (c.X - b.X) * (a.Y - c.Y);
            if (Math.Abs(det) < .001f) continue;
            double u = ((b.Y - c.Y) * (pos.X - c.X) + (c.X - b.X) * (pos.Y - c.Y)) / det;
            double v = ((c.Y - a.Y) * (pos.X - c.X) + (a.X - c.X) * (pos.Y - c.Y)) / det;
            if (u < -.0001 || v < -.0001 || u + v > 1.0001) continue;
            double z = u * a.Z + v * b.Z + (1 - u - v) * c.Z;
            if (z <= pos.Z + 1 && (result == null || z > result.Value.height)) result = (z, w.Surfaces[n.Surface].Texture);
        }
    }
    return result;
}
