using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Hp2.Player
{
    internal sealed class GameIni
    {
        private readonly string path;
        private readonly string defaults;
        private readonly Dictionary<string, string> values;
        private readonly Dictionary<string, string> defaultsValues;

        internal GameIni(string path, string defaults)
        {
            this.path = path;
            this.defaults = defaults;
            values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Load(defaults);
            defaultsValues = new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase);
            Load(path);
        }

        internal string Get(string section, string key, string fallback = null) =>
            values.TryGetValue(section + ":" + key, out var value) ? value : fallback;

        internal string GetDefault(string section, string key, string fallback = null) =>
            defaultsValues.TryGetValue(section + ":" + key, out var value) ? value : fallback;

        private void Load(string file)
        {
            try
            {
                string section = "";
                foreach (string line in Split(Read(file, out _)))
                {
                    if (TrySection(line, out string heading)) section = heading;
                    else if (TryKey(line, out string key, out int equals))
                        values[section + ":" + key] = line.Substring(equals + 1).Split(';')[0].Trim();
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                UnityEngine.Debug.LogWarning($"{file}: {error.Message}");
            }
        }

        internal void Set(string section, params (string key, string value)[] updates)
        {
            string source = File.Exists(path) ? path : defaults;
            string contents = Read(source, out var encoding);
            string newline = contents.Contains("\r\n") ? "\r\n" :
                contents.Contains("\n") ? "\n" : contents.Contains("\r") ? "\r" : "\r\n";
            var lines = new List<string>(Split(contents));
            foreach (var (key, value) in updates)
                Update(lines, section, key, value, newline);

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, string.Concat(lines), encoding);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
            foreach (var (key, value) in updates) values[section + ":" + key] = value;
        }

        private static void Update(List<string> lines, string section, string key, string value, string newline)
        {
            bool inSection = false;
            int end = -1, match = -1, equals = -1;
            for (int i = 0; i < lines.Count; i++)
            {
                if (TrySection(lines[i], out var heading)) inSection = Same(heading, section);
                if (!inSection) continue;
                end = i + 1;
                if (TryKey(lines[i], out var name, out int separator) && Same(name, key))
                {
                    match = i;
                    equals = separator;
                }
            }
            if (match >= 0)
            {
                string line = lines[match];
                int start = equals + 1;
                int limit = line.IndexOf(';', start);
                if (limit < 0) limit = line.TrimEnd('\r', '\n').Length;
                while (start < limit && char.IsWhiteSpace(line[start])) start++;
                while (limit > start && char.IsWhiteSpace(line[limit - 1])) limit--;
                lines[match] = line.Substring(0, start) + value + line.Substring(limit);
                return;
            }
            if (end < 0)
            {
                end = lines.Count;
                FinishLine(lines, end, newline);
                lines.Add("[" + section + "]" + newline);
                end++;
            }
            FinishLine(lines, end, newline);
            lines.Insert(end, key + "=" + value + newline);
        }

        private static void FinishLine(List<string> lines, int position, string newline)
        {
            if (position == 0) return;
            string previous = lines[position - 1];
            if (!previous.EndsWith("\n", StringComparison.Ordinal) && !previous.EndsWith("\r", StringComparison.Ordinal))
                lines[position - 1] = previous + newline;
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static bool TrySection(string line, out string heading)
        {
            string trimmed = line.Trim();
            int close = trimmed.IndexOf(']');
            heading = close > 0 && trimmed[0] == '[' ? trimmed.Substring(1, close - 1).Trim() : null;
            return heading != null;
        }

        private static bool TryKey(string line, out string key, out int equals)
        {
            equals = line.IndexOf('=');
            key = equals > 0 ? line.Substring(0, equals).Trim() : "";
            return key.Length > 0 && key[0] != ';' && key[0] != '#';
        }

        private static string[] Split(string contents) => contents.Length == 0
            ? Array.Empty<string>() : Regex.Split(contents, @"(?<=\n|\r(?!\n))(?!\z)");

        private static string Read(string file, out Encoding encoding)
        {
            encoding = Encoding.GetEncoding(28591);
            if (!File.Exists(file)) return "";
            using var reader = new StreamReader(file, encoding, true);
            string text = reader.ReadToEnd();
            encoding = reader.CurrentEncoding;
            return text;
        }
    }
}
