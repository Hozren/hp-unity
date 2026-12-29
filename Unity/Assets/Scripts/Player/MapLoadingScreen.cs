using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hp2.Cutscenes;
using Hp2.Geometry;
using Hp2.Packages;
using UnityEngine;
using UnityEngine.Video;

namespace Hp2.Player
{
    // The original baseConsole loading branch draws FELoadingScreen from
    // hgame.u, scaled by screen height, at the left edge of the centred 4:3
    // frame, with the HPMenu Options_0058 caption centred separately.
    [DefaultExecutionOrder(-200)]
    internal sealed class MapLoadingScreen : MonoBehaviour
    {
        private const float DotIntervalSeconds = .3f;
        private static MapLoadingScreen current;
        private static readonly string[] SerifFonts =
            { "Times New Roman", "Liberation Serif", "DejaVu Serif", "Georgia" };
        private static readonly string[] DotSuffixes = { "", ".", "..", "..." };

        internal sealed class Work
        {
            internal readonly IEnumerator Routine;
            internal Exception Error;
            internal Work(IEnumerator routine) { Routine = routine; }
        }

        internal static bool Active => current && current.open;

        private bool open;
        private int shows;
        private bool useSkinFont;
        private Texture2D art;
        private Font captionFont;
        private GUIStyle captionStyle;
        private string caption = "Загрузка игры";
        private readonly List<string> clips = new List<string>();
        private VideoPlayer videoPlayer;
        private RenderTexture videoTexture;
        private Texture2D clipPoster;
        private bool videoFailed;
        private string forcedClip, selectedClip;
        private int lastClipIndex = -1, shownDots = -1;
        private float shownAt;
        private float progress, shownProgress;
        private string progressStatus = "";
        private GUIStyle progressLeftStyle, progressPercentStyle;

        internal static MapLoadingScreen Install(GameObject host, string gameData)
        {
            var screen = host.GetComponent<MapLoadingScreen>();
            if (!screen) screen = host.AddComponent<MapLoadingScreen>();
            current = screen;
            screen.Load(gameData);
            return screen;
        }

        internal static void SetProgress(float value, string status = null)
        {
            if (!current) return;
            current.progress = Mathf.Clamp01(value);
            if (status != null) current.progressStatus = status;
            if (current.progress >= 1f) current.progressStatus = "";
            if (current.progress < current.shownProgress) current.shownProgress = current.progress;
        }

        private void Load(string gameData)
        {
            caption = ReadCaption(gameData);
            if (art)
            {
                Destroy(art);
                art = null;
            }
            try
            {
                string gamePath = Path.Combine(gameData, "System", "hgame.u");
                if (File.Exists(gamePath))
                {
                    var game = UnrealPackage.Open(gamePath);
                    art = BeanRoomTimer.ReadIcon(game, new SurfaceTextures(game), "FELoadingScreen", masked: false);
                    if (!art) Debug.LogWarning("Map loading screen texture FELoadingScreen is missing");
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("Map loading screen: " + error.Message);
            }
            LoadClips();
#if UNITY_WEBGL && !UNITY_EDITOR
            // CampaignPlayer installs the bundled Cyrillic font into GUI.skin.
            useSkinFont = true;
#else
            try
            {
                captionFont = Font.CreateDynamicFontFromOSFont(SerifFonts, 24);
            }
            catch (Exception error)
            {
                Debug.LogWarning("Map loading screen font: " + error.Message);
            }
            if (!captionFont)
                captionFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
#endif
        }

        private void LoadClips()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return;
#else
            clips.Clear();
            try
            {
                string folder = Path.Combine(Application.streamingAssetsPath, "LoadingClips");
                if (Directory.Exists(folder))
                {
                    string[] files = Directory.GetFiles(folder, "*.mp4", SearchOption.TopDirectoryOnly);
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    clips.AddRange(files);
                }
                forcedClip = CampaignPlayer.Option("--loading-clip");
                Debug.Log(clips.Count == 0
                    ? "Map loading clips: none, using static FELoadingScreen"
                    : "Map loading clips: " + clips.Count + " available");
            }
            catch (Exception error)
            {
                Debug.LogWarning("Map loading clips: " + error.Message);
            }
#endif
        }

        private static string ReadCaption(string gameData)
        {
            string menuPath = Path.Combine(gameData, "System", "HPMenu.rus");
            if (!File.Exists(menuPath)) return "Загрузка игры";
            try
            {
                foreach (string raw in File.ReadLines(menuPath))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("Options_0058=", StringComparison.OrdinalIgnoreCase))
                        return line.Substring("Options_0058=".Length).Trim();
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("Map loading caption: " + error.Message);
            }
            return "Загрузка игры";
        }

        internal static void Begin()
        {
            if (!current) return;
            if (current.shows++ == 0)
            {
                current.open = true;
                current.shownAt = Time.unscaledTime;
                current.shownDots = -1;
                current.progress = 0f;
                current.shownProgress = 0f;
                current.progressStatus = "";
                Debug.Log("Map loading screen shown");
                current.PrepareClip();
            }
        }

