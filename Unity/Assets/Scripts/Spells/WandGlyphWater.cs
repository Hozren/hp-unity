using System;
using Hp2.Geometry;
using Hp2.Packages;

namespace Hp2.Spells
{
    // Fire.dll WaterRedrawDrops (0x7E00), CalculateWater (0x63D0) and
    // ApplyWetTexture (0x7710). All seven campaign glyphs use 64x64 type-2 WetTextures.
    internal sealed class WandGlyphWater
    {
        private const int Width = 64, Half = Width / 2;
        private static readonly int[] DropDepth = CreateDropTable();
        private readonly byte[] source, depth = new byte[Half * Width];
        private readonly byte[] phase, step, x, y;
        private readonly byte waveAmp;
        private readonly float fastInterval, slowInterval;
        private readonly bool still;
        private bool odd;
        private float elapsed;
        private double lastDraw;
        internal byte[] Pixels { get; } = new byte[Width * Width * 4];

        internal static WandGlyphWater Read(UnrealPackage package, PackageExport wet,
            SurfaceImage source, bool noFractalAnim)
        {
            if (wet == null || source.Width != Width || source.Height != Width ||
                !TaggedDefaults.TryInt(package, wet, "NumDrops", out int count) || count <= 0 || count > 256)
                return null;
            byte amp = 128, prime = 0;
            TaggedDefaults.TryByte(package, wet, "WaveAmp", ref amp);
            TaggedDefaults.TryByte(package, wet, "PrimeCount", ref prime);
            TaggedDefaults.TryFloat(package, wet, "MinFrameRate", out float minRate);
            TaggedDefaults.TryFloat(package, wet, "MaxFrameRate", out float maxRate);
            var drops = new byte[count][];
            for (int i = 0; i < drops.Length; i++)
                if (!TaggedDefaults.TryStruct(package, wet, "Drops", "ADrop", i, out drops[i]) ||
                    drops[i].Length != 8 || drops[i][0] != 2 || drops[i][2] >= Half || drops[i][3] >= Half)
                    return null;
            return new WandGlyphWater(source.Rgba, drops, amp, prime, minRate, maxRate, noFractalAnim);
        }

        private WandGlyphWater(byte[] source, byte[][] drops, byte amplitude, byte prime,
            float minRate, float maxRate, bool noFractalAnim)
        {
            this.source = source;
            waveAmp = amplitude;
            still = noFractalAnim;
            fastInterval = maxRate > 0f ? 1f / Clamp(maxRate, .1f, 100f) : 0f;
            slowInterval = 1f / Clamp(minRate, .1f, 100f);
            phase = new byte[drops.Length];
            step = new byte[drops.Length];
            x = new byte[drops.Length];
            y = new byte[drops.Length];
            for (int i = 0; i < drops.Length; i++)
            {
                phase[i] = drops[i][1];
                x[i] = drops[i][2];
                y[i] = drops[i][3];
                step[i] = drops[i][7];
            }

            for (int i = 0; i < depth.Length; i++) depth[i] = 128;
            int count = noFractalAnim ? Math.Max(48, (int)prime) : prime;
            for (int i = 0; i < count; i++) Step(i == count - 1);
        }

        internal bool Advance(double now)
        {
            if (still || now <= lastDraw) return false;
            elapsed += (float)(now - lastDraw);
            lastDraw = now;
            if (elapsed < fastInterval) return false;
            Step(true);
            elapsed = Clamp(elapsed - slowInterval, 0f, slowInterval);
            return true;
        }

        private void Step(bool render)
        {
            for (int i = 0; i < phase.Length; i++)
            {
                phase[i] = unchecked((byte)(phase[i] + step[i]));
                int index = y[i] * Width + x[i];
                depth[index] = depth[index + Half] = (byte)DropDepth[phase[i]];
            }

            odd = !odd;
            int shift = odd ? 1 : 0;
            int sourceField = odd ? 0 : Half;
            int targetField = Half - sourceField;
            int Sample(int sx, int sy) => depth[(sy & (Half - 1)) * Width + sourceField + (sx & (Half - 1))];

            for (int gy = 0; gy < Half; gy++)
            {
                int sy = gy + shift;
                int row = gy * Width + targetField;
                for (int gx = 0; gx < Half; gx++)
                {
                    int sx = gx + shift;
                    int current = Sample(sx, sy), above = Sample(sx, sy - 1);
                    int left = Sample(sx - 1, sy), upperLeft = Sample(sx - 1, sy - 1);
                    int sum = current + above + left + upperLeft - 2 * depth[row + gx];
                    // Constructor's 1536-byte lookup at offset 0xDAC.
                    depth[row + gx] = (byte)Clamp((sum + 512) / 2 - 256 + (sum < 256 ? 1 : 0), 0, 255);
                    if (!render) continue;
                    int a = current - Sample(sx - 2, sy);
                    int b = above - Sample(sx - 2, sy - 1);
                    int c = left - Sample(sx - 3, sy);
                    int d = upperLeft - Sample(sx - 3, sy - 1);
                    int outputX = 2 * gx + shift, outputY = 2 * gy + shift;
                    Write(outputX, outputY, 2 * a);
                    Write(outputX - 1, outputY, a + c);
                    Write(outputX, outputY - 1, a + b);
                    Write(outputX - 1, outputY - 1, (a + b + c + d) / 2);
                }
            }
        }

        private void Write(int px, int py, int gradient)
        {
            // Offset table at 0xB720. The displacement wraps within the same source row.
            int offset = Clamp((gradient + 1) * waveAmp / 512, -128, 127);
            int row = (py & (Width - 1)) * Width;
            int src = (row + ((px + offset) & (Width - 1))) * 4;
            int dest = (row + (px & (Width - 1))) * 4;
            Pixels[dest] = source[src];
            Pixels[dest + 1] = source[src + 1];
            Pixels[dest + 2] = source[src + 2];
            Pixels[dest + 3] = 255;
        }

        private static float Clamp(float value, float min, float max) => Math.Max(min, Math.Min(max, value));
        private static int Clamp(int value, int min, int max) => Math.Max(min, Math.Min(max, value));

        private static int[] CreateDropTable()
        {
            var table = new int[256];
            for (int i = 0; i < table.Length; i++)
            {
                float phase = i * (1f / 256f) * (2f * (float)Math.PI);
                var sine = (float)(Math.Sin(phase) * 127.5 + 127.44999694824219);
                table[i] = 64 + ((int)Math.Round(sine) >> 1);
            }
            return table;
        }
    }
}
