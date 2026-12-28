using System;
using System.Collections.Generic;
using Hp2.Packages;
using Hp2.Player;
using UnityEngine;

namespace Hp2.Actors
{
    internal sealed class MapTriggerLights : MonoBehaviour, IMapCheckpoint
    {
        internal sealed class Light
        {
            internal string Name, Tag;
            internal float ChangeTime, Alpha, RadiusInner;
            internal byte Full, Brightness;
            internal bool Present, TurnsOn, Toggles, DelayFullOn, Onward, Moving;

            internal byte SampleBrightness()
            {
                if (DelayFullOn)
                    return Alpha == 0f || (Onward && Alpha != 1f) ? (byte)0 : Full;
                return (byte)(Alpha * Full);
            }
        }

        [Serializable]
        private sealed class Saved
        {
            public SavedLight[] lights;
        }

        [Serializable]
        private sealed class SavedLight
        {
            public string name;
            public float alpha;
            public bool onward, moving;
        }

        private static readonly bool Trace = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HP2_MECH_QA_FILE"));
        private readonly Dictionary<PackageExport, Light> lights = new Dictionary<PackageExport, Light>();
        internal int Revision { get; private set; }

        internal static MapTriggerLights Install(UnrealPackage map, Transform root, string state)
        {
            MapTriggerLights result = null;
            MapLightSettings settings = null;
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (!map.ClassName(actor).Equals("TriggerLight", StringComparison.OrdinalIgnoreCase)) continue;
                settings ??= new MapLightSettings(map);
                var data = settings.Read(actor);
                TaggedDefaults.TryFloat(map, actor, "ChangeTime", out float changeTime);
                TaggedDefaults.TryBool(map, actor, "bDelayFullOn", out bool delayed);
                // Entryhall stores the TriggerLight inner radius as a byte.
                byte byteInner = 0;
                float radiusInner = TaggedDefaults.TryByte(map, actor, "LightRadiusInner", ref byteInner)
                    ? byteInner : data.LightRadiusInner;
                bool present = data.PresentIn(state);
                bool on = present && data.InitiallyOn;
                if (!result) result = root.gameObject.AddComponent<MapTriggerLights>();
                result.lights.Add(actor, new Light
                {
                    Name = actor.Name, Tag = data.Tag, ChangeTime = changeTime, Full = data.Brightness,
                    Alpha = on ? 1f : 0f, Onward = on, Brightness = on ? data.Brightness : (byte)0,
                    Present = present, DelayFullOn = delayed, RadiusInner = radiusInner,
                    TurnsOn = string.Equals(data.InitialState, "TriggerTurnsOn", StringComparison.OrdinalIgnoreCase),
                    Toggles = string.Equals(data.InitialState, "TriggerToggle", StringComparison.OrdinalIgnoreCase)
                });
            }
            return result;
        }

        internal Light Find(PackageExport actor) => lights.TryGetValue(actor, out var state) ? state : null;

        internal Light Control(PackageExport actor, byte fullBrightness, bool initiallyOn, float radiusInner)
        {
            if (lights.TryGetValue(actor, out var existing)) return existing;
            var added = new Light
            {
                Name = actor.Name, Full = fullBrightness, RadiusInner = radiusInner,
                Alpha = initiallyOn ? 1f : 0f, Onward = initiallyOn,
                Brightness = initiallyOn ? fullBrightness : (byte)0, Present = true
            };
            lights.Add(actor, added);
            return added;
        }

        internal void SetControlled(Light light, bool on)
        {
            byte brightness = on ? light.Full : (byte)0;
            if (light.Brightness == brightness && light.Onward == on) return;
            light.Onward = on;
            light.Alpha = on ? 1f : 0f;
            light.Moving = false;
            light.DelayFullOn = false;
            UpdateBrightness(light);
        }

        internal void NotifyChanged() => Revision++;

        internal bool Receive(string tag)
        {
            bool handled = false;
            foreach (var light in lights.Values)
            {
                if (!light.Present || !string.Equals(tag, light.Tag, StringComparison.OrdinalIgnoreCase) ||
                    (!light.TurnsOn && !light.Toggles)) continue;
                light.Onward = light.TurnsOn || !light.Onward;
                light.Moving = true;
                handled = true;
                if (Trace) Debug.Log($"TriggerLight {light.Name} ({light.Tag}) direction={(light.Onward ? 1 : -1)} alpha={light.Alpha:F3}");
            }
            return handled;
        }

        private void Update()
        {
            float delta = Time.deltaTime;
            if (delta <= 0f) return;
            foreach (var light in lights.Values)
            {
                if (!light.Moving) continue;
                float goal = light.Onward ? 1f : 0f;
                // The original float division reaches the endpoint at once when ChangeTime is zero.
                light.Alpha = light.ChangeTime > 0f
                    ? Mathf.MoveTowards(light.Alpha, goal, delta / light.ChangeTime)
                    : goal;
                light.Moving = light.Alpha != goal;
                UpdateBrightness(light);
            }
        }

        private void UpdateBrightness(Light light)
        {
            byte brightness = light.SampleBrightness();
            if (brightness == light.Brightness) return;
            light.Brightness = brightness;
            Revision++;
            if (Trace) Debug.Log($"TriggerLight {light.Name} brightness={brightness} alpha={light.Alpha:F3}");
        }

        public string CaptureCheckpoint()
        {
            var saved = new List<SavedLight>();
            foreach (var light in lights.Values)
                if (light.Present)
                    saved.Add(new SavedLight { name = light.Name, alpha = light.Alpha, onward = light.Onward, moving = light.Moving });
            return JsonUtility.ToJson(new Saved { lights = saved.ToArray() });
        }

        public void RestoreCheckpoint(string data)
        {
            var saved = JsonUtility.FromJson<Saved>(data)?.lights;
            if (saved == null) return;
            var byName = new Dictionary<string, SavedLight>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in saved) byName[entry.name] = entry;
            foreach (var light in lights.Values)
            {
                if (!light.Present || !byName.TryGetValue(light.Name, out var entry)) continue;
                light.Alpha = Mathf.Clamp01(entry.alpha);
                light.Onward = entry.onward;
                light.Moving = entry.moving;
                UpdateBrightness(light);
            }
        }
    }
}
