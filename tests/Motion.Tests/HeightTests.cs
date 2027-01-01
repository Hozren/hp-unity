using Hp2.Models;
using NUnit.Framework;
using System;

internal class HeightTests
{
    [TestCase(false, false, true, MarkContact.Stand)]
    [TestCase(false, false, false, MarkContact.KeepHeight)]
    [TestCase(true, false, true, MarkContact.Stand)]
    [TestCase(true, false, false, MarkContact.CheckFall)]
    [TestCase(true, true, true, MarkContact.KeepHeight)]
    [TestCase(true, true, false, MarkContact.KeepHeight)]
    public void InstantMark(bool teleport, bool preserve, bool support, MarkContact expected)
    {
        Assert.That(GroundHeight.AtMark(teleport, preserve, support), Is.EqualTo(expected));
    }

    [TestCase(30, 1)]
    [TestCase(60, -1)]
    [TestCase(120, 1)]
    public void Staircase(int fps, int direction)
    {
        var filter = new GroundHeight();
        float dt = 1f / fps;
        float last = filter.Follow(10, dt, true);
        for (int i = 0; i < fps * 2; ++i)
        {
            float target = 10 + direction * .406f * Math.Min(10, 1 + i * 8 / fps);
            float next = filter.Follow(target, dt, true);
            Assert.That(direction * (next - last), Is.InRange(-.00001f, 5.5f * dt));
            last = next;
        }
        Assert.That(last, Is.EqualTo(10 + direction * 4.06f).Within(.001f));
        Assert.That(filter.Follow(30, dt, true), Is.EqualTo(30));
        Assert.That(filter.Follow(30.3f, dt, false), Is.EqualTo(30.3f));
    }

    [Test]
    public void RootDoesNotDipOrPopAtClipChange()
    {
        float last = 0;
        for (int i = 0; i <= 100; i++)
        {
            float pose = i < 40 ? i * .025f : i < 50 ? .4f : 2.44f;
            float next = GroundHeight.Climb(last, pose, 2.25f, i / 100f, 1f / 60);
            Assert.That(next - last, Is.InRange(0f, .067f));
            last = next;
        }
        Assert.That(last, Is.EqualTo(2.25f));
    }
}