        internal static void End()
        {
            if (!current || current.shows == 0) return;
            current.shows--;
            if (current.shows == 0)
            {
                current.open = false;
                if (current.videoPlayer) current.videoPlayer.Stop();
                Debug.Log("Map loading screen hidden");
            }
        }

        internal static Work Track(IEnumerator routine) => new Work(routine);

        // Run the whole load while the loading screen keeps rendering. Nested
        // iterators are advanced explicitly so an exception anywhere in the
        // load still closes the screen instead of leaving it frozen.
        internal static IEnumerator Run(Work work)
        {
            Begin();
            var stack = new Stack<IEnumerator>();
            stack.Push(work.Routine);
            try
            {
                yield return null;
                while (stack.Count > 0)
                {
                    bool moved;
                    try { moved = stack.Peek().MoveNext(); }
                    catch (Exception error)
                    {
                        work.Error = error;
                        break;
                    }
                    if (!moved) { stack.Pop(); continue; }
                    object current = stack.Peek().Current;
                    if (current is IEnumerator nested) { stack.Push(nested); continue; }
                    yield return current;
                }
                if (work.Error == null && current)
                {
                    current.progress = 1f;
                    current.shownProgress = 1f;
                    current.progressStatus = "";
                    yield return null;
                }
            }
            finally
            {
                while (stack.Count > 0)
                {
                    try { (stack.Pop() as IDisposable)?.Dispose(); }
                    catch { }
                }
                End();
            }
        }

        private void PrepareClip()
        {
            videoFailed = false;
            selectedClip = null;
            if (clips.Count == 0) return;
            int index = ChooseClip();
            if (index < 0) return;
            string file = clips[index];
            try
            {
                if (clipPoster) Destroy(clipPoster);
                clipPoster = null;
                string posterPath = Path.ChangeExtension(file, ".png");
                if (File.Exists(posterPath))
                {
                    var poster = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Loading clip poster" };
                    if (poster.LoadImage(File.ReadAllBytes(posterPath), true)) clipPoster = poster;
                    else Destroy(poster);
                }
                if (!videoPlayer)
                {
                    videoPlayer = gameObject.AddComponent<VideoPlayer>();
                    videoPlayer.playOnAwake = false;
                    videoPlayer.source = VideoSource.Url;
                    videoPlayer.renderMode = VideoRenderMode.RenderTexture;
                    videoPlayer.isLooping = true;
                    videoPlayer.waitForFirstFrame = true;
                    videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
                    videoPlayer.skipOnDrop = false;
                    videoPlayer.errorReceived += OnClipError;
                    videoPlayer.prepareCompleted += OnClipPrepared;
                }
                if (!videoTexture)
                {
                    videoTexture = new RenderTexture(1280, 720, 0, RenderTextureFormat.ARGB32)
                    {
                        name = "Loading clip video",
                        useMipMap = false,
                        autoGenerateMips = false
                    };
                    videoTexture.Create();
                }
                videoPlayer.Stop();
                videoPlayer.targetTexture = videoTexture;
                videoPlayer.url = new Uri(Path.GetFullPath(file)).AbsoluteUri;
                videoPlayer.Play();
                lastClipIndex = index;
                selectedClip = Path.GetFileNameWithoutExtension(file);
                Debug.Log("Map loading clip " + selectedClip);
            }
            catch (Exception error)
            {
                videoFailed = true;
                Debug.LogWarning("Map loading clip: " + error.Message);
            }
        }

        private int ChooseClip()
        {
            if (!string.IsNullOrEmpty(forcedClip))
            {
                for (int i = 0; i < clips.Count; i++)
                {
                    string stem = Path.GetFileNameWithoutExtension(clips[i]);
                    if (stem.Equals(forcedClip, StringComparison.OrdinalIgnoreCase))
                        return i;
                    int dash = stem.IndexOf('-');
                    if (dash >= 0 && (stem.Substring(dash + 1).Equals(forcedClip, StringComparison.OrdinalIgnoreCase) ||
                        stem.Substring(0, dash).Equals(forcedClip, StringComparison.OrdinalIgnoreCase)))
                        return i;
                }
                Debug.LogWarning("Map loading clip '" + forcedClip + "' was not found; using a random clip");
            }
            if (clips.Count == 1) return 0;
            int index = lastClipIndex;
            while (index == lastClipIndex) index = UnityEngine.Random.Range(0, clips.Count);
            return index;
        }

        private void OnClipPrepared(VideoPlayer source)
        {
            if (source && ReferenceEquals(source, videoPlayer) && open)
                Debug.Log("Map loading clip ready " + selectedClip);
        }

        private void OnClipError(VideoPlayer source, string message)
        {
            if (!source || !ReferenceEquals(source, videoPlayer)) return;
            videoFailed = true;
            Debug.LogWarning("Map loading clip " + selectedClip + " failed: " + message);
        }

        private int CurrentDots()
        {
            if (!open) return 0;
            return Mathf.Clamp(Mathf.FloorToInt((Time.unscaledTime - shownAt) / DotIntervalSeconds) % 4, 0, 3);
        }

