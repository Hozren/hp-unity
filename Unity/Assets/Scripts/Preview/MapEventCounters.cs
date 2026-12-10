using System;
using System.IO;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Packages;

namespace Hp2.Preview
{
    internal sealed class MapEventCounters
    {
        private sealed class Entry
        {
            public ActorProperties Data;
            public bool RoundRobin;
            public int Initial, Remaining, Index;
        }

        private readonly Dictionary<string, List<Entry>> byTag = new Dictionary<string, List<Entry>>(StringComparer.OrdinalIgnoreCase);
        private static readonly string[] Numbers = { "", "one", "two", "three", "four", "five", "six" };
        [Serializable] private sealed class Counts { public List<int> values = new List<int>(); }
        internal string Capture()
        {
            var state = new Counts();
            foreach (var group in byTag.Values)
                foreach (var item in group) state.values.Add(item.RoundRobin ? item.Index : item.Remaining);
            return UnityEngine.JsonUtility.ToJson(state);
        }
        internal void Restore(string data)
        {
            if (string.IsNullOrEmpty(data)) return;
            var saved = UnityEngine.JsonUtility.FromJson<Counts>(data);
            int i = 0;
            foreach (var group in byTag.Values)
                foreach (var item in group)
                {
                    if (i >= saved.values.Count) return;
                    int value = saved.values[i++];
                    if (item.RoundRobin) item.Index = value; else item.Remaining = value;
                }
        }

        internal MapEventCounters(UnrealPackage map, string state)
        {
            UnrealPackage engine = null;
            foreach (var actor in LevelActors.InLevel(map))
            {
                string type = map.ClassName(actor);
                if (type != "Counter" && type != "RoundRobin") continue;
                var data = ActorProperties.Read(map, actor);
                if (!data.PresentIn(state) || string.IsNullOrEmpty(data.Tag)) continue;
                if (engine == null) engine = UnrealPackage.Open(Path.Combine(Path.GetDirectoryName(map.Path), "../System/Engine.u"));
                var cls = Array.Find(engine.Exports, e => e.ClassIndex == 0 && e.Name == type);
                var item = new Entry { Data = data, RoundRobin = type == "RoundRobin" };
                if (item.RoundRobin)
                {
                    if (data.LoopEvents == null && TaggedDefaults.TryBool(engine, cls, "bLoop", out bool loop)) data.LoopEvents = loop;
                }
                else
                {
                    byte count = 0;
                    TaggedDefaults.TryByte(engine, cls, "NumToCount", ref count);
                    item.Remaining = item.Initial = data.CountLimit ?? count;
                    if (data.ResetCounter == null && TaggedDefaults.TryBool(engine, cls, "bResetWhenDone", out bool reset)) data.ResetCounter = reset;
                    if (data.ShowCount == null && TaggedDefaults.TryBool(engine, cls, "bShowMessage", out bool show)) data.ShowCount = show;
                    if (data.ShowCount == true)
                    {
                        if (data.CountMessage == null) TaggedDefaults.TryString(engine, cls, "CountMessage", out data.CountMessage);
                        if (data.CompleteMessage == null) TaggedDefaults.TryString(engine, cls, "CompleteMessage", out data.CompleteMessage);
                    }
                }
                if (!byTag.TryGetValue(data.Tag, out var entries)) byTag.Add(data.Tag, entries = new List<Entry>());
                entries.Add(item);
            }
        }

        internal bool Receive(string tag, Func<string, bool> dispatch, Action<string> message)
        {
            if (!byTag.TryGetValue(tag, out var entries)) return false;
            foreach (var item in entries)
            {
                var data = item.Data;
                if (item.RoundRobin)
                {
                    var outputs = data.OutEvents;
                    if (outputs == null || item.Index >= outputs.Length || Empty(outputs[item.Index])) continue;
                    dispatch(outputs[item.Index]);
                    item.Index++;
                    if ((item.Index == outputs.Length || Empty(outputs[item.Index])) && data.LoopEvents == true) item.Index = 0;
                    continue;
                }
                if (item.Remaining == 0) continue;
                item.Remaining--;
                if (message != null && data.ShowCount == true)
                {
                    string text = item.Remaining == 0 ? data.CompleteMessage : data.CountMessage;
                    if (!string.IsNullOrEmpty(text)) message(item.Remaining == 0 ? text :
                        text.Replace("%i", item.Remaining < Numbers.Length ? Numbers[item.Remaining] : item.Remaining.ToString()));
                }
                if (item.Remaining != 0) continue;
                if (!Empty(data.Event)) dispatch(data.Event);
                if (data.ResetCounter == true) item.Remaining = item.Initial;
            }
            return true;
        }

        private static bool Empty(string value) => string.IsNullOrEmpty(value) || value.Equals("None", StringComparison.OrdinalIgnoreCase);
    }
}
