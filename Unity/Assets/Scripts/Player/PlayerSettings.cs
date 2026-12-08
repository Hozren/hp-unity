using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Hp2.Player
{
    // Runtime mirror of the small set of User.ini options that change gameplay.
    // The original reads these from Documents\Harry Potter II\User.ini and falls
    // back to System\DefUser.ini (the shipped defaults).
    internal static class PlayerSettings
    {
        internal static bool Loaded { get; private set; }
        internal static bool Crosshair { get; private set; }
        internal static bool AutoAim { get; private set; } = true;
        internal static bool MoveWhileCasting { get; private set; }
        internal static float FieldOfView { get; private set; } = 90f;

        internal static void Load(string gameData)
        {
            if (Loaded) return;
            string config = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "Harry Potter II", "User.ini");
            string defaults = Path.Combine(gameData ?? string.Empty, "System", "DefUser.ini");
            if (!File.Exists(config)) config = defaults;
            try
            {
                if (File.Exists(defaults))
                    foreach (string line in File.ReadLines(defaults))
                        if (line.TrimStart().StartsWith("DesiredFOV=", StringComparison.OrdinalIgnoreCase) &&
                            float.TryParse(line.Substring(line.IndexOf('=') + 1), NumberStyles.Float,
                                CultureInfo.InvariantCulture, out float fov) && fov > 1f && fov < 179f)
                            FieldOfView = fov;
                if (File.Exists(config))
                    foreach (var raw in File.ReadLines(config))
                    {
                        string line = raw.Trim();
                        int split = line.IndexOf('=');
                        if (split <= 0) continue;
                        string key = line.Substring(0, split).Trim();
                        string value = line.Substring(split + 1).Trim();
                        if (key.Equals("Crosshair", StringComparison.OrdinalIgnoreCase)) Crosshair = Bool(value, false);
                        else if (key.Equals("MyAutoAim", StringComparison.OrdinalIgnoreCase)) AutoAim = Bool(value, true);
                        else if (key.Equals("bMoveWhileCasting", StringComparison.OrdinalIgnoreCase)) MoveWhileCasting = Bool(value, false);
                    }
            }
            catch (Exception error) { UnityEngine.Debug.LogWarning("User.ini: " + error.Message); }
            Crosshair = PlayerPrefs.GetInt("HP2.Crosshair", Crosshair ? 1 : 0) != 0;
            AutoAim = PlayerPrefs.GetInt("HP2.AutoAim", AutoAim ? 1 : 0) != 0;
            FieldOfView = PlayerPrefs.GetFloat("HP2.FieldOfView", FieldOfView);
            Loaded = true;
            UnityEngine.Debug.Log($"User settings: Crosshair={(Crosshair ? 1 : 0)} MyAutoAim={(AutoAim ? 1 : 0)} " +
                $"bMoveWhileCasting={(MoveWhileCasting ? "True" : "False")}");
        }

        internal static void SetCrosshair(bool value)
        {
            Crosshair = value;
            PlayerPrefs.SetInt("HP2.Crosshair", value ? 1 : 0);
            PlayerPrefs.Save();
        }

        internal static void SetAutoAim(bool value)
        {
            AutoAim = value;
            PlayerPrefs.SetInt("HP2.AutoAim", value ? 1 : 0);
            PlayerPrefs.Save();
        }

        internal static void SetFieldOfView(float value)
        {
            FieldOfView = value;
            PlayerPrefs.SetFloat("HP2.FieldOfView", value);
            PlayerPrefs.Save();
        }

        private static bool Bool(string value, bool fallback)
        {
            if (bool.TryParse(value, out bool parsed)) return parsed;
            if (int.TryParse(value, out int number)) return number != 0;
            return fallback;
        }
    }
}
