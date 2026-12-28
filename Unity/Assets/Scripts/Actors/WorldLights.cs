using System;
using System.Collections.Generic;
using Hp2.Geometry;
using Hp2.Models;
using Hp2.Packages;
using Hp2.Spells;
using UnityEngine;

namespace Hp2.Actors
{
    [DefaultExecutionOrder(120)]
    public sealed class WorldLights : MonoBehaviour
    {
        private static readonly int WandLight = Shader.PropertyToID("_Hp2WandLight");
        private static readonly int WandSubject = Shader.PropertyToID("_Hp2WandSubject");

        private sealed class Emitter
        {
            public ActorProperties Data;
            public MapTriggerLights.Light Trigger;
            public Func<byte> CurrentBrightness;
            public byte Brightness => CurrentBrightness != null ? CurrentBrightness() :
                Trigger == null ? Data.Brightness : Trigger.Brightness;
            public Vector3 Position, Direction;
            public float Radius, InvFalloff;
            public Color Color;
        }

        private sealed class Subject
        {
            public Renderer Renderer;
            public Transform Origin;
            public ActorProperties Data;
            public Vector3 LastPosition, RankedOrigin;
            public Vector4 LastWandSubject;
            public bool Initialized, HasStaticRanks, WandRemembered;
            public int WandWeight, MinimumLightScore, CacheBoundary, StaticCandidateCount;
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
        private MapTriggerLights triggerLights;
        private int triggerRevision;
        private Collider worldCollider;
        private Color[] zones;
        private Color levelAmbient;
        private Shader meshShader;
        private readonly List<Emitter> emitters = new List<Emitter>();
        private readonly List<Subject> subjects = new List<Subject>();
        private readonly List<Candidate> candidates = new List<Candidate>();
        private readonly Dictionary<int, ActorProperties> meshStaticLights = new Dictionary<int, ActorProperties>();
        private readonly List<int> meshLightScores = new List<int>();
        private readonly HashSet<int> rankedLights = new HashSet<int>();
        private float meshFadeRemainder;
        private MaterialPropertyBlock block;
        private readonly Vector4[] positions = new Vector4[3], colors = new Vector4[3], directions = new Vector4[3];
        public int LightCount => emitters.Count;

