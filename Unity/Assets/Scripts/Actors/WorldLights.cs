using System;
using System.Collections.Generic;
using Hp2.Geometry;
using Hp2.Models;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Actors
{
    public sealed class WorldLights : MonoBehaviour
    {
        private sealed class Emitter
        {
            public ActorProperties Data;
            public Vector3 Position, Direction;
            public float Radius, InvFalloff;
            public Color Color;
        }

        private sealed class Subject
        {
            public Renderer Renderer;
            public Transform Origin;
            public ActorProperties Data;
            public Vector3 LastPosition;
            public bool Initialized;
            public Color ZoneAmbient;
            public readonly Emitter[] Selected = new Emitter[3];
        }

        private struct Candidate
        {
            public Emitter Light;
            public float Importance;
            public int Order;
        }

        private BspWorld world;
        private Collider worldCollider;
        private Color[] zones;
        private Color levelAmbient;
        private Shader meshShader;
        private readonly List<Emitter> emitters = new List<Emitter>();
        private readonly List<Subject> subjects = new List<Subject>();
        private readonly List<Candidate> candidates = new List<Candidate>();
        private MaterialPropertyBlock block;
        private readonly Vector4[] positions = new Vector4[3], colors = new Vector4[3], directions = new Vector4[3];
        public int LightCount => emitters.Count;

        public static void Create(UnrealPackage map, Transform parent, BspWorld world, Collider collider)
        {
            var lighting = parent.gameObject.AddComponent<WorldLights>();
            lighting.block = new MaterialPropertyBlock();
            lighting.world = world;
            lighting.worldCollider = collider;
            var settings = new MapLightSettings(map);
            var level = Array.Find(map.Exports, e => map.ClassName(e) == "LevelInfo");
            var levelData = level != null ? settings.Read(level) : new ActorProperties();
            lighting.levelAmbient = Ambient(levelData);
            lighting.zones = new Color[world.ZoneActors.Length];
            for (int i = 0; i < lighting.zones.Length; i++)
            {
                int reference = world.ZoneActors[i];
                lighting.zones[i] = reference > 0 ? Ambient(settings.Read(map.Exports[reference - 1])) : lighting.levelAmbient;
            }
            var byName = new Dictionary<string, PackageExport>(StringComparer.OrdinalIgnoreCase);
            PackageExport playerActor = null;
            foreach (var actor in LevelActors.InLevel(map))
            {
                byName[actor.Name] = actor;
                if (map.ClassName(actor).Equals("Harry", StringComparison.OrdinalIgnoreCase)) playerActor = actor;
                var p = settings.Read(actor);
                if (p.LightType == 0 || p.Brightness == 0 || p.Radius <= 0) continue;
                float radius = p.Radius * 25f * .0254f;
                lighting.emitters.Add(new Emitter {
                    Data = p, Position = p.Position, Direction = p.Rotation * Vector3.forward, Radius = radius,
                    InvFalloff = 1f / Mathf.Max(.0254f, radius * (1f - p.LightRadiusInner / 256f)),
                    Color = LightPalette.Color(p.Hue, p.Saturation, 255) * (levelData.LevelBrightness * p.Brightness / 255f)
                });
            }
            lighting.meshShader = Resources.Load<Shader>("Hp2MeshLighting");
            if (!lighting.meshShader) throw new InvalidOperationException("Missing HP2 mesh lighting shader");
            foreach (var model in parent.GetComponentsInChildren<CharacterModel>(true))
            {
                var origin = model.transform.parent;
                PackageExport actor = null;
                for (Transform t = origin; t && t != parent; t = t.parent)
                {
                    if (byName.TryGetValue(t.name, out actor)) { origin = t; break; }
                    if (t.GetComponent<CharacterController>()) { actor = playerActor; origin = t; break; }
                }
                var p = actor != null ? settings.Read(actor) : new ActorProperties();
                lighting.RegisterModel(model, origin, p);
            }
        }

        public void RegisterModel(CharacterModel model, Transform origin, ActorProperties properties)
        {
            var renderer = model.Renderer;
            foreach (var material in renderer.sharedMaterials)
            {
                if (!material || material.shader == meshShader) continue;
                bool masked = material.IsKeywordEnabled("_ALPHATEST_ON");
                material.shader = meshShader;
                material.SetFloat("_Masked", masked ? 1f : 0f);
            }
            RegisterRenderer(renderer, origin, properties);
        }

        internal void RegisterRenderer(Renderer renderer, Transform origin, ActorProperties properties)
        {
            subjects.Add(new Subject { Renderer = renderer, Origin = origin, Data = properties });
        }

        internal void UnregisterRenderer(Renderer renderer)
        {
            subjects.RemoveAll(subject => subject.Renderer == renderer);
        }

        private static Color Ambient(ActorProperties p) =>
            LightPalette.Color(p.AmbientHue, p.AmbientSaturation, p.AmbientBrightness);

        private void OnEnable()
        {
            if (world == null) return;
            Physics.SyncTransforms();
            Refresh(true);
        }

        private void LateUpdate() => Refresh(false);

        private void Refresh(bool force)
        {
            foreach (var subject in subjects)
            {
                if (!subject.Renderer || (!force && !subject.Renderer.enabled)) continue;
                Vector3 origin = subject.Origin.position;
                bool moved = !subject.Initialized || (origin - subject.LastPosition).sqrMagnitude > .0001f;
                if (moved || force) Select(subject, origin);
                else if (subject.Data.AmbientGlow != 255 &&
                    !Array.Exists(subject.Selected, e => e != null && e.Data.LightType > 1)) continue;
                Apply(subject);
            }
        }

        private void Select(Subject subject, Vector3 origin)
        {
            subject.Initialized = true;
            subject.LastPosition = origin;
            Vector3 p = transform.InverseTransformPoint(origin);
            int zone = world.FindZone(p.z / .0254f, p.x / .0254f, p.y / .0254f);
            subject.ZoneAmbient = (uint)zone < zones.Length ? zones[zone] : levelAmbient;
            candidates.Clear();
            Array.Clear(subject.Selected, 0, subject.Selected.Length);
            if (subject.Data.Unlit) return;
            for (int i = 0; i < emitters.Count; i++)
            {
                var e = emitters[i];
                if (subject.Data.SpecialLit != e.Data.SpecialLit || ReferenceEquals(subject.Data, e.Data)) continue;
                float distance = Vector3.Distance(e.Position, p);
                if (distance >= e.Radius) continue;
                candidates.Add(new Candidate { Light = e, Importance = (1f - distance / e.Radius) * e.Data.Brightness, Order = i });
            }
            candidates.Sort(Compare);
            int count = 0;
            float threshold = 0f;
            foreach (var candidate in candidates)
            {
                if (count == subject.Selected.Length || candidate.Importance < threshold) break;
                var e = candidate.Light;
                Vector3 start = transform.TransformPoint(e.Position);
                Vector3 ray = origin - start;
                if (worldCollider && ray.sqrMagnitude > .0001f &&
                    worldCollider.Raycast(new Ray(start, ray.normalized), out _, ray.magnitude)) continue;
                if (count == 0) threshold = candidate.Importance / 8f;
                subject.Selected[count++] = e;
            }
        }

        private static int Compare(Candidate a, Candidate b)
        {
            int rank = b.Importance.CompareTo(a.Importance);
            return rank != 0 ? rank : a.Order.CompareTo(b.Order);
        }

        private void Apply(Subject subject)
        {
            var data = subject.Data;
            float glow = data.AmbientGlow == 255 ? .25f + .2f * Mathf.Sin(8f * Time.time) : data.AmbientGlow / 255f;
            Color ambient = subject.ZoneAmbient * (2f * data.ScaleGlow) + Color.white * glow;
            float unlitIntensity = Mathf.Clamp01(data.AmbientGlow / 256f + data.ScaleGlow * .5f);
            if (data.Unlit) ambient = Color.white * unlitIntensity;
            for (int i = 0; i < subject.Selected.Length; i++)
            {
                var e = subject.Selected[i];
                if (e == null) { colors[i] = Vector4.zero; continue; }
                Vector3 position = transform.TransformPoint(e.Position);
                positions[i] = new Vector4(position.x, position.y, position.z, e.Radius);
                Vector3 dir = transform.TransformDirection(e.Direction);
                directions[i] = new Vector4(dir.x, dir.y, dir.z, e.Data.LightSource);
                Color c = e.Color * Modulation(e.Data, i) * (e.Data.DarkLight ? -1f : 1f);
                colors[i] = new Vector4(c.r, c.g, c.b, e.InvFalloff);
            }
            var renderer = subject.Renderer;
            renderer.GetPropertyBlock(block);
            block.SetFloat("_UnlitIntensity", unlitIntensity);
            block.SetVector("_ZoneAmbient", new Vector4(ambient.r, ambient.g, ambient.b, data.ScaleGlow));
            block.SetVector("_Specular", new Vector4(data.SpecularGlow, data.SpecularWidth, 0f, 0f));
            block.SetVectorArray("_SourcePosition", positions);
            block.SetVectorArray("_SourceColor", colors);
            block.SetVectorArray("_SourceDirection", directions);
            renderer.SetPropertyBlock(block);
        }

        private static float Modulation(ActorProperties p, int index)
        {
            float phase = Time.time * 35f / Mathf.Max(1, (int)p.LightPeriod) + p.LightPhase / 256f;
            switch (p.LightType)
            {
                case 2: return .6f + .39f * Mathf.Sin(2f * Mathf.PI * phase);
                case 3: return Mathf.Repeat(phase, 1f) < .5f ? 1f : 0f;
                case 4: return Mathf.PerlinNoise(Time.time * 16f, index + p.LightPhase);
                case 5: return (Time.frameCount & 1) == 0 ? 1f : 0f;
                case 7: return .9f + .09f * Mathf.Sin(2f * Mathf.PI * phase);
                default: return 1f;
            }
        }
    }
}
