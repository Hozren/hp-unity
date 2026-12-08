using System;
using System.IO;
using Hp2.Geometry;
using UnityEngine;

namespace Hp2.Player
{
    internal sealed class CursorFireTexture : IDisposable
    {
        private const int Blaze = 4;
        private const int TicksPerSecond = 30;
        private const int MaxSparks = 256;

        private struct Particle
        {
            internal Vector2 Position, Velocity;
            internal int Heat, Age, Lifetime;
        }

        private readonly SurfaceTextures.FireSpark[] emitters;
        private readonly Color32[] palette;
        private readonly Color32[] pixels;
        private readonly byte[] heat;
        private readonly Particle[] particles = new Particle[MaxSparks];
        private readonly System.Random random = new System.Random(8401);
        private readonly Texture2D texture;
        private int tick = -1, particleCount;

        internal CursorFireTexture(SurfaceTextures decoder, int reference)
        {
            var fire = decoder.ReadFire(reference);
            emitters = Array.FindAll(fire.Sparks, spark => spark.Type == Blaze);
            if (emitters.Length == 0) throw new InvalidDataException("WandSpark has no Blaze emitters");
            palette = new Color32[256];
            for (int i = 1; i < palette.Length; i++)
            {
                int start = i * 4;
                int red = fire.Palette[start], green = fire.Palette[start + 1], blue = fire.Palette[start + 2];
                int intensity = Mathf.Max(red, Mathf.Max(green, blue));
                if (intensity == 0) continue;
                palette[i] = new Color32((byte)(red * 255 / intensity), (byte)(green * 255 / intensity),
                    (byte)(blue * 255 / intensity), (byte)intensity);
            }

            texture = new Texture2D(fire.Width, fire.Height, TextureFormat.RGBA32, false)
            {
                name = "WandSpark",
                wrapMode = TextureWrapMode.Clamp
            };
            pixels = new Color32[fire.Width * fire.Height];
            heat = new byte[pixels.Length];
        }

        internal Texture2D Frame(float unscaledTime)
        {
            int requested = Mathf.FloorToInt(unscaledTime * TicksPerSecond);
            if (requested == tick) return texture;
            int steps = Mathf.Clamp(requested - tick, 1, 8);
            for (int i = 0; i < steps; i++) Advance();
            tick = requested;

            Array.Clear(heat, 0, heat.Length);
            foreach (var emitter in emitters)
                Plot(emitter.X, emitter.Y, emitter.Heat * (3 + random.Next(3)) / 6);
            for (int i = 0; i < particleCount; i++)
            {
                var particle = particles[i];
                int intensity = particle.Heat * (particle.Lifetime - particle.Age) / particle.Lifetime;
                Plot(Mathf.RoundToInt(particle.Position.x), Mathf.RoundToInt(particle.Position.y), intensity);
                var trail = particle.Position - particle.Velocity;
                Plot(Mathf.RoundToInt(trail.x), Mathf.RoundToInt(trail.y), intensity / 2);
            }

            for (int i = 0; i < pixels.Length; i++) pixels[i] = palette[heat[i]];
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }

        private void Advance()
        {
            for (int i = particleCount - 1; i >= 0; i--)
            {
                ref var particle = ref particles[i];
                if (++particle.Age >= particle.Lifetime) particle = particles[--particleCount];
                else particle.Position += particle.Velocity;
            }
            foreach (var emitter in emitters)
            {
                if (particleCount == particles.Length) break;
                if (random.Next(3) == 0) continue;
                float angle = (float)random.NextDouble() * 2f * Mathf.PI;
                float speed = .75f + (float)random.NextDouble() * 1.25f;
                particles[particleCount++] = new Particle
                {
                    Position = new Vector2(emitter.X, emitter.Y),
                    Velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed,
                    Heat = emitter.Heat,
                    Lifetime = random.Next(5, 13)
                };
            }
        }

        private void Plot(int x, int y, int intensity)
        {
            if ((uint)x >= (uint)texture.width || (uint)y >= (uint)texture.height) return;
            int index = y * texture.width + x;
            if (intensity > heat[index]) heat[index] = (byte)intensity;
        }

        public void Dispose() => UnityEngine.Object.Destroy(texture);
    }
}
