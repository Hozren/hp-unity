using System;
using System.IO;
using System.Reflection;
using Hp2.Geometry;
using Hp2.Packages;
using UnityEditor;
using UnityEngine;

namespace Hp2.Editor
{
    // Exports the HUD icon textures that are not part of the pause-menu inventory.
    // The PNGs feed tools/upscale_hud_icons.py; the resulting HD files live in
    // StreamingAssets/UIHD and are picked up by UiTextureOverrides.
    public static class HudTextureInventory
    {
        private static readonly string[] MenuKeys = {
            "HP2Bicorn", "HP2boomslang", "HP2StarCounter", "HP2BigChallengeScore",
            "HP2EnemyHealthAragog", "HP2EnemyHealthBasilisk", "HP2EnemyHealthEmpty",
            "HP2EnemyHealthPeeves", "HP2EnemyHealthWizard",
            "HP2HealthBorder", "HP2HealthOrangeInside",
            "HP2_QuidBarEmpty", "HP2_QuidBarFull", "HP2_QuidBarGryf", "HP2_QuidBarHuff",
            "HP2_QuidBarRave", "HP2_QuidBarSlyth", "HP2QuidditchBarWhite",
            "HP2GriffindorCrestSm", "HP2HufflepuffCrestSm", "HP2RavenclawCrestSm", "HP2SlytherinCrestSm",
            "HP2Nimbus2001", "HP2QuidditchArmor", "HP2VendorBarLeft", "HP2VendorBarRight",
            "HP2VendorFMucus", "HP2VendorWBark", "HP2VendorWizDuel",
            "HP2SpellExpelliarmus", "HP2SpellExpelliarmusSelect",
            "HP2SpellMimblewimble", "HP2SpellMimbleWimbleSelect",
            "HP2SpellRictusempra", "HP2SpellRictusempraSelect"
        };

        private static readonly string[] DxtKeys = { "HP2HealthOrangeInside", "HP2HealthBorder" };

        public static void Run()
        {
            string moduleRoot = Path.GetDirectoryName(Path.GetDirectoryName(Application.dataPath));
            string gameData = Path.Combine(moduleRoot, "Builds/Windows/GameData");
            string outDir = Path.Combine(Path.GetDirectoryName(moduleRoot), "_out", "hud_inventory");
            Directory.CreateDirectory(outDir);

            ExportMenu(Path.Combine(gameData, "Textures/HP2_Menu.utx"), MenuKeys, outDir);
            ExportDxt(Path.Combine(gameData, "System/hgame.u"), DxtKeys, outDir);
        }

        private static void ExportMenu(string path, string[] keys, string outDir)
        {
            var package = UnrealPackage.Open(path);
            var decoder = new SurfaceTextures(package);
            foreach (string key in keys)
            {
                int index = Array.FindIndex(package.Exports, e => package.ClassName(e) == "Texture" &&
                    e.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
                if (index < 0) { Debug.Log("HUDINV HP2_Menu MISSING " + key); continue; }
                var image = decoder.Read(index + 1, true);
                var texture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false);
                texture.SetPixelData(image.Rgba, 0);
                texture.Apply(false, false);
                File.WriteAllBytes(Path.Combine(outDir, "HP2_Menu__" + key + ".png"), texture.EncodeToPNG());
                Debug.Log("HUDINV HP2_Menu " + key + " " + image.Width + "x" + image.Height);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        // The health HUD reads these two as raw DXT5 from hgame.u on Windows, so the
        // export mirrors that path: load the same blocks and round-trip through PNG.
        private static void ExportDxt(string path, string[] keys, string outDir)
        {
            var package = UnrealPackage.Open(path);
            var decoder = new SurfaceTextures(package);
            var readDxt5 = typeof(SurfaceTextures).GetMethod("ReadDxt5",
                BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (string key in keys)
            {
                int index = Array.FindIndex(package.Exports, e => package.ClassName(e) == "Texture" &&
                    e.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
                if (index < 0) { Debug.Log("HUDINV hgame MISSING " + key); continue; }
                if (readDxt5 == null) { Debug.Log("HUDINV hgame ReadDxt5 not found"); return; }
                var tuple = readDxt5.Invoke(decoder, new object[] { index + 1 });
                var type = tuple.GetType();
                int width = (int)type.GetField("Item1").GetValue(tuple);
                int height = (int)type.GetField("Item2").GetValue(tuple);
                byte[] blocks = (byte[])type.GetField("Item3").GetValue(tuple);
                var source = new Texture2D(width, height, TextureFormat.DXT5, false);
                source.LoadRawTextureData(blocks);
                source.Apply(false, false);
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                texture.SetPixels32(source.GetPixels32());
                texture.Apply(false, false);
                File.WriteAllBytes(Path.Combine(outDir, "hgame__" + key + ".png"), texture.EncodeToPNG());
                Debug.Log("HUDINV hgame " + key + " " + width + "x" + height + " dxt5");
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }
    }
}
