using System;
using System.IO;
using NUnit.Framework;
using Hp2.Models;

public class StudioTest
{
    [Test]
    public void RestRigMatchesByNameAndRejectsUnknownBones()
    {
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream);
        w.Write(0x31315048);
        w.Write(2);
        w.Write("head");
        w.Write("neck");
        stream.Position=0;
        using var r=new BinaryReader(stream);
        Assert.That(StudioBuffer.ReadRig(r,new[]{"Neck","Head"}),Is.EqualTo(new[]{1,0}));
        stream.Position=0;
        Assert.Throws<InvalidDataException>(()=>StudioBuffer.ReadRig(r,new[]{"neck"}));
    }

    [Test]
    public void ExportedWeightsAndTriangles()
    {
        string folder=TestContext.CurrentContext.TestDirectory;
        var file=Path.Combine(folder,"../../../../../Unity/Assets/Scripts/Player/Resources/HarryStudio.bytes");
        using var r=new BinaryReader(File.OpenRead(file));
        Assert.That(r.ReadUInt32(),Is.EqualTo(0x31315048));
        var names=new string[r.ReadInt32()];
        for(int i=0;i<names.Length;i++) names[i]=r.ReadString();
        r.BaseStream.Position=0;
        var map=StudioBuffer.ReadRig(r,names);
        Assert.That(map.Length,Is.EqualTo(143));
        int count=r.ReadInt32();
        Assert.That(count,Is.EqualTo(43024));
        float maxZ=0;
        for(int i=0;i<count;i++)
        {
            for(int j=0;j<8;j++)
            {
                float v=r.ReadSingle();
                if(!float.IsFinite(v)) Assert.Fail("Invalid vertex "+i);
                if(j==1) maxZ=Math.Max(maxZ,v);
            }
            for(int j=0;j<4;j++) if(r.ReadByte()>=map.Length) Assert.Fail("Bad bone "+i);
            float sum=0;
            for(int j=0;j<4;j++) sum+=r.ReadSingle();
            if(Math.Abs(sum-1)>.0001f) Assert.Fail("Bad weight "+i);
            var shade=r.ReadSingle();
            if(!(shade>.25f && shade<1.6f)) Assert.Fail("Invalid fabric shading "+i);
        }
        Assert.That(maxZ,Is.InRange(2.07f,2.11f),"Hair is the highest point when the hood is lowered");
        int parts=r.ReadInt32();
        Assert.That(parts,Is.EqualTo(14));
        int scalpLayers=0;
        for(int p=0;p<parts;p++)
        {
            string part=r.ReadString();
            Assert.That(part,Is.Not.EqualTo("locks"));
            if(part=="skins.skharrytex0.png")scalpLayers++;
            r.ReadBytes(12);
            int n=r.ReadInt32();
            Assert.That(n%3,Is.Zero);
            for(int i=0;i<n;i++) if(r.ReadUInt32()>=count) Assert.Fail("Bad triangle "+p);
        }
        Assert.That(scalpLayers,Is.EqualTo(2));
    }
}
