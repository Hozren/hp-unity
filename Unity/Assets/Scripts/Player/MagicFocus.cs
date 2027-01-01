using System.Collections.Generic;
using UnityEngine;

namespace Hp2.Player
{
    /// <summary>
    /// Soft violet selection light. Icons get a halo that follows their alpha
    /// silhouette and is drawn underneath the icon, so no rectangular frame is
    /// ever visible. Buttons and cards get a rounded halo drawn outside the
    /// outer edge of the whole control. Both react to keyboard focus and to
    /// the mouse pointer.
    /// </summary>
    internal static class MagicFocus
    {
        private const int Size = 128;
        private const int Margin = 16;
        private const int RoundedSize = 64;
        private const int RoundedBorder = 12;
        private const float RoundedRadius = 10f;

        private static readonly Dictionary<int, Texture2D> silhouettes = new Dictionary<int, Texture2D>();
        private static Texture2D rounded, sparkle;
        private static GUIStyle roundedStyle;

        /// <summary>Halo following the icon's alpha, drawn below the icon.</summary>
        internal static void Silhouette(Rect rect, Texture2D shape, float strength = 1f, float haloScale = 1f,
            bool flipY = false)
        {
            if (!shape || Event.current.type != EventType.Repaint || rect.width <= 0f || rect.height <= 0f) return;
            int id = shape.GetInstanceID();
            if (!silhouettes.TryGetValue(id, out var glow))
            {
                glow = BuildSilhouette(shape);
                silhouettes[id] = glow;
            }
            if (!glow)
            {
                Rounded(rect, Mathf.Max(6f, Mathf.Min(rect.width, rect.height) * .22f * haloScale), strength);
                return;
            }
            float side = Mathf.Max(rect.width, rect.height);
            float extra = side * Margin / (Size - Margin * 2f) * haloScale;
            var area = new Rect(rect.center.x - side * .5f - extra, rect.center.y - side * .5f - extra,
                side + extra * 2f, side + extra * 2f);
            Draw(glow, area, strength, flipY);
        }

        /// <summary>Rounded halo around the whole control, outside its outer edge.</summary>
        internal static void Rounded(Rect bounds, float spread = 10f, float strength = 1f)
        {
            if (Event.current.type != EventType.Repaint) return;
            EnsureRounded();
            DrawRounded(new Rect(bounds.x - spread, bounds.y - spread,
                bounds.width + spread * 2f, bounds.height + spread * 2f), strength);
        }

        /// <summary>Radial twinkles around an icon; they never form a frame.</summary>
        internal static void Sparkles(Rect rect, float strength = 1f)
        {
            if (Event.current.type != EventType.Repaint) return;
            EnsureSparkle();
            float time = Time.unscaledTime;
            Color previous = GUI.color;
            Vector2 center = rect.center;
            float rx = rect.width * .64f, ry = rect.height * .64f;
            for (int i = 0; i < 9; i++)
            {
                float angle = i * 2.399963f + .6f;
                float wobble = .9f + .1f * Mathf.Sin(time * .7f + i * 1.9f);
                float pulse = .5f + .5f * Mathf.Sin(time * 1.9f + i * 2.3f);
                float size = 3f + 4f * pulse;
                float x = center.x + Mathf.Cos(angle) * rx * wobble;
                float y = center.y + Mathf.Sin(angle) * ry * wobble;
                GUI.color = new Color(.93f, .83f, 1f, (.2f + .55f * pulse) * strength);
                GUI.DrawTexture(new Rect(x - size * .5f, y - size * .5f, size, size), sparkle);
            }
            GUI.color = previous;
        }

        private static void Draw(Texture2D texture, Rect area, float strength, bool flipY = false)
        {
            float breathe = .82f + .18f * Mathf.Sin(Time.unscaledTime * 2.4f);
            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, breathe * strength);
            if (flipY) GUI.DrawTextureWithTexCoords(area, texture, new Rect(0f, 1f, 1f, -1f));
            else GUI.DrawTexture(area, texture, ScaleMode.StretchToFill, true);
            GUI.color = previous;
        }

