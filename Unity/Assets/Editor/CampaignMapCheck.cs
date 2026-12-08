using System;
using System.IO;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Editor
{
    public static class CampaignMapCheck
    {
        public static void Run()
        {
            string folder = Path.Combine(Application.dataPath, "../../GameData/Maps");
            string[] paths = Directory.GetFiles(folder, "*.unr");
            if (paths.Length == 0) throw new InvalidDataException("No campaign maps found");
            int count = 0;
            foreach (string path in paths)
                count += UnrealPackage.Open(path).Exports.Length;
            CampaignMapBrowser.ShowWindow();
            Debug.Log($"Campaign map check passed: {paths.Length} maps, {count} exports.");
        }
    }
}
