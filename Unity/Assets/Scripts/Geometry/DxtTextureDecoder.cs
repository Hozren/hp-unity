using System;

namespace Hp2.Geometry
{
    /// <summary>
    /// Software BC1 (DXT1) and BC3 (DXT5) decoders. Used for the HD override
    /// packages so the same RGBA32 pipeline works on desktop and WebGL.
    /// The returned data is bottom-up, ready for Texture2D.SetPixelData.
    /// </summary>
    internal static class DxtTextureDecoder
    {
        public static byte[] DecodeDxt1(byte[] blocks, int width, int height) =>
            Decode(blocks, width, height, false);

        public static byte[] DecodeDxt5(byte[] blocks, int width, int height) =>
            Decode(blocks, width, height, true);

        private static byte[] Decode(byte[] blocks, int width, int height, bool dxt5)
        {
            if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            int blockCountX = (width + 3) / 4;
            int blockCountY = (height + 3) / 4;
            int blockBytes = dxt5 ? 16 : 8;
            if (blocks.Length < blockCountX * blockCountY * blockBytes)
                throw new ArgumentException("DXT data is shorter than the image", nameof(blocks));

            var pixels = new byte[checked(width * height * 4)];
            var color = new byte[4 * 4];
            var alpha = new byte[8];
            int offset = 0;
            for (int blockY = 0; blockY < blockCountY; blockY++)
            {
                for (int blockX = 0; blockX < blockCountX; blockX++)
                {
                    ulong alphaBits = 0;
                    if (dxt5)
                    {
                        int a0 = blocks[offset], a1 = blocks[offset + 1];
                        alpha[0] = (byte)a0;
                        alpha[1] = (byte)a1;
                        if (a0 > a1)
                        {
                            for (int i = 1; i <= 6; i++)
                                alpha[i + 1] = (byte)(((7 - i) * a0 + i * a1) / 7);
                        }
                        else
                        {
                            for (int i = 1; i <= 4; i++)
                                alpha[i + 1] = (byte)(((5 - i) * a0 + i * a1) / 5);
                            alpha[6] = 0;
                            alpha[7] = 255;
                        }
                        alphaBits = 0;
                        for (int i = 0; i < 6; i++)
                            alphaBits |= (ulong)blocks[offset + 2 + i] << (8 * i);
                    }

                    int colorOffset = offset + (dxt5 ? 8 : 0);
                    int c0 = blocks[colorOffset] | (blocks[colorOffset + 1] << 8);
                    int c1 = blocks[colorOffset + 2] | (blocks[colorOffset + 3] << 8);
                    Decode565(c0, out int r0, out int g0, out int b0);
                    Decode565(c1, out int r1, out int g1, out int b1);
                    SetColor(color, 0, r0, g0, b0, 255);
                    SetColor(color, 1, r1, g1, b1, 255);
                    if (dxt5 || c0 > c1)
                    {
                        SetColor(color, 2, (2 * r0 + r1) / 3, (2 * g0 + g1) / 3, (2 * b0 + b1) / 3, 255);
                        SetColor(color, 3, (r0 + 2 * r1) / 3, (g0 + 2 * g1) / 3, (b0 + 2 * b1) / 3, 255);
                    }
                    else
                    {
                        SetColor(color, 2, (r0 + r1) / 2, (g0 + g1) / 2, (b0 + b1) / 2, 255);
                        SetColor(color, 3, 0, 0, 0, 0);
                    }

                    uint colorBits = (uint)(blocks[colorOffset + 4]
                        | (blocks[colorOffset + 5] << 8)
                        | (blocks[colorOffset + 6] << 16)
                        | (blocks[colorOffset + 7] << 24));
                    for (int py = 0; py < 4; py++)
                    {
                        int y = blockY * 4 + py;
                        if (y >= height) break;
                        int dstY = height - 1 - y;
                        for (int px = 0; px < 4; px++)
                        {
                            int x = blockX * 4 + px;
                            if (x >= width) continue;
                            int colorIndex = (int)((colorBits >> (py * 8 + px * 2)) & 3u);
                            int dst = (dstY * width + x) * 4;
                            pixels[dst] = color[colorIndex * 4];
                            pixels[dst + 1] = color[colorIndex * 4 + 1];
                            pixels[dst + 2] = color[colorIndex * 4 + 2];
                            pixels[dst + 3] = dxt5
                                ? alpha[(int)((alphaBits >> (py * 4 + px) * 3) & 7u)]
                                : color[colorIndex * 4 + 3];
                        }
                    }
                    offset += blockBytes;
                }
            }
            return pixels;
        }

        private static void SetColor(byte[] color, int index, int r, int g, int b, int a)
        {
            int at = index * 4;
            color[at] = (byte)r;
            color[at + 1] = (byte)g;
            color[at + 2] = (byte)b;
            color[at + 3] = (byte)a;
        }

        private static void Decode565(int value, out int r, out int g, out int b)
        {
            int r5 = (value >> 11) & 31;
            int g6 = (value >> 5) & 63;
            int b5 = value & 31;
            r = (r5 << 3) | (r5 >> 2);
            g = (g6 << 2) | (g6 >> 4);
            b = (b5 << 3) | (b5 >> 2);
        }
    }
}
