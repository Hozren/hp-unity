using System;
using System.IO;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Geometry
{
    /// <summary>
    /// Optional HD overrides for UI textures. Files live under
    /// StreamingAssets/UIHD/{package}/{texture}.png and are only used when
    /// HP2_HD_TEXTURES is not disabled. HD UI assets are authored 4x larger
    /// than their logical slots, so a mip chain with trilinear filtering is
    /// needed: without it IMGUI downsamples only the base level and diagonal
    /// edges (folio card backs, icons, slots) show stair-stepping.
    /// </summary>
    public static class UiTextureOverrides
    {
        private static bool rootResolved;
        private static string root;

        public static bool TryLoad(UnrealPackage package, string textureName, out Texture2D texture)
        {
            texture = null;
            if (package == null) return false;
            return TryLoad(Path.GetFileNameWithoutExtension(package.Path), textureName, out texture);
        }

        public static bool TryLoad(string packageName, string textureName, out Texture2D texture)
        {
            texture = null;
            if (string.IsNullOrEmpty(packageName) || string.IsNullOrEmpty(textureName) || !Enabled()) return false;
            if (!rootResolved)
            {
                root = Path.Combine(Application.streamingAssetsPath, "UIHD");
                rootResolved = true;
            }
            string path = Path.Combine(root, packageName, textureName + ".png");
            if (!File.Exists(path)) return false;
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes.Length == 0) return false;
                var loaded = new Texture2D(2, 2, TextureFormat.RGBA32, true, false);
                if (!loaded.LoadImage(bytes, false))
                {
                    UnityEngine.Object.Destroy(loaded);
                    return false;
                }
                loaded.name = textureName;
                loaded.filterMode = FilterMode.Trilinear;
                loaded.wrapMode = TextureWrapMode.Clamp;
                loaded.anisoLevel = 0;
                loaded.Apply(true, false);
                texture = loaded;
                Debug.Log($"UIHD {packageName}/{textureName} {loaded.width}x{loaded.height}");
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning($"UIHD failed {packageName}/{textureName}: {error.Message}");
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
