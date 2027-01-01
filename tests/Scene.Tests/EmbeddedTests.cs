using System.Collections.Generic;
using Hp2.Cutscenes;
using NUnit.Framework;

public class EmbeddedTests
{
    [TestCase("release sorting hat")]
    [TestCase("Release SortingHat")]
    public void ReleaseAfterAnimation(string release)
    {
        var script = CutsceneScript.FromActor(new SortedDictionary<int, string>
        {
            [0] = "[Main]\nCapture SortingHat\nsleep 1\n" + release + "\ncue Done"
        });
        var thread = new CutsceneThread(script.Threads[0]);
        var actors = new HashSet<string>();
        var cues = new HashSet<string>();
        bool Command(string line)
        {
            var args = line.Split(' ');
            if (args.Length != 2) return false;
            return args[0] == "Capture" ? actors.Add(args[1]) : args[0] == "Release" && actors.Remove(args[1]);
        }
        thread.Advance(0, cues.Contains, cue => cues.Add(cue), Command);
        Assert.That(actors, Does.Contain("SortingHat"));
        Assert.That(cues, Is.Empty);
        thread.Advance(1, cues.Contains, cue => cues.Add(cue), Command);
        Assert.That(actors, Is.Empty);
        Assert.That(thread.Finished, Is.True);
        Assert.That(cues, Does.Contain("Done"));
    }
}
