using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hp2.Actors;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Geometry
{
    public sealed class BspLighting : IDisposable
    {
        private readonly BspWorld world;
        private readonly RectInt[] tiles;
        private readonly Texture2D atlas;
        internal Texture2D Atlas => atlas;

        public BspLighting(UnrealPackage package, BspWorld bsp, int disabledLight = 0)
        {
            world = bsp;
            var maps = world.LightMaps;
            tiles = new RectInt[maps.Length];
            var settings = new MapLightSettings(package);
            var actors = new Dictionary<int, ActorProperties>();
            foreach (int reference in world.LightActors.Concat(world.ZoneActors).Distinct())
                if (reference > 0 && reference != disabledLight) actors.Add(reference, settings.Read(package.Exports[reference - 1]));
            var level = Array.Find(package.Exports, e => package.ClassName(e) == "LevelInfo");
            var levelProperties = level != null ? settings.Read(level) : new ActorProperties();
            var ambient = new Color[world.ZoneActors.Length];
            for (int i = 0; i < ambient.Length; i++)
            {
                ActorProperties zone;
                if (!actors.TryGetValue(world.ZoneActors[i], out zone)) zone = levelProperties;
                ambient[i] = LightPalette.Color(zone.AmbientHue, zone.AmbientSaturation, zone.AmbientBrightness) * .5f;
            }

            int area = 4, widest = 2;
            var surfaces = new int[maps.Length];
            var zones = new int[maps.Length];
            for (int i = 0; i < surfaces.Length; i++) surfaces[i] = -1;
            foreach (var node in bsp.Nodes)
            {
                if (node.VertexCount < 3) continue;
                var surface = bsp.Surfaces[node.Surface];
                if (!surface.IsVisible || (surface.Flags & 0x400000u) != 0) continue;
                int index = surface.LightMap;
                if ((uint)index >= maps.Length || surfaces[index] >= 0) continue;
                var map = maps[index];
                if (map.Width <= 0 || map.Height <= 0) continue;
                surfaces[index] = node.Surface;
                zones[index] = node.FrontZone;
                area += (map.Width + 2) * (map.Height + 2);
                widest = Math.Max(widest, map.Width + 2);
            }
            int width = Mathf.NextPowerOfTwo(Math.Max(widest, Mathf.CeilToInt(Mathf.Sqrt(area))));
            int x = 0, y = 2, row = 0;
            var ordered = Enumerable.Range(0, maps.Length).Where(i => surfaces[i] >= 0).OrderByDescending(i => maps[i].Height).ToArray();
            foreach (int i in ordered)
            {
                var map = maps[i];
                if (x + map.Width + 2 > width) { x = 0; y += row; row = 0; }
                tiles[i] = new RectInt(x + 1, y + 1, map.Width, map.Height);
                x += map.Width + 2;
                row = Math.Max(row, map.Height + 2);
            }
            int height = Mathf.NextPowerOfTwo(y + row);
            var pixels = new Color32[width * height];
            pixels[0] = new Color32(128, 128, 128, 255);
            void BakeTile(int index)
            {
                int zone = zones[index];
                Bake(index, bsp.Surfaces[surfaces[index]], (uint)zone < ambient.Length ? ambient[zone] : Color.black,
                     actors, levelProperties.LevelBrightness, pixels, width);
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            foreach (int index in ordered) BakeTile(index);
#else
            Parallel.ForEach(ordered, BakeTile);
#endif
            atlas = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
                { name = "BSP lightmap", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            atlas.SetPixels32(pixels);
            atlas.Apply(false, true);
            Debug.Log($"BSP lighting: {ordered.Length} mapped surfaces, {width}x{height} atlas, {world.LightBits.Length} shadow bytes");
        }

        private static Vector3 Axis(BspVector v) => new Vector3(v.Y, v.Z, v.X);

        private void Bake(int index, BspSurface surface, Color ambient, Dictionary<int, ActorProperties> actors,
            float levelBrightness, Color32[] pixels, int atlasWidth)
        {
            var map = world.LightMaps[index];
            var normal = Axis(world.Vectors[surface.Normal]).normalized;
            var basePoint = Axis(world.Points[surface.BasePoint]);
            var u = Axis(world.Vectors[surface.U]);
            var v = Axis(world.Vectors[surface.V]);
            var du = Vector3.Cross(v, normal);
            var dv = Vector3.Cross(normal, u);
            float det = Vector3.Dot(u, du);
            if (Math.Abs(det) > 1e-10f) { du /= det; dv /= det; }
            var origin = basePoint + du * map.PanU + dv * map.PanV;
            du *= map.ScaleU;
            dv *= map.ScaleV;
            var samples = new Color[map.Width * map.Height];
            for (int i = 0; i < samples.Length; i++) samples[i] = ambient;
            int stride = (map.Width + 7) / 8;
            for (int i = map.FirstLight, offset = map.Offset; i >= 0 && i < world.LightActors.Length && world.LightActors[i] != 0;
                i++, offset += stride * map.Height)
            {
                ActorProperties light;
                if (!actors.TryGetValue(world.LightActors[i], out light) || light.LightType == 0 || light.Brightness == 0 || light.Radius == 0) continue;
                if (offset < 0 || offset + stride * map.Height > world.LightBits.Length) break;
                float radius = light.Radius * 25f;
                Vector3 pos = light.Position / .0254f;
                int source = light.LightEffect == 13 ? 2 : light.LightSource;
                float incidence = source == 0 ? Mathf.Abs(Vector3.Dot(pos - basePoint, normal)) / radius
                    : source == 1 ? Mathf.Max(0, -Vector3.Dot(light.Rotation * Vector3.forward, normal)) : 1f;
                float factor = incidence / Mathf.Max(1f / 256f, 1f - light.LightRadiusInner / 256f);
                bool spot = light.LightEffect == 8 || light.LightEffect == 12;
                var direction = light.Rotation * Vector3.forward;
                var color = LightPalette.Color(light.Hue, light.Saturation, 255) * (light.Brightness / 255f * levelBrightness);
                for (int y = 0; y < map.Height; y++)
                {
                    Vector3 delta = origin + y * dv - pos;
                    for (int x = 0; x < map.Width; x++, delta += du)
                    {
                        float dsq = delta.sqrMagnitude / (radius * radius);
                        if (dsq >= 1f) continue;
                        float distance = Mathf.Sqrt(Mathf.Max(dsq, 1f / 4096f));
                        float attenuation = (1f - distance) * (1f - distance) * (1f + 2f * distance);
                        if (source == 0) attenuation /= distance;
                        float amount = Mathf.Min(1f, factor * attenuation);
                        if (spot)
                        {
                            float cosine = Vector3.Dot(delta, direction) / Mathf.Max(.001f, Mathf.Sqrt(delta.sqrMagnitude));
                            float cone = Mathf.Clamp01(1f - (1f - cosine) * 255f / Mathf.Max(1, (int)light.LightCone));
                            amount *= cone * cone;
                        }
                        amount *= Shadow(offset, stride, map.Width, map.Height, x, y);
                        int sample = x + y * map.Width;
                        var total = samples[sample] + color * (light.DarkLight ? -amount : amount);
                        samples[sample] = new Color(Mathf.Clamp01(total.r), Mathf.Clamp01(total.g), Mathf.Clamp01(total.b));
                    }
                }
            }
            var rect = tiles[index];
            for (int y = -1; y <= map.Height; y++)
                for (int x = -1; x <= map.Width; x++)
                    pixels[(rect.y + y) * atlasWidth + rect.x + x] = samples[Mathf.Clamp(y, 0, map.Height - 1) * map.Width + Mathf.Clamp(x, 0, map.Width - 1)];
        }

        private float Shadow(int offset, int stride, int width, int height, int x, int y)
        {
            int sum = 0;
            for (int dy = -1; dy <= 1; dy++)
            {
                int row = offset + Mathf.Clamp(y + dy, 0, height - 1) * stride;
                int mask = 0;
                for (int dx = -1; dx <= 1; dx++)
                {
                    int column = Mathf.Clamp(x + dx, 0, width - 1);
                    mask += ((world.LightBits[row + (column >> 3)] >> (column & 7)) & 1) * (dx == 0 ? 2 : 1);
                }
                sum += mask * (dy == 0 ? 2 : 1);
            }
            return sum / 8f;
        }

        internal Vector2 Uv(int index, float u, float v)
        {
            if ((uint)index >= tiles.Length || tiles[index].width == 0)
                return new Vector2(.5f / atlas.width, .5f / atlas.height);
            var r = tiles[index];
            var m = world.LightMaps[index];
            return new Vector2((r.x + .5f + Mathf.Clamp((u - m.PanU) / m.ScaleU, 0, r.width - 1)) / atlas.width,
                               (r.y + .5f + Mathf.Clamp((v - m.PanV) / m.ScaleV, 0, r.height - 1)) / atlas.height);
        }

        internal bool TryGetProjection(int index, out Vector4 mapping, out Vector4 bounds)
        {
            mapping = bounds = default;
            if ((uint)index >= tiles.Length || tiles[index].width == 0) return false;
            var tile = tiles[index];
            var map = world.LightMaps[index];
            if (map.ScaleU == 0f || map.ScaleV == 0f) return false;
            float x = (tile.x + .5f) / atlas.width, y = (tile.y + .5f) / atlas.height;
            float scaleU = 1f / (atlas.width * map.ScaleU), scaleV = 1f / (atlas.height * map.ScaleV);
            mapping = new Vector4(x - map.PanU * scaleU, y - map.PanV * scaleV, scaleU, scaleV);
            bounds = new Vector4(x, y, (tile.xMax - .5f) / atlas.width, (tile.yMax - .5f) / atlas.height);
            return true;
        }

        public void Apply(Material[] materials)
        {
            foreach (var material in materials)
                if (material.shader.name == "HP2/Baked BSP") material.SetTexture("_BspLight", atlas);
        }
        public void Dispose() { UnityEngine.Object.Destroy(atlas); }
    }
}
