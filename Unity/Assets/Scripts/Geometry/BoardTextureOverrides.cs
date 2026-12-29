using System;
using System.IO;
using UnityEngine;

namespace Hp2.Geometry
{
    /// <summary>
    /// Optional HD blackboard variants. Files live under
    /// StreamingAssets/BoardHD/skBlackboard1Tex0_{variant}.png; variant 0 is
    /// the upscaled original, variants 1..5 are the alternate chalk faces.
    /// Disabled together with the other HD packs through HP2_HD_TEXTURES=0.
    /// </summary>
    public static class BoardTextureOverrides
    {
        private static bool rootResolved;
        private static string root;

        public static bool TryLoad(int variant, out Texture2D texture)
        {
            texture = null;
            if (!Enabled()) return false;
            if (!rootResolved)
            {
                root = Path.Combine(Application.streamingAssetsPath, "BoardHD");
                rootResolved = true;
            }
            string path = Path.Combine(root, "skBlackboard1Tex0_" + variant + ".png");
            if (!File.Exists(path)) return false;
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
                loaded.name = "skBlackboard1Tex0_" + variant;
                loaded.filterMode = FilterMode.Trilinear;
                loaded.anisoLevel = 16;
                loaded.mipMapBias = -0.5f;
                texture = loaded;
                Debug.Log($"BOARDHD skBlackboard1Tex0_{variant} {loaded.width}x{loaded.height}");
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning($"BOARDHD failed {variant}: {error.Message}");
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
