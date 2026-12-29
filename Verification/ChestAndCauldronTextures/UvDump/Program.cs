using System.Globalization;
using Hp2.Models;
using Hp2.Packages;

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: UvDump <HPModels.u> <output.csv> [mesh-name ...]");
    return 2;
}

var package = UnrealPackage.Open(args[0]);
var output = args[1];
var requested = args.Skip(2).ToArray();
if (requested.Length == 0)
    requested = new[] { "skwoodchestMesh", "skbronzechestMesh", "skgoldchestMesh", "skironchestMesh" };

var rows = new List<string>();
rows.Add("mesh,texture,face,material,a_u,a_v,b_u,b_v,c_u,c_v,min_u,max_u,min_v,max_v,u_span,v_span,ax,ay,az,bx,by,bz,cx,cy,cz,nx,ny,nz,area,centroid_x,centroid_y,centroid_z");
foreach (var meshName in requested)
{
    PackageExport export = null;
    for (int i = 0; i < package.Exports.Length; i++)
        if (string.Equals(package.Exports[i].Name, meshName, StringComparison.OrdinalIgnoreCase)) { export = package.Exports[i]; break; }
    if (export == null) { Console.Error.WriteLine("missing " + meshName); continue; }
    var model = SkeletalModel.Read(package, export);
    Console.WriteLine($"{meshName}: faces={model.Faces.Length} wedges={model.Wedges.Length} materials={model.Materials.Length} textures={string.Join(",", model.Textures)}");
    for (int i = 0; i < model.Materials.Length; i++)
    {
        var m = model.Materials[i];
        int tex = m.TextureSlot >= 0 && m.TextureSlot < model.Textures.Length ? model.Textures[m.TextureSlot] : 0;
        string texName = tex > 0 ? package.Exports[tex - 1].Name : "";
        Console.WriteLine($"  material {i}: textureSlot={m.TextureSlot} texture={texName} flags=0x{m.Flags:X8}");
    }
    var faces = model.Faces;
    var wedges = model.Wedges;
    for (int i = 0; i < faces.Length; i++)
    {
        var f = faces[i];
        var wa = wedges[f.A]; var wb = wedges[f.B]; var wc = wedges[f.C];
        var material = model.Materials[f.Material];
        int tex = material.TextureSlot >= 0 && material.TextureSlot < model.Textures.Length ? model.Textures[material.TextureSlot] : 0;
        string texName = tex > 0 ? package.Exports[tex - 1].Name : "";
        float minU = Math.Min(wa.U, Math.Min(wb.U, wc.U));
        float maxU = Math.Max(wa.U, Math.Max(wb.U, wc.U));
        float minV = Math.Min(wa.V, Math.Min(wb.V, wc.V));
        float maxV = Math.Max(wa.V, Math.Max(wb.V, wc.V));
        var pa = model.Points[wa.Point]; var pb = model.Points[wb.Point]; var pc = model.Points[wc.Point];
        float e1x = pb.X - pa.X, e1y = pb.Y - pa.Y, e1z = pb.Z - pa.Z;
        float e2x = pc.X - pa.X, e2y = pc.Y - pa.Y, e2z = pc.Z - pa.Z;
        float nx = e1y * e2z - e1z * e2y, ny = e1z * e2x - e1x * e2z, nz = e1x * e2y - e1y * e2x;
        float len = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
        float area = len / 2f;
        if (len > 1e-9f) { nx /= len; ny /= len; nz /= len; }
        rows.Add(string.Join(",", new[] {
            meshName, texName, i.ToString(), f.Material.ToString(),
            F(wa.U), F(wa.V), F(wb.U), F(wb.V), F(wc.U), F(wc.V),
            F(minU), F(maxU), F(minV), F(maxV), F(maxU-minU), F(maxV-minV),
            F(pa.X), F(pa.Y), F(pa.Z), F(pb.X), F(pb.Y), F(pb.Z), F(pc.X), F(pc.Y), F(pc.Z),
            F(nx), F(ny), F(nz), F(area),
            F((pa.X + pb.X + pc.X) / 3f), F((pa.Y + pb.Y + pc.Y) / 3f), F((pa.Z + pb.Z + pc.Z) / 3f)
        }));
    }
}
File.WriteAllLines(output, rows);
Console.WriteLine("wrote " + output + " rows=" + (rows.Count - 1));
return 0;

static string F(float value) => value.ToString("0.######", CultureInfo.InvariantCulture);
