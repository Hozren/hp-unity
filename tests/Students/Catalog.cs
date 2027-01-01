using Hp2.Packages;
using Hp2.Models;
using NUnit.Framework;
using System.Text.RegularExpressions;

class Catalog
{
    [Test]
    public void PleatedTrainFollowsWithoutOvershooting()
    {
        Assert.That(SchoolRig.PleatedReach(0),Is.Zero);
        Assert.That(SchoolRig.PleatedReach(.25f),Is.InRange(.175f,.19f));
        Assert.That(SchoolRig.PleatedReach(.55f),Is.InRange(.31f,.33f));
        Assert.That(SchoolRig.PleatedReach(1),Is.InRange(.56f,.60f));
        for(int i=1;i<=100;i++)
            Assert.That(SchoolRig.PleatedReach(i/100f),Is.GreaterThan(SchoolRig.PleatedReach((i-1)/100f)));
    }

    [Test]
    public void RearPanelClearsTheRaisedHeel()
    {
        foreach(bool hero in new[]{false,true})
        {
            Assert.That(SchoolRig.HemReach(0,.12f,hero),Is.Zero);
            float step=SchoolRig.HemReach(-.36f,.15f,hero);
            float run=SchoolRig.HemReach(-.52f,.52f,hero);
            Assert.That(step,Is.InRange(.20f,.40f));
            Assert.That(run,Is.InRange(.65f,.85f));
            Assert.That(SchoolRig.HemReach(-1,1,hero),Is.EqualTo(1));
            Assert.That(SchoolRig.HemReach(.52f,.52f,hero),Is.Zero);
        }
    }

    [Test]
    public void HemNeverPullsCuffsOrLapels()
    {
        Assert.That(SchoolRig.IsTrain(.16f,.28f,-.29f,"bip01 R Calf"));
        Assert.That(SchoolRig.IsTrain(-.16f,.72f,-.20f,"bip01 Pelvis"));
        foreach(string bone in new[]{"bip01 R Forearm","bip01 L Hand","bip01 R Finger0"})
            Assert.That(SchoolRig.IsTrain(.31f,.92f,-.12f,bone),Is.False);
        Assert.That(SchoolRig.IsTrain(.43f,.91f,-.12f,"bip01 Pelvis"),Is.False);
        Assert.That(SchoolRig.IsTrain(.08f,.45f,.18f,"bip01 L Thigh"),Is.False);
    }

    static string Root=Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory,"../../../../../"));
    [TestCase("School",37,18)]
    [TestCase("Faculty",11,0)]
    public void Buffers(string folder,int expectedCount,int expectedUniforms)
    {
        var models=UnrealPackage.Open(Path.Combine(Root,"GameData/System/HPModels.u"));
        var files=Directory.GetFiles(Path.Combine(Root,"Unity/Assets/Scripts/Player/Resources",folder),"sk*.bytes");
        Assert.That(files.Length,Is.EqualTo(expectedCount));
        int uniforms=0;
        foreach(var file in files)
        {
            var name=Path.GetFileNameWithoutExtension(file);
            var source=SkeletalModel.Read(models,models.Exports.Single(e=>e.Name==name));
            using var r=new BinaryReader(File.OpenRead(file));
            var bones=SchoolRig.Map(r,source.Bones.Select(b=>b.Name).ToArray(),out int house);
            int n=r.ReadInt32();
            Assert.That(n,Is.InRange(1,65535));
            for(int i=0;i<n;i++)
            {
                for(int j=0;j<8;j++)if(!float.IsFinite(r.ReadSingle()))Assert.Fail(name);
                for(int j=0;j<4;j++)if(r.ReadUInt16()>=bones.Length)Assert.Fail(name);
                float w=0;
                for(int j=0;j<4;j++)w+=r.ReadSingle();
                float shade=r.ReadSingle();
                if(!(Math.Abs(w-1)<.0001f) || !(shade>.2f && shade<1.7f))Assert.Fail(name);
            }
            var slots=new HashSet<string>();
            int parts=r.ReadInt32();
            for(int i=0;i<parts;i++)
            {
                Assert.That(slots.Add(r.ReadString()));
                int count=r.ReadInt32();
                Assert.That(count>0 && count%3==0);
                for(int j=0;j<count;j++)if(r.ReadUInt16()>=n)Assert.Fail(name);
            }
            if(folder=="Faculty"){
                Assert.That(house,Is.EqualTo(-1));
                Assert.That(slots.Contains("rubber") && slots.Contains("welt"),name);
                Assert.That(slots.Contains("brass"),Is.EqualTo(name is "skProfMcGonagallMesh" or "skProfSproutMesh" or "skmadamepomfreyMesh"),name);
                var coat=slots.Where(s=>s.StartsWith("coat")).ToList();
                Assert.That(coat.Count,Is.Positive);
                foreach(string panel in coat)Assert.That(slots.Contains("lining"+panel.Substring(4)),name);
            }
            if(house>=0){
                uniforms++;
                bool skirt=name is "skhermioneMesh" or "skGinnyMesh" or "skhp2_genfemale1Mesh" or "skhp2_genfemale2Mesh";
                Assert.That(slots.Contains("twill"),Is.EqualTo(!skirt),name);
                foreach(string key in new[]{"skirt","hem","rib","tights","oxford"})
                    Assert.That(slots.Contains(key),Is.EqualTo(skirt),name);
                foreach(string key in new[]{"crest","wool","trim","knit",skirt?"oxford":"leather"})
                    Assert.That(slots.Contains(key),name);
            }
            Assert.That(r.BaseStream.Position,Is.EqualTo(r.BaseStream.Length));
        }
        Assert.That(uniforms,Is.EqualTo(expectedUniforms));
        for(int i=0;i<8;i++)Assert.That(SchoolRig.House($"skhp2_genmale1_{i}Tex1",-1),Is.EqualTo(i/2));
        Assert.That(SchoolRig.House("skronTex1",2),Is.EqualTo(2));
    }

    [Test]
    public void Roster()
    {
        var game=UnrealPackage.Open(Path.Combine(Root,"GameData/System/hgame.u"));
        var models=UnrealPackage.Open(Path.Combine(Root,"GameData/System/HPModels.u"));
        var catalog=new ClassModelCatalog(game,models);
        int classes=0;
        foreach(var e in game.Exports.Where(e=>game.ClassName(e)=="Class"))
        {
            bool generic=Regex.IsMatch(e.Name,@"^G(Fem|Male|OldMale)(Gry|Rav|Huf|Sly)\d$");
            if(generic)classes++;
            if(!catalog.TryFind(e.Name,out var mesh)){
                Assert.That(generic,Is.False,e.Name);
                continue;
            }
            var tex=new List<string>();
            for(int i=0;i<4;i++)
                if(TaggedDefaults.TryObject(game,e,"MultiSkins",out int id,i))tex.Add(game.ObjectName(id));
            TestContext.Out.WriteLine($"MODEL {e.Name} {mesh.Name} {string.Join(' ',tex)}");
        }
        Assert.That(classes,Is.EqualTo(28));
    }
}
