using Hp2.Cutscenes;
using Hp2.Packages;
using NUnit.Framework;

public class ResetLevelTests
{
    [Test]
    public void OriginalWatch()
    {
        var game = UnrealPackage.Open(Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../../../GameData/System/hgame.u"));
        var hchar = game.Exports.Single(e => e.Name == "HChar" && e.ClassIndex == 0);
        Assert.That(TaggedDefaults.TryFloat(game, hchar, "fWatchForHarryDist", out var range));
        Assert.That(range, Is.EqualTo(512));
        Assert.That(TaggedDefaults.TryFloat(game, hchar, "fNotifyOthersHearDistance", out var hearing));
        Assert.That(hearing, Is.EqualTo(600));
        var sight = game.ReadPayload(game.Exports.Single(e => e.Name == "CanSeeHarry" &&
            game.ObjectName(e.OuterIndex) == "HChar"));
        Assert.That(sight.AsSpan().IndexOf(new byte[] { 0x1e, 0x33, 0x33, 0x33, 0xbf }), Is.Positive,
            "CanSeeHarry should compare the horizontal dot product against -0.7");
        Assert.That(TaggedDefaults.TryName(game,hchar,"EventName",out var tag) && tag=="CallSnape");
    }

    [TestCase(false, 512, -.7f, true)]
    [TestCase(false, 513, 1, false)]
    [TestCase(false, 90, -.71f, false)]
    [TestCase(true, 90, 1, false)]
    public void WatchCone(bool disguised, float distance, float facing, bool expected) =>
        Assert.That(PatrolRoute.CanSpot(disguised, distance, 512, facing), Is.EqualTo(expected));

    [TestCase("patrol", "PatrolPoint0", true)]
    [TestCase("Patrol", "PatrolPoint47", true)]
    [TestCase("Idle", "PatrolPoint0", false)]
    [TestCase(null, "PatrolPoint0", false)]
    [TestCase("patrol", "None", false)]
    [TestCase("patrol", null, false)]
    public void SavedStart(string state, string point, bool expected) =>
        Assert.That(PatrolRoute.HasStart(state, point), Is.EqualTo(expected));

    [TestCase("b", 1)]
    [TestCase("A", 0)]
    [TestCase(null, -1)]
    [TestCase("missing", -1)]
    public void LinkedPoints(string last, int expectedLoop)
    {
        var links = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)
            { ["A"] = "B", ["B"] = "C", ["C"] = last };
        var points = links.Keys.ToDictionary(k => k, StringComparer.OrdinalIgnoreCase);
        var route = PatrolRoute.Follow("A", points, k => links[k], out int loop);
        Assert.That(route, Is.EqualTo(new[] { "A", "B", "C" }));
        Assert.That(loop, Is.EqualTo(expectedLoop));
    }

    [Test]
    public void OriginalPatrolCommands()
    {
        var game = UnrealPackage.Open(Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../../../GameData/System/hgame.u"));
        byte[] Function(string owner, string name) => game.ReadPayload(game.Exports.Single(e =>
            e.Name == name && game.ClassName(e) == "Function" && game.ObjectName(e.OuterIndex) == owner));

        // Resolve compact object/name references in the shipped UE1 function payloads.
        // These offsets are specific to System/hgame.u, not the Decomp package.
        string Reference(byte[] payload, int offset, byte opcode, bool name = false)
        {
            Assert.That(payload[offset], Is.EqualTo(opcode), $"opcode at {offset}");
            using var reader = new BinaryReader(new MemoryStream(payload));
            reader.BaseStream.Position = offset + 1;
            int index = UnrealPackage.Compact(reader);
            return name ? game.Names[index] : game.ObjectName(index);
        }
        var reset = Function("harry", "CutCommand_ResetLevel");
        Assert.That(Reference(reset, 27, 0x20), Is.EqualTo("Characters"));
        Assert.That(reset[38], Is.EqualTo(0x77)); // != None
        Assert.That(Reference(reset, 53, 1), Is.EqualTo("SavedFirstNavP"));
        Assert.That(reset[56], Is.EqualTo(0x2a));
        Assert.That(Reference(reset, 72, 0x1b, true), Is.EqualTo("RestartPatrol"));
        Assert.That(Reference(reset, 78, 0x1b, true), Is.EqualTo("CutCue"));

        var restart = Function("HPawn", "RestartPatrol");
        Assert.That(Reference(restart, 21, 0x1b, true), Is.EqualTo("SetLocation2"));
        Assert.That(Reference(restart, 25, 1), Is.EqualTo("SavedFirstNavP"));
        Assert.That(Reference(restart, 38, 1), Is.EqualTo("Location"));
        Assert.That(Reference(restart, 43, 1), Is.EqualTo("bPlayRunAnim"));
        Assert.That(restart[46], Is.EqualTo(0x28)); // false
        Assert.That(Reference(restart, 47, 0x1b, true), Is.EqualTo("FollowPatrolPoints"));
        Assert.That(Reference(restart, 51, 1), Is.EqualTo("SavedFirstNavP"));
    }
}
