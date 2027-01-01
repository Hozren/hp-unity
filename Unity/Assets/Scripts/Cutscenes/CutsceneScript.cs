using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Hp2.Cutscenes
{
    public sealed class CutsceneScript
    {
        public readonly SortedDictionary<int, SortedDictionary<int, string>> Threads =
            new SortedDictionary<int, SortedDictionary<int, string>>();

        public static CutsceneScript FromActor(SortedDictionary<int, string> source)
        {
            var script = new CutsceneScript();
            foreach (var entry in source)
            {
                if (string.IsNullOrEmpty(entry.Value)) continue;
                var lines = new SortedDictionary<int, string>();
                using (var reader = new StringReader(entry.Value))
                {
                    string text;
                    while ((text = reader.ReadLine()) != null)
                        lines.Add(lines.Count, text.Trim().Equals("[Main]", StringComparison.OrdinalIgnoreCase) ? string.Empty : text);
                }
                script.Threads.Add(entry.Key, lines);
            }
            return script;
        }

        public static CutsceneScript Load(string path)
        {
            var result = new CutsceneScript();
            SortedDictionary<int, string> lines = null;
            foreach (string raw in File.ReadLines(path, Encoding.GetEncoding(28591)))
            {
                string text = raw.Trim();
                if (text.Length == 0) continue;
                if (text.StartsWith("[Thread_", StringComparison.OrdinalIgnoreCase) && text.EndsWith("]"))
                {
                    int number = int.Parse(text.Substring(8, text.Length - 9), CultureInfo.InvariantCulture);
                    lines = new SortedDictionary<int, string>();
                    result.Threads.Add(number, lines);
                    continue;
                }
                int separator = text.IndexOf('=');
                if (lines == null || separator < 6 || !text.StartsWith("line_", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Invalid cutscene line in " + path);
                int index = int.Parse(text.Substring(5, separator - 5), CultureInfo.InvariantCulture);
                lines.Add(index, text.Substring(separator + 1));
            }
            return result;
        }
    }

    // The host advances each thread using the same scene clock and supplies actor
    // completion and cue state. Unhandled commands remain on the current line.
    public sealed class CutsceneThread
    {
        private readonly IEnumerator<KeyValuePair<int, string>> lines;
        private static readonly char[] CommentMarkers = { ';', '/' };
        private bool blockComment;
        private double readyAt;
        public bool FastForwarding { get; private set; }
        public void SetFastForward(bool enabled)
        {
            FastForwarding = enabled;
            if (enabled) readyAt = 0;
        }
        public bool Finished { get; private set; }
        internal void Finish() { Finished = true; }
        public int Line { get { return lines.Current.Key; } }
        internal double Remaining(double now) => Math.Max(0, readyAt - now);
        internal void Resume(int line, double wait, double now)
        {
            if (line < 0) { Finished = true; return; }
            while (!Finished && Line < line) Finished = !lines.MoveNext();
            readyAt = now + wait;
        }

        public CutsceneThread(SortedDictionary<int, string> source)
        {
            lines = source.GetEnumerator();
            Finished = !lines.MoveNext();
        }

        public void Advance(double now, Func<string, bool> cueReady, Action<string> cue,
            Func<string, bool> execute)
        {
            while (!Finished && now >= readyAt)
            {
                string instruction = lines.Current.Value.Trim();
                if (instruction.StartsWith("/*", StringComparison.Ordinal)) blockComment = true;
                if (blockComment)
                {
                    if (instruction.Contains("*/")) blockComment = false;
                    Finished = !lines.MoveNext();
                    continue;
                }
                int commentIndex = instruction.IndexOfAny(CommentMarkers);
                if (commentIndex >= 0) instruction = instruction.Substring(0, commentIndex);
                instruction = instruction.Trim();
                if (instruction.Length > 0)
                {
                    // Adv12Chamber captures SortingHat, then separates the name on release.
                    if (instruction.Equals("release sorting hat", StringComparison.OrdinalIgnoreCase))
                        instruction = "Release SortingHat";
                    string[] args = instruction.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    switch (args[0].ToLowerInvariant())
                    {
                        case "sleep":
                            if (!FastForwarding) readyAt = now + double.Parse(args[1], CultureInfo.InvariantCulture);
                            break;
                        case "cue":
                            cue(args[1]);
                            break;
                        case "waitfor":
                            if (!cueReady(args[1])) return;
                            break;
                        default:
                            if (!execute(instruction)) return;
                            break;
                    }
                }
                if (Finished) return;
                Finished = !lines.MoveNext();
                // Original CutScript.Running parses one instruction per tick in fast-forward.
                if (FastForwarding && instruction.Length > 0) return;
            }
        }
    }
}

