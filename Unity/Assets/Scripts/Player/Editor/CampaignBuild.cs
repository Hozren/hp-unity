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
            string campaign = Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));
            string output = Path.Combine(campaign, "Builds", "Windows", "Campaign.exe");
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-campaignBuildPath");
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
                target = BuildTarget.StandaloneWindows64
            };
            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Build failed: " + report.summary.result);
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
    }
}

