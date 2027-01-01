using System;
using System.IO;
using Hp2.Packages;
using Hp2.Spells;
using NUnit.Framework;

public class FoodTests
{
    [Test]
    public void OriginalSettings()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../../GameData/System/hgame.u");
        var package = UnrealPackage.Open(Path.GetFullPath(path));
        var cls = Array.Find(package.Exports, e => e.Name == "GNOME" && e.ClassIndex == 0);
        Assert.That(cls, Is.Not.Null);
        TaggedDefaults.TryFloat(package, cls, "SightRadius", out float sight);
        TaggedDefaults.TryFloat(package, cls, "hunger", out float hunger);
        TaggedDefaults.TryInt(package, cls, "MaxGoodies", out int limit);
        TestContext.Out.WriteLine($"SightRadius={sight} hunger={hunger} MaxGoodies={limit}");
        Assert.That(sight, Is.EqualTo(400));
        Assert.That(hunger, Is.EqualTo(.94f));
        Assert.That(limit, Is.EqualTo(15));
    }

    [TestCase(0, false, true)]
    [TestCase(1, true, false)]
    [TestCase(14, false, true)]
    [TestCase(15, false, false)]
    public void HandsAndCapacity(int beans, bool carrying, bool expected) =>
        Assert.That(GnomeFood.CanSeek(beans, 15, carrying), Is.EqualTo(expected));

    [TestCase(1f, 1f, true)]
    [TestCase(1.01f, 0f, false)]
    [TestCase(.4f, -1.01f, false)]
    public void CylinderOverlap(float squared, float height, bool expected) =>
        Assert.That(GnomeFood.Touching(squared, height, 1, 1), Is.EqualTo(expected));

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(144)]
    public void OneSecond(int frames)
    {
        float result = 1;
        for (int i = 0; i < frames; i++) result *= GnomeFood.Scale(.94f, 1f / frames);
        Assert.That(result, Is.EqualTo(Math.Pow(.94, 60)).Within(.00001));
    }
}
