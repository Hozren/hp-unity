using Hp2.Geometry;
using Hp2.Packages;
using NUnit.Framework;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

class WaterInventory
{
    [Test]
    public void CampaignSurfacesAndEffects()
    {
        var root = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory,"../../../../../"));
        var paths = Directory.GetFiles(Path.Combine(root,"GameData/Maps"),"*.unr");
        var materials = new Regex(@"^(liquid\d+|neutral[12]|.*water.*|Fountain_SL|chamberpuddle)$",RegexOptions.IgnoreCase);
        var effects = new Regex("^(waterpuddle|WaterDripCOS|RainBasic|WaterZone)$",RegexOptions.IgnoreCase);
        var found = new List<string>();
        var actors = File.ReadLines(Path.Combine(root,"ObjectInventory/placed_actors.csv")).Skip(1)
            .Select(row=>row.Split(',')).ToLookup(row=>row[0]);
        foreach (var file in new[]{"MoverInventory/panels.csv","ObjectInventory/placed_actors.csv",
            "tests/Performance/WaterInventory.cs","Unity/Assets/Scripts/Geometry/BspWorld.cs",
            "Unity/Assets/Scripts/Packages/UnrealPackage.cs"})
            TestContext.Out.WriteLine($"{file} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(root,file))))}");
        var panels = File.ReadLines(Path.Combine(root,"MoverInventory/panels.csv")).Skip(1)
            .Select(row=>row.Split(',')).ToLookup(row=>row[0]);
        foreach (var path in paths.Order())
        {
            string map = Path.GetFileNameWithoutExtension(path);
            var p = UnrealPackage.Open(path);
            TestContext.Out.WriteLine($"{map} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))}");
            foreach (var group in p.Exports.Select(p.ClassName).Where(x=>effects.IsMatch(x)).GroupBy(x=>x))
            {
                found.Add($"{map} {group.Key} {group.Count()}");
                var placed = actors[map].Where(a=>a[3]==group.Key).ToArray();
                Assert.That(placed.Length,Is.EqualTo(group.Count()),map);
                foreach(var a in placed)
                    TestContext.Out.WriteLine($"  {a[2]} {a[28]}");
            }
            foreach (var i in p.Imports.Where(i=>i.ClassName=="WetTexture" || i.ClassName=="WaveTexture"))
                TestContext.Out.WriteLine($"  import {i.Name}");
            if (!p.Exports.Any(e=>p.ClassName(e)=="Level")) continue;
            var w = BspWorld.Load(p);
            foreach (var row in panels[map])
            {
                var model = p.Exports.Single(e=>e.Name==row[6] && p.ClassName(e)=="Model");
                var brush = BspWorld.LoadModel(p,model);
                foreach (var name in brush.Surfaces.Where(s=>s.IsVisible).Select(s=>p.ObjectName(s.Texture)).Distinct())
                    if (materials.IsMatch(name ?? ""))
                    {
                        var actor = actors[map].Single(a=>a[2]==row[1]);
                        found.Add($"{map} {row[1]} {name}");
                        TestContext.Out.WriteLine($"  mover {row[1]} {row[4]} {name} {actor[28]}");
                    }
            }
            var faces = w.Nodes.Where(n=>n.VertexCount>=3 && w.Surfaces[n.Surface].IsVisible)
                .GroupBy(n=>p.ObjectName(w.Surfaces[n.Surface].Texture));
            foreach (var group in faces.Where(g=>materials.IsMatch(g.Key ?? "")))
            {
                var surfaces = group.GroupBy(n=>n.Surface).ToArray();
                found.Add($"{map} {group.Key} {surfaces.Length}");
                foreach (var face in surfaces)
                {
                    var points = face.SelectMany(n=>Enumerable.Range(n.FirstVertex,n.VertexCount))
                        .Select(i=>w.Points[w.VertexPool[i]]).ToArray();
                    string Range(Func<BspVector,float> axis) => $"{points.Min(axis):F0}..{points.Max(axis):F0}";
                    TestContext.Out.WriteLine($"  {group.Key} #{face.Key} {Range(v=>v.X)} {Range(v=>v.Y)} {Range(v=>v.Z)}");
                }
            }
        }
        TestContext.Out.WriteLine(string.Join("\n",found));
        Assert.That(paths,Has.Length.EqualTo(42));
        Assert.That(found,Is.EquivalentTo(new[]{
            "Adv12Chamber WaterDripCOS 2","Adv1Willow RainBasic 13","Adv1Willow liquid7 6","Adv1Willow liquid11 18",
            "Adv3DungeonQuest Neutral1 4","Adv3DungeonQuest Neutral2 7","Adv3DungeonQuest liquid3 7",
            "Adv3DungeonQuest liquid6 13","Adv3DungeonQuest Mover57 liquid6","Adv3DungeonQuest Mover79 liquid6",
            "Adv6Goyle liquid10 1","Adv6Goyle liquid7 1","Adv6Goyle liquid3 1",
            "Adv7SlythComRoom liquid6 11","Adv7SlythComRoom Mover39 Fountain_SL","Adv7SlythComRoom Mover40 Fountain_SL",
            "Adv8Forest FF_Waterfall 6","BeanRewardRoom liquid4 2","Grandstaircase_hub waterpuddle 9",
            "Grandstaircase_hub ElevatorMover13 liquid3","Grandstaircase_hub ElevatorMover14 liquid3"
        }));
    }
}
