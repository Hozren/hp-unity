using System;
using System.IO;
using Hp2.Geometry;
using Hp2.Packages;
using UnityEditor;
using UnityEngine;

namespace Hp2.Editor
{
    // Diagnostic: export the pause-menu UI textures (buttons, badges, panels) with
    // their original sizes so an upscale decision can be based on real pixels.
    public static class UiTextureInventory
    {
        private static readonly string[] MenuKeys = {
            "HP2MenuWPotion", "HP2MenuFMucus", "HP2MenuWBark", "HP2MenuJellybeans",
            "HP2MenuSecrets", "HP2GriffindorCrest", "HP2MenuChallenges", "HP2MenuWizardDuel",
            "HP2MenuFolioButtonIdle", "HP2MenuQuidditch", "HP2MenuQuit", "HP2MenuSoundOptions",
            "HP2Options", "HP2MenuBackToGame", "HP2HufflepuffCrestSM", "HP2RavenclawCrestSM",
            "HP2SlytherinCrestSM", "HP2Maps", "HP2ChallengeScore", "HP2confirmload",
            "HP2confirmYes", "HP2confirmYes_HighLight", "HP2TopLeft", "HP2TopMiddle",
            "HP2TopRight", "HP2BottomLeft", "HP2BottomMiddle", "HP2BottomRight",
            "HP2HufflepuffCrest", "HP2RavenclawCrest", "HP2SlytherinCrest", "HP2GriffindorCrestSM",
            "HP2FolioBronzeNormal", "HP2FolioBronzeHilite", "HP2FolioSilverNormal", "HP2FolioSilverHilite",
            "HP2FolioGoldNormal", "HP2FolioGoldHilite", "HP2FolioLeftOver", "HP2FolioRightOver",
            "HP2CardFolio", "HP2GoldCardTimerEmpty", "HP2GoldCardTimerFull", "HP2MagicStrengthSlider",
            "HP2Slider", "HP2SliderBar", "HP2VendorBronzeCard", "HP2VendorSilverCard"
        };
        private static readonly string[] GameDxtKeys = { "FETop", "FETLeft", "FETRight", "FEBottom", "FEBLeft", "FEBRight" };

        public static void Run()
        {
            string moduleRoot = Path.GetDirectoryName(Path.GetDirectoryName(Application.dataPath));
            string gameData = Path.Combine(moduleRoot, "Builds/Windows/GameData");
            string outDir = Path.Combine(Path.GetDirectoryName(moduleRoot), "_out", "ui_inventory");
            Directory.CreateDirectory(outDir);
            ExportMenu(Path.Combine(gameData, "Textures/HP2_Menu.utx"), "HP2_Menu", MenuKeys, outDir);
            ExportDxt(Path.Combine(gameData, "System/hgame.u"), "hgame", GameDxtKeys, outDir);
            ExportOne(Path.Combine(gameData, "System/hgame.u"), "hgame", "FEBack", false, outDir);
            foreach (string key in new[] {
                "WizardCardDodderidgeTex0", "WizCardDodderidgeBigTexture",
                "WizardCardDumbledoreTex0", "WizCardDumbledoreBigTexture",
                "WizardCardIcon", "CardGlowGold", "CardGlowGoldBig"
            })
                ExportOne(Path.Combine(gameData, "System/hgame.u"), "hgame", key, true, outDir);
            ExportOne(Path.Combine(gameData, "System/UWindow.u"), "UWindow", "MouseCursor", true, outDir);
        }

        private static void ExportMenu(string path, string packageName, string[] keys, string outDir)
        {
            var package = UnrealPackage.Open(path);
            var decoder = new SurfaceTextures(package);
            foreach (string key in keys)
            {
                int index = Array.FindIndex(package.Exports, e => package.ClassName(e) == "Texture" && e.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
                if (index < 0) { Debug.Log("UIINV " + packageName + " MISSING " + key); continue; }
                var image = decoder.Read(index + 1, true);
                var texture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false);
                texture.SetPixelData(image.Rgba, 0);
                texture.Apply(false, false);
                File.WriteAllBytes(Path.Combine(outDir, packageName + "__" + key + ".png"), texture.EncodeToPNG());
                Debug.Log("UIINV " + packageName + " " + key + " " + image.Width + "x" + image.Height);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static void ExportOne(string path, string packageName, string key, bool masked, string outDir)
        {
            var package = UnrealPackage.Open(path);
            var decoder = new SurfaceTextures(package);
            int index = Array.FindIndex(package.Exports, e => package.ClassName(e) == "Texture" && e.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (index < 0) { Debug.Log("UIINV " + packageName + " MISSING " + key); return; }
            var image = decoder.Read(index + 1, masked);
            var texture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false);
            texture.SetPixelData(image.Rgba, 0);
            texture.Apply(false, false);
            File.WriteAllBytes(Path.Combine(outDir, packageName + "__" + key + ".png"), texture.EncodeToPNG());
            Debug.Log("UIINV " + packageName + " " + key + " " + image.Width + "x" + image.Height);
            UnityEngine.Object.DestroyImmediate(texture);
        }

        private static void ExportDxt(string path, string packageName, string[] keys, string outDir)
        {
            var package = UnrealPackage.Open(path);
            var decoder = new SurfaceTextures(package);
            foreach (string key in keys)
            {
                int index = Array.FindIndex(package.Exports, e => package.ClassName(e) == "Texture" && e.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
                if (index < 0) { Debug.Log("UIINV " + packageName + " MISSING " + key); continue; }
                var image = decoder.Read(index + 1, true);
                var texture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false);
                texture.SetPixelData(image.Rgba, 0);
                texture.Apply(false, false);
                File.WriteAllBytes(Path.Combine(outDir, packageName + "__" + key + ".png"), texture.EncodeToPNG());
                Debug.Log("UIINV " + packageName + " " + key + " " + image.Width + "x" + image.Height);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }
    }
}
