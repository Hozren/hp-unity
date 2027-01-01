using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using Microsoft.VisualBasic.FileIO;
using Hp2.Packages;
using Hp2.Models;
using NUnit.Framework;

public class OriginalAssets
{
    static readonly string Root = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory,
        "../../../../../"));
    static readonly Lazy<UnrealPackage> Models = new(() =>
        UnrealPackage.Open(Path.Combine(Root, "GameData/System/HPModels.u")));

    public static IEnumerable<TestCaseData> Actors()
    {
        var done = new HashSet<string>();
        using var csv = new TextFieldParser(Path.Combine(Root, "enemy_inventory.csv"));
        csv.SetDelimiters(",");
        csv.ReadFields();
        while (!csv.EndOfData)
        {
            var row = csv.ReadFields();
            if (row[1] is not ("Существо" or "Опасное растение" or "Босс") || !done.Add(row[0])) continue;
            yield return new TestCaseData(row[6].Split('.').Last(), row[7]).SetName("Original_" + row[0]);
        }
        if (done.Count != 17) throw new InvalidDataException($"Expected 17 enemies, found {done.Count}");
    }

    [TestCaseSource(nameof(Actors))]
    public void SkinAndAnimations(string meshName,string clips)
    {
        var package = Models.Value;
        var export = package.Exports.Single(item => item.Name.Equals(meshName,StringComparison.OrdinalIgnoreCase));
        var mesh = SkeletalModel.Read(package,export);
        Assert.That(mesh.Faces,Is.Not.Empty);
        Assert.That(mesh.Bones,Is.Not.Empty);
        Assert.That(mesh.Animation,Is.InRange(1,package.Exports.Length));
        foreach (var part in mesh.Faces.Select(face=>face.Material).Distinct())
        {
            int slot=mesh.Materials[part].TextureSlot;
            Assert.That(slot,Is.InRange(0,mesh.Textures.Length-1));
            Assert.That(mesh.Textures[slot],Is.Not.Zero);
            Assert.That(package.ObjectName(mesh.Textures[slot]), Is.Not.Empty);
        }
        foreach (var vertex in mesh.Wedges)
        {
            if (!float.IsFinite(vertex.U) || !float.IsFinite(vertex.V) ||
                vertex.Point<0 || vertex.Point>=mesh.Points.Length) Assert.Fail("Invalid UV or point");
        }
        var bank = ModelAnimations.Read(package,package.Exports[mesh.Animation-1]);
        foreach (var clip in clips.Split(" | "))
        {
            var fields=clip.Split(':','@');
            Assert.That(bank.Sequences.TryGetValue(fields[0],out var sequence),Is.True,clip);
            Assert.That(sequence.Frames,Is.EqualTo(int.Parse(fields[1])),clip);
            Assert.That(sequence.Rate,Is.EqualTo(float.Parse(fields[2],CultureInfo.InvariantCulture)).Within(.001),clip);
            Assert.That(sequence.CanSample,Is.True,clip);
        }
    }
}
