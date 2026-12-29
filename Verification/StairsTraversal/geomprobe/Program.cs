using System.Numerics;
using Hp2.Geometry;
using Hp2.Packages;

const float Unit = .0254f;
BspVector Ax(BspVector v) => new BspVector { X = v.Y, Y = v.Z, Z = v.X };
var map = UnrealPackage.Open(args[0]);
var world = BspWorld.Load(map);
float xmin = float.Parse(args[1]), xmax = float.Parse(args[2]);
float zmin = float.Parse(args[3]), zmax = float.Parse(args[4]);
float ymin = float.Parse(args[5]), ymax = float.Parse(args[6]);
var rows = new List<(float y, float area, float cx, float cz, float minx, float maxx, float minz, float maxz, string tex, int surf)>();
for (int n = 0; n < world.Nodes.Length; n++)
{
    var node = world.Nodes[n];
    if (node.VertexCount < 3) continue;
    var surf = world.Surfaces[node.Surface];
    if (!surf.IsSolid) continue;
    var nrm = Ax(world.Vectors[surf.Normal]);
    var nv = Vector3.Normalize(new Vector3(nrm.X, nrm.Y, nrm.Z));
    var pn = Ax(node.PlaneNormal);
    if (nv.Y * pn.Y + nv.X * pn.X + nv.Z * pn.Z < 0) nv = -nv;
    if (nv.Y < .85f) continue;
    var pts = new List<Vector3>();
    float cx = 0, cy = 0, cz = 0, minx = float.MaxValue, maxx = float.MinValue, minz = float.MaxValue, maxz = float.MinValue;
    for (int i = 0; i < node.VertexCount; i++)
    {
        var p = Ax(world.Points[world.VertexPool[node.FirstVertex + i]]);
        var v = new Vector3(p.X, p.Y, p.Z) * Unit;
        pts.Add(v);
        cx += v.X; cy += v.Y; cz += v.Z;
        minx = MathF.Min(minx, v.X); maxx = MathF.Max(maxx, v.X);
        minz = MathF.Min(minz, v.Z); maxz = MathF.Max(maxz, v.Z);
    }
    cx /= pts.Count; cy /= pts.Count; cz /= pts.Count;
    if (cx < xmin || cx > xmax || cz < zmin || cz > zmax || cy < ymin || cy > ymax) continue;
    float area = 0;
    for (int i = 1; i < pts.Count - 1; i++)
    {
        var a = pts[i] - pts[0]; var b = pts[i + 1] - pts[0];
        area += Vector3.Cross(a, b).Length() * .5f;
    }
    string tex = (uint)surf.Texture < map.Names.Length ? map.Names[surf.Texture] : "?";
    rows.Add((cy, area, cx, cz, minx, maxx, minz, maxz, tex, node.Surface));
}
Console.WriteLine($"FLOORPOLYS {rows.Count} in x[{xmin},{xmax}] z[{zmin},{zmax}] y[{ymin},{ymax}]");
foreach (var g in rows.GroupBy(r => MathF.Round(r.y, 2)).OrderBy(g => g.Key))
    Console.WriteLine($"Y={g.Key:F2} n={g.Count()} area={g.Sum(r => r.area):F1} tex={string.Join("|", g.GroupBy(r => r.tex).OrderByDescending(x => x.Count()).Take(4).Select(x => x.Key + ":" + x.Count()))} x=[{g.Min(r => r.minx):F1},{g.Max(r => r.maxx):F1}] z=[{g.Min(r => r.minz):F1},{g.Max(r => r.maxz):F1}]");
Console.WriteLine("--- tread-sized polygons (area <= 3 m2) ---");
foreach (var r in rows.Where(r => r.area <= 3 && r.area > .05f).OrderBy(r => r.cz).ThenBy(r => r.cx))
    Console.WriteLine($"node={r.surf} y={r.y:F3} area={r.area:F2} c=({r.cx:F2},{r.cz:F2}) x=[{r.minx:F2},{r.maxx:F2}] z=[{r.minz:F2},{r.maxz:F2}] tex={r.tex}");

