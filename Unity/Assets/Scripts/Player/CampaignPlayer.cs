using System;
using System.IO;
using System.IO.Compression;
using System.Collections;
using Hp2.Packages;
using Hp2.Cutscenes;
using Hp2.Geometry;
using System.Linq;
using Hp2.Preview;
using UnityEngine;
using UnityEngine.Networking;

namespace Hp2.Player
{
    [DefaultExecutionOrder(-90)]
    public sealed class CampaignPlayer : MonoBehaviour
    {
        private string folder;
        private string[] maps = Array.Empty<string>();
        private string message;
        private string[] states = Array.Empty<string>();
        private MapPreview active;
        private Camera menuCamera;
        private CampaignFrontEnd frontEnd;
        private AudioListener menuListener;
        private AudioSource menuMusic;
        private string buildTime;
        private CampaignPauseMenu pauseMenu;
        private CampaignDebugPanel debugPanel;
        private bool debugOpen;
        private bool? trialLighting;
        private string lightingMap;
        private int lightingProfile;
        private static readonly int TrialProfile = Shader.PropertyToID("_Hp2TrialProfile");
        internal bool LightingAvailable => lightingProfile != 0;
        internal bool EnhancedLighting => trialLighting ?? PlayerSettings.EnhancedLighting;
        internal bool LightingEnabled => EnhancedLighting && LightingAvailable;

        internal void SetEnhancedLighting(bool enabled)
        {
            if (!PlayerSettings.SetEnhancedLighting(enabled)) return;
            trialLighting = null;
            Shader.SetGlobalFloat(TrialProfile, LightingEnabled ? lightingProfile : 0);
        }

        private void SyncLighting()
        {
            string path = active ? active.MapPath : null;
            if (path == lightingMap) return;
            lightingMap = path;
            lightingProfile = Hp2.Rendering.HallSources.Supports(Path.GetFileNameWithoutExtension(path)) ? 1 : 0;
            Shader.SetGlobalFloat(TrialProfile, LightingEnabled ? lightingProfile : 0);
        }

        internal void ToggleLighting()
        {
            if (!debugOpen || !LightingAvailable) return;
            trialLighting = !EnhancedLighting;
            Shader.SetGlobalFloat(TrialProfile, LightingEnabled ? lightingProfile : 0);
            Debug.Log($"Trial lighting {lightingProfile} enabled={LightingEnabled}");
        }
#if UNITY_WEBGL && !UNITY_EDITOR
        private Font webFont;
#endif
        internal string[] DebugMaps => maps;
        internal string[] DebugStates => states;
        internal string Message => message;
        internal string BuildTime => buildTime;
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
#if UNITY_WEBGL && !UNITY_EDITOR
            webFont = Resources.Load<Font>("Fonts/NotoSans-Regular");
            StartCoroutine(StartWeb());
#else
            Initialize();
#endif
        }

