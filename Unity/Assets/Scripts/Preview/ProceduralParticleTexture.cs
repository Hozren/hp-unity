using System;
using System.Collections.Generic;
using Hp2.Geometry;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class ProceduralParticleTexture
    {
        // Authored spark types in Fire.dll and the transient types they spawn.
        private const int Blaze = 4, Wheel = 26, Wander = 27;
        private const int Fading = 32, Turning = 39, Wavering = 43;

        private struct Spark
        {
            internal int type, heat, x, y, a, b, c, d;
        }

        private static readonly int[] Sine = CreateSineTable();
        private readonly List<OriginalParticleEmitter> emitters = new List<OriginalParticleEmitter>();
        private readonly List<Spark> sparks;
        private readonly byte[] grid, firstRow, heatTable = new byte[1024];
        private readonly Color32[] palette = new Color32[256], pixels;
        private readonly System.Random random;
        private readonly int width, height, xMask, yMask, limit;
        private readonly bool rising;
        private readonly float maxInterval, minInterval;
        private float elapsed;

        internal Texture2D Texture { get; }
        internal int Frame { get; private set; }
        internal IReadOnlyList<OriginalParticleEmitter> Emitters => emitters;
        internal void AddEmitter(OriginalParticleEmitter emitter) => emitters.Add(emitter);
        internal uint Fingerprint
        {
            get
            {
                unchecked
                {
                    uint hash = 2166136261u;
                    foreach (byte value in grid) hash = (hash ^ value) * 16777619u;
                    return hash;
                }
            }
        }

        internal static bool Supports(SurfaceTextures.FireImage fire) =>
            fire.Sparks.Length != 0 && (fire.Width & (fire.Width - 1)) == 0 && (fire.Height & (fire.Height - 1)) == 0 &&
            Array.TrueForAll(fire.Sparks, spark => spark.Type is Blaze or Wheel or Wander);

        internal ProceduralParticleTexture(SurfaceTextures.FireImage fire)
        {
            width = fire.Width;
            height = fire.Height;
            xMask = width - 1;
            yMask = height - 1;
            rising = fire.Rising;
            limit = Mathf.Clamp(fire.SparksLimit, 4, 8192);
            random = new System.Random(fire.Offset);
            float nativeSecond = 1.0001f;
            maxInterval = fire.MaxFrameRate > 0 ? nativeSecond / Mathf.Clamp(fire.MaxFrameRate, .1f, 100f) : 0;
            minInterval = nativeSecond / Mathf.Clamp(fire.MinFrameRate, .1f, 100f);
            sparks = new List<Spark>(limit);
            foreach (var spark in fire.Sparks)
            {
                if (sparks.Count == limit) break;
                sparks.Add(new Spark
                {
                    type = spark.Type, heat = spark.Heat, x = spark.X & xMask, y = spark.Y & yMask,
                    a = spark.A, b = spark.B, c = spark.C, d = spark.D
                });
            }
            grid = new byte[width * height];
            firstRow = new byte[width];
            pixels = new Color32[grid.Length];
            for (int i = 0; i < heatTable.Length; i++)
                heatTable[i] = (byte)Mathf.Clamp(i * .25f + 1f - (255 - fire.RenderHeat) * .0625f, 0, 255);
            for (int i = 1; i < palette.Length; i++)
            {
                int start = i * 4;
                palette[i] = new Color32(fire.Palette[start], fire.Palette[start + 1], fire.Palette[start + 2],
                    fire.AlphaBlend ? fire.Palette[start + 3] : (byte)255);
            }
            Texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = fire.Name };
            for (int i = 0; i < fire.PrimeCount; i++) Simulate();
            Draw();
        }

        internal void Update(float dt)
        {
            if (dt <= 0) return;
            bool active = false;
            for (int i = emitters.Count - 1; i >= 0; i--)
            {
                var emitter = emitters[i];
                if (!emitter) emitters.RemoveAt(i);
                else if (emitter.isActiveAndEnabled && emitter.LiveCount > 0) active = true;
            }
            if (!active) return;
            elapsed += dt;
            if (elapsed < maxInterval) return;
            Simulate();
            Draw();
            elapsed = Mathf.Clamp(elapsed - minInterval, 0, minInterval);
        }

        private static int[] CreateSineTable()
        {
            var sine = new int[256];
            for (int i = 0; i < sine.Length; i++)
                sine[i] = Mathf.RoundToInt((float)(Math.Sin(i * (1f / 256f) * (2f * Mathf.PI)) * 127.5 + 127.45)) - 128;
            return sine;
        }

        private int RandomByte() => random.Next(256);

        private void Move(ref Spark spark, int dx, int dy)
        {
            if ((RandomByte() & 127) < Mathf.Abs(dx)) spark.x = (spark.x + Math.Sign(dx)) & xMask;
            if ((RandomByte() & 127) < Mathf.Abs(dy)) spark.y = (spark.y + Math.Sign(dy)) & yMask;
        }

        private void Simulate()
        {
            for (int i = 0; i < sparks.Count; i++)
            {
                Spark spark = sparks[i];
                switch (spark.type)
                {
                    case Blaze:
                        if (sparks.Count < limit && RandomByte() < 128)
                            sparks.Add(new Spark { type = Fading, heat = spark.heat, x = spark.x, y = spark.y,
                                a = RandomByte(), b = RandomByte() });
                        break;
                    case Wheel:
                        if (sparks.Count < limit)
                            sparks.Add(new Spark { type = Turning, heat = spark.heat, x = spark.x, y = spark.y,
                                b = spark.a, c = spark.b, d = spark.d });
                        spark.a = (spark.a + spark.c) & 255;
                        break;
                    case Wander:
                        if (RandomByte() < 20 && sparks.Count < limit)
                            sparks.Add(new Spark { type = Wavering, heat = spark.heat,
                                x = (spark.x + (RandomByte() & 31)) & xMask,
                                y = (spark.y + (RandomByte() & 31)) & yMask,
                                a = RandomByte(), c = spark.c, d = RandomByte() });
                        if ((RandomByte() & 15) == 15) spark.x = (spark.x + (RandomByte() & 15) - 7) & xMask;
                        if ((RandomByte() & 15) == 15) spark.y = (spark.y + (RandomByte() & 15) - 7) & yMask;
                        break;
                    case Fading:
                        spark.heat -= 5;
                        if (spark.heat < 0) { Remove(i); continue; }
                        grid[spark.x + spark.y * width] = (byte)spark.heat;
                        Move(ref spark, (sbyte)spark.a, (sbyte)spark.b);
                        break;
                    case Turning:
                        if (--spark.c < 0) { Remove(i); continue; }
                        grid[spark.x + spark.y * width] = (byte)spark.heat;
                        int phase = spark.b;
                        int next = (spark.a | (phase << 8)) + (spark.d << 4);
                        spark.a = next & 255;
                        spark.b = (next >> 8) & 255;
                        Move(ref spark, Sine[(phase + 64) & 255], Sine[phase]);
                        break;
                    case Wavering:
                        if (--spark.c < 0) { Remove(i); continue; }
                        grid[spark.x + spark.y * width] = (byte)spark.heat;
                        spark.a = (spark.a + 7) & 255;
                        int wave = spark.a & 127;
                        int angle = (spark.d + Mathf.Min(wave, 127 - wave)) & 255;
                        Move(ref spark, unchecked((sbyte)(Sine[angle] + 1)), unchecked((sbyte)(Sine[(angle + 64) & 255] + 1)));
                        break;
                }
                sparks[i] = spark;
            }
            DiffuseHeat();
            Frame++;
        }

        private void Remove(int index)
        {
            sparks[index] = sparks[sparks.Count - 1];
            sparks.RemoveAt(sparks.Count - 1);
        }

        private void DiffuseHeat()
        {
            // Native FireTexture diffuses in place, with wrapped rows and columns.
            if (!rising) Array.Copy(grid, firstRow, width);
            for (int y = 0; y < height; y++)
            {
                int output = y * width;
                int from = rising ? ((y + 1) & yMask) * width : output;
                int lower = ((y + (rising ? 2 : 1)) & yMask) * width;
                for (int x = 0; x < width; x++)
                {
                    int below = !rising && y == yMask ? firstRow[x] : grid[lower + x];
                    int sum = grid[from + x] + grid[from + ((x - 1) & xMask)] +
                        grid[from + ((x + 1) & xMask)] + below;
                    grid[output + x] = heatTable[sum];
                }
            }
        }

        private void Draw()
        {
            for (int i = 0; i < pixels.Length; i++) pixels[i] = palette[grid[i]];
            Texture.SetPixels32(pixels);
            Texture.Apply(false, false);
        }
    }
}
