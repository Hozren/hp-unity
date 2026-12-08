using System;
using Hp2.Packages;
using Hp2.Preview;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Hp2.Editor
{
    [InitializeOnLoad]
    public static class CampaignMapPlay
    {
        private const string PendingMap = "Hp2.Preview.PendingMap";
        private const string InitialState = "Hp2.Preview.InitialState";
        private const string BeginCampaign = "Hp2.Preview.StartCampaign";
        private const string PreviousScene = "Hp2.Preview.PreviousScene";
        private const string PreviewScenePath = "Assets/Scripts/Preview/MapPreview.unity";

        static CampaignMapPlay() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        public static void Start(string path, bool campaign = false, string initialState = "GState000")
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(PreviewScenePath);
            if (!scene) throw new InvalidOperationException("Cannot find preview scene: " + PreviewScenePath);
            var previous = EditorSceneManager.playModeStartScene;
            SessionState.SetString(PreviousScene, previous ? AssetDatabase.GetAssetPath(previous) : "");
            SessionState.SetString(PendingMap, path);
            SessionState.SetString(InitialState, initialState);
            SessionState.SetBool(BeginCampaign, campaign);
            EditorSceneManager.playModeStartScene = scene;
            EditorApplication.EnterPlaymode();
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            string path = SessionState.GetString(PendingMap, "");
            if (path.Length == 0) return;
            if (state != PlayModeStateChange.EnteredPlayMode && state != PlayModeStateChange.EnteredEditMode) return;
            string previous = SessionState.GetString(PreviousScene, "");
            EditorSceneManager.playModeStartScene = previous.Length == 0 ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
            SessionState.EraseString(PreviousScene);
            SessionState.EraseString(PendingMap);
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            try
            {
                MapPreview.Open(UnrealPackage.Open(path), SessionState.GetBool(BeginCampaign, false),
                    SessionState.GetString(InitialState, "GState000"));
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.ExitPlaymode();
            }
        }
    }
}
