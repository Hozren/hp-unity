using System;
using System.Globalization;
using System.IO;
using System.Text;
using Hp2.Models;
using Hp2.Packages;
using UnityEditor;
using UnityEngine;

namespace Hp2.Editor
{
    // Diagnostic only: dumps skeletal mesh UVs so texture seams can be matched
    // against the atlas. Not used by the player.
    public static class CharacterUvDump
    {
        public static void Normals()
        {
            string moduleRoot = Path.GetDirectoryName(Path.GetDirectoryName(Application.dataPath));
            var package = UnrealPackage.Open(Path.Combine(moduleRoot, "Builds/Windows/GameData/System/HPModels.u"));
            string[] meshes = { "skhp2_genmale1Mesh", "skhp2_genmale2Mesh", "skhp2_genfemale1Mesh", "skhp2_genfemale2Mesh" };
            foreach (string meshName in meshes)
            {
                PackageExport export = null;
                foreach (var e in package.Exports)
                    if (e.Name.Equals(meshName, StringComparison.OrdinalIgnoreCase)) { export = e; break; }
                if (export == null) continue;
                var model = SkeletalModel.Read(package, export);
                var vertices = new Vector3[model.Wedges.Length];
                for (int i = 0; i < model.Wedges.Length; i++)
                {
                    var p = model.Points[model.Wedges[i].Point];
                    vertices[i] = new Vector3(p.X, p.Y, p.Z);
                }
                var triangles = new int[model.Faces.Length * 3];
                for (int i = 0; i < model.Faces.Length; i++)
                {
                    triangles[i * 3] = model.Faces[i].A;
                    triangles[i * 3 + 1] = model.Faces[i].B;
                    triangles[i * 3 + 2] = model.Faces[i].C;
                }
                var mesh = new Mesh { vertices = vertices };
                mesh.triangles = triangles;
                mesh.RecalculateNormals();
                var normals = mesh.normals;
                var log = new StringBuilder();
                log.AppendLine("NORMALS " + meshName);
                for (int i = 0; i < model.Faces.Length; i++)
                {
                    var f = model.Faces[i];
                    var p = model.Points[model.Wedges[f.A].Point];
                    double u = model.Wedges[f.A].U;
                    // report the faces covering the front torso (center UV u=0.6465 / 0.748)
                    if (f.Material == 0 && p.Z > 32 && p.Z < 50 && u > 0.60 && u < 0.80 && i < 60)
                    {
                        log.AppendLine(string.Format(CultureInfo.InvariantCulture,
                            "f{0} mat{1} A{2}(pt{3}) n=({4:F3},{5:F3},{6:F3}) B{7}(pt{8}) n=({9:F3},{10:F3},{11:F3}) C{12}(pt{13}) n=({14:F3},{15:F3},{16:F3})",
                            i, f.Material, f.A, model.Wedges[f.A].Point, normals[f.A].x, normals[f.A].y, normals[f.A].z,
                            f.B, model.Wedges[f.B].Point, normals[f.B].x, normals[f.B].y, normals[f.B].z,
                            f.C, model.Wedges[f.C].Point, normals[f.C].x, normals[f.C].y, normals[f.C].z));
                    }
                }
                Debug.Log(log.ToString());
            }
        }

        public static void Dump()
        {
            string moduleRoot = Path.GetDirectoryName(Path.GetDirectoryName(Application.dataPath));
            string packagePath = Path.Combine(moduleRoot, "Builds/Windows/GameData/System/HPModels.u");
            string outPath = Path.Combine(moduleRoot, "Verification/SeamFix/uv-dump.tsv");
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
            var package = UnrealPackage.Open(packagePath);
            string[] meshes = { "skhp2_genmale1Mesh", "skhp2_genfemale1Mesh", "skhp2_genmale2Mesh", "skhp2_genfemale2Mesh", "skharryMesh", "skronMesh", "skhermioneMesh" };
            using (var w = new StreamWriter(outPath, false, new UTF8Encoding(false)))
            {
                w.WriteLine("mesh\tmat\ttexture\tface\tcx\tcy\tcz\tnx\tny\tnz\tu0\tv0\tu1\tv1\tu2\tv2\ta\tb\tc\tpa\tpb\tpc\tpax\tpay\tpaz\tpbx\tpby\tpbz\tpcx\tpcy\tpcz");
                foreach (string meshName in meshes)
                {
                    PackageExport export = null;
                    foreach (var e in package.Exports)
                        if (e.Name.Equals(meshName, StringComparison.OrdinalIgnoreCase)) { export = e; break; }
                    if (export == null || package.ClassName(export) != "SkeletalMesh") { w.WriteLine(meshName + "\tMISSING"); continue; }
                    var model = SkeletalModel.Read(package, export);
                    for (int fi = 0; fi < model.Faces.Length; fi++)
                    {
                        var f = model.Faces[fi];
                        if (f.Material < 0 || f.Material >= model.Materials.Length) continue;
                        var mat = model.Materials[f.Material];
                        int texIndex = mat.TextureSlot >= 0 && mat.TextureSlot < model.Textures.Length ? model.Textures[mat.TextureSlot] : -1;
                        string texName = texIndex >= 0 && texIndex < package.Exports.Length ? package.Exports[texIndex].Name : "";
                        var wa = model.Wedges[f.A]; var wb = model.Wedges[f.B]; var wc = model.Wedges[f.C];
                        var pa = model.Points[wa.Point]; var pb = model.Points[wb.Point]; var pc = model.Points[wc.Point];
                        double cx = (pa.X + pb.X + pc.X) / 3.0, cy = (pa.Y + pb.Y + pc.Y) / 3.0, cz = (pa.Z + pb.Z + pc.Z) / 3.0;
                        double ax = pb.X - pa.X, ay = pb.Y - pa.Y, az = pb.Z - pa.Z;
                        double bx = pc.X - pa.X, by = pc.Y - pa.Y, bz = pc.Z - pa.Z;
                        double nx = ay * bz - az * by, ny = az * bx - ax * bz, nz = ax * by - ay * bx;
                        double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                        if (len > 1e-9) { nx /= len; ny /= len; nz /= len; }
                        var ci = CultureInfo.InvariantCulture;
                        w.WriteLine(string.Format(ci, "{0}\t{1}\t{2}\t{3}\t{4:F3}\t{5:F3}\t{6:F3}\t{7:F3}\t{8:F3}\t{9:F3}\t{10:F4}\t{11:F4}\t{12:F4}\t{13:F4}\t{14:F4}\t{15:F4}\t{16}\t{17}\t{18}\t{19}\t{20}\t{21}\t{22:F3}\t{23:F3}\t{24:F3}\t{25:F3}\t{26:F3}\t{27:F3}\t{28:F3}\t{29:F3}\t{30:F3}",
                            meshName, f.Material, texName, fi, cx, cy, cz, nx, ny, nz, wa.U, wa.V, wb.U, wb.V, wc.U, wc.V, f.A, f.B, f.C, wa.Point, wb.Point, wc.Point, pa.X, pa.Y, pa.Z, pb.X, pb.Y, pb.Z, pc.X, pc.Y, pc.Z));
                    }
                }
            }
            Debug.Log("UVDUMP " + outPath);
        }
    }
}
