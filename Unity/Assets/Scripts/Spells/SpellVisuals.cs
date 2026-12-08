using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Dialogue;
using Hp2.Geometry;
using Hp2.Packages;
using UnityEngine;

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
        private UnrealPackage particles, classes, shapes;
        private SurfaceTextures particleImages, shapeImages;
        private readonly Dictionary<int, Material> materials = new Dictionary<int, Material>();
        private readonly Dictionary<string, Effect> effects = new Dictionary<string, Effect>();
        private readonly Dictionary<byte, Texture2D> glyphs = new Dictionary<byte, Texture2D>();

        public SpellVisuals(UnrealPackage map, Transform owner)
        {
            root = owner;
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

        public void DrawGlyph(byte type, Vector2 center)
        {
            if (!glyphs.TryGetValue(type, out var texture))
            {
                if (shapes == null)
                {
                    shapes = UnrealPackage.Open(Path.Combine(dataRoot, "Textures", "SpellShapes.utx"));
                    shapeImages = new SurfaceTextures(shapes);
                }
                var name = "SPS" + Name(type);
                int i = Array.FindIndex(shapes.Exports, e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
                if (i >= 0) texture = Texture(shapeImages.Read(i + 1, true));
                glyphs.Add(type, texture);
            }
            if (!texture)
            {
                DrawFallbackGlyph(center, type);
                return;
            }
            float size = Mathf.Clamp(Screen.height * .077f, 28, 72);
            GUI.DrawTextureWithTexCoords(new Rect(center.x - size/2, center.y - size/2, size, size), texture, new Rect(0, 1, 1, -1));
        }

        private static void DrawFallbackGlyph(Vector2 center, byte type)
        {
            float size = Mathf.Clamp(Screen.height * .077f, 28, 72) * (1f + .06f * Mathf.Sin(Time.time * 7f));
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

        private Effect ReadEffect(byte type, bool impact, string particleClass)
        {
            string name = Name(type);
            if (name == null) return null;
            string key = particleClass == null ? name + (impact ? "_hit" : "_fly") : "class:" + particleClass;
            if (effects.TryGetValue(key, out var saved)) return saved;
            if (particles == null)
            {
                classes = UnrealPackage.Open(Path.Combine(dataRoot, "System", "hgame.u"));
                particles = UnrealPackage.Open(Path.Combine(dataRoot, "System", "HPParticle.u"));
                particleImages = new SurfaceTextures(particles);
            }
            var spell = Array.Find(classes.Exports, e => e.ClassIndex == 0 && e.Name.Equals("spell" + name, StringComparison.OrdinalIgnoreCase));
            string property = impact ? "fxHitParticleEffectClass" : "fxFlyParticleEffectClass";
            Effect effect = null;
            if (particleClass == null && TaggedDefaults.TryObject(classes, spell, property, out int fx)) particleClass = classes.ObjectName(fx);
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

        internal Transform SwordCharge(Vector3 position) => Spawn(SpellInteraction.SwordEffect, position, false, "SwordBlade2FX");

        private Transform Spawn(byte type, Vector3 position, bool hit, string particleClass = null)
        {
            var effect = ReadEffect(type, hit, particleClass);
            if (effect == null) return null;
            var host = new GameObject(effect.Name);
            host.transform.SetParent(root, true);
            host.transform.position = position;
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
            ps.Emit(1);
            if (hit) UnityEngine.Object.Destroy(host, main.duration + Mathf.Max(effect.Life.x, effect.Life.y));
            return host.transform;
        }

        public Transform CreateProjectile(byte type, Vector3 position)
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
            if (phrase != 0)
            {
                var dialogue = DialoguePlayback.GetOrCreate(root.gameObject, dataRoot);
                dialogue.TryStart("PC_Hry_SpellCast_0" + phrase + (char)('a' + UnityEngine.Random.Range(0, 3)), out _);
            }
            return Spawn(type, position, false);
        }

        public void Finish(Transform flight, byte type, Vector3 position, bool impact)
        {
            if (flight)
            {
                var ps = flight.GetComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                UnityEngine.Object.Destroy(flight.gameObject, ps.main.startLifetime.constantMax);
            }
            if (impact) Spawn(type, position, true);
        }

        public void Dispose()
        {
            foreach (var texture in glyphs.Values) if (texture) UnityEngine.Object.Destroy(texture);
            foreach (var material in materials.Values)
            {
                UnityEngine.Object.Destroy(material.mainTexture);
                UnityEngine.Object.Destroy(material);
            }
        }
    }
}
