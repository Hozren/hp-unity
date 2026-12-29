using System;
using System.IO;
using UnityEngine;

namespace Hp2.Player
{
    // The original SavePoint calls PlayerHarry.SaveGame(). UGameEngine::SaveGame
    // sets LevelAction=LEVACT_Saving and paints one progress frame before writing
    // the package: UGameEngine::PaintProgress sets FlashFog to (0, 0.1, 0.25, 0.2)
    // and baseConsole.DrawLevelAction draws HPMenu Options_0057 ("Сохранение игры")
    // centred on the screen. The engine tick is stopped while the save runs, so the
    // book save is also a pause. The Unity save is synchronous; hold that original
    // frame for a short moment so the pause and caption are actually visible.
    [DefaultExecutionOrder(-150)]
    internal sealed class CampaignSaveNotice : MonoBehaviour
    {
        private const float CaptionSeconds = 1f;
        private static readonly string[] SerifFonts =
            { "Times New Roman", "Liberation Serif", "DejaVu Serif", "Georgia" };
        private static CampaignSaveNotice current;

        internal static bool Active => current && current.active;

        private bool active;
        private float until, previousTimeScale = 1f;
        private string caption = "Сохранение игры";
        private Font captionFont;
        private GUIStyle style;
        private bool useSkinFont;

        internal static CampaignSaveNotice Ensure(GameObject host, string gameData)
        {
            var notice = host.GetComponent<CampaignSaveNotice>();
            if (!notice) notice = host.AddComponent<CampaignSaveNotice>();
            current = notice;
            notice.Load(gameData);
            return notice;
        }

        private void Load(string gameData)
        {
            if (style != null) return;
            string menuPath = Path.Combine(gameData, "System", "HPMenu.rus");
            try
            {
                if (File.Exists(menuPath))
                    foreach (string raw in File.ReadLines(menuPath))
                    {
                        string line = raw.Trim();
                        if (line.StartsWith("Options_0057=", StringComparison.OrdinalIgnoreCase))
                        {
                            caption = line.Substring("Options_0057=".Length).Trim();
                            break;
                        }
                    }
            }
            catch (Exception error)
            {
                Debug.LogWarning("Save caption: " + error.Message);
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            useSkinFont = true;
#else
            try
            {
                captionFont = Font.CreateDynamicFontFromOSFont(SerifFonts, 24);
            }
            catch (Exception error)
            {
                Debug.LogWarning("Save caption font: " + error.Message);
            }
            if (!captionFont)
                captionFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
#endif
        }

        internal void Show()
        {
            if (active) return;
            active = true;
            previousTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            until = Time.unscaledTime + CaptionSeconds;
            Debug.Log("Save book caption shown: " + caption);
        }

        internal void End()
        {
            if (!active) return;
            active = false;
            Time.timeScale = previousTimeScale;
            Debug.Log("Save book caption hidden");
        }

        private void Update()
        {
            if (active && Time.unscaledTime >= until) End();
        }

        private void OnGUI()
        {
            if (!active || Event.current.type != EventType.Repaint) return;
            int oldDepth = GUI.depth;
            Color oldColor = GUI.color;
            GUI.depth = -10000;
            float width = Screen.width, height = Screen.height, scale = height / 480f;

            // UGameEngine::Draw's FlashFog quad: RGB (0, 0.1, 0.25), W 0.2.
            GUI.color = new Color(0f, 0.1f, 0.25f, 0.2f);
            GUI.DrawTexture(new Rect(0f, 0f, width, height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            style ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false
            };
            if (useSkinFont) style.font = GUI.skin.font;
            else if (captionFont) style.font = captionFont;
            style.fontSize = Mathf.Max(8, Mathf.RoundToInt(24f * scale));
            style.normal.textColor = Color.white;
            GUI.Label(new Rect(0f, height * .5f - 60f * scale, width, 120f * scale), caption, style);

            GUI.color = oldColor;
            GUI.depth = oldDepth;
        }

        private void OnDisable()
        {
            End();
        }

        private void OnDestroy()
        {
            End();
            if (ReferenceEquals(current, this)) current = null;
        }
    }
}