        public static void Create(UnrealPackage map, Transform parent, BspWorld world, Collider collider, string stateAtLoad)
        {
            var lighting = parent.gameObject.AddComponent<WorldLights>();
            lighting.block = new MaterialPropertyBlock();
            lighting.world = world;
            lighting.triggerLights = parent.GetComponent<MapTriggerLights>();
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
                var trigger = lighting.triggerLights ? lighting.triggerLights.Find(actor) : null;
                lighting.emitters.Add(new Emitter {
                    Data = p, Trigger = trigger,
                    Position = p.Position, Direction = p.Rotation * Vector3.forward, Radius = radius,
                    InvFalloff = 1f / Mathf.Max(.0254f, radius * (1f - (trigger?.RadiusInner ?? p.LightRadiusInner) / 256f)),
                    Color = LightPalette.Color(p.Hue, p.Saturation, 255) * (levelData.LevelBrightness * p.Brightness / 255f)
                });
            }
            lighting.AddFixtureLights(parent, levelData.LevelBrightness);
            lighting.ReadMeshStaticLights(map, settings, stateAtLoad);
            lighting.meshShader = Resources.Load<Shader>("Hp2MeshLighting");
            if (!lighting.meshShader) throw new InvalidOperationException("Missing HP2 mesh lighting shader");
            foreach (var model in parent.GetComponentsInChildren<CharacterModel>(true))
            {
                var origin = model.transform.parent;
                if (model.name.Equals("WandMesh", StringComparison.OrdinalIgnoreCase) &&
                    origin && origin.name.Equals("WeaponRight", StringComparison.OrdinalIgnoreCase))
                {
                    // The equipped wand is a separate actor and has no inherited Harry AmbientGlow.
                    lighting.RegisterModel(model, origin, new ActorProperties());
                    continue;
                }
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

        private void ReadMeshStaticLights(UnrealPackage map, MapLightSettings settings, string stateAtLoad)
        {
            var visited = new HashSet<int>();
            foreach (int reference in world.LightActors)
            {
                if (reference <= 0 || reference > map.Exports.Length || !visited.Add(reference)) continue;
                var actor = map.Exports[reference - 1];
                var data = settings.Read(actor);
                // Only persistent authored lights contribute to this estimate of the native cache rank.
                if (data.Static != true || data.SpecialLit || data.LightType != 1 || data.Brightness == 0 ||
                    data.Radius <= 0f || data.LightEffect is 19 or 20 or 23 || !data.PresentIn(stateAtLoad) ||
                    settings.IsSubclassOf(map, actor.ClassIndex, "TriggerLight")) continue;
                meshStaticLights.Add(reference, data);
            }
        }

        private void AddFixtureLights(Transform parent, float levelBrightness)
        {
            var fixtures = parent.GetComponent<Hp2.Spells.LumosLightFixtures>();
            if (!fixtures) return;
            foreach (var current in fixtures.VirtualLights)
            {
                var light = current;
                float radius = light.Radius * 25f * .0254f;
                var data = new ActorProperties
                {
                    LightType = 1, LightSource = 0, LightEffect = 0, Brightness = light.FullBrightness,
                    Radius = light.Radius, LightRadiusInner = light.LightRadiusInner,
                    Hue = light.Hue, Saturation = light.Saturation
                };
                emitters.Add(new Emitter
                {
                    Data = data, CurrentBrightness = () => light.Brightness,
                    Position = light.Position, Direction = Vector3.forward, Radius = radius,
                    InvFalloff = 1f / Mathf.Max(.0254f, radius * (1f - light.LightRadiusInner / 256f)),
                    Color = LightPalette.Color(light.Hue, light.Saturation, 255) *
                        (levelBrightness * light.FullBrightness / 255f)
                });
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

        private void LateUpdate()
        {
            int revision = triggerLights ? triggerLights.Revision : 0;
            bool changed = triggerRevision != revision;
            triggerRevision = revision;
            float advance = (float)(Time.deltaTime * 768.0 + meshFadeRemainder);
            int fadeStep = Mathf.Clamp(Mathf.RoundToInt(advance - .5f), 0, 255);
            meshFadeRemainder = advance - fadeStep;
            Refresh(false, changed, fadeStep);
        }

        private void Refresh(bool force, bool lightsChanged = false, int fadeStep = 0)
        {
            Vector4 wand = Shader.GetGlobalVector(WandLight);
            foreach (var subject in subjects)
            {
                if (wand.w <= 0f) subject.WandRemembered = false;
                if (!subject.Renderer || !subject.Origin || (!force && !subject.Renderer.enabled)) continue;
                Vector3 origin = subject.Origin.position;
                Vector4 wandSubject = SelectWandLight(subject, origin, wand, fadeStep);
                bool moved = !subject.Initialized || (origin - subject.LastPosition).sqrMagnitude > .0001f;
                if (moved || force || lightsChanged) Select(subject, origin);
                else if (subject.Data.AmbientGlow != 255 &&
                    !Array.Exists(subject.Selected, e => e != null && e.Data.LightType > 1))
                {
                    if (wand.w > 0f && !wandSubject.Equals(subject.LastWandSubject))
                    {
                        var renderer = subject.Renderer;
                        renderer.GetPropertyBlock(block);
                        SetWandSubject(subject, wandSubject);
                        renderer.SetPropertyBlock(block);
                    }
                    continue;
                }
                Apply(subject, wandSubject);
            }
        }

        private Vector4 SelectWandLight(Subject subject, Vector3 origin, Vector4 wand, int fadeStep)
        {
            var result = new Vector4(origin.x, origin.y, origin.z, -1f);
            if (subject.Data.Unlit || subject.Data.SpecialLit) return result;
            if (!(subject.Renderer is SkinnedMeshRenderer))
            {
                result.w = 1f;
                return result;
            }

            float distanceSquared = (origin - (Vector3)wand).sqrMagnitude;
            if (wand.w <= 0f || !InsideLightRadius(distanceSquared, wand.w, SpellObjectLumos.LightRadiusInner))
            {
                subject.WandRemembered = false;
                subject.WandWeight = 0;
                return result;
            }

            int importance = MeshLightScore(distanceSquared, wand.w, SpellObjectLumos.MeshLightBrightness);
            if (importance < -1 && !subject.WandRemembered)
            {
                subject.WandWeight = 0;
                return result;
            }
            if (!subject.HasStaticRanks || !origin.Equals(subject.RankedOrigin))
                ReadMeshStaticRanks(subject, origin);
            if (!subject.WandRemembered && subject.StaticCandidateCount == 120)
            {
                subject.WandWeight = 0;
                return result;
            }
            bool selected = importance >= subject.MinimumLightScore;
            int previous = subject.WandRemembered ? subject.WandWeight : Mathf.Max(fadeStep, 1);
            subject.WandWeight = selected ? (Mathf.Min(255, previous + fadeStep) | 1) :
                (Mathf.Max(0, previous - fadeStep) & ~1);

            // A moving light can contribute even when brighter static lights fill the history.
            subject.WandRemembered = subject.WandWeight > 0 && importance >= subject.CacheBoundary;
            // Values above one carry a skeletal mesh weight; one keeps the unweighted brush path.
            if (subject.WandWeight > 0) result.w = 1f + subject.WandWeight / 255f;
            return result;
        }

        private void ReadMeshStaticRanks(Subject subject, Vector3 origin)
        {
            subject.RankedOrigin = origin;
            subject.HasStaticRanks = true;
            subject.MinimumLightScore = -1;
            subject.CacheBoundary = int.MinValue;
            subject.StaticCandidateCount = 0;
            if (!worldCollider) return;
            const float unit = .0254f;
            Vector3 local = transform.InverseTransformPoint(origin);
            int start = world.FindMeshLightStart(local.z / unit, local.x / unit, local.y / unit);
            var references = world.LightActors;
            meshLightScores.Clear();
            rankedLights.Clear();
            for (int i = start; (uint)i < references.Length && references[i] != 0 && rankedLights.Count < 120; i++)
            {
                int reference = references[i];
                if (!meshStaticLights.TryGetValue(reference, out var data) || ReferenceEquals(subject.Data, data)) continue;
                float radius = (data.Radius + 1f) * 25f * unit * Mathf.Max(1f, data.HasDrawScaleOverride ? data.DrawScale : data.MeshLightScale);
                float distanceSquared = (data.Position - local).sqrMagnitude;
                if (!InsideLightRadius(distanceSquared, radius, data.LightRadiusInner) || !rankedLights.Add(reference)) continue;
                int score = MeshLightScore(distanceSquared, radius, data.Brightness);
                if (score < -1) continue;
                Vector3 ray = transform.TransformPoint(data.Position) - origin;
                if (ray.sqrMagnitude > .0001f && worldCollider.Raycast(new Ray(origin, ray.normalized), out _, ray.magnitude))
                    continue;
                meshLightScores.Add(score);
            }

            subject.StaticCandidateCount = rankedLights.Count;
            if (meshLightScores.Count == 0) return;
            meshLightScores.Sort();
            int threshold = Mathf.Clamp(subject.Data.LightThreshold, 0, 255);
            if (threshold > 0) subject.MinimumLightScore = meshLightScores[meshLightScores.Count - 1] / threshold;
            int capacity = Mathf.Clamp(subject.Data.DesiredMaxLightCount, 1, 255);
            int boundary = meshLightScores.Count - capacity;
            if (boundary >= 0 && meshLightScores[boundary] >= subject.MinimumLightScore)
                subject.CacheBoundary = meshLightScores[boundary];
        }

        private static bool InsideLightRadius(float distanceSquared, float radius, float inner)
        {
            const float unit = .0254f;
            // Render compares a squared product in Unreal units before checking the light score.
            float collectorRadius = (radius - radius * inner / 256f) * (radius / unit);
            return distanceSquared <= collectorRadius * collectorRadius;
        }

        private static int MeshLightScore(float distanceSquared, float radius, byte brightness) =>
            Mathf.RoundToInt((1f - Mathf.Sqrt(distanceSquared) / radius) * brightness * 1024f);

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
                if (e.Brightness == 0 || subject.Data.SpecialLit != e.Data.SpecialLit || ReferenceEquals(subject.Data, e.Data)) continue;
                float distance = Vector3.Distance(e.Position, p);
                if (distance >= e.Radius) continue;
                candidates.Add(new Candidate { Light = e, Importance = (1f - distance / e.Radius) * e.Brightness, Order = i });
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

        private void Apply(Subject subject, Vector4 wandSubject)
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
                Color c = e.Color * (e.Brightness / (float)e.Data.Brightness) * Modulation(e.Data, i) * (e.Data.DarkLight ? -1f : 1f);
                colors[i] = new Vector4(c.r, c.g, c.b, e.InvFalloff);
            }
            var renderer = subject.Renderer;
            renderer.GetPropertyBlock(block);
            block.SetFloat("_UnlitIntensity", unlitIntensity);
            block.SetVector("_ZoneAmbient", new Vector4(ambient.r, ambient.g, ambient.b, data.ScaleGlow));
            block.SetVector("_Specular", new Vector4(data.SpecularGlow, data.SpecularWidth, 0f, 0f));
            SetWandSubject(subject, wandSubject);
            block.SetVectorArray("_SourcePosition", positions);
            block.SetVectorArray("_SourceColor", colors);
            block.SetVectorArray("_SourceDirection", directions);
            renderer.SetPropertyBlock(block);
        }

        private void SetWandSubject(Subject subject, Vector4 wandSubject)
        {
            subject.LastWandSubject = wandSubject;
            block.SetVector(WandSubject, wandSubject);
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
