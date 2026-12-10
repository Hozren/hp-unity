using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Hp2.Player
{
    internal static class PlayerSettings
    {
        private const string WindowsClient = "WinDrv.WindowsClient";
        private const string OpenAL = "ALAudio.ALAudioSubsystem";
        private const string LegacyAudio = "Audio.GenericAudioSubsystem";
        private const string Pawn = "Engine.PlayerPawn";
        private const string Hud = "Engine.HUD";
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private static GameIni game, user;
        private static string audioSection;

        internal static bool Loaded { get; private set; }
        internal static bool Crosshair { get; private set; }
        internal static bool AutoAim { get; private set; } = true;
        internal static bool AutoCenterCamera { get; private set; }
        internal static bool DollyZoomCamera { get; private set; }
        internal static bool MoveWhileCasting { get; private set; }
        internal static bool KeyboardLook { get; private set; }
        internal static bool UseXInput { get; private set; } = true;
        internal static int Difficulty { get; private set; }
        internal static bool NoFractalAnim => Loaded && Flag(game, WindowsClient, "NoFractalAnim", false);
        internal static float FieldOfView { get; private set; } = 90f;
        internal static float SoundGain { get; private set; } = 1f;
        internal static float MusicGain { get; private set; } = 1f;
        internal static float MouseGain { get; private set; } = 1f;
        internal static bool InvertMouse { get; private set; }
        internal static string SaveError { get; private set; }

        internal static void Load(string gameData)
        {
            if (Loaded) return;
            string config = ConfigDirectory();
            string system = Path.Combine(gameData ?? "", "System");
            game = new GameIni(Path.Combine(config, "Game.ini"), Path.Combine(system, "Default.ini"));
            user = new GameIni(Path.Combine(config, "User.ini"), Path.Combine(system, "DefUser.ini"));

            audioSection = string.Equals(game.Get("Engine.Engine", "AudioDevice"), LegacyAudio,
                StringComparison.OrdinalIgnoreCase) ? LegacyAudio : OpenAL;
            SoundGain = LoadVolume("SoundVolume");
            MusicGain = LoadVolume("MusicVolume");
            MouseGain = Mathf.Clamp(Number(user, Pawn, "MouseSensitivity", 5f) / 5f, .2f, 2f);
            InvertMouse = Flag(user, Pawn, "bInvertMouse", false);
            Crosshair = Flag(user, Hud, "Crosshair", false);
            AutoAim = Flag(user, Pawn, "MyAutoAim", true);
            AutoCenterCamera = Flag(user, "HGame.Harry", "bAutoCenterCamera", false);
            DollyZoomCamera = Flag(user, "HGame.Harry", "bDollyZoomCamera", false);
            MoveWhileCasting = Flag(user, "HGame.Harry", "bMoveWhileCasting", false);
            KeyboardLook = Flag(user, Pawn, "bEnableKBMove", false);
            UseXInput = Flag(game, WindowsClient, "UseXInput", true);
            Difficulty = user.Get(Pawn, "Difficulty")?.ToLowerInvariant() switch
            {
                "difficultyhard" or "hard" => 2,
                "difficultymedium" or "medium" or "normal" => 1,
                _ => 0
            };
            float angle = Number(user, Pawn, "DesiredFOV", 90f);
            if (angle > 1f && angle < 179f) FieldOfView = angle;
            Loaded = true;
            Debug.Log($"User settings: Crosshair={(Crosshair ? 1 : 0)} MyAutoAim={(AutoAim ? 1 : 0)} " +
                $"bMoveWhileCasting={MoveWhileCasting} bEnableKBMove={KeyboardLook}");
            Debug.Log(FormattableString.Invariant(
                $"INI settings: sound={SoundGain:0.##} music={MusicGain:0.##} sensitivity={MouseGain:0.##} invert={InvertMouse} fov={FieldOfView:0.##} dollyZoom={DollyZoomCamera}"));
        }

        internal static string InputBinding(string name) => user.Get("Engine.Input", name, "");

        internal static string ConfigDirectory()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return Application.persistentDataPath;
#else
            return Path.GetFullPath(CampaignPlayer.Option("--config-dir") ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Harry Potter II"));
#endif
        }

        internal static FullScreenMode FullscreenMode => Flag(game, WindowsClient, "BorderlessFullscreen", true)
            ? FullScreenMode.FullScreenWindow : FullScreenMode.ExclusiveFullScreen;

        private static string Viewport(FullScreenMode mode) =>
            mode == FullScreenMode.Windowed ? "WindowedViewport" : "FullscreenViewport";

        internal static FullScreenMode LoadDisplayMode() =>
            Flag(game, WindowsClient, "StartupFullscreen", Screen.fullScreenMode != FullScreenMode.Windowed)
                ? FullscreenMode : FullScreenMode.Windowed;

        internal static Vector2Int LoadDisplaySize(FullScreenMode mode, Vector2Int fallback)
        {
            string viewport = Viewport(mode);
            return new Vector2Int(Dimension(viewport + "X", fallback.x), Dimension(viewport + "Y", fallback.y));
        }

        internal static bool SaveDisplay(Vector2Int size, FullScreenMode mode)
        {
            string viewport = Viewport(mode);
            var width = (viewport + "X", size.x.ToString(Invariant));
            var height = (viewport + "Y", size.y.ToString(Invariant));
            if (mode == FullScreenMode.Windowed)
                return Save(game, WindowsClient, ("StartupFullscreen", "False"), width, height);
            return Save(game, WindowsClient, ("StartupFullscreen", "True"), width, height,
                ("BorderlessFullscreen", (mode != FullScreenMode.ExclusiveFullScreen).ToString()));
        }

        internal static void SetCrosshair(bool value)
        {
            if (Save(user, Hud, ("Crosshair", value ? "1" : "0"))) Crosshair = value;
        }

        internal static void SetAutoAim(bool value)
        {
            if (Save(user, Pawn, ("MyAutoAim", value ? "1" : "0"))) AutoAim = value;
        }

        internal static void SetKeyboardLook(bool value)
        {
            if (Save(user, Pawn, ("bEnableKBMove", value.ToString()))) KeyboardLook = value;
        }

        internal static bool SetAutoCenterCamera(bool value)
        {
            if (!Save(user, "HGame.Harry", ("bAutoCenterCamera", value.ToString()))) return false;
            AutoCenterCamera = value;
            return true;
        }

        internal static void SetDollyZoomCamera(bool value)
        {
            if (Save(user, "HGame.Harry", ("bDollyZoomCamera", value.ToString()))) DollyZoomCamera = value;
        }

        internal static void SetFieldOfView(float value)
        {
            if (Save(user, Pawn, ("DesiredFOV", Format(value)), ("DefaultFOV", Format(value)))) FieldOfView = value;
        }

        internal static void SetMouseGain(float gain)
        {
            if (Save(user, Pawn, ("MouseSensitivity", Format(gain * 5f)))) MouseGain = gain;
        }

        internal static void SetInvertMouse(bool invert)
        {
            if (Save(user, Pawn, ("bInvertMouse", invert.ToString()))) InvertMouse = invert;
        }

        internal static void SetSoundGain(float gain)
        {
            if (SaveVolume("SoundVolume", gain)) SoundGain = LoadVolume("SoundVolume");
        }

        internal static void SetMusicGain(float gain)
        {
            if (SaveVolume("MusicVolume", gain)) MusicGain = LoadVolume("MusicVolume");
        }

        private static float AudioScale => audioSection == LegacyAudio ? 255f : 1f;
        private static float LoadVolume(string key) => Mathf.Clamp01(Number(game, audioSection, key, AudioScale) / AudioScale);
        private static bool SaveVolume(string key, float gain) => Save(game, audioSection,
            (key, audioSection == LegacyAudio ? Mathf.RoundToInt(gain * AudioScale).ToString(Invariant) : Format(gain)));

        private static string Format(float value) => value.ToString("0.####", Invariant);

        private static int Dimension(string key, int fallback) =>
            int.TryParse(game.Get(WindowsClient, key), NumberStyles.Integer, Invariant, out int value) && value > 0
                ? value : fallback;

        private static float Number(GameIni ini, string section, string key, float fallback) =>
            float.TryParse(ini.Get(section, key), NumberStyles.Float, Invariant, out float value) &&
            !float.IsNaN(value) && !float.IsInfinity(value) ? value : fallback;

        private static bool Flag(GameIni ini, string section, string key, bool fallback)
        {
            string value = ini.Get(section, key);
            if (bool.TryParse(value, out bool flag)) return flag;
            return int.TryParse(value, NumberStyles.Integer, Invariant, out int number) ? number != 0 : fallback;
        }

        private static bool Save(GameIni ini, string section, params (string key, string value)[] updates)
        {
            try
            {
                ini.Set(section, updates);
                SaveError = null;
                return true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                SaveError = "Не удалось сохранить настройки";
                Debug.LogWarning(error);
                return false;
            }
        }
    }
}
