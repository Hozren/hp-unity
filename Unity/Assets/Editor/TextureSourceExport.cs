using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Hp2.Geometry;
using Hp2.Packages;
using UnityEditor;
using UnityEngine;

namespace Hp2.Tools
{
    /// <summary>
    /// Batch-exports original-format RGBA images for the texture-upscale pipeline.
    /// Input TSV rows: id, package, texture reference, masked (1/0).
    /// Environment: HP2_TEX_EXPORT_MANIFEST, HP2_TEX_EXPORT_OUTPUT, HP2_GAME_DATA.
    /// </summary>
    public static class TextureSourceExport
    {
        public static void Run()
        {
            string manifest = Environment.GetEnvironmentVariable("HP2_TEX_EXPORT_MANIFEST");
            string output = Environment.GetEnvironmentVariable("HP2_TEX_EXPORT_OUTPUT");
            string gameData = Environment.GetEnvironmentVariable("HP2_GAME_DATA");
            if (string.IsNullOrEmpty(manifest) || string.IsNullOrEmpty(output) || string.IsNullOrEmpty(gameData))
                throw new InvalidOperationException("HP2_TEX_EXPORT_MANIFEST, HP2_TEX_EXPORT_OUTPUT and HP2_GAME_DATA are required");
            Directory.CreateDirectory(output);
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string folder in new[] { "Textures", "System" })
            {
                string directory = Path.Combine(gameData, folder);
                if (!Directory.Exists(directory)) continue;
                foreach (string path in Directory.GetFiles(directory))
                {
                    string extension = Path.GetExtension(path);
                    if (!extension.Equals(".utx", StringComparison.OrdinalIgnoreCase) &&
                        !extension.Equals(".u", StringComparison.OrdinalIgnoreCase)) continue;
                    files[Path.GetFileNameWithoutExtension(path)] = path;
                }
            }

            var byPackage = new Dictionary<string, List<Row>>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadAllLines(manifest))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                string[] parts = line.Split('\t');
                if (parts.Length < 4) throw new InvalidDataException("Bad manifest row: " + line);
                var row = new Row
                {
                    Id = parts[0], Package = parts[1], Texture = parts[2],
                    Masked = parts[3].Trim() == "1"
                };
                if (!byPackage.TryGetValue(row.Package, out var list))
                    byPackage[row.Package] = list = new List<Row>();
                list.Add(row);
            }

            int exported = 0, skipped = 0, failed = 0;
            foreach (var pair in byPackage)
            {
                if (!files.TryGetValue(pair.Key, out string packagePath))
                {
                    Debug.LogError("TEXTURE EXPORT package not found: " + pair.Key);
                    failed += pair.Value.Count;
                    continue;
                }
                UnrealPackage package;
                try { package = UnrealPackage.Open(packagePath); }
                catch (Exception error)
                {
                    Debug.LogError("TEXTURE EXPORT open failed " + pair.Key + ": " + error.Message);
                    failed += pair.Value.Count;
                    continue;
                }
                var paths = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < package.Exports.Length; i++)
                {
                    if (package.ClassName(package.Exports[i]) != "Texture" &&
                        package.ClassName(package.Exports[i]) != "FireTexture" &&
                        package.ClassName(package.Exports[i]) != "WaterTexture") continue;
                    paths[ObjectPath(package, i + 1)] = i + 1;
                }
                var textures = new SurfaceTextures(package);
                foreach (var row in pair.Value)
                {
                    string target = Path.Combine(output, row.Id + ".png");
                    if (File.Exists(target) && new FileInfo(target).Length > 0)
                    {
                        skipped++;
                        continue;
                    }
                    if (!paths.TryGetValue(row.Texture, out int reference))
                    {
                        string leaf = row.Texture.Substring(row.Texture.LastIndexOf('.') + 1);
                        var matches = new List<KeyValuePair<string, int>>();
                        foreach (var item in paths)
                            if (item.Key.Equals(leaf, StringComparison.OrdinalIgnoreCase) ||
                                item.Key.EndsWith("." + leaf, StringComparison.OrdinalIgnoreCase))
                                matches.Add(item);
                        if (matches.Count == 1)
                        {
                            reference = matches[0].Value;
                            if (row.Id.EndsWith("_u", StringComparison.Ordinal) && row.Package == "HPModels")
                                Debug.Log($"TEXTURE EXPORT path fallback {row.Texture} -> {matches[0].Key}");
                        }
                        else
                        {
                            Debug.LogError($"TEXTURE EXPORT missing {row.Package}/{row.Texture} candidates={matches.Count}");
                            failed++;
                            continue;
                        }
                    }
                    try
                    {
                        var image = textures.Read(reference, row.Masked);
                        if (image == null) throw new InvalidDataException("decoder returned null");
                        var texture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false, false);
                        texture.SetPixelData(image.Rgba, 0);
                        texture.Apply(false, false);
                        File.WriteAllBytes(target, ImageConversion.EncodeToPNG(texture));
                        UnityEngine.Object.DestroyImmediate(texture);
                        exported++;
                        if (exported % 50 == 0) Debug.Log($"TEXTURE EXPORT progress exported={exported} skipped={skipped} failed={failed}");
                    }
                    catch (Exception error)
                    {
                        Debug.LogError($"TEXTURE EXPORT failed {row.Package}/{row.Texture}: {error.Message}");
                        failed++;
                    }
                }
            }
            Debug.Log($"TEXTURE EXPORT done exported={exported} skipped={skipped} failed={failed}");
        }

        private static string ObjectPath(UnrealPackage package, int reference)
        {
            var path = new List<string>();
            while (reference != 0)
            {
                if (path.Count > 64) throw new InvalidDataException("Cyclic object path");
                path.Add(package.ObjectName(reference));
                reference = reference > 0 ? package.Exports[reference - 1].OuterIndex : package.Imports[-reference - 1].OuterIndex;
            }
            path.Reverse();
            return string.Join(".", path);
        }

        private sealed class Row
        {
            public string Id, Package, Texture;
            public bool Masked;
        }
    }
}
