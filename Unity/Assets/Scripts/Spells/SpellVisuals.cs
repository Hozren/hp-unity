using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Dialogue;
using Hp2.Geometry;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hp2.Spells
{
    internal sealed class SpellVisuals : IDisposable
    {
        private sealed class Effect
        {
            public string Name;
            public Material Material;
            public Color Start, End;
            public Vector2 Size, Life, Rate, Speed;
            public int Limit;
        }

        private readonly Transform root;
        private readonly string dataRoot;
        private readonly MapParticleEffects campaignParticles;
        private UnrealPackage particles, classes, shapes;
        private SurfaceTextures particleImages, shapeImages;
        private readonly Dictionary<int, Material> materials = new Dictionary<int, Material>();
        private readonly Dictionary<string, Effect> effects = new Dictionary<string, Effect>();
        private sealed class Glyph
        {
            public Texture2D Texture;
            public WandGlyphWater Water;
        }

        private const float GlyphHalfWidth = 32f * .0254f;
        private readonly Dictionary<byte, Glyph> glyphs = new Dictionary<byte, Glyph>();
        private readonly Dictionary<byte, Texture2D> fallbackGlyphs = new Dictionary<byte, Texture2D>();
        private Mesh glyphMesh;
        private MeshRenderer glyphSprite;
        private Material glyphMaterial;
        private bool triedGlyphShader;

        public SpellVisuals(UnrealPackage map, Transform owner, MapParticleEffects campaignParticles = null)
        {
            root = owner;
            this.campaignParticles = campaignParticles;
            dataRoot = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
        }

        internal static string Name(byte type)
        {
            switch (type)
            {
                case 1: return "Alohomora";
                case 4: return "Lumos";
                case 13: return "Flipendo";
                case 19: return "Diffindo";
                case 20: return "Skurge";
                case 21: return "Spongify";
                case 22: return "Rictusempra";
                case 23: return "Ecto";
                case 25: return "DuelRictusempra";
                case 26: return "DuelMimblewimble";
                case 27: return "DuelExpelliarmus";
                case SpellInteraction.SwordEffect: return "SwordFire";
                default: return null;
            }
        }

        private static Texture2D Texture(SurfaceImage image)
        {
            var result = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false)
                { name = image.Name, wrapMode = TextureWrapMode.Clamp };
            result.LoadRawTextureData(image.Rgba);
            result.Apply(false, true);
            return result;
        }

        public bool ShowGlyph(byte type, Vector3 center, Camera camera)
        {
            // The native UTexture clock is only ticked when this sprite is requested.
            var viewport = camera.WorldToViewportPoint(center);
            if (viewport.z < camera.nearClipPlane || viewport.z >= camera.farClipPlane)
            {
                HideGlyph();
                return true;
            }
            var corner = camera.WorldToViewportPoint(center + camera.transform.TransformDirection(
                new Vector3(GlyphHalfWidth, GlyphHalfWidth, 0f)));
            var extents = corner - viewport;
            if (viewport.x + extents.x < 0f || viewport.x - extents.x > 1f ||
                viewport.y + extents.y < 0f || viewport.y - extents.y > 1f)
            {
                HideGlyph();
                return true;
            }
            if (!CreateGlyphSprite()) return false;
            if (!glyphs.TryGetValue(type, out var image))
            {
                image = ReadGlyph(type);
                glyphs.Add(type, image);
            }
            if (image == null)
            {
                HideGlyph();
                return false;
            }

            if (image.Water != null && image.Water.Advance(Time.timeAsDouble))
            {
                image.Texture.LoadRawTextureData(image.Water.Pixels);
                image.Texture.Apply(false, false);
            }
            glyphMaterial.mainTexture = image.Texture;
            glyphSprite.transform.position = center;
            glyphSprite.enabled = true;
            return true;
        }

        public void HideGlyph()
        {
            if (glyphSprite) glyphSprite.enabled = false;
        }

        private bool CreateGlyphSprite()
        {
            if (triedGlyphShader) return glyphSprite;
            triedGlyphShader = true;
            var shader = Resources.Load<Shader>("Hp2WandGlyph");
            if (!shader || !shader.isSupported) return false;
            float d = GlyphHalfWidth;
            glyphMesh = new Mesh
            {
                name = "Spell gesture tile",
                vertices = new[] { new Vector3(-d, -d), new Vector3(d, -d), new Vector3(d, d), new Vector3(-d, d) },
                uv = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
                // Culling runs before the vertex shader turns the tile toward the camera.
                bounds = new Bounds(Vector3.zero, Vector3.one * (2f * Mathf.Sqrt(2f) * d))
            };
            glyphMaterial = new Material(shader);
            var host = new GameObject("Spell gesture sprite");
            host.transform.SetParent(root, false);
            host.AddComponent<MeshFilter>().sharedMesh = glyphMesh;
            glyphSprite = host.AddComponent<MeshRenderer>();
            glyphSprite.sharedMaterial = glyphMaterial;
            glyphSprite.shadowCastingMode = ShadowCastingMode.Off;
            glyphSprite.receiveShadows = false;
            glyphSprite.lightProbeUsage = LightProbeUsage.Off;
            glyphSprite.reflectionProbeUsage = ReflectionProbeUsage.Off;
            glyphSprite.enabled = false;
            return true;
        }

        private Glyph ReadGlyph(byte type)
        {
            var name = Name(type);
            if (name == null) return null;
            try
            {
                OpenGlyphShapes();
                var wetName = type == 22 ? "RictusWet1" : name + "Wet1";
                var wet = Array.Find(shapes.Exports, item => item.Name.Equals(wetName, StringComparison.OrdinalIgnoreCase));
                if (!TaggedDefaults.TryObject(shapes, wet, "SourceTexture", out int source) || source == 0)
                    source = StaticShapeReference(name);
                if (source == 0) return null;

                // Index 0 is the native black RGB palette entry. Use the undecorated
                // source for translucency, keeping palette colors on both sides of an edge.
                var bitmap = shapeImages.Read(source, false);
                var water = WandGlyphWater.Read(shapes, wet, bitmap, Hp2.Player.PlayerSettings.NoFractalAnim);
                var texture = new Texture2D(bitmap.Width, bitmap.Height, TextureFormat.RGBA32, false)
                {
                    name = water != null ? wet.Name : bitmap.Name,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    anisoLevel = 16
                };
                texture.LoadRawTextureData(water != null ? water.Pixels : bitmap.Rgba);
                texture.Apply(false, water == null);
                return new Glyph { Water = water, Texture = texture };
            }
            catch (Exception error) when (error is IOException || error is NotSupportedException)
            {
                Debug.LogWarning("Spell gesture " + name + ": " + error.Message);
                return null;
            }
        }

        private void OpenGlyphShapes()
        {
            if (shapes != null) return;
            shapes = UnrealPackage.Open(Path.Combine(dataRoot, "Textures", "SpellShapes.utx"));
            shapeImages = new SurfaceTextures(shapes);
        }

        private int StaticShapeReference(string name) =>
            Array.FindIndex(shapes.Exports, item => item.Name.Equals("SPS" + name, StringComparison.OrdinalIgnoreCase)) + 1;

        public void DrawFallbackGlyph(Vector2 center, byte type)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (!fallbackGlyphs.TryGetValue(type, out var texture))
            {
                var name = Name(type);
                try
                {
                    if (name != null)
                    {
                        OpenGlyphShapes();
                        int source = StaticShapeReference(name);
                        if (source != 0) texture = Texture(shapeImages.Read(source, true));
                    }
                }
                catch (Exception error) when (error is IOException || error is NotSupportedException)
                {
                    Debug.LogWarning("Fallback spell gesture " + name + ": " + error.Message);
                }
                fallbackGlyphs.Add(type, texture);
            }
            float size = Mathf.Clamp(Screen.height * .077f, 28, 72);
            if (texture)
            {
                GUI.DrawTextureWithTexCoords(new Rect(center.x - size * .5f, center.y - size * .5f, size, size),
                    texture, new Rect(0, 1, 1, -1));
                return;
            }
            size *= 1f + .06f * Mathf.Sin(Time.time * 7f);
            var color = type == 19 ? new Color(0f, .9f, .9f, .9f) :
                type == 21 ? new Color(.6f, .3f, 1f, .9f) :
                type == 22 ? new Color(1f, .55f, .1f, .9f) : new Color(1f, .85f, .2f, .9f);
            var previous = GUI.color;
            GUI.color = color;
            float a = size * .5f, b = size * .12f;
            GUI.DrawTexture(new Rect(center.x - a, center.y - b * .5f, a * 2f, b), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(center.x - b * .5f, center.y - a, b, a * 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(center.x - b, center.y - b, b * 2f, b * 2f), Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private string ReadSpellParticleClass(string name, bool impact)
        {
            if (classes == null) classes = UnrealPackage.Open(Path.Combine(dataRoot, "System", "hgame.u"));
            var spell = Array.Find(classes.Exports, e => e.ClassIndex == 0 &&
                e.Name.Equals("spell" + name, StringComparison.OrdinalIgnoreCase));
            string property = impact ? "fxHitParticleEffectClass" : "fxFlyParticleEffectClass";
            return TaggedDefaults.TryObject(classes, spell, property, out int fx) ? classes.ObjectName(fx) : null;
        }

        private Effect ReadEffect(byte type, bool impact, string particleClass)
        {
            string name = Name(type);
            if (name == null) return null;
            string key = particleClass == null ? name + (impact ? "_hit" : "_fly") : "class:" + particleClass;
            if (effects.TryGetValue(key, out var saved)) return saved;
            if (particles == null)
            {
                particles = UnrealPackage.Open(Path.Combine(dataRoot, "System", "HPParticle.u"));
                particleImages = new SurfaceTextures(particles);
            }
            Effect effect = null;
            particleClass ??= ReadSpellParticleClass(name, impact);
            if (particleClass != null)
            {
                var cls = Array.Find(particles.Exports, e => e.ClassIndex == 0 && e.Name.Equals(particleClass, StringComparison.OrdinalIgnoreCase));
                if (cls != null && TaggedDefaults.TryObject(particles, cls, "Textures", out var tex))
                {
                    if (!materials.TryGetValue(tex, out var material))
                    {
                        var image = particleImages.Read(tex, false);
                        material = new Material(Resources.Load<Shader>("Hp2Particle")) { mainTexture = Texture(image) };
                        materials.Add(tex, material);
                    }
                    Vector2 Param(string tag, float fallback)
                    {
                        if (!TaggedDefaults.TryStruct(particles, cls, tag, "FloatParams", 0, out var b)) return new Vector2(fallback, fallback);
                        float min = BitConverter.ToSingle(b, 0);
                        return new Vector2(min, min + BitConverter.ToSingle(b, 4));
                    }
                    Color Tint(string tag, Color fallback)
                    {
                        if (!TaggedDefaults.TryStruct(particles, cls, tag, "ColorParams", 0, out var b)) return fallback;
                        return new Color32(b[0], b[1], b[2], 255);
                    }
                    effect = new Effect { Name = cls.Name, Material = material, Life = Param("Lifetime", 1),
                        Rate = Param("ParticlesPerSec", 10), Size = Param("SizeWidth", 4) * .0254f,
                        Speed = Param("Speed", 0) * .0254f, Start = Tint("ColorStart", Color.white), End = Tint("ColorEnd", Color.white),
                        Limit = TaggedDefaults.TryInt(particles, cls, "ParticlesMax", out int cap) && cap > 0 ? cap : 128 };
                }
            }
            effects.Add(key, effect);
            return effect;
        }

        internal Transform WandEffect(byte type, Vector3 position, bool reflection = false) =>
            Spawn(type,position,false,reflection ? "Exep_Shield" : Name(type)+"_fly");

        private Transform Spawn(byte type, Vector3 position, bool hit, string particleClass = null, bool prime = true,
            Quaternion? flightRotation = null)
        {
            if (particleClass == null && campaignParticles && type is 1 or 4 or 13 or 19 or 20 or 21 or 22)
            {
                var campaignClass = ReadSpellParticleClass(Name(type), hit);
                if (campaignClass != null)
                {
                    var emitter = campaignParticles.CreateCampaignSpellEmitter(campaignClass, position, flightRotation);
                    if (emitter) return emitter;
                }
            }

            var effect = ReadEffect(type, hit, particleClass);
            if (effect == null) return null;
            var host = new GameObject(effect.Name);
            host.transform.SetParent(root, true);
            host.transform.position = position;
            if (!prime && flightRotation.HasValue) host.transform.rotation = flightRotation.Value;
            var ps = host.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = !hit;
            main.duration = hit ? Mathf.Max(.025f, effect.Limit / Mathf.Max(1f, effect.Rate.x)) : 1f;
            main.maxParticles = effect.Limit;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(effect.Life.x, effect.Life.y);
            main.startSize = new ParticleSystem.MinMaxCurve(effect.Size.x, effect.Size.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(effect.Speed.x, effect.Speed.y);
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .01f;
            var emission = ps.emission;
            emission.rateOverTime = new ParticleSystem.MinMaxCurve(effect.Rate.x, effect.Rate.y);
            var colors = ps.colorOverLifetime;
            colors.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[]{new GradientColorKey(effect.Start, 0), new GradientColorKey(effect.End, 1)},
                             new[]{new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1)});
            colors.color = gradient;
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = effect.Material;
            ps.Play();
            if (prime) ps.Emit(1);
            if (hit) UnityEngine.Object.Destroy(host, main.duration + Mathf.Max(effect.Life.x, effect.Life.y));
            return host.transform;
        }

        public Transform CreateProjectile(byte type, Vector3 position, bool prime = true, Quaternion? flightRotation = null,
            bool playIncantation = true)
        {
            if (playIncantation && PickProjectileIncantation(type) is string cue)
                DialoguePlayback.GetOrCreate(root.gameObject, dataRoot).TryStart(cue, out _);
            var flight = Spawn(type, position, false, prime: prime, flightRotation: flightRotation);
            Hp2.Rendering.HallLighting.Flight(flight, type);
            return flight;
        }

        internal static string PickProjectileIncantation(byte type)
        {
            int phrase;
            switch (type)
            {
                case 1: phrase = 1; break;
                case 13: phrase = 2; break;
                case 4: phrase = 3; break;
                case 20: phrase = 4; break;
                case 19: phrase = 5; break;
                case 22: phrase = 6; break;
                case 21: phrase = 7; break;
                default: phrase = 0; break;
            }
            return phrase == 0 ? null : "PC_Hry_SpellCast_0" + phrase + (char)('a' + UnityEngine.Random.Range(0, 3));
        }

        internal void SpawnWallImpact(byte type, Vector3 position) =>
            Spawn(type, position, true, "DustCloud02_small");

        internal void ScaleDuelFlight(byte type, Transform flight, float scale)
        {
            if (!flight || !(scale > 0f)) return;
            var effect = ReadEffect(type, false, null);
            var particles = flight.GetComponent<ParticleSystem>();
            if (effect == null || !particles) return;
            var emission = particles.emission;
            float rate = effect.Rate.x * scale;
            emission.rateOverTime = new ParticleSystem.MinMaxCurve(rate, rate + (effect.Rate.y - effect.Rate.x));
            var main = particles.main;
            float size = effect.Size.x * scale;
            main.startSize = new ParticleSystem.MinMaxCurve(size, size + (effect.Size.y - effect.Size.x));
            var shape = particles.shape;
            shape.radius = .01f * scale;
        }

        internal void FinishProjectileTrail(Transform flight, byte type)
        {
            if (!flight) return;
            Hp2.Rendering.HallLighting.Impact(flight);
            var emitter = flight.GetComponent<OriginalParticleEmitter>();
            if (emitter)
            {
                emitter.Shutdown();
                if (emitter.LiveCount == 0) UnityEngine.Object.Destroy(flight.gameObject);
                return;
            }
            var particles = flight.GetComponent<ParticleSystem>();
            if (particles && particles.particleCount == 0)
            {
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                UnityEngine.Object.Destroy(flight.gameObject);
                return;
            }
            Finish(flight, type, flight.position, false);
        }

        public void Finish(Transform flight, byte type, Vector3 position, bool impact)
        {
            if (flight)
            {
                var emitter = flight.GetComponent<OriginalParticleEmitter>();
                if (emitter) emitter.Shutdown();
                else
                {
                    var ps = flight.GetComponent<ParticleSystem>();
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    UnityEngine.Object.Destroy(flight.gameObject, ps.main.startLifetime.constantMax);
                }
            }
            if (impact) Spawn(type, position, true);
        }

        public void Dispose()
        {
            if (glyphSprite) UnityEngine.Object.Destroy(glyphSprite.gameObject);
            if (glyphMaterial) UnityEngine.Object.Destroy(glyphMaterial);
            if (glyphMesh) UnityEngine.Object.Destroy(glyphMesh);
            foreach (var glyph in glyphs.Values)
                if (glyph?.Texture) UnityEngine.Object.Destroy(glyph.Texture);
            foreach (var texture in fallbackGlyphs.Values)
                if (texture) UnityEngine.Object.Destroy(texture);
            foreach (var material in materials.Values)
            {
                UnityEngine.Object.Destroy(material.mainTexture);
                UnityEngine.Object.Destroy(material);
            }
        }
    }
}