        private static void DrawRounded(Rect area, float strength)
        {
            float breathe = .82f + .18f * Mathf.Sin(Time.unscaledTime * 2.4f);
            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, breathe * strength);
            GUI.Box(area, GUIContent.none, roundedStyle);
            GUI.color = previous;
        }

        private static Texture2D BuildSilhouette(Texture2D source)
        {
            try
            {
                Color32[] src = source.GetPixels32();
                int sw = source.width, sh = source.height;
                if (sw <= 0 || sh <= 0) return null;
                const int inner = Size - Margin * 2;
                float scale = inner / (float)Mathf.Max(sw, sh);
                int dw = Mathf.Max(1, Mathf.RoundToInt(sw * scale));
                int dh = Mathf.Max(1, Mathf.RoundToInt(sh * scale));
                int ox = (Size - dw) / 2, oy = (Size - dh) / 2;
                var alpha = new float[Size * Size];
                int covered = 0, total = 0;
                for (int y = 0; y < dh; y++)
                {
                    int sy = Mathf.Min(sh - 1, (int)((y + .5f) * sh / dh));
                    for (int x = 0; x < dw; x++)
                    {
                        int sx = Mathf.Min(sw - 1, (int)((x + .5f) * sw / dw));
                        int a = src[sy * sw + sx].a;
                        alpha[(oy + y) * Size + ox + x] = a / 255f;
                        total++;
                        if (a > 8) covered++;
                    }
                }
                // A fully opaque square has no silhouette to follow; the caller
                // will use the rounded glow instead. Almost-opaque signs (a
                // checkbox or a slider knob with transparent rounded corners)
                // still have a useful outline.
                if (total == 0 || covered < total * .02f || covered >= total - 1) return null;
                BoxBlur(alpha, 5);
                BoxBlur(alpha, 5);
                var pixels = new Color[Size * Size];
                for (int i = 0; i < pixels.Length; i++)
                {
                    float a = Mathf.Clamp01(alpha[i] * 1.2f);
                    float t = Mathf.Clamp01(alpha[i] * 1.35f);
                    Color color = Color.Lerp(new Color(.42f, .20f, .95f), new Color(.88f, .72f, 1f), t);
                    color.a = a;
                    pixels[i] = color;
                }
                var glow = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
                };
                glow.SetPixels(pixels);
                glow.Apply();
                return glow;
            }
            catch (UnityException)
            {
                return null;
            }
        }

        private static void BoxBlur(float[] values, int radius)
        {
            var temp = new float[values.Length];
            float norm = 1f / (radius * 2 + 1);
            for (int y = 0; y < Size; y++)
            {
                float sum = 0f;
                for (int x = -radius; x <= radius; x++) sum += values[y * Size + Mathf.Clamp(x, 0, Size - 1)];
                for (int x = 0; x < Size; x++)
                {
                    temp[y * Size + x] = sum * norm;
                    sum += values[y * Size + Mathf.Clamp(x + radius + 1, 0, Size - 1)];
                    sum -= values[y * Size + Mathf.Clamp(x - radius, 0, Size - 1)];
                }
            }
            for (int x = 0; x < Size; x++)
            {
                float sum = 0f;
                for (int y = -radius; y <= radius; y++) sum += temp[Mathf.Clamp(y, 0, Size - 1) * Size + x];
                for (int y = 0; y < Size; y++)
                {
                    values[y * Size + x] = sum * norm;
                    sum += temp[Mathf.Clamp(y + radius + 1, 0, Size - 1) * Size + x];
                    sum -= temp[Mathf.Clamp(y - radius, 0, Size - 1) * Size + x];
                }
            }
        }

        private static void EnsureRounded()
        {
            if (rounded) return;
            var pixels = new Color[RoundedSize * RoundedSize];
            float half = RoundedSize * .5f;
            for (int y = 0; y < RoundedSize; y++)
                for (int x = 0; x < RoundedSize; x++)
                {
                    float px = x + .5f - half, py = y + .5f - half;
                    float ax = Mathf.Abs(px) - (half - RoundedRadius);
                    float ay = Mathf.Abs(py) - (half - RoundedRadius);
                    float outside = Mathf.Sqrt(Mathf.Max(ax, 0f) * Mathf.Max(ax, 0f) +
                                               Mathf.Max(ay, 0f) * Mathf.Max(ay, 0f)) +
                                    Mathf.Min(Mathf.Max(ax, ay), 0f) - RoundedRadius;
                    float inside = -outside;
                    float t = Mathf.Clamp01(inside / (RoundedBorder * .8f));
                    t = t * t * (3f - 2f * t);
                    Color color = Color.Lerp(new Color(.46f, .24f, .96f), new Color(.88f, .72f, 1f), t);
                    color.a = t;
                    pixels[y * RoundedSize + x] = color;
                }
            rounded = new Texture2D(RoundedSize, RoundedSize, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            rounded.SetPixels(pixels);
            rounded.Apply();
            roundedStyle = new GUIStyle
            {
                border = new RectOffset(RoundedBorder, RoundedBorder, RoundedBorder, RoundedBorder),
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0)
            };
            roundedStyle.normal.background = rounded;
        }

        private static void EnsureSparkle()
        {
            if (sparkle) return;
            const int sparkSize = 32;
            sparkle = new Texture2D(sparkSize, sparkSize, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            var stars = new Color[sparkSize * sparkSize];
            for (int y = 0; y < sparkSize; y++)
                for (int x = 0; x < sparkSize; x++)
                {
                    float dx = (x + .5f) / sparkSize - .5f;
                    float dy = (y + .5f) / sparkSize - .5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                    float core = Mathf.Exp(-r * r * 14f);
                    float cross = Mathf.Max(0f, 1f - Mathf.Abs(dx) * 16f) * Mathf.Max(0f, 1f - Mathf.Abs(dy) * 3.2f) +
                                  Mathf.Max(0f, 1f - Mathf.Abs(dy) * 16f) * Mathf.Max(0f, 1f - Mathf.Abs(dx) * 3.2f);
                    stars[y * sparkSize + x] = new Color(.94f, .84f, 1f, Mathf.Clamp01(core + cross * .85f));
                }
            sparkle.SetPixels(stars);
            sparkle.Apply();
        }
    }
}