        private void Update()
        {
            if (!open) return;
            if (shownProgress < progress)
                shownProgress = Mathf.MoveTowards(shownProgress, progress, Mathf.Max(.01f, Time.unscaledDeltaTime) * 1.6f);
            int dots = CurrentDots();
            if (dots == shownDots) return;
            shownDots = dots;
            Debug.Log("Map loading caption dots=" + dots);
        }

        private static void DrawContained(Texture texture, float aspect, float width, float height)
        {
            Rect rect;
            if (width / height > aspect)
            {
                float itemWidth = height * aspect;
                rect = new Rect((width - itemWidth) * .5f, 0f, itemWidth, height);
            }
            else
            {
                float itemHeight = width / aspect;
                rect = new Rect(0f, (height - itemHeight) * .5f, width, itemHeight);
            }
            GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, false);
        }

        private void DrawProgress(float scale, float ui, float width, float height)
        {
            progressLeftStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false
            };
            progressPercentStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleRight,
                wordWrap = false
            };
            Font font = captionStyle.font ? captionStyle.font : GUI.skin.font;
            int fontSize = Mathf.Max(10, Mathf.RoundToInt(16f * scale));
            progressLeftStyle.font = font;
            progressLeftStyle.fontSize = fontSize;
            progressLeftStyle.normal.textColor = new Color(1f, .94f, .8f, 1f);
            progressPercentStyle.font = font;
            progressPercentStyle.fontSize = fontSize;
            progressPercentStyle.normal.textColor = new Color(1f, .88f, .6f, 1f);

            float barWidth = Mathf.Min(width - 80f * ui, 640f * ui);
            float barHeight = Mathf.Max(6f, 10f * ui);
            float border = Mathf.Max(1f, 1f * ui);
            float barX = (width - barWidth) * .5f;
            float barY = height - 34f * ui - barHeight;
            GUI.color = new Color(.55f, .45f, .28f, .82f);
            GUI.DrawTexture(new Rect(barX - border, barY - border, barWidth + border * 2f, barHeight + border * 2f),
                Texture2D.whiteTexture);
            GUI.color = new Color(.035f, .035f, .05f, .94f);
            GUI.DrawTexture(new Rect(barX, barY, barWidth, barHeight), Texture2D.whiteTexture);
            if (shownProgress > .0001f)
            {
                GUI.color = new Color(.96f, .74f, .32f, .98f);
                GUI.DrawTexture(new Rect(barX, barY, barWidth * shownProgress, barHeight), Texture2D.whiteTexture);
            }
            Rect labelRect = new Rect(barX, barY - 30f * ui, barWidth, 26f * ui);
            if (!string.IsNullOrEmpty(progressStatus))
                GUI.Label(labelRect, progressStatus, progressLeftStyle);
            GUI.Label(labelRect, Mathf.RoundToInt(shownProgress * 100f) + "%", progressPercentStyle);
        }

        private void OnGUI()
        {
            if (!open || Event.current.type != EventType.Repaint) return;
            int oldDepth = GUI.depth;
            Color oldColor = GUI.color;
            GUI.depth = -10000;

            float width = Screen.width, height = Screen.height;
            float heightScale = (4f / 3f) / (width / height);
            float scale = height / 480f;
            float left = width * .5f - width * .5f * heightScale;

            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0f, 0f, width, height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            bool playing = videoPlayer && videoTexture && !videoFailed && videoPlayer.isPrepared &&
                videoPlayer.frame >= 0;
            if (playing)
            {
                float videoAspect = videoPlayer.width > 0 && videoPlayer.height > 0
                    ? (float)videoPlayer.width / videoPlayer.height : 16f / 9f;
                DrawContained(videoTexture, videoAspect, width, height);
            }
            else if (clipPoster)
                DrawContained(clipPoster, (float)clipPoster.width / clipPoster.height, width, height);
            else if (art)
                BeanRoomTimer.DrawIcon(new Rect(left, 0f, art.width * scale, art.height * scale), art);

            captionStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false
            };
            if (useSkinFont) captionStyle.font = GUI.skin.font;
            else if (captionFont) captionStyle.font = captionFont;
            captionStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(24f * scale));
            captionStyle.normal.textColor = Color.white;
            float captionX = width * .5f - (width * .5f - width * .25f) * heightScale;
            float captionY = height / 4.5f;
            GUI.Label(new Rect(captionX - width * .5f, captionY - 60f * scale, width, 120f * scale),
                caption + DotSuffixes[CurrentDots()], captionStyle);
            DrawProgress(scale, Mathf.Max(.75f, height / 720f), width, height);

            GUI.color = oldColor;
            GUI.depth = oldDepth;
        }

        private void OnDestroy()
        {
            if (art) Destroy(art);
            if (videoPlayer)
            {
                videoPlayer.errorReceived -= OnClipError;
                videoPlayer.prepareCompleted -= OnClipPrepared;
                videoPlayer.Stop();
                Destroy(videoPlayer);
            }
            if (videoTexture)
            {
                videoTexture.Release();
                Destroy(videoTexture);
            }
            if (clipPoster) Destroy(clipPoster);
            if (CurrentMatches()) current = null;
        }

        private bool CurrentMatches() => ReferenceEquals(current, this);
    }
}
