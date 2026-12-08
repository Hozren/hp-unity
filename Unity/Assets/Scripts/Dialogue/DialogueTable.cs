using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Hp2.Dialogue
{
    public sealed class DialogueLine
    {
        public readonly string Id, Emotion, Text;
        internal DialogueLine(string id, string value)
        {
            Id = id;
            int end = value.StartsWith("[", StringComparison.Ordinal) ? value.IndexOf(']') : -1;
            Emotion = end < 0 ? "" : value.Substring(1, end - 1);
            Text = value.Substring(end + 1);
        }
    }

    public sealed class DialogueTable
    {
        private readonly Dictionary<string, DialogueLine> entries =
            new Dictionary<string, DialogueLine>(StringComparer.OrdinalIgnoreCase);
        public int Count { get { return entries.Count; } }
        public bool TryGet(string id, out DialogueLine line) { return entries.TryGetValue(id, out line); }

        public static DialogueTable Load(string path)
        {
            var result = new DialogueTable();
            using (var reader = new StreamReader(path, Encoding.UTF8, true))
            {
                bool active = false;
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.StartsWith("[", StringComparison.Ordinal))
                    {
                        active = line.Trim().Equals("[All]", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }
                    int separator = line.IndexOf('=');
                    if (!active || separator <= 0 || line.StartsWith(";")) continue;
                    string id = line.Substring(0, separator).Trim();
                    result.entries[id] = new DialogueLine(id, line.Substring(separator + 1));
                }
            }
            return result;
        }
    }
}
