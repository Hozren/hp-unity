using NUnit.Framework;
using Hp2.Geometry;
using Hp2.Packages;

class MapCache
{
    static string Map(string name) => Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory,
        "../../../../../GameData/Maps", name+"_hub.unr"));

    [TestCase("Grandstaircase")]
    [TestCase("Entryhall")]
    public void ReturnTrip(string name)
    {
        var package = UnrealPackage.Open(Map(name));
        var first = BspWorld.LoadScene(package);
        uint flags = first.Surfaces[0].Flags;
        first.Surfaces[0].Flags ^= 1;
        UnrealPackage.Open(Map(name=="Entryhall" ? "Grandstaircase" : "Entryhall"));
        var again = UnrealPackage.Open(Map(name));
        Assert.That(again,Is.SameAs(package));
        var second = BspWorld.LoadScene(again);
        Assert.That(second.Nodes,Is.SameAs(first.Nodes));
        Assert.That(second.Surfaces[0].Flags,Is.EqualTo(flags));
        var e=package.Exports.First(x=>x.SerialSize>0);
        var bytes=package.ReadPayload(e);
        bytes[0]^=1;
        Assert.That(package.ReadPayload(e)[0],Is.Not.EqualTo(bytes[0]));
        Assert.That(second.Visibility.Length,Is.EqualTo(second.ZoneActors.Length));
        TestContext.Out.WriteLine(string.Join(" ",second.Visibility.Select(z=>z.ToString("X"))));
        TestContext.Out.WriteLine($"{name} zones={second.ZoneActors.Length} nodes={second.Nodes.Length}");
    }

    [Test]
    public void PrepareOnWorkerAndEvictLeastRecentlyUsed()
    {
        var a=UnrealPackage.Open(Map("Grandstaircase"));
        var b=UnrealPackage.Open(Map("Entryhall"));
        Task.Run(()=>BspWorld.Prepare(a)).GetAwaiter().GetResult();
        Assert.That(UnrealPackage.Open(a.Path), Is.SameAs(a));
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".unr");
        try
        {
            File.Copy(b.Path,path);
            UnrealPackage.Open(path);
            Assert.That(UnrealPackage.Open(a.Path), Is.SameAs(a));
            Assert.That(UnrealPackage.Open(b.Path), Is.Not.SameAs(b));
            Assert.Throws<EndOfStreamException>(()=>a.ReadPayload(new PackageExport{SerialOffset=int.MaxValue,SerialSize=1}));
        }
        finally { File.Delete(path); }
    }

    [Test]
    public void RefreshOnChange()
    {
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".unr");
        try
        {
            File.Copy(Map("Entryhall"),path);
            var old=UnrealPackage.Open(path);
            File.SetLastWriteTimeUtc(path,File.GetLastWriteTimeUtc(path).AddHours(1));
            Assert.That(UnrealPackage.Open(path),Is.Not.SameAs(old));
        }
        finally { File.Delete(path); }
    }
}
