using NUnit.Framework;
using Hp2.Geometry;
using Hp2.Packages;

class CompiledMaps
{
    static string Maps => Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory,"../../../../../GameData/Maps"));
    [Test]
    public void RoundTripCampaign()
    {
        string directory=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
        int count=0;
        foreach(var path in Directory.GetFiles(Maps,"*.unr"))
        {
            var p=UnrealPackage.Open(path);
            if(!p.Exports.Any(e=>p.ClassName(e)=="Level")) continue;
            BspWorld.Compile(directory,p);
            var src=BspWorld.Load(p);
            var copy=BspWorld.TryRead(directory,p);
            Assert.That(copy,Is.Not.Null,path);
            Assert.That(copy.Nodes.SequenceEqual(src.Nodes),Is.True,path);
            Assert.That(copy.Surfaces.SequenceEqual(src.Surfaces),Is.True,path);
            Assert.That(copy.VertexPool.SequenceEqual(src.VertexPool),Is.True,path);
            Assert.That(copy.LightBits.SequenceEqual(src.LightBits),Is.True,path);
            foreach(var point in src.Points.Take(15))
                Assert.That(copy.FindZone(point.X,point.Y,point.Z),Is.EqualTo(src.FindZone(point.X,point.Y,point.Z)));
            string bin=Path.Combine(directory,Path.GetFileName(path)+".bspbin");
            using(var writer=File.OpenWrite(bin)){writer.Seek(-1,SeekOrigin.End);writer.Write(new byte[]{0,1});}
            Assert.That(BspWorld.TryRead(directory,p),Is.Null);
            File.Delete(bin);
            count++;
        }
        TestContext.Out.WriteLine("Maps: "+count);
        Assert.That(count,Is.GreaterThan(20));
        Directory.Delete(directory);
    }
}
