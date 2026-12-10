using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Hp2.Cutscenes
{
    public sealed partial class CutsceneDirector
    {
        private List<string> creditLines;
        private float creditsStarted;
        private GUIStyle creditStyle;

        private void StartCredits()
        {
            creditLines = new List<string>();
            foreach (string row in File.ReadLines(Path.Combine(dataRoot, "System", "HPCredits.rus")))
            {
                string prefix = "Line" + creditLines.Count + "=";
                if (!row.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                string line = row.Substring(prefix.Length).TrimEnd();
                if (line.StartsWith("/Q", StringComparison.OrdinalIgnoreCase)) break;
                creditLines.Add(line);
            }
            creditsStarted = Time.unscaledTime;
            var music = GetComponent<Hp2.Music.MapMusic>();
            bool musicQueued = music != null && music.PlayScriptTrack("SM_FEM_AltThemeOrch_01", 0f);
            Debug.Log($"Started credits with {creditLines.Count} lines; music SM_FEM_AltThemeOrch_01 queued={musicQueued}");
        }

        private void DrawCredits()
        {
            if (!Hp2.Player.CampaignPauseMenu.BlocksDebugInput && Event.current.type == EventType.KeyDown &&
                (Event.current.keyCode == KeyCode.Escape || Event.current.keyCode == KeyCode.Space))
            {
                var player = FindFirstObjectByType<Hp2.Player.CampaignPlayer>();
                if (player) player.ReturnFromCredits();
                Event.current.Use();
                return;
            }
            float scale = Screen.height / 480f;
            creditStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset() };
            creditStyle.normal.textColor = Color.white;
            float y = Screen.height - 10 * scale - (Time.unscaledTime - creditsStarted) * 30 * scale;
            foreach (var line in creditLines)
            {
                bool bold = line.StartsWith("/B", StringComparison.OrdinalIgnoreCase);
                creditStyle.fontSize = Mathf.RoundToInt((bold ? 17 : 15) * scale);
                creditStyle.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
                float height = creditStyle.lineHeight;
                if (y > Screen.height) break;
                if (y + height >= 0 && line.Length > 0)
                    GUI.Label(new Rect(0, y, Screen.width, height), bold ? line.Substring(2) : line, creditStyle);
                y += height;
            }
            if (y < 0) creditsStarted = Time.unscaledTime;
        }
    }
}
