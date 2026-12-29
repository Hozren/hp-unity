using System;
using System.IO;
using UnityEngine;

namespace Hp2.Geometry
{
    /// <summary>
    /// Optional external HD texture overrides. Files live under
    /// StreamingAssets/TexturesHD/{package}/{texture}.png (opaque) or
    /// {texture}_m.png (masked). A missing file keeps the original texture.
    /// </summary>
    public static class TextureOverrides
    {
        private static bool rootResolved;
        private static string root;

        public static bool TryLoad(string package, string textureName, bool masked, out Texture2D texture)
        {
            texture = null;
            if (string.IsNullOrEmpty(package) || string.IsNullOrEmpty(textureName) || !Enabled()) return false;
            if (!rootResolved)
            {
                root = Path.Combine(Application.streamingAssetsPath, "TexturesHD");
                rootResolved = true;
            }
            string folder = Path.Combine(root, package);
            string opaque = Path.Combine(folder, textureName + ".png");
            string maskedPath = Path.Combine(folder, textureName + "_m.png");
            string path = null;
            if (masked)
            {
                if (File.Exists(maskedPath)) path = maskedPath;
            }
            else if (File.Exists(opaque)) path = opaque;
            else if (File.Exists(maskedPath)) path = maskedPath;
            if (path == null) return false;
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes.Length == 0) return false;
                var loaded = new Texture2D(2, 2, TextureFormat.RGBA32, true, false);
                if (!loaded.LoadImage(bytes, true))
                {
                    UnityEngine.Object.Destroy(loaded);
                    return false;
                }
                loaded.name = textureName;
                loaded.filterMode = FilterMode.Trilinear;
                loaded.anisoLevel = 16;
                loaded.mipMapBias = -0.5f;
                texture = loaded;
                Debug.Log($"HDTEX {package}/{textureName} {(masked ? "masked" : "opaque")} {loaded.width}x{loaded.height}");
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning($"HDTEX failed {package}/{textureName}: {error.Message}");
                return false;
            }
        }

        private static bool Enabled()
        {
            string value = Environment.GetEnvironmentVariable("HP2_HD_TEXTURES");
            return value == null || (value != "0" && !value.Equals("false", StringComparison.OrdinalIgnoreCase));
        }
    }
}
