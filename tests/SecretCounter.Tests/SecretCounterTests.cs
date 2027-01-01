using System.Linq;
using System.Reflection;
using Hp2.Actors;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Preview;
using NUnit.Framework;
using UnityEngine;

namespace SecretCounter.Tests;

[TestFixture]
public sealed class SecretCounterTests
{
    private static MapSecretMarkers Install(MapSoundEffects sounds, params ActorProperties[] actors)
    {
        var root = new Transform();
        MapSecretMarkers.Install(new UnrealPackage(actors), root, "GState020",
            new CharacterController { center = new Vector3(0) }, sounds);
        return (MapSecretMarkers)root.gameObject.Component;
    }

    private static void Tick(MapSecretMarkers markers) =>
        typeof(MapSecretMarkers).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(markers, null);

    [Test]
    public void FourOfTwelve_RevisitDoesNotCountTwice()
    {
        var markers = Install(null, Enumerable.Range(0, 12)
            .Select(i => new ActorProperties($"Marker{i}", $"Door{i}")).ToArray());
        Assert.That(markers.Progress, Is.EqualTo((0, 12)));
        foreach (int i in new[] { 7, 11, 4, 6, 7 })
            Assert.That(markers.Receive($"door{i}"), Is.True);
        Assert.That(markers.Progress, Is.EqualTo((4, 12)));
    }

    [Test]
    public void TotalExcludesUnrelatedAndInactiveActors()
    {
        var markers = Install(null, new("A", "door"), new("B", "door", Present: false),
            new("C", "door", Kind: "Chest"));
        Assert.That(markers.Receive("missing"), Is.False);
        Assert.That(markers.Progress, Is.EqualTo((0, 1)));
    }

    [Test]
    public void TouchAndEventShareDiscoveryButEventOnlyMarkerWaits()
    {
        var sounds = new MapSoundEffects();
        var markers = Install(sounds, new("A", "shared"), new("B", "shared", Touch: false));
        Tick(markers);
        Tick(markers);
        Assert.That(markers.Progress, Is.EqualTo((1, 2)));
        Assert.That(sounds.Calls, Is.EqualTo(1));
        markers.Receive("shared");
        Assert.That(markers.Progress, Is.EqualTo((2, 2)));
        Assert.That(sounds.Calls, Is.EqualTo(2));
    }

    [Test]
    public void OutOfEarshotStillCounts()
    {
        var sounds = new MapSoundEffects();
        var markers = Install(sounds, new ActorProperties("A", "door") { Position = new Vector3(100) });
        markers.Receive("door");
        Assert.That(sounds.Calls, Is.Zero);
        Assert.That(markers.Progress, Is.EqualTo((1, 1)));
    }

    [Test]
    public void CheckpointRestoresByNameAfterReorderingWithoutReplayingSound()
    {
        var first = Install(null, new("A", "left"), new("B", "right"));
        first.Receive("left");
        var sounds = new MapSoundEffects();
        var next = Install(sounds, new("B", "right"), new("A", "left"));
        Assert.That(next.Progress, Is.EqualTo((0, 2)));
        next.RestoreCheckpoint(first.CaptureCheckpoint());
        next.Receive("left");
        Assert.That(next.Progress, Is.EqualTo((1, 2)));
        Assert.That(sounds.Calls, Is.Zero);
        next.Receive("right");
        Assert.That(next.Progress, Is.EqualTo((2, 2)));
    }

    [Test]
    public void RestoreReplacesOldProgressAndIgnoresUnknownAndDuplicateNames()
    {
        var markers = Install(null, new("A", "left"), new("B", "right"));
        markers.Receive("right");
        markers.RestoreCheckpoint("""{"found":["A","a","removed"]}""");
        Assert.That(markers.Progress, Is.EqualTo((1, 2)));
        markers.RestoreCheckpoint("""{"found":[]}""");
        Assert.That(markers.Progress, Is.EqualTo((0, 2)));
    }
}
