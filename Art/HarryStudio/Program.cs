using Hp2.Packages;
using Hp2.Geometry;
foreach (string file in Directory.GetFiles("../../GameData/TexturesHD","HPModels*.utx"))
{
    var pkg=UnrealPackage.Open(Path.GetFullPath(file));
    for (int j=0;j<pkg.Exports.Length;j++)
    {
        string name=pkg.Exports[j].Name;
        if (!name.Contains("skharryTex", StringComparison.OrdinalIgnoreCase)) continue;
        var t=new SurfaceTextures(pkg).ReadCompressed(j+1);
        var pixels=t.CompFormat==7? DxtTextureDecoder.DecodeDxt5(t.Blocks,t.Width,t.Height):
                                   DxtTextureDecoder.DecodeDxt1(t.Blocks,t.Width,t.Height);
        Console.WriteLine($"{name} {t.Width} x {t.Height}");
        using var output=new BinaryWriter(File.Create(Path.GetFileName(name).ToLowerInvariant()+".rgba"));
        output.Write(t.Width);
        output.Write(t.Height);
        output.Write(pixels);
    }
}
