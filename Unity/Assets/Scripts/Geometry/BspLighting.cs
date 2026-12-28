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
        private readonly Texture2D directAtlas;
        private readonly Color[] zoneAmbient;
        private readonly Dictionary<int, MapTriggerLights.Light> triggerLights = new Dictionary<int, MapTriggerLights.Light>();
        private readonly Dictionary<int, byte> triggerBrightness = new Dictionary<int, byte>();
        private readonly Dictionary<int, List<int>> triggerTiles = new Dictionary<int, List<int>>();
        private readonly HashSet<int> dirtyTiles = new HashSet<int>();
        private readonly IReadOnlyList<IBspDynamicLight> dynamicLights;
        private readonly byte[] dynamicBrightness;
        private readonly List<int>[] dynamicTiles;
        private Action<int> updateTile;
        private Color32[] updatePixels;
        private Color32[] updateDirectPixels;
        internal Texture2D Atlas => atlas;

        public BspLighting(UnrealPackage package, BspWorld bsp, int disabledLight = 0)
            : this(package, bsp, null, disabledLight, null, null) { }

        internal BspLighting(UnrealPackage package, BspWorld bsp, MapTriggerLights eventLights, int disabledLight = 0,
            Matrix4x4? brushToMap = null, IReadOnlyList<IBspDynamicLight> dynamicLights = null)
        {
            world = bsp;
            this.dynamicLights = dynamicLights;
            var maps = world.LightMaps;
            tiles = new RectInt[maps.Length];
            var settings = new MapLightSettings(package);
            var actors = new Dictionary<int, ActorProperties>();
            foreach (int reference in world.LightActors.Concat(world.ZoneActors).Distinct())
            {
                if ((uint)(reference - 1) >= package.Exports.Length || reference == disabledLight) continue;
                var actor = package.Exports[reference - 1];
                actors.Add(reference, settings.Read(actor));
                var trigger = eventLights ? eventLights.Find(actor) : null;
                if (trigger == null) continue;
                triggerLights.Add(reference, trigger);
                triggerBrightness.Add(reference, trigger.Brightness);
                triggerTiles.Add(reference, new List<int>());
            }
            var level = Array.Find(package.Exports, e => package.ClassName(e) == "LevelInfo");
            var levelProperties = level != null ? settings.Read(level) : new ActorProperties();
            zoneAmbient = new Color[world.ZoneActors.Length];
            for (int i = 0; i < zoneAmbient.Length; i++)
            {
                ActorProperties zone;
                if (!actors.TryGetValue(world.ZoneActors[i], out zone)) zone = levelProperties;
                zoneAmbient[i] = LightPalette.Color(zone.AmbientHue, zone.AmbientSaturation, zone.AmbientBrightness);
            }

            int area = 4, widest = 2;
            var surfaces = new int[maps.Length];
            var zones = new int[maps.Length];
            var tileBounds = new Bounds[maps.Length];
            var hasTileBounds = new bool[maps.Length];
            for (int i = 0; i < surfaces.Length; i++) surfaces[i] = -1;
            foreach (var node in bsp.Nodes)
            {
                if (node.VertexCount < 3) continue;
                int index = bsp.Surfaces[node.Surface].LightMap;
                if ((uint)index >= maps.Length) continue;
                for (int v = 0; v < node.VertexCount; v++)
                {
                    Vector3 point = Axis(bsp.Points[bsp.VertexPool[node.FirstVertex + v]]);
                    if (!hasTileBounds[index])
                    {
                        tileBounds[index] = new Bounds(point, Vector3.zero);
                        hasTileBounds[index] = true;
                    }
                    else tileBounds[index].Encapsulate(point);
                }
            }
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
                if (triggerTiles.Count > 0)
                    for (int j = map.FirstLight; j >= 0 && j < world.LightActors.Length && world.LightActors[j] != 0; j++)
                        if (triggerTiles.TryGetValue(world.LightActors[j], out var affected)) affected.Add(i);
                if (x + map.Width + 2 > width) { x = 0; y += row; row = 0; }
                tiles[i] = new RectInt(x + 1, y + 1, map.Width, map.Height);
                x += map.Width + 2;
                row = Math.Max(row, map.Height + 2);
            }
            int height = Mathf.NextPowerOfTwo(y + row);
            int dynamicCount = dynamicLights?.Count ?? 0;
            dynamicBrightness = new byte[dynamicCount];
            dynamicTiles = new List<int>[dynamicCount];
            for (int i = 0; i < dynamicCount; i++)
            {
                var light = dynamicLights[i];
                dynamicBrightness[i] = light.Brightness;
                var affected = dynamicTiles[i] = new List<int>();
                Vector3 position = light.Position / .0254f;
                float radius = light.Radius * 25f;
                float radiusSquared = radius * radius;
                if (radius <= 0f) continue;
                for (int tile = 0; tile < maps.Length; tile++)
                {
                    if (hasTileBounds[tile] && tileBounds[tile].SqrDistance(position) <= radiusSquared)
                        affected.Add(tile);
                }
            }
            var pixels = new Color32[width * height];
            pixels[0] = new Color32(128, 128, 128, 255);
            // Keep the existing combined atlas for brush seams. BSP draw surfaces
            // sample the separate packed direct lightmap and submit zone ambient per node.
            var directPixels = ordered.Length > 0 ? new Color32[pixels.Length] : null;
            void BakeTile(int index)
            {
                int zone = zones[index];
                Bake(index, bsp.Surfaces[surfaces[index]], Ambient(zone) * .5f,
                     actors, levelProperties.LevelBrightness, pixels, directPixels, width, brushToMap, dynamicLights);
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            foreach (int index in ordered) BakeTile(index);
#else
            Parallel.ForEach(ordered, BakeTile);
#endif
            bool animated = triggerTiles.Values.Any(indices => indices.Count > 0) ||
                (dynamicTiles != null && dynamicTiles.Any(indices => indices.Count > 0));
            atlas = CreateAtlas("BSP lightmap", width, height, pixels, animated);
            if (directPixels != null)
                directAtlas = CreateAtlas("BSP direct lightmap", width, height, directPixels, animated);
            if (animated)
            {
                updateTile = BakeTile;
                updatePixels = pixels;
                updateDirectPixels = directPixels;
            }
            Debug.Log($"BSP lighting: {ordered.Length} mapped surfaces, {width}x{height} atlas, {world.LightBits.Length} shadow bytes");
        }

        private static Texture2D CreateAtlas(string name, int width, int height, Color32[] pixels, bool animated)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
                { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(false, !animated);
            return texture;
        }

        internal void RefreshTriggerLights()
        {
            if (updateTile == null) return;
            if (dynamicLights != null)
            {
                for (int i = 0; i < dynamicLights.Count; i++)
                {
                    byte brightness = dynamicLights[i].Brightness;
                    if (dynamicBrightness[i] == brightness) continue;
                    dynamicBrightness[i] = brightness;
                    dirtyTiles.UnionWith(dynamicTiles[i]);
                }
            }
            foreach (var pair in triggerLights)
            {
                byte brightness = pair.Value.Brightness;
                if (triggerBrightness[pair.Key] == brightness) continue;
                triggerBrightness[pair.Key] = brightness;
                dirtyTiles.UnionWith(triggerTiles[pair.Key]);
            }
            if (dirtyTiles.Count == 0) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            foreach (int index in dirtyTiles) updateTile(index);
#else
            Parallel.ForEach(dirtyTiles, updateTile);
#endif
            dirtyTiles.Clear();
            atlas.SetPixels32(updatePixels);
            atlas.Apply(false, false);
            if (directAtlas)
            {
                directAtlas.SetPixels32(updateDirectPixels);
                directAtlas.Apply(false, false);
            }
        }

        internal Color Ambient(int zone) =>
            (uint)zone < zoneAmbient.Length ? zoneAmbient[zone] : Color.black;

        internal bool HasMappedTile(int index) =>
            (uint)index < tiles.Length && tiles[index].width > 0;

        private static Vector3 Axis(BspVector v) => new Vector3(v.Y, v.Z, v.X);

        private void Bake(int index, BspSurface surface, Color ambient, Dictionary<int, ActorProperties> actors,
            float levelBrightness, Color32[] pixels, Color32[] directPixels, int atlasWidth, Matrix4x4? brushToMap,
            IReadOnlyList<IBspDynamicLight> dynamicLights = null)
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
            if (brushToMap is Matrix4x4 matrix)
            {
                basePoint = matrix.MultiplyPoint3x4(basePoint * .0254f) / .0254f;
                origin = matrix.MultiplyPoint3x4(origin * .0254f) / .0254f;
                normal = matrix.MultiplyVector(normal).normalized;
                du = matrix.MultiplyVector(du);
                dv = matrix.MultiplyVector(dv);
            }
            var samples = new Color[map.Width * map.Height];
            var directSamples = directPixels != null && ambient.maxColorComponent > 0f ? new Color[samples.Length] : null;
            for (int i = 0; i < samples.Length; i++) samples[i] = ambient;
            int stride = (map.Width + 7) / 8;
            for (int i = map.FirstLight, offset = map.Offset; i >= 0 && i < world.LightActors.Length && world.LightActors[i] != 0;
                i++, offset += stride * map.Height)
            {
                int reference = world.LightActors[i];
                if (!actors.TryGetValue(reference, out var light) || light.LightType == 0 || light.Radius == 0) continue;
                bool isTrigger = triggerBrightness.TryGetValue(reference, out byte currentBrightness);
                byte brightness = isTrigger ? currentBrightness : light.Brightness;
                if (brightness == 0) continue;
                if (offset < 0 || offset + stride * map.Height > world.LightBits.Length) break;
                float radius = light.Radius * 25f;
                Vector3 pos = light.Position / .0254f;
                int source = light.LightEffect == 13 ? 2 : light.LightSource;
                float incidence = source == 0 ? Mathf.Abs(Vector3.Dot(pos - basePoint, normal)) / radius
                    : source == 1 ? Mathf.Max(0, -Vector3.Dot(light.Rotation * Vector3.forward, normal)) : 1f;
                float radiusInner = isTrigger ? triggerLights[reference].RadiusInner : light.LightRadiusInner;
                float factor = incidence / Mathf.Max(1f / 256f, 1f - radiusInner / 256f);
                bool spot = light.LightEffect == 8 || light.LightEffect == 12;
                var direction = light.Rotation * Vector3.forward;
                var color = LightPalette.Color(light.Hue, light.Saturation, 255) * (brightness / 255f * levelBrightness);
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
                        var contribution = color * (light.DarkLight ? -amount : amount);
                        samples[sample] = AddLight(samples[sample], contribution);
                        if (directSamples != null) directSamples[sample] = AddLight(directSamples[sample], contribution);
                    }
                }
            }
            if (dynamicLights != null)
            {
                for (int lightIndex = 0; lightIndex < dynamicLights.Count; lightIndex++)
                {
                    var light = dynamicLights[lightIndex];
                    if (light.Brightness == 0) continue;
                    float radius = light.Radius * 25f;
                    if (radius <= 0f) continue;
                    Vector3 pos = light.Position / .0254f;
                    float incidence = Mathf.Abs(Vector3.Dot(pos - basePoint, normal)) / radius;
                    float factor = incidence / Mathf.Max(1f / 256f, 1f - light.LightRadiusInner / 256f);
                    var color = LightPalette.Color(light.Hue, light.Saturation, 255) *
                        (light.Brightness / 255f * levelBrightness);
                    for (int y = 0; y < map.Height; y++)
                    {
                        Vector3 delta = origin + y * dv - pos;
                        for (int x = 0; x < map.Width; x++, delta += du)
                        {
                            float dsq = delta.sqrMagnitude / (radius * radius);
                            if (dsq >= 1f) continue;
                            float distance = Mathf.Sqrt(Mathf.Max(dsq, 1f / 4096f));
                            float attenuation = (1f - distance) * (1f - distance) * (1f + 2f * distance) / distance;
                            float amount = Mathf.Min(1f, factor * attenuation);
                            int sample = x + y * map.Width;
                            samples[sample] = AddLight(samples[sample], color * amount);
                            if (directSamples != null) directSamples[sample] = AddLight(directSamples[sample], color * amount);
                        }
                    }
                }
            }
            var rect = tiles[index];
            for (int y = -1; y <= map.Height; y++)
                for (int x = -1; x <= map.Width; x++)
                {
                    int texel = (rect.y + y) * atlasWidth + rect.x + x;
                    int sample = Mathf.Clamp(y, 0, map.Height - 1) * map.Width + Mathf.Clamp(x, 0, map.Width - 1);
                    pixels[texel] = samples[sample];
                    if (directPixels != null)
                    {
                        Color32 direct = directSamples == null ? pixels[texel] : (Color32)directSamples[sample];
                        directPixels[texel] = new Color32(PackDirect(direct.r), PackDirect(direct.g), PackDirect(direct.b), 255);
                    }
                }
        }

        private static byte PackDirect(byte value) => (byte)Math.Min(127, (value + 1) >> 1);

        private static Color AddLight(Color previous, Color contribution)
        {
            var total = previous + contribution;
            return new Color(Mathf.Clamp01(total.r), Mathf.Clamp01(total.g), Mathf.Clamp01(total.b));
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
            {
                if (material.shader.name != "HP2/Baked BSP") continue;
                material.SetTexture("_BspLight", atlas);
                material.SetTexture("_BspDirectLight", directAtlas ? directAtlas : atlas);
            }
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(atlas);
            if (directAtlas) UnityEngine.Object.Destroy(directAtlas);
        }
    }
}