        private void Initialize()
        {
            try
            {
#if !UNITY_WEBGL || UNITY_EDITOR
                folder = Option("--game-data") ?? FindGameData();
#endif
                TextureOverrides.SetRoot(folder);
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--faculty-room")>=0)
                {
                    gameObject.AddComponent<FacultyRoom>().Open(folder,Option("--faculty-qa"));
                    return;
                }
                string schoolOutput = Option("--school-preview");
                if (schoolOutput != null)
                {
                    StartCoroutine(SchoolPreview.Render(folder,schoolOutput));
                    return;
                }
                string clipOutput = Option("--render-loading-clip");
                if (clipOutput != null)
                {
                    StartCoroutine(LoadingClipCapture.Render(folder, clipOutput));
                    return;
                }
                Scan();
                menuListener = gameObject.AddComponent<AudioListener>();
                frontEnd = gameObject.AddComponent<CampaignFrontEnd>();
                frontEnd.Initialize(folder, StartSlot, LoadSlotFromMenu);
                pauseMenu = gameObject.AddComponent<CampaignPauseMenu>();
                pauseMenu.Initialize(this);
                debugPanel = new CampaignDebugPanel(this);
                MapLoadingScreen.Install(gameObject, folder);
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
                    StartCoroutine(LoadSlotAtStartup(slot));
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

#if UNITY_WEBGL && !UNITY_EDITOR
        private IEnumerator StartWeb()
        {
            folder = "/hp2/GameData";
            TextureOverrides.SetRoot(folder);
            MapLoadingScreen.Install(gameObject, folder);
            var job = MapLoadingScreen.Track(LoadWebData());
            yield return MapLoadingScreen.Run(job);
            if (job.Error != null) Report(job.Error);
            if (message == null) Initialize();
        }

        private IEnumerator LoadWebData()
        {
            message = "Загрузка данных игры…";
            MapLoadingScreen.SetProgress(0f, "Данные игры");
            string[] archives;
            using (var manifest = UnityWebRequest.Get(WebDataUrl("archives.txt")))
            {
                var operation = manifest.SendWebRequest();
                while (!operation.isDone) yield return null;
                if (manifest.result != UnityWebRequest.Result.Success)
                    throw new IOException(manifest.error);
                archives = manifest.downloadHandler.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            }
            for (int i = 0; i < archives.Length; i++)
            {
                string stage = "Данные игры " + (i + 1) + "/" + archives.Length;
                using var request = UnityWebRequest.Get(WebDataUrl(archives[i]));
                var operation = request.SendWebRequest();
                while (!operation.isDone)
                {
                    float part = Mathf.Clamp01(request.downloadProgress);
                    MapLoadingScreen.SetProgress((i + part * .3f) / archives.Length, stage);
                    yield return null;
                }
                if (request.result != UnityWebRequest.Result.Success)
                    throw new IOException(archives[i] + ": " + request.error);
                using (var contents = new MemoryStream(request.downloadHandler.data, false))
                using (var archive = new ZipArchive(contents, ZipArchiveMode.Read))
                {
                    long total = 0;
                    foreach (var item in archive.Entries)
                        if (!string.IsNullOrEmpty(item.FullName) && !item.FullName.EndsWith("/")) total += item.Length;
                    long done = 0;
                    var buffer = new byte[64 * 1024];
                    var sliceClock = System.Diagnostics.Stopwatch.StartNew();
                    foreach (var entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.FullName) || entry.FullName.EndsWith("/")) continue;
                        string path = Path.GetFullPath(Path.Combine(folder, entry.FullName));
                        if (!path.StartsWith(folder + "/", StringComparison.Ordinal))
                            throw new InvalidDataException("Invalid campaign data path: " + entry.FullName);
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        using var input = entry.Open();
                        using var output = File.Open(path, FileMode.Append);
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            output.Write(buffer, 0, read);
                            done += read;
                            if (sliceClock.ElapsedMilliseconds < 18) continue;
                            float local = .3f + .7f * (total > 0 ? Mathf.Clamp01((float)done / total) : 1f);
                            MapLoadingScreen.SetProgress((i + local) / archives.Length, stage);
                            yield return null;
                            sliceClock.Restart();
                        }
                        if (sliceClock.ElapsedMilliseconds >= 18)
                        {
                            float local = .3f + .7f * (total > 0 ? Mathf.Clamp01((float)done / total) : 1f);
                            MapLoadingScreen.SetProgress((i + local) / archives.Length, stage);
                            yield return null;
                            sliceClock.Restart();
                        }
                    }
                    MapLoadingScreen.SetProgress((i + 1f) / archives.Length, stage);
                }
            }
            message = null;
        }

        private static string WebDataUrl(string relative) =>
            Application.streamingAssetsPath + "/CampaignData/" + relative;
#endif

        internal static UnityWebRequest RequestMusic(string file)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            string name = Path.GetFileNameWithoutExtension(file) + ".mp3";
            return UnityWebRequestMultimedia.GetAudioClip(WebDataUrl("Music/" + Uri.EscapeDataString(name)), AudioType.MPEG);
#else
            return UnityWebRequestMultimedia.GetAudioClip(new Uri(Path.GetFullPath(file)).AbsoluteUri, AudioType.OGGVORBIS);
