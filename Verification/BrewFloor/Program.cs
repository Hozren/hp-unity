using Hp2.Geometry;
using Hp2.Packages;

var map = UnrealPackage.Open(args[0]);
var bsp = BspWorld.Load(map);
var game = UnrealPackage.Open(Path.Combine(Path.GetDirectoryName(map.Path)!, "../System/hgame.u"));
foreach (string type in new[] { "harry", "CauldronMixing", "HCauldron", "HProp", "HPawn" })
{
    var export = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name.Equals(type, StringComparison.OrdinalIgnoreCase))!;
    foreach (string property in new[] { "CollisionRadius", "CollisionHeight" })
        if (TaggedDefaults.TryFloat(game, export, property, out var value)) Console.WriteLine($"{type}.{property}={value}");
    foreach (string property in new[] { "bAlignBottom", "bAlignBottomAlways", "bCollideWorld", "bStatic" })
        if (TaggedDefaults.TryBool(game, export, property, out var value)) Console.WriteLine($"{type}.{property}={value}");
    byte physics = 0;
    if (TaggedDefaults.TryByte(game, export, "Physics", ref physics)) Console.WriteLine($"{type}.Physics={physics}");
}
double ox = double.Parse(args[1]), oz = double.Parse(args[2]);
foreach (double dz in new[] { -.5, 0, .5 })
foreach (double dx in new[] { -1.2, -.6, 0, .6, 1.2 })
{
    double x = (ox + dx) / .0254, z = (oz + dz) / .0254;
    Console.Write($"{ox + dx:F2},{oz + dz:F2}: ");
    for (int i = 0; i < bsp.Nodes.Length; i++)
    {
        var node = bsp.Nodes[i];
        if (node.VertexCount < 3) continue;
        var surface = bsp.Surfaces[node.Surface];
        var n = bsp.Vectors[surface.Normal];
        if (Math.Abs(n.Z) < .5) continue;
        var polygon = Enumerable.Range(node.FirstVertex, node.VertexCount)
            .Select(j => bsp.Points[bsp.VertexPool[j]]).ToArray();
        bool inside = false;
        for (int v = 0, u = polygon.Length - 1; v < polygon.Length; u = v++)
        {
            var a = polygon[v];
            var b = polygon[u];
            if ((a.X > z) != (b.X > z) && x < (b.Y - a.Y) * (z - a.X) / (b.X - a.X) + a.Y) inside = !inside;
        }
        if (!inside) continue;
        var point = polygon[0];
        double y = .0254 * (point.Z - (n.X * (z - point.X) + n.Y * (x - point.Y)) / n.Z);
        Console.Write($" [{y:F3} nY={n.Z:F1} solid={surface.IsSolid} #{i}]");
    }
    Console.WriteLine();
}
