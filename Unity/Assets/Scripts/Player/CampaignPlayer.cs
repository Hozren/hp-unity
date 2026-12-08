using System;
using System.IO;
using System.Collections;
using Hp2.Packages;
using Hp2.Cutscenes;
using System.Linq;
using Hp2.Preview;
using UnityEngine;
using UnityEngine.Networking;

namespace Hp2.Player
{
    public sealed class CampaignPlayer : MonoBehaviour
    {
        private string folder;
        private string[] maps = Array.Empty<string>();
        private string message;
        private string[] states = Array.Empty<string>();
        private int stateIndex;
        private Vector2 scroll;
        private MapPreview active;
        private Camera menuCamera;
        private CampaignFrontEnd frontEnd;
        private AudioListener menuListener;
        private AudioSource menuMusic;
        private bool browser;
        private bool playSelectedMap = true;
        private string buildTime;
        private CampaignPauseMenu pauseMenu;
        internal string GameDataFolder => folder;
        internal MapPreview Active => active;
        internal CampaignFrontEnd FrontEnd => frontEnd;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartPlayer()
        {
            if (Application.isEditor) return;
            Application.runInBackground = true;
            new GameObject("Campaign player").AddComponent<CampaignPlayer>();
        }

        private void Start()
        {
            string stamp = Path.Combine(Application.dataPath, "build-time.txt");
            if (File.Exists(stamp))
            {
                buildTime = File.ReadAllText(stamp).Trim();
                Debug.Log("Campaign build " + buildTime);
            }
            menuCamera = gameObject.AddComponent<Camera>();
            menuCamera.clearFlags = CameraClearFlags.SolidColor;
            menuCamera.backgroundColor = Color.black;
            try
            {
                folder = Option("--game-data") ?? FindGameData();
                Scan();
                menuListener = gameObject.AddComponent<AudioListener>();
                frontEnd = gameObject.AddComponent<CampaignFrontEnd>();
                frontEnd.Initialize(folder, StartSlot, LoadSlot);
                pauseMenu = gameObject.AddComponent<CampaignPauseMenu>();
                pauseMenu.Initialize(this);
                string requested = Option("--map");
                string capture = Option("--capture-frame");
                bool captureDisplay = Array.IndexOf(Environment.GetCommandLineArgs(), "--capture-display") >= 0;
                if (capture != null) Application.runInBackground = true;
                string requestedState = Option("--game-state");
                if (requestedState != null && requested == null) throw new ArgumentException("--game-state requires --map");
                string loadSlot = Option("--load-slot");
                if (loadSlot != null)
                {
                    if (requested != null || capture != null) throw new ArgumentException("--load-slot cannot be combined with --map or --capture-frame");
                    if (!int.TryParse(loadSlot, out int slot) || slot < 0) throw new ArgumentException("--load-slot requires a nonnegative slot number");
                    LoadSlot(slot);
                    if (!active) Application.Quit(1);
                    return;
                }
                bool newGame = Array.IndexOf(Environment.GetCommandLineArgs(), "--new-game") >= 0;
                if (requested != null && newGame) throw new ArgumentException("Use --new-game or --map");
                if (newGame)
                {
                    BeginCampaign();
                    if (capture != null)
                    {
                        if (!active) Application.Quit(1);
                        else if (captureDisplay) StartCoroutine(CaptureDisplay(capture, OpeningCaptureDelay()));
                        else StartCoroutine(CaptureOpening(capture, OpeningCaptureDelay()));
                    }
                    return;
                }
                if (capture != null && requested == null)
                {
                    StartCoroutine(LoadMenuMusic());
                    StartCoroutine(CaptureDisplay(capture, OpeningCaptureDelay()));
                    return;
                }
                if (requested != null)
                {
                    string name = Path.GetFileNameWithoutExtension(requested);
                    string path = Array.Find(maps, item => string.Equals(
                        Path.GetFileNameWithoutExtension(item), name, StringComparison.OrdinalIgnoreCase));
                    if (path == null) throw new FileNotFoundException("Map not found: " + requested);
                    bool playFromMap = Array.IndexOf(Environment.GetCommandLineArgs(), "--play-map") >= 0;
                    Open(path, playFromMap, requestedState ?? "GState000");
                    if (capture != null)
                    {
                        if (active == null) Application.Quit(1);
                        else if (captureDisplay) StartCoroutine(CaptureDisplay(capture, OpeningCaptureDelay()));
                        else if (playFromMap) StartCoroutine(CaptureOpening(capture, OpeningCaptureDelay()));
                        else CaptureFrame(active.GetComponentInChildren<Camera>(), capture);
                    }
                }
                else StartCoroutine(LoadMenuMusic());
            }
            catch (Exception exception)
            {
                Report(exception);
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "--capture-frame") >= 0)
                    Application.Quit(1);
            }
        }

        private static float OpeningCaptureDelay()
        {
            string raw = Option("--capture-after");
            if (raw == null) return .5f;
            if (!float.TryParse(raw, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var seconds) || seconds < 0 ||
                float.IsInfinity(seconds) || float.IsNaN(seconds))
                throw new ArgumentException("--capture-after requires a nonnegative time in seconds");
            return seconds;
        }

        private IEnumerator CaptureOpening(string output, float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (!active)
            {
                Debug.LogError("No map loaded during campaign capture");
                Application.Quit(1);
                yield break;
            }
            foreach (var camera in active.GetComponentsInChildren<Camera>())
                if (camera.isActiveAndEnabled)
                {
                    CaptureFrame(camera, output);
                    yield break;
                }
            Debug.LogError("No active camera during campaign capture");
            Application.Quit(1);
        }

        private static IEnumerator CaptureDisplay(string output, float delay)
        {
            if (delay > 0) yield return new WaitForSecondsRealtime(delay);
            yield return new WaitForEndOfFrame();
            Texture2D pixels = null;
            int exitCode = 0;
            try
            {
                pixels = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.GetFullPath(output), pixels.EncodeToPNG());
                Debug.Log("Captured player display " + output);
            }
            catch (Exception error) { Debug.LogException(error); exitCode = 1; }
            finally { Destroy(pixels); }
            Application.Quit(exitCode);
        }

        private static void CaptureFrame(Camera camera, string output) => Application.Quit(WriteCameraFrame(camera, output));

        internal static int WriteCameraFrame(Camera camera, string output)
        {
            try
            {
                File.WriteAllBytes(Path.GetFullPath(output), RenderCameraFrame(camera, 960, 540, false));
                Debug.Log("Captured map frame " + output);
                return 0;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return 1;
            }
        }

        internal static byte[] RenderCameraFrame(Camera camera, int width, int height, bool jpeg)
        {
            var previous = RenderTexture.active;
            var originalTarget = camera.targetTexture;
            RenderTexture target = null;
            Texture2D pixels = null;
            try
            {
                target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                return jpeg ? pixels.EncodeToJPG(85) : pixels.EncodeToPNG();
            }
            finally
            {
                camera.targetTexture = originalTarget;
                RenderTexture.active = previous;
                if (target) RenderTexture.ReleaseTemporary(target);
                Destroy(pixels);
            }
        }

        internal static string Option(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            if (i < 0) return null;
            if (++i == args.Length || args[i].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("Missing value for " + name);
            return args[i];
        }

        private static string FindGameData()
        {
            var folder = Directory.GetParent(Application.dataPath);
            for (var dir = folder; dir != null; dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, "GameData");
                if (Directory.Exists(Path.Combine(candidate, "Maps"))) return candidate;
            }
            return Path.Combine(folder.FullName, "GameData");
        }

        private void Scan()
        {
            maps = Array.Empty<string>();
            message = null;
            try
            {
                maps = Directory.GetFiles(Path.Combine(folder, "Maps"), "*.unr");
                Array.Sort(maps, StringComparer.OrdinalIgnoreCase);
                states = new CampaignState(Path.Combine(folder, "System", "FrontEnd.ini")).ValidStates
                    .OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToArray();
                stateIndex = 0;
                if (maps.Length == 0) message = "No .unr maps found.";
            }
            catch (Exception exception) { Report(exception); }
        }

        private void Report(Exception exception)
        {
            message = exception.Message;
            Debug.LogError(exception);
        }

        private void BeginCampaign()
        {
            // The original Windows frontend starts a new slot at PrivetDr.unr.
            Open(Path.Combine(folder, "Maps", "PrivetDr.unr"), true);
        }

        private void StartSlot(int slot)
        {
            BeginCampaign();
            if (active) CampaignSaves.Begin(active, slot);
        }

        private void LoadSlot(int slot)
        {
            try
            {
                Activate(CampaignSaves.Load(slot));
                Debug.Log($"Loaded campaign slot {slot}: {Path.GetFileName(active.MapPath)}");
                string output = Option("--verify-restored-world");
                if (output != null)
                    File.WriteAllText(output, JsonUtility.ToJson(active.CaptureWorld()));
            }
            catch (Exception exception) { Report(exception); }
        }

        private void Activate(MapPreview map)
        {
            active = map;
            Verification.WillowRouteVerification.Install(active);
            menuCamera.enabled = false;
            menuListener.enabled = false;
            if (menuMusic) menuMusic.Stop();
            message = null;
        }

        private void Open(string path, bool playCampaign = false, string initialState = "GState000")
        {
            try
            {
                Activate(MapPreview.Open(UnrealPackage.Open(path), playCampaign, initialState));
                Debug.Log("Opened campaign map " + Path.GetFileName(path) + " in " + active.StateAtLoad);
            }
            catch (Exception exception) { Report(exception); }
        }

        private IEnumerator LoadMenuMusic()
        {
            string file = Path.Combine(folder, "Music", "Front_End_Music.ogg");
            if (!File.Exists(file)) yield break;
            menuMusic = gameObject.AddComponent<AudioSource>();
            menuMusic.playOnAwake = false;
            menuMusic.loop = true;
            menuMusic.ignoreListenerVolume = true;
            using (var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(Path.GetFullPath(file)).AbsoluteUri, AudioType.OGGVORBIS))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning("Front_End_Music: " + request.error);
                    yield break;
                }
                menuMusic.clip = DownloadHandlerAudioClip.GetContent(request);
            }
            if (!active)
            {
                menuMusic.volume = CampaignFrontEnd.MusicGain;
                menuMusic.Play();
                Debug.Log("Playing Front_End_Music");
            }
        }

        private void OnDestroy()
        {
            if (menuMusic && menuMusic.clip) Destroy(menuMusic.clip);
        }

        public void ReturnFromCredits()
        {
            Debug.Log("Returning from credits to menu");
            CloseMap(false);
        }

        private void CloseMap(bool showBrowser)
        {
            pauseMenu?.Close();
            CampaignSaves.FinishEntry(active);
            active.gameObject.SetActive(false);
            Destroy(active.gameObject);
            active = null;
            menuCamera.enabled = true;
            menuListener.enabled = true;
            if (menuMusic && menuMusic.clip) menuMusic.Play();
            else if (!menuMusic) StartCoroutine(LoadMenuMusic());
            browser = showBrowser;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            frontEnd?.ResetPage();
        }

        private void Update()
        {
            if (!active && menuMusic) menuMusic.volume = CampaignFrontEnd.MusicGain;
            if (!Input.GetKeyDown(KeyCode.F1)) return;
            if (active)
            {
                CloseMap(true);
                return;
            }
            else browser = !browser;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            frontEnd?.ResetPage();
        }

        private void OnGUI()
        {
            if (active != null) return;
            if (!browser && frontEnd)
            {
                frontEnd.Draw(message);
                return;
            }
            GUILayout.BeginArea(new Rect(16, 16, Mathf.Min(Screen.width - 32, 600), Screen.height - 32));
            if (!string.IsNullOrEmpty(buildTime)) GUILayout.Label("Сборка " + buildTime);
            GUILayout.Label("Game data folder");
            folder = GUILayout.TextField(folder ?? "");
            if (GUILayout.Button("Read maps")) Scan();
            if (!string.IsNullOrEmpty(message)) GUILayout.Label(message);
            if (maps.Length > 0 && GUILayout.Button("New game")) BeginCampaign();
            playSelectedMap = GUILayout.Toggle(playSelectedMap, "Запускать сюжет карты");
            if (states.Length > 0)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Map preview state");
                if (GUILayout.Button("<", GUILayout.Width(32))) stateIndex = (stateIndex + states.Length - 1) % states.Length;
                GUILayout.Label(states[stateIndex]);
                if (GUILayout.Button(">", GUILayout.Width(32))) stateIndex = (stateIndex + 1) % states.Length;
                GUILayout.EndHorizontal();
            }
            scroll = GUILayout.BeginScrollView(scroll);
            foreach (string path in maps)
            {
                if (GUILayout.Button(Path.GetFileNameWithoutExtension(path)))
                    Open(path, playSelectedMap, initialState: states.Length > 0 ? states[stateIndex] : "GState000");
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button("Главное меню")) browser = false;
            if (GUILayout.Button("Quit")) Application.Quit();
            GUILayout.EndArea();
        }
    }
}




