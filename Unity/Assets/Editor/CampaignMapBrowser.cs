using System;
using System.IO;
using System.Linq;
using Hp2.Packages;
using Hp2.Cutscenes;
using UnityEditor;
using UnityEngine;

namespace Hp2.Editor
{
    public sealed class CampaignMapBrowser : EditorWindow
    {
        private string[] paths = Array.Empty<string>();
        private string[] titles = Array.Empty<string>();
        private string[] classCounts = Array.Empty<string>();
        private int selected, stateIndex;
        private string[] states = Array.Empty<string>();
        private UnrealPackage package;
        private string error;
        private Vector2 scroll;

        [MenuItem("Tools/HP2/Campaign Maps")]
        public static void ShowWindow() => GetWindow<CampaignMapBrowser>("Campaign Maps");

        private static string MapsPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "GameData", "Maps"));

        private void OnEnable() => RefreshMaps();

        private void RefreshMaps()
        {
            paths = Directory.Exists(MapsPath)
                ? Directory.GetFiles(MapsPath, "*.unr").OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray()
                : Array.Empty<string>();
            titles = paths.Select(Path.GetFileNameWithoutExtension).ToArray();
            selected = Mathf.Clamp(selected, 0, Math.Max(0, paths.Length - 1));
            LoadMap();
        }

        private void LoadMap()
        {
            package = null;
            error = null;
            scroll = Vector2.zero;
            if (paths.Length == 0)
            {
                error = "No .unr maps found in " + MapsPath;
                return;
            }
            try
            {
                string ini = Path.Combine(Directory.GetParent(MapsPath).FullName, "System", "FrontEnd.ini");
                states = new CampaignState(ini).ValidStates.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToArray();
                stateIndex = Mathf.Clamp(stateIndex, 0, states.Length - 1);
                package = UnrealPackage.Open(paths[selected]);
                classCounts = package.Exports.GroupBy(package.ClassName)
                    .OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal)
                    .Select(group => group.Key + "   " + group.Count()).ToArray();
            }
            catch (Exception exception)
            {
                package = null;
                error = exception.Message;
            }
        }

        private void OnGUI()
        {
            if (GUILayout.Button("Reload maps")) RefreshMaps();
            if (paths.Length > 0)
            {
                EditorGUI.BeginChangeCheck();
                selected = EditorGUILayout.Popup("Map", selected, titles);
                if (EditorGUI.EndChangeCheck()) LoadMap();
            }
            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Warning);
            if (package == null) return;
            EditorGUILayout.LabelField("Package version", package.Version.ToString());
            EditorGUILayout.LabelField("Imports", package.Imports.Length.ToString());
            EditorGUILayout.LabelField("Exports", package.Exports.Length.ToString());
            stateIndex = EditorGUILayout.Popup("Game state", stateIndex, states);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button("Play map preview")) CampaignMapPlay.Start(paths[selected], initialState: states[stateIndex]);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (string item in classCounts) EditorGUILayout.LabelField(item);
            EditorGUILayout.EndScrollView();
        }
    }
}