#endif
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
            StartCoroutine(StartSlotWithLoading(slot));
        }

        private IEnumerator StartSlotWithLoading(int slot)
        {
            MapPreview loaded = null;
            var job = MapLoadingScreen.Track(BeginCampaignWork(map => loaded = map));
            yield return MapLoadingScreen.Run(job);
            if (job.Error != null)
            {
                Report(job.Error);
                yield break;
            }
            try
            {
                Activate(loaded);
                if (active) CampaignSaves.Begin(active, slot);
            }
            catch (Exception exception) { Report(exception); }
        }

        private IEnumerator BeginCampaignWork(Action<MapPreview> loaded)
        {
            MapPreview map = null;
            bool success = false;
            try
            {
                string path = Path.Combine(folder, "Maps", "PrivetDr.unr");
                map = MapPreview.PrepareOpen(UnrealPackage.Open(path), out var load, true, "GState000");
                yield return load;
                loaded(map);
                success = true;
            }
            finally
            {
                if (!success && map) Destroy(map.gameObject);
            }
        }

        private void LoadSlotFromMenu(int slot)
        {
            StartCoroutine(LoadSlotWithLoading(slot, false));
        }

        private IEnumerator LoadSlotAtStartup(int slot)
        {
            yield return LoadSlotWithLoading(slot, true);
        }

        private IEnumerator LoadSlotWithLoading(int slot, bool quitOnFailure)
        {
            MapPreview loaded = null;
            var job = MapLoadingScreen.Track(CampaignSaves.LoadWork(slot, map => loaded = map));
            yield return MapLoadingScreen.Run(job);
            if (job.Error != null) Report(job.Error);
            else
            {
                try
                {
                    Activate(loaded);
                    Debug.Log($"Loaded campaign slot {slot}: {Path.GetFileName(active.MapPath)}");
                    string output = Option("--verify-restored-world");
                    if (output != null)
                        File.WriteAllText(output, JsonUtility.ToJson(active.CaptureWorld()));
                }
                catch (Exception exception) { Report(exception); }
            }
            if (quitOnFailure && !active) Application.Quit(1);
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
                var next = MapPreview.Open(UnrealPackage.Open(path), playCampaign, initialState);
                if (!string.Equals(initialState, "GState000", StringComparison.OrdinalIgnoreCase))
                    next.State.GrantDebugStoryRewards();
                Activate(next);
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
            using (var request = RequestMusic(file))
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
            Shader.SetGlobalFloat(TrialProfile, 0);
            if (menuMusic && menuMusic.clip) Destroy(menuMusic.clip);
        }

        public void ReturnFromCredits()
        {
            Debug.Log("Returning from credits to menu");
            CloseMap();
        }

        private void CloseMap()
        {
            CloseDebug();
            pauseMenu?.Close();
            CampaignSaves.FinishEntry(active);
            active.gameObject.SetActive(false);
            Destroy(active.gameObject);
            active = null;
            menuCamera.enabled = true;
            menuListener.enabled = true;
            if (menuMusic && menuMusic.clip) menuMusic.Play();
            else if (!menuMusic) StartCoroutine(LoadMenuMusic());
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            frontEnd?.ResetPage();
        }

        internal void ScanDebugFolder(string dataFolder)
        {
            folder = dataFolder;
            Scan();
        }

        internal void OpenDebugMap(string path, bool playCampaign, string state, string selectedStart)
        {
            var next = MapPreview.Open(UnrealPackage.Open(path), playCampaign, state, selectedStart: selectedStart);
            next.State.GrantDebugStoryRewards();
            CloseDebug();
            if (active)
            {
                CampaignSaves.FinishEntry(active);
                active.gameObject.SetActive(false);
                Destroy(active.gameObject);
            }
            Activate(next);
        }

        internal void CloseDebug()
        {
            if (!debugOpen) return;
            debugOpen = false;
            pauseMenu.CloseDebug();
            debugPanel.Close();
        }

        private void Update()
        {
            SyncLighting();
            if (!active && menuMusic) menuMusic.volume = CampaignFrontEnd.MusicGain;
            if (debugPanel == null) return;
            if (MapLoadingScreen.Active || CampaignSaveNotice.Active || Hp2.Spells.WizardCardPickups.Celebrating) return;
            if (Input.GetKeyDown(KeyCode.F1))
            {
                ToggleDebugPanel();
            }
            else if (debugOpen && Input.GetKeyDown(KeyCode.Escape)) CloseDebug();
            if (debugOpen) debugPanel.Update();
        }

        private void OnGUI()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (webFont && GUI.skin.font != webFont) GUI.skin.font = webFont;
            if (!frontEnd && !MapLoadingScreen.Active && !string.IsNullOrEmpty(message))
                GUI.Label(new Rect(20, 20, Screen.width - 40, 40), message);
#endif
            if (debugOpen) debugPanel.Draw();
            else if (!active && frontEnd && !MapLoadingScreen.Active) frontEnd.Draw(message);
        }

        internal void ToggleDebugPanel()
        {
            if (debugPanel == null) return;
            if (debugOpen)
            {
                CloseDebug();
                return;
            }
            debugOpen = true;
            if (active)
            {
                pauseMenu.OpenDebug();
                active.DebugSceneComponent<Hp2.Spells.SpellInteraction>()?.CancelPlayerAim();
            }
            debugPanel.Open();
        }

        internal void ShowDebugTab(int index, int progressPage = 0)
        {
            debugPanel?.ShowTab(index, progressPage);
        }
    }
}
