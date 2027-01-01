using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Hp2.Player.Editor
{
    public static class CampaignBuild
    {
        [MenuItem("Tools/HP2/Build Windows Player")]
        public static void Windows()
        {
            string output = Build(BuildTarget.StandaloneWindows64, "Windows", "Campaign.exe");
            string destination=Path.Combine(Path.GetDirectoryName(output),"PreparedMaps");
            string maps=Path.GetFullPath(Path.Combine(Application.dataPath,"../../GameData/Maps"));
            foreach(string path in Directory.GetFiles(maps,"*.unr"))
            {
                try { Hp2.Geometry.BspWorld.Compile(destination,Hp2.Packages.UnrealPackage.Open(path)); }
                catch(InvalidDataException error) { Debug.LogWarning($"Using native map {path}: {error.Message}"); }
            }
            var builtAt = DateTimeOffset.Now;
            string stamp = builtAt.ToString("yyyy-MM-dd HH:mm:ss zzz", System.Globalization.CultureInfo.InvariantCulture);
            string data = Path.Combine(Path.GetDirectoryName(output), Path.GetFileNameWithoutExtension(output) + "_Data");
            File.WriteAllText(Path.Combine(data, "build-time.txt"), stamp);
            try
            {
                File.SetLastWriteTimeUtc(output, builtAt.UtcDateTime);
            }
            catch (IOException error) when ((error.HResult & 0xffff) == 32)
            {
                Debug.LogWarning("The running player locked the executable timestamp. The build time is recorded in build-time.txt.");
            }
            Debug.Log("Built Windows player " + output + " at " + stamp);
        }

        [MenuItem("Tools/HP2/Build WebGL Player")]
        public static void Web()
        {
            var compression = PlayerSettings.WebGL.compressionFormat;
            bool fallback = PlayerSettings.WebGL.decompressionFallback;
            bool stripEngineCode = PlayerSettings.stripEngineCode;
            try
            {
                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
                PlayerSettings.WebGL.decompressionFallback = true;
                PlayerSettings.stripEngineCode = false;
                string output = Build(BuildTarget.WebGL, "WebGL", "");
                string index = Path.Combine(output, "index.html");
                string html = File.ReadAllText(index);
                const string config = "streamingAssetsUrl:";
                if (!html.Contains(config)) throw new InvalidOperationException("WebGL template has no player configuration");
                File.WriteAllText(index, html.Replace(config, "autoSyncPersistentDataPath: true,\n        " + config));
            }
            finally
            {
                PlayerSettings.WebGL.compressionFormat = compression;
                PlayerSettings.WebGL.decompressionFallback = fallback;
                PlayerSettings.stripEngineCode = stripEngineCode;
            }
        }

        private static string Build(BuildTarget target, string platform, string fileName)
        {
            string campaign = Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));
            string output = Path.Combine(campaign, "Builds", platform, fileName);
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-campaignBuildPath");
            if (index < 0) index = Array.IndexOf(args, "-customBuildPath");
            if (index >= 0) output = Path.GetFullPath(args[index + 1]);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            const string assets = "Assets/Scripts/Player/Resources";
            const string materialPath = assets + "/PreviewStandard.mat";
            if (!AssetDatabase.IsValidFolder(assets))
                AssetDatabase.CreateFolder("Assets/Scripts/Player", "Resources");
            if (!AssetDatabase.LoadAssetAtPath<Material>(materialPath))
            {
                // MapPreview resolves this shader at runtime. Retain it in the player.
                AssetDatabase.CreateAsset(new Material(Shader.Find("Standard")), materialPath);
                AssetDatabase.SaveAssets();
            }
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scripts/Preview/MapPreview.unity" },
                locationPathName = output,
                options = Array.IndexOf(args, "-cleanCampaignBuild") >= 0 ? BuildOptions.CleanBuildCache : BuildOptions.None,
                target = target
            };
            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Build failed: " + report.summary.result);
            return output;
        }
    }
}
