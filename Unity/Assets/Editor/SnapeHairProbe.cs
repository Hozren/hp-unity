using System;
using System.Globalization;
using System.IO;
using System.Text;
using Hp2.Models;
using Hp2.Packages;
using Hp2.Geometry;
using UnityEditor;
using UnityEngine;

namespace Hp2.Editor
{
    // Diagnostic only: dumps skProfSnapeMesh UVs and bones so the hair
    // reskin can separate the old hair shell from the face/cloth and attach
    // new loc geometry to the real head bone.
    public static class SnapeHairProbe
    {
        public static void Dump()
        {
            string moduleRoot = Path.GetDirectoryName(Path.GetDirectoryName(Application.dataPath));
            string packagePath = Path.Combine(moduleRoot, "GameData/System/HPModels.u");
            string outDir = Path.Combine(moduleRoot, "Verification/SnapeReskin");
            Directory.CreateDirectory(outDir);
            var package = UnrealPackage.Open(packagePath);
            PackageExport export = null;
            foreach (var e in package.Exports)
                if (e.Name.Equals("skProfSnapeMesh", StringComparison.OrdinalIgnoreCase)) { export = e; break; }
            if (export == null) throw new InvalidOperationException("skProfSnapeMesh not found");
            var model = SkeletalModel.Read(package, export);
            var surfaces = new SurfaceTextures(package);
            var ci = CultureInfo.InvariantCulture;
            using (var w = new StreamWriter(Path.Combine(outDir, "snape-uv.tsv"), false, new UTF8Encoding(false)))
            {
                w.WriteLine("mesh\tmat\ttexture\tface\tu0\tv0\tu1\tv1\tu2\tv2\tcx\tcy\tcz\tpa\tpb\tpc");
                for (int fi = 0; fi < model.Faces.Length; fi++)
                {
                    var f = model.Faces[fi];
                    if (f.Material < 0 || f.Material >= model.Materials.Length) continue;
                    var mat = model.Materials[f.Material];
                    int texIndex = mat.TextureSlot >= 0 && mat.TextureSlot < model.Textures.Length ? model.Textures[mat.TextureSlot] : -1;
                    string texName = "";
                    if (texIndex != 0)
                    {
                        try
                        {
                            var image = surfaces.Read(texIndex, (mat.Flags & 2u) != 0);
                            if (image != null) texName = image.Name + "|" + image.Path;
                        }
                        catch (Exception error) { texName = "ERR " + error.Message; }
                    }
                    var wa = model.Wedges[f.A]; var wb = model.Wedges[f.B]; var wc = model.Wedges[f.C];
                    var pa = model.Points[wa.Point]; var pb = model.Points[wb.Point]; var pc = model.Points[wc.Point];
                    var a = MeshVector(pa) * .0254f;
                    var b = MeshVector(pb) * .0254f;
                    var c = MeshVector(pc) * .0254f;
                    var centroid = (a + b + c) / 3f;
                    w.WriteLine(string.Format(ci,
                        "skProfSnapeMesh\t{0}\t{1}\t{2}\t{3:F4}\t{4:F4}\t{5:F4}\t{6:F4}\t{7:F4}\t{8:F4}\t{9:F4}\t{10:F4}\t{11:F4}\t{12}\t{13}\t{14}",
                        f.Material, texName, fi, wa.U, wa.V, wb.U, wb.V, wc.U, wc.V,
                        centroid.x, centroid.y, centroid.z, wa.Point, wb.Point, wc.Point));
                }
            }
            using (var w = new StreamWriter(Path.Combine(outDir, "snape-bones.tsv"), false, new UTF8Encoding(false)))
            {
                w.WriteLine("index\tname\tparent\tx\ty\tz");
                for (int i = 0; i < model.Bones.Length; i++)
                {
                    var bone = model.Bones[i];
                    var p = MeshVector(bone.Position) * .0254f;
                    w.WriteLine(string.Format(ci, "{0}\t{1}\t{2}\t{3:F4}\t{4:F4}\t{5:F4}",
                        i, bone.Name, bone.Parent, p.x, p.y, p.z));
                }
            }
            using (var w = new StreamWriter(Path.Combine(outDir, "snape-mesh-info.txt"), false, new UTF8Encoding(false)))
            {
                w.WriteLine("faces=" + model.Faces.Length + " wedges=" + model.Wedges.Length + " points=" + model.Points.Length + " bones=" + model.Bones.Length);
                for (int i = 0; i < model.Materials.Length; i++)
                {
                    var mat = model.Materials[i];
                    int texIndex = mat.TextureSlot >= 0 && mat.TextureSlot < model.Textures.Length ? model.Textures[mat.TextureSlot] : -1;
                    string texName = "ref=" + texIndex;
                    try
                    {
                        var image = surfaces.Read(texIndex, (mat.Flags & 2u) != 0);
                        if (image != null) texName = image.Name + "|" + image.Path;
                    }
                    catch (Exception error) { texName += " ERR " + error.Message; }
                    int count = 0;
                    foreach (var f in model.Faces) if (f.Material == i) count++;
                    w.WriteLine(string.Format(ci, "material {0}: texture={1} flags={2} faces={3}", i, texName, mat.Flags, count));
                }
                w.WriteLine("boundsMin=" + model.BoundsMin.X + "," + model.BoundsMin.Y + "," + model.BoundsMin.Z);
                w.WriteLine("boundsMax=" + model.BoundsMax.X + "," + model.BoundsMax.Y + "," + model.BoundsMax.Z);
            }
            using (var w = new StreamWriter(Path.Combine(outDir, "snape-hair-points.tsv"), false, new UTF8Encoding(false)))
            {
                w.WriteLine("set\tx\ty\tz\tu\tv");
                for (int fi = 0; fi < model.Faces.Length; fi++)
                {
                    var f = model.Faces[fi];
                    if (f.Material != 0) continue;
                    var wa = model.Wedges[f.A]; var wb = model.Wedges[f.B]; var wc = model.Wedges[f.C];
                    var a = MeshVector(model.Points[wa.Point]) * .0254f;
                    var b = MeshVector(model.Points[wb.Point]) * .0254f;
                    var c = MeshVector(model.Points[wc.Point]) * .0254f;
                    var centroid = (a + b + c) / 3f;
                    if (Math.Abs(centroid.x) > 0.35f || centroid.y < 1.85f) continue;
                    float xa = (1f - wa.U) * 1024f, ya = wa.V * 1024f;
                    float xb = (1f - wb.U) * 1024f, yb = wb.V * 1024f;
                    float xc = (1f - wc.U) * 1024f, yc = wc.V * 1024f;
                    bool cap = xa < 600 && ya < 520 && xb < 600 && yb < 520 && xc < 600 && yc < 520;
                    bool longHair = xa >= 600 && ya < 520 && xb >= 600 && yb < 520 && xc >= 600 && yc < 520;
                    if (!cap && !longHair) continue;
                    string set = cap ? "cap" : "long";
                    w.WriteLine(string.Format(ci, "{0}\t{1:F4}\t{2:F4}\t{3:F4}\t{4:F4}\t{5:F4}", set, a.x, a.y, a.z, wa.U, wa.V));
                    w.WriteLine(string.Format(ci, "{0}\t{1:F4}\t{2:F4}\t{3:F4}\t{4:F4}\t{5:F4}", set, b.x, b.y, b.z, wb.U, wb.V));
                    w.WriteLine(string.Format(ci, "{0}\t{1:F4}\t{2:F4}\t{3:F4}\t{4:F4}\t{5:F4}", set, c.x, c.y, c.z, wc.U, wc.V));
                }
            }
            Debug.Log("SNAPE PROBE " + outDir);
        }

        private static Vector3 MeshVector(MeshPoint p) => new Vector3(-p.Y, p.Z, p.X);
    }
}
