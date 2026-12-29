using System;
using System.IO;
using System.Reflection;
using Hp2.Packages;
using UnityEditor;
using UnityEngine;

namespace Hp2.Tools
{
    /// <summary>Logs the object names behind FEFolioPage's empty-card properties.</summary>
    public static class FolioTextureProbe
    {
        public static void Run()
        {
            string gameData = Environment.GetEnvironmentVariable("HP2_GAME_DATA") ??
                Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "GameData"));
            var game = UnrealPackage.Open(Path.Combine(gameData, "System", "hgame.u"));
            var folio = Array.Find(game.Exports, entry => entry.ClassIndex == 0 && entry.Name == "FEFolioPage");
            if (folio == null)
            {
                Debug.LogError("FOLIOPROBE FEFolioPage not found");
                return;
            }
            var defaults = typeof(UnrealPackage).Assembly.GetType("Hp2.Packages.TaggedDefaults");
            var tryObject = defaults?.GetMethod("TryObject", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (tryObject == null)
            {
                Debug.LogError("FOLIOPROBE TaggedDefaults.TryObject not found");
                return;
            }
            foreach (string property in new[] { "textureBigEmptyCard", "textureSmallEmptyCard" })
            {
                object[] arguments = { game, folio, property, 0, 0, false };
                if ((bool)tryObject.Invoke(null, arguments))
                    Debug.Log($"FOLIOPROBE {property} = {game.ObjectName((int)arguments[3])}");
                else
                    Debug.LogWarning($"FOLIOPROBE {property} missing");
            }
        }
    }
}
