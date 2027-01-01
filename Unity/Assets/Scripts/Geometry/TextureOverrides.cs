using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Geometry
{
    /// <summary>
    /// Optional HD texture overrides packed as DXT1/DXT5 .utx packages.
    /// Files live under GameData/TexturesHD/{package}.utx (large packages
    /// may be split into {package}.partNN.utx). Exports use the original
    /// group-qualified name; masked surfaces use the "{name}_m" export.
    /// A missing package or export keeps the original game texture.
    /// </summary>
    public static class TextureOverrides
    {
        private sealed class PackagePart
        {
            internal bool Portraits;
            internal SurfaceTextures Decoder;
            internal Dictionary<string, int> Exports;
        }

        private static bool rootResolved;
        private static string root;
        private static readonly HashSet<string> PortraitPackages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, List<PackagePart>> Packages =
            new Dictionary<string, List<PackagePart>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Point the override loader at the active GameData folder.</summary>
        public static void SetRoot(string gameDataFolder)
        {
            root = Path.Combine(gameDataFolder, "TexturesHD");
            rootResolved = true;
            Packages.Clear();
            PortraitPackages.Clear();
            const string suffix = ".partPortraits.utx";
            if (Directory.Exists(root))
                foreach (string path in Directory.GetFiles(root, "*" + suffix))
                {
                    string name = Path.GetFileName(path);
                    PortraitPackages.Add(name.Substring(0, name.Length - suffix.Length));
                }
        }

        internal static bool IsPainting(string package, string path)
        {
            if (!PortraitPackages.Contains(package) || !Enabled()) return false;
            var parts = Parts(package);
            return parts.Count > 0 && parts[0].Portraits && parts[0].Exports.ContainsKey(path);
        }

        public static bool TryLoad(string package, string textureName, bool masked, out Texture2D texture)
        {
            texture = null;
            if (string.IsNullOrEmpty(package) || string.IsNullOrEmpty(textureName) || !Enabled()) return false;
            try
            {
                if (!rootResolved)
                {
                    string folder = Directory.GetParent(Application.dataPath)?.FullName ?? Application.dataPath;
                    for (var dir = new DirectoryInfo(folder); dir != null; dir = dir.Parent)
                    {
                        string candidate = Path.Combine(dir.FullName, "GameData");
                        if (Directory.Exists(Path.Combine(candidate, "Maps")))
                        {
                            SetRoot(candidate);
                            break;
                        }
                    }
                    if (!rootResolved) SetRoot(Path.Combine(folder, "GameData"));
                }
                foreach (var part in Parts(package))
                {
                    int reference;
                    if (masked)
                    {
                        if (!part.Exports.TryGetValue(textureName + "_m", out reference)) continue;
                    }
                    else if (!part.Exports.TryGetValue(textureName, out reference) &&
                             !part.Exports.TryGetValue(textureName + "_m", out reference)) continue;

                    var compressed = part.Decoder.ReadCompressed(reference);
                    byte[] rgba = compressed.CompFormat == 7
                        ? DxtTextureDecoder.DecodeDxt5(compressed.Blocks, compressed.Width, compressed.Height)
                        : DxtTextureDecoder.DecodeDxt1(compressed.Blocks, compressed.Width, compressed.Height);
                    var loaded = new Texture2D(compressed.Width, compressed.Height, TextureFormat.RGBA32, true, false);
                    loaded.SetPixelData(rgba, 0);
                    loaded.Apply(true, true);
                    loaded.name = textureName;
                    loaded.filterMode = FilterMode.Trilinear;
                    loaded.anisoLevel = 16;
                    loaded.mipMapBias = -0.5f;
                    texture = loaded;
                    Debug.Log($"HDTEX {package}/{textureName} {(masked ? "masked" : "opaque")} " +
                              $"{compressed.Width}x{compressed.Height} DXT{(compressed.CompFormat == 7 ? 5 : 1)}");
                    return true;
                }
                return false;
            }
            catch (Exception error)
            {
                Debug.LogWarning($"HDTEX failed {package}/{textureName}: {error.Message}");
                return false;
            }
        }

        private static List<PackagePart> Parts(string package)
        {
            if (Packages.TryGetValue(package, out var parts)) return parts;
            parts = new List<PackagePart>();
            if (!Directory.Exists(root)) return parts;
            // Curated paintings supersede the generic HD export of the same name.
            var paths = Directory.GetFiles(root, "*.utx");
            string portraits = package + ".partPortraits.utx";
            int preferred = Array.FindIndex(paths, path =>
                Path.GetFileName(path).Equals(portraits, StringComparison.OrdinalIgnoreCase));
            if (preferred > 0) (paths[0], paths[preferred]) = (paths[preferred], paths[0]);
            foreach (string path in paths)
            {
                string stem = Path.GetFileNameWithoutExtension(path);
                if (!stem.Equals(package, StringComparison.OrdinalIgnoreCase) &&
                    !stem.StartsWith(package + ".part", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var unreal = UnrealPackage.Open(path);
                    var exports = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < unreal.Exports.Length; i++)
                    {
                        var item = unreal.Exports[i];
                        if (unreal.ClassName(item) == "Texture") exports[item.Name] = i + 1;
                    }
                    parts.Add(new PackagePart
                    {
                        Portraits = Path.GetFileName(path).Equals(portraits, StringComparison.OrdinalIgnoreCase),
                        Decoder = new SurfaceTextures(unreal),
                        Exports = exports
                    });
                }
                catch (Exception error)
                {
                    Debug.LogWarning($"HDTEX package failed {path}: {error.Message}");
                }
            }
            Packages[package] = parts;
            return parts;
        }

        private static bool Enabled()
        {
            string value = Environment.GetEnvironmentVariable("HP2_HD_TEXTURES");
            return value == null || (value != "0" && !value.Equals("false", StringComparison.OrdinalIgnoreCase));
        }
    }
}
