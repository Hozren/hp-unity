using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Hp2.Geometry;
using Hp2.Music;
using UnityEngine;

namespace Hp2.Player
{
    public sealed class CampaignFrontEnd : MonoBehaviour
    {
        private enum Page { Main, NewGame, LoadGame, Options, Video, ConfirmVideo, Sound, Controls, Overwrite, Quit, Lighting, Performance, PerformanceMore, Water, WaterMore }

        private struct Control
        {
            internal string Id;
            internal Rect Bounds;
            internal Action Activate;
            internal Action<int> Adjust;
        }

        private struct Display
        {
            internal Vector2Int Size;
            internal FullScreenMode Mode;

            internal static Display Current => new Display
            {
                Size = new Vector2Int(Screen.width, Screen.height),
                Mode = Screen.fullScreenMode
            };

            internal void Apply() => Screen.SetResolution(Size.x, Size.y, Mode);
        }

        private static readonly Color Gold = new Color(1f, .87f, .54f);
        private static readonly Color Panel = new Color(.055f, .058f, .085f, .97f);
        private static readonly Color PreviewBackground = new Color(.13f, .14f, .18f);
        private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

        private readonly Dictionary<string, string> labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Control> controls = new List<Control>();
        private readonly CampaignSaves.SlotInfo[] saves = new CampaignSaves.SlotInfo[6];
        private Action<int> startGame, loadGame;
        private Action returnToPause;
        private Page pauseRoot;
        private Action clicked;
        private CampaignSaves.SlotInfo latest;
        private Texture2D background, keyUp, keyDown, keyHover, sliderBar, sliderKnob, checkOn, checkOff, slotUp;
        private GUIStyle button, caption, label, centered, dateLabel, locationLabel, slotLocationLabel, thumb, emptySlider;
        private AudioClip click;
        private AudioSource speaker;
        private Page page;
        private string focus;
        private string focusDefault;
        private string frameHoverId;
        private KeyCode qaKey = KeyCode.None;
        private bool qaShift;
        private Vector2 qaPointer;
        private bool qaPointerActive;
        internal string QaFocus => focus;
        internal string QaPage => page.ToString();
        internal void QaKey(KeyCode key, bool shift = false)
        {
            qaKey = key;
            qaShift = shift;
        }
        internal void QaHover(float x, float y, bool active = true)
        {
            qaPointer = new Vector2(x, y);
            qaPointerActive = active;
        }
        private Vector2 Pointer => qaPointerActive ? qaPointer : Event.current.mousePosition;
        private int slot;
        private Vector2Int[] resolutions;
        private int resolution;
        private FullScreenMode screenMode;
        private Display previousDisplay;
        private float confirmUntil;
        public static float MusicGain => PlayerSettings.MusicGain;
        public static float MouseGain => PlayerSettings.MouseGain;
        public static bool InvertMouse => PlayerSettings.InvertMouse;

        public void Initialize(string data, Action<int> start, Action<int> load)
        {
            startGame = start;
            loadGame = load;
            PlayerSettings.Load(data);
            ApplyStartupDisplay();
            ReadText(Path.Combine(data, "System", "HPMenu.rus"));
            ReadText(Path.Combine(data, "System", "Startup.rus"));
            Texture2D Image(string name) => UiTextureOverrides.TryLoad("FrontEnd", name, out var hd)
                ? hd
                : Resources.Load<Texture2D>("FrontEnd/" + name);
            background = Image("Background");
            if (background) background.wrapMode = TextureWrapMode.Clamp;
            keyUp = Image("buttonUp");
            keyDown = Image("buttonDown");
            keyHover = Image("buttonHover");
            if (!keyHover) keyHover = keyUp;
            slotUp = Image("buttonThumbUp");
            sliderBar = Image("HP2Slider");
            sliderKnob = Image("HP2SliderKnob");
            checkOn = Image("CheckBoxOn");
            checkOff = Image("CheckBoxOff");
            click = Resources.Load<AudioClip>("FrontEnd/Button0");
            speaker = gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.ignoreListenerPause = true;
            MapSoundEffects.SetListenerVolume(PlayerSettings.SoundGain);
            ResetPage();
        }

        private static void ApplyStartupDisplay()
        {
            if (Application.isEditor || Application.isBatchMode || Application.platform == RuntimePlatform.WebGLPlayer) return;
            string[] args = Environment.GetCommandLineArgs();
            var current = Display.Current;
            var mode = Array.IndexOf(args, "-screen-fullscreen") >= 0 || Array.IndexOf(args, "-window-mode") >= 0
                ? current.Mode : PlayerSettings.LoadDisplayMode();
            var size = PlayerSettings.LoadDisplaySize(mode, current.Size);
            if (Array.IndexOf(args, "-screen-width") >= 0) size.x = current.Size.x;
            if (Array.IndexOf(args, "-screen-height") >= 0) size.y = current.Size.y;
            if (size != current.Size || mode != current.Mode) new Display { Size = size, Mode = mode }.Apply();
        }

        private void ReadText(string file)
        {
            string section = "";
            foreach (string raw in File.ReadLines(file))
            {
                string line = raw.Trim();
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    section = line.Substring(1, line.Length - 2);
                    continue;
                }
                int split = line.IndexOf('=');
                if (split < 1) continue;
                string key = line.Substring(0, split).Trim();
                string value = line.Substring(split + 1).Trim();
                if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
                    value = value.Substring(1, value.Length - 2);
                labels[section + "." + key] = value;
            }
        }

        private string T(string id) => labels.TryGetValue("All." + id, out var value) ? value : id;
        private string Windows(string section, string key) => labels.TryGetValue(
            "IDDIALOG_FrontEndPage" + section + ".IDC_" + key, out var value) ? value : key;

        private string Location(CampaignSaves.SlotInfo save) => LocationFor(save.MapName, save.MapState);

        internal string LocationFor(string mapPath, string mapState = null)
        {
            string name = Path.GetFileNameWithoutExtension(mapPath ?? "");
            if (string.IsNullOrEmpty(name)) return "Локация неизвестна";
            return name.ToLowerInvariant() switch
            {
                "privetdr" when string.Equals(mapState, "GState010", StringComparison.OrdinalIgnoreCase) => "Косой переулок",
                "privetdr" => "Тисовая улица",
                "flyingfordcutscene" => "Летающий «Форд»",
                "adv1willow" => T("Maps_0013"),
                "grounds_night" or "grounds_hub" => T("Maps_0003"),
                "entryhall_hub" or "entry" => "Вестибюль Хогвартса",
                "grandstaircase_hub" => T("Maps_0009"),
                "greathall_g" => T("Maps_0005"),
                "adv3dungeonquest" => T("Maps_0002"),
                "adv4greenhouse" => "Теплицы Хогвартса",
                "adv6goyle" => "Тайник Гойла",
                "adv7slythcomroom" => T("Maps_0021"),
                "adv8forest" => T("Maps_0014"),
                "adv9aragog" => "Логово Арагога",
                "adv11acorridor" => T("Maps_0018"),
                "adv11bsecrets" => "Подземелья Тайной комнаты",
                "adv12chamber" => "Тайная комната",
                "arena" => "Дуэльная арена",
                "beanrewardroom" => "Бонусная комната",
                "ch1rictusempra" => T("Maps_0006"),
                "ch2skurge" => T("Maps_0008"),
                "ch3diffindo" => T("Maps_0011"),
                "ch4spongify" => T("Maps_0001"),
                "ch6wizardcard" => T("Maps_0024"),
                "ch7gryffindor" => T("Maps_0007"),
                "quidditch" or "quidditch_intro" => "Стадион для квиддича",
                "sepia_hallway" => "Коридор Хогвартса",
                "credits" => "Титры",
                "startup" => Windows("MainMenu", "Title"),
                "transition" => "Переход",
                _ => name.StartsWith("Duel", StringComparison.OrdinalIgnoreCase) ? "Дуэльный клуб" : name
            };
        }

        public void ResetPage()
        {
            if (page == Page.ConfirmVideo) previousDisplay.Apply();
            returnToPause = null;
            RefreshSaves();
            Go(Page.Main);
        }

        internal void OpenPauseSettings(bool controls, Action back)
        {
            returnToPause = back;
            pauseRoot = controls ? Page.Controls : Page.Options;
            Go(pauseRoot);
        }

        internal void ClosePauseSettings()
        {
            if (returnToPause == null) return;
            if (page == Page.ConfirmVideo) previousDisplay.Apply();
            returnToPause = null;
            Go(Page.Main);
        }

        internal void HandlePauseEscape()
        {
            if (page == Page.ConfirmVideo) CancelVideo();
            else if (page == Page.PerformanceMore) Go(Page.Performance,"perf-more");
            else if (page == Page.Lighting) Go(Page.Video,"lighting-quality");
            else if (page == Page.Water) Go(Page.Video,"water");
            else if (page == Page.WaterMore) Go(Page.Water,"water-more");
            else BackFromSettings(Page.Options);
        }

        private void BackFromSettings(Page previous)
        {
            if (returnToPause != null && page == pauseRoot)
            {
                var back = returnToPause;
                ClosePauseSettings();
                back();
            }
            else if (previous == Page.Main) ResetPage();
            else Go(previous);
        }

        private void OnDestroy()
        {
            foreach (var save in saves)
                if (save?.Preview) Destroy(save.Preview);
        }

        private void RefreshSaves()
        {
            latest = null;
            for (int i = 0; i < saves.Length; i++)
            {
                if (saves[i]?.Preview) Destroy(saves[i].Preview);
                var save = saves[i] = CampaignSaves.ReadSlot(i + 1);
                if (save?.Available == true && (latest == null ||
                    (save.SavedUtc ?? DateTimeOffset.MinValue) > (latest.SavedUtc ?? DateTimeOffset.MinValue)))
                    latest = save;
            }
        }

        private static string SlotId(int number) => "slot-" + number;
        private int FirstFreeSlot() => Array.FindIndex(saves, save => save == null) + 1;

        private void Go(Page next, string selected = null)
        {
            page = next;
            focusDefault = selected ?? (next switch
            {
                Page.Main => latest != null ? "continue" : "new",
                Page.NewGame => SlotId(Mathf.Max(1, FirstFreeSlot())),
                Page.ConfirmVideo or Page.Overwrite or Page.Quit => "back",
                _ => null
            });
            focus = focusDefault;
        }

        private void ShowSlots(bool load)
        {
            RefreshSaves();
            Go(load ? Page.LoadGame : Page.NewGame);
        }

        private void ShowVideo(string selected = null)
        {
            var display = Display.Current;
            resolutions = Screen.resolutions.Select(r => new Vector2Int(r.width, r.height))
                .Concat(new[] { new Vector2Int(800, 600), new Vector2Int(960, 540), new Vector2Int(1024, 768),
                    new Vector2Int(1280, 720), display.Size })
                .Distinct().OrderBy(r => r.x).ThenBy(r => r.y).ToArray();
            resolution = Array.IndexOf(resolutions, display.Size);
            screenMode = display.Mode;
            Go(Page.Video, selected);
        }

        private void ApplyVideo()
        {
            previousDisplay = Display.Current;
            new Display { Size = resolutions[resolution], Mode = screenMode }.Apply();
            confirmUntil = Time.realtimeSinceStartup + 12f;
            Go(Page.ConfirmVideo);
        }

        private void CancelVideo()
        {
            previousDisplay.Apply();
            // Keep the previous values selected while the deferred Screen.SetResolution takes effect.
            resolution = Array.IndexOf(resolutions, previousDisplay.Size);
            screenMode = previousDisplay.Mode;
            Go(Page.Video, "screen-mode");
        }

        private void KeepVideo()
        {
            var applied = Display.Current;
            if (PlayerSettings.SaveDisplay(applied.Size, applied.Mode)) ShowVideo("screen-mode");
            else CancelVideo();
        }

        private void Update()
        {
            if (page == Page.ConfirmVideo && Time.realtimeSinceStartup >= confirmUntil) CancelVideo();
        }

        private void Styles()
        {
            if (button != null) return;
            button = new GUIStyle(GUI.skin.button)
            {
                fontSize = 17, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(6, 6, 7, 7), padding = new RectOffset(8, 8, 2, 3)
            };
            button.normal.background = keyUp;
            button.hover.background = button.focused.background = keyHover;
            button.active.background = keyDown;
            button.normal.textColor = button.active.textColor = button.focused.textColor = Color.white;
            button.hover.textColor = Gold;
            caption = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter, fontSize = 22, fontStyle = FontStyle.Bold, wordWrap = true
            };
            caption.normal.textColor = Gold;
            label = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft, fontSize = 17, wordWrap = true
            };
            label.normal.textColor = Color.white;
            centered = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
            dateLabel = new GUIStyle(centered) { fontSize = 14 };
            dateLabel.normal.textColor = new Color(.82f, .85f, .93f);
            locationLabel = new GUIStyle(centered) { fontSize = 15, fontStyle = FontStyle.Bold };
            locationLabel.padding = new RectOffset(3, 3, 0, 0);
            slotLocationLabel = new GUIStyle(locationLabel) { wordWrap = false, clipping = TextClipping.Clip };
            emptySlider = new GUIStyle { fixedHeight = 16 };
            thumb = new GUIStyle { fixedWidth = 13, fixedHeight = 20 };
            // The native slider handles dragging. Its visible thumb is drawn after the track fill.
            thumb.normal.background = thumb.hover.background = thumb.active.background = Texture2D.whiteTexture;
        }

        private static void Fill(Rect rect, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private static void PagePanel(Page page)
        {
            float height = page == Page.Options ? 310f :
                page == Page.Sound || page == Page.ConfirmVideo ? 236f : 448f;
            var panel = new Rect(24f, 150f, 552f, height);
            Fill(panel, new Color(.045f, .06f, .11f, .86f));
            Color edge = new Color(1f, .87f, .54f, .5f);
            Fill(new Rect(panel.x, panel.y, panel.width, 1f), edge);
            Fill(new Rect(panel.x, panel.yMax - 1f, panel.width, 1f), edge);
            Fill(new Rect(panel.x, panel.y, 1f, panel.height), edge);
            Fill(new Rect(panel.xMax - 1f, panel.y, 1f, panel.height), edge);
        }

        private void Register(Rect bounds, string id, Action action, Action<int> adjust = null)
        {
            controls.Add(new Control { Id = id, Bounds = bounds, Activate = action, Adjust = adjust });
        }

        private void Button(Rect bounds, string id, string text, Action action, bool available = true)
        {
            if (available) Register(bounds, id, action);
            // The light sits outside the whole button rectangle and below the
            // button art, and appears for both keyboard focus and mouse hover.
            if (available && (id == frameHoverId || (focus == id && frameHoverId == null)))
                MagicFocus.Rounded(bounds, 10f);
            bool old = GUI.enabled;
            GUI.enabled = available;
            if (GUI.Button(bounds, text, button))
            {
                focus = id;
                clicked = action;
            }
            GUI.enabled = old;
        }

        private void Row(float y, string id, string text, Action action, bool available = true) =>
            Button(new Rect(176, y, 248, 42), id, text, action, available);

        private void Back(Action action) => Button(new Rect(40, 542, 144, 42), "back", "Назад", action);
        private void Heading(string text) => GUI.Label(new Rect(28, 168, 544, 40), text, caption);

        private void LocationLabel(Rect bounds, string text)
        {
            int size = 15;
            slotLocationLabel.fontSize = size;
            while (size > 11 && slotLocationLabel.CalcSize(new GUIContent(text)).x > bounds.width)
            {
                size--;
                slotLocationLabel.fontSize = size;
            }
            GUI.Label(bounds, text, slotLocationLabel);
        }

        private void DrawMain()
        {
            float y = 190;
            if (latest != null)
            {
                Row(y, "continue", "Продолжить", () => loadGame(latest.Number));
                Fill(new Rect(125, y + 47, 350, 48), Panel);
                LocationLabel(new Rect(129, y + 47, 342, 25), Location(latest));
                GUI.Label(new Rect(129, y + 71, 342, 22), latest.LocalTime, dateLabel);
                y += 106;
            }
            Row(y, "new", "Новая игра", () => ShowSlots(false));
            Row(y + 53, "load", "Загрузить игру", () => ShowSlots(true));
            Row(y + 106, "options", "Настройки", () => Go(Page.Options));
            Row(y + 159, "quit", "Выход", () => Go(Page.Quit));
        }

        private void DrawSlots(bool load)
        {
            Heading(load ? "Загрузить игру" : "Новая игра");
            for (int i = 0; i < saves.Length; i++)
            {
                int number = i + 1;
                var save = saves[i];
                string id = SlotId(number);
                bool available = !load || save?.Available == true;
                var card = new Rect(38 + 178 * (i % 3), 202 + 165 * (i / 3), 168, 153);
                var frame = new Rect(card.x + 6, card.y + 6, 156, 87.75f);
                var panel = new Rect(frame.x, frame.yMax, frame.width, 53);
                bool hot = available && (id == frameHoverId || (focus == id && frameHoverId == null));
                if (hot) MagicFocus.Rounded(card, 10f);
                if (slotUp) GUI.DrawTexture(card, slotUp);
                Fill(frame, PreviewBackground);
                if (save?.Preview) GUI.DrawTexture(frame, save.Preview, ScaleMode.ScaleToFit);
                else GUI.Label(frame, save == null ? "Свободно" : save.Available ? "Нет кадра" : "Недоступно", dateLabel);
                Fill(new Rect(frame.x + 4, frame.y + 4, 26, 22), Panel);
                GUI.Label(new Rect(frame.x + 4, frame.y + 4, 26, 22), number.ToString(), locationLabel);
                Fill(panel, Panel);
                if (save != null)
                {
                    LocationLabel(new Rect(panel.x + 3, panel.y, panel.width - 6, 33), Location(save));
                    GUI.Label(new Rect(panel.x, panel.y + 33, panel.width, 20), save.LocalTime, dateLabel);
                }

                if (!available) continue;
                Action select = () => SelectSlot(number, load);
                Register(card, id, select);
                if (GUI.Button(card, GUIContent.none, GUIStyle.none))
                {
                    focus = id;
                    clicked = select;
                }
                if (card.Contains(Pointer))
                    Fill(card, new Color(1f, .94f, .78f, .07f));
            }
            Back(ResetPage);
        }

        private void SelectSlot(int number, bool load)
        {
            if (load) loadGame(number);
            else if (saves[number - 1] == null) startGame(number);
            else
            {
                slot = number;
                Go(Page.Overwrite);
            }
        }

        private void DrawOverwrite()
        {
            var save = saves[slot - 1];
            Heading("Перезаписать сохранение?");
            Fill(new Rect(126, 216, 348, 99), Panel);
            GUI.Label(new Rect(136, 222, 328, 28), "Ячейка " + slot, centered);
            GUI.Label(new Rect(136, 250, 328, 32), Location(save), locationLabel);
            GUI.Label(new Rect(136, 282, 328, 25), save.LocalTime, dateLabel);
            Row(331, "overwrite", "Перезаписать", () => startGame(slot));
            Back(() => Go(Page.NewGame, SlotId(slot)));
        }

        private void DrawVideo()
        {
            Heading(Windows("ConfigVideo", "Title"));
            GUI.Label(new Rect(82, 211, 190, 40), "Режим экрана", label);
            DisplayMode(new Rect(267, 211, 158, 40), "screen-mode", "Полноэкранный", PlayerSettings.FullscreenMode);
            DisplayMode(new Rect(433, 211, 97, 40), "window-mode", "Оконный", FullScreenMode.Windowed);
            GUI.Label(new Rect(82, 255, 206, 40), Windows("ConfigVideo", "Resolution"), label);
            Button(new Rect(293, 255, 41, 40), "previous-size", "‹",
                () => resolution = (resolution + resolutions.Length - 1) % resolutions.Length);
            var size = resolutions[resolution];
            GUI.Label(new Rect(335, 255, 138, 40), size.x + " × " + size.y, centered);
            Button(new Rect(474, 255, 41, 40), "next-size", "›", () => resolution = (resolution + 1) % resolutions.Length);
            var current = Display.Current;
            Row(300, "apply", "Применить", ApplyVideo, size != current.Size || screenMode != current.Mode);
            float angle = PlayerSettings.FieldOfView;
            Slider(345, "fov", "Угол обзора", angle, Mathf.Min(50f, angle), Mathf.Max(130f, angle), 1f,
                value => value.ToString("0") + "°", PlayerSettings.SetFieldOfView);
            Toggle(390, "dolly-zoom-camera", "Регулировка расстояния камеры", PlayerSettings.DollyZoomCamera,
                PlayerSettings.SetDollyZoomCamera);
            var player = GetComponent<CampaignPlayer>();
            Toggle(435, "enhanced-lighting", "Улучшенное освещение", player.EnhancedLighting, player.SetEnhancedLighting);
            Row(480, "lighting-quality", "Качество освещения", () => Go(Page.Lighting,"shadow-quality"));
            Button(new Rect(330,542,206,42),"water","Вода",()=>Go(Page.Water,"water-Ripples"));
            Back(() => Go(Page.Options));
        }

        static readonly string[] waterLabels = { "Рябь на воде", "Течение и водопады", "Блики на волнах",
            "Пена на порогах", "Цвет воды", "Прозрачные лужи", "Круги от дождя", "Волны от шагов и заклинаний",
            "Преломление", "Отражения на воде", "Световые узоры на дне", "Струи и брызги фонтанов",
            "Мокрый камень у фонтанов", "Водяная пыль у водопада" };
        private void DrawWater()
        {
            bool more = page==Page.WaterMore;
            Heading(more ? "Вода  2 / 2" : "Вода  1 / 2");
            int first = more ? 7 : 0;
            for (int i=first;i<Math.Min(first+7,PlayerSettings.WaterEffects.Length);i++)
            {
                var effect=PlayerSettings.WaterEffects[i];
                Toggle(205+44*(i-first),"water-"+effect,waterLabels[i],
                    PlayerSettings.WaterEnabled(effect),v=>PlayerSettings.SetWater(effect,v));
            }
            Button(new Rect(330,542,206,42),"water-more",more?"‹ Страница 1":"Страница 2 ›",
                ()=>Go(more?Page.Water:Page.WaterMore));
            Back(()=>Go(Page.Video,"water"));
        }

        static readonly string[] featureNames={
            "Кэш материалов теней","Тени по изменениям сцены","Объединение теней моделей","Пространственный индекс",
            "Инстансинг теней","Отсечение по глубине (Hi-Z)","Отсечение источников света",
            "Геометрия в потоках (Jobs)","Подготовленные карты","Кэш моделей между картами",
            "Скиннинг теней на GPU","Уровни детализации (LOD)","Потоковая загрузка текстур"
        };
        private void DrawPerformance(bool more)
        {
            Heading(more ? "Производительность  2 / 2" : "Производительность  1 / 2");
            int first=more?7:0;
            for(int i=first;i<Math.Min(first+7,featureNames.Length);i++)
            {
                var f=PlayerSettings.Features[i];
                Toggle(202+40*(i-first),"perf-"+f,featureNames[i],PlayerSettings.Selected(f),
                    value=>PlayerSettings.SetFeature(f,value));
            }
            GUI.Label(new Rect(36,487,528,45),"Изменения при следующей загрузке карты",centered);
            Button(new Rect(330,542,206,42),"perf-more",more?"‹ Страница 1":"Страница 2 ›",
                ()=>Go(more?Page.Performance:Page.PerformanceMore));
            Back(()=>Go(Page.Options,"performance"));
        }

        private void DrawLighting()
        {
            Heading("Качество освещения");
            void Level(int y, string id, string name, PlayerSettings.Effect effect)
            {
                Slider(y,id,name,PlayerSettings.Quality(effect),0,3,1,
                    v => (int)v switch { 0 => "Нет", 1 => "Низкое", 2 => "Среднее", _ => "Высокое" },
                    v => PlayerSettings.SetQuality(effect,(int)v));
            }
            Level(228,"shadow-quality","Тени",PlayerSettings.Effect.Shadow);
            Level(290,"bounce-quality","Переотражения",PlayerSettings.Effect.Bounce);
            Level(352,"shaft-quality","Объёмные лучи",PlayerSettings.Effect.Shaft);
            Level(414,"reflection-quality","Отражения",PlayerSettings.Effect.Reflection);
            GUI.Label(new Rect(46,478,508,42),"Для улучшенного освещения в вестибюле",centered);
            Back(() => Go(Page.Video,"lighting-quality"));
        }

        private void DisplayMode(Rect bounds, string id, string text, FullScreenMode mode)
        {
            bool selected = (mode == FullScreenMode.Windowed) == (screenMode == FullScreenMode.Windowed);
            Button(bounds, id, text, () => { if (!selected) screenMode = mode; });
            if (selected) Fill(new Rect(bounds.x + 8, bounds.yMax - 5, bounds.width - 16, 2), Gold);
        }

        private void DrawVideoConfirmation()
        {
            Heading("Сохранить параметры экрана?");
            int seconds = Mathf.Max(0, Mathf.CeilToInt(confirmUntil - Time.realtimeSinceStartup));
            GUI.Label(new Rect(125, 227, 350, 54), $"Возврат к прежним параметрам через {seconds} с", centered);
            Row(310, "keep", "Сохранить", KeepVideo);
            Back(CancelVideo);
        }

        private void DrawSound()
        {
            Heading(Windows("ConfigSound", "Title"));
            Slider(238, "sound", Windows("ConfigSound", "SoundVolume"), PlayerSettings.SoundGain, 0f, 1f, .01f, Percent, value =>
            {
                PlayerSettings.SetSoundGain(value);
                MapSoundEffects.SetListenerVolume(PlayerSettings.SoundGain);
            });
            Slider(307, "music", Windows("ConfigSound", "MusicVolume"), MusicGain, 0f, 1f, .01f, Percent,
                PlayerSettings.SetMusicGain);
            Back(() => Go(Page.Options));
        }

        private void DrawControls()
        {
            Heading(T("Options_0012"));
            Slider(216, "sensitivity", T("Options_0013"), MouseGain, .2f, 2f, .1f,
                value => value.ToString("0.0", Russian) + "×", PlayerSettings.SetMouseGain);
            Toggle(275, "invert", T("Options_0035"), InvertMouse, PlayerSettings.SetInvertMouse);
            Toggle(329, "crosshair", "Прицел", PlayerSettings.Crosshair, PlayerSettings.SetCrosshair);
            Toggle(383, "auto-aim", "Автоприцеливание", PlayerSettings.AutoAim, PlayerSettings.SetAutoAim);
            var map = returnToPause != null ? GetComponent<CampaignPlayer>().Active : null;
            var follow = map ? map.GetComponentInChildren<Hp2.Preview.StandardFollowCamera>(true) : null;
            Toggle(437, "auto-center-camera", T("InGameMenu_0032"),
                follow ? follow.AutoCenterCamera : PlayerSettings.AutoCenterCamera, value =>
                {
                    if (PlayerSettings.SetAutoCenterCamera(value) && follow) follow.SetBasiliskAutoCenter(null);
                });
            Toggle(489, "keyboard-look", "Прицеливание с клавиатуры", PlayerSettings.KeyboardLook,
                PlayerSettings.SetKeyboardLook);
            Back(() => BackFromSettings(Page.Options));
            Button(new Rect(376, 542, 184, 42), "reset-controls", "Сбросить", ResetControls);
        }

        internal void ResetControls()
        {
            PlayerSettings.ResetControls();
            var map = returnToPause != null ? GetComponent<CampaignPlayer>().Active : null;
            var follow = map ? map.GetComponentInChildren<Hp2.Preview.StandardFollowCamera>(true) : null;
            if (follow) follow.SetBasiliskAutoCenter(null);
        }

        private void Toggle(float y, string id, string text, bool value, Action<bool> set)
        {
            var bounds = new Rect(64, y, 472, 42);
            var check = new Rect(69, y + 9, 24, 24);
            bool hot = id == frameHoverId || (focus == id && frameHoverId == null);
            Action toggle = () => set(!value);
            Register(bounds, id, toggle);
            if (hot) MagicFocus.Rounded(check, 7f);
            GUI.DrawTexture(check, value ? checkOn : checkOff);
            GUI.Label(new Rect(105, y, 421, bounds.height), text, label);
            if (GUI.Button(bounds, GUIContent.none, GUIStyle.none))
            {
                focus = id;
                clicked = toggle;
            }
        }

        private static string Percent(float value) => Mathf.RoundToInt(value * 100) + "%";

        private void Slider(float y, string id, string name, float value, float min, float max, float step,
            Func<float, string> format, Action<float> set)
        {
            var bounds = new Rect(64, y, 472, 42);
            var track = page==Page.Lighting ? new Rect(245,y+12,158,16) : new Rect(274, y + 12, 175, 16);
            bool hot = id == frameHoverId || (focus == id && frameHoverId == null);
            float Quantize(float v) => Mathf.Clamp(Mathf.Round(v / step) * step, min, max);
            Register(bounds, id, null, direction => set(Quantize(value + direction * step)));
            if (Event.current.type == EventType.MouseDown && bounds.Contains(Event.current.mousePosition)) focus = id;
            // Suppress the native track and thumb visuals. Keep native drag and pointer capture.
            var oldColor = GUI.color;
            GUI.color = Color.clear;
            float next = Quantize(GUI.HorizontalSlider(track, value, min, max, emptySlider, thumb));
            GUI.color = oldColor;
            if (next != Quantize(value)) set(next);

            GUI.Label(new Rect(69, y, 198, 42), name, label);
            GUI.Label(page==Page.Lighting ? new Rect(410,y,125,42) : new Rect(459, y, 71, 42), format(next), centered);
            if (sliderBar) GUI.DrawTexture(track, sliderBar);
            float fill = 6.5f + (track.width - 13f) * Mathf.InverseLerp(min, max, next);
            Fill(new Rect(track.x + fill, track.y + 4, Mathf.Max(0f, track.width - fill - 4), 8),
                new Color(.11f, .15f, .10f, .95f));
            var knob = new Rect(track.x + fill - 6.5f, track.y - 2, 13, 20);
            if (hot) MagicFocus.Rounded(knob, 7f);
            if (sliderKnob) GUI.DrawTexture(knob, sliderKnob);
        }

        public void Draw(string error, bool drawBackground = true)
        {
            Styles();
            frameHoverId = null;
            if (controls.Count > 0)
            {
                float hoverScale = Mathf.Min(Screen.width / 600f, Screen.height / 600f);
                var hoverOffset = new Vector2((Screen.width - 600f * hoverScale) / 2f,
                    (Screen.height - 600f * hoverScale) / 2f);
                Vector2 hoverPointer = qaPointerActive ? qaPointer
                    : (Event.current.mousePosition - hoverOffset) / hoverScale;
                for (int i = controls.Count - 1; i >= 0; i--)
                    if (controls[i].Bounds.Contains(hoverPointer))
                    {
                        frameHoverId = controls[i].Id;
                        break;
                    }
            }
            controls.Clear();
            clicked = null;
            var evt = Event.current;
            bool shift = evt.shift;
            var key = KeyCode.None;
            if (evt.type == EventType.KeyDown && IsNavigationKey(evt.keyCode))
            {
                if (evt.keyCode != KeyCode.Escape || returnToPause == null) key = evt.keyCode;
                evt.Use();
            }
            if (qaKey != KeyCode.None)
            {
                key = qaKey;
                shift = qaShift;
                qaKey = KeyCode.None;
            }

            var previous = GUI.matrix;
            float scale = Mathf.Min(Screen.width / 600f, Screen.height / 600f);
            var offset = new Vector3((Screen.width - 600f * scale) / 2f, (Screen.height - 600f * scale) / 2f, 0f);
            if (drawBackground)
            {
                Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(.047f, .043f, .039f));
                if (background)
                {
                    float width = 533.33f * scale;
                    float height = 457.78f * scale;
                    float left = (Screen.width - width) / 2f;
                    GUI.DrawTextureWithTexCoords(new Rect(0, 0, Screen.width, offset.y + height), background,
                        new Rect(-left / width, 0, Screen.width / width, 1f + offset.y / height));
                }
            }
            GUI.matrix = Matrix4x4.TRS(offset, Quaternion.identity, new Vector3(scale, scale, 1f));
            if (page == Page.Options || page == Page.Video || page == Page.ConfirmVideo ||
                page == Page.Sound || page == Page.Controls || page == Page.Lighting || page == Page.Water || page == Page.WaterMore || page == Page.Performance || page == Page.PerformanceMore) PagePanel(page);
            switch (page)
            {
                case Page.Main: DrawMain(); break;
                case Page.NewGame: DrawSlots(false); break;
                case Page.LoadGame: DrawSlots(true); break;
                case Page.Overwrite: DrawOverwrite(); break;
                case Page.Options:
                    Heading("Настройки");
                    Row(214, "video", Windows("Config", "VideoConfig"), () => ShowVideo());
                    Row(272, "sound", Windows("Config", "SoundConfig"), () => Go(Page.Sound));
                    Row(330, "controls", Windows("Config", "JoystickConfig"), () => Go(Page.Controls));
                    Row(388,"performance","Производительность",()=>Go(Page.Performance));
                    Back(() => BackFromSettings(Page.Main));
                    break;
                case Page.Performance: DrawPerformance(false); break;
                case Page.PerformanceMore: DrawPerformance(true); break;
                case Page.Video: DrawVideo(); break;
                case Page.Lighting: DrawLighting(); break;
                case Page.Water: case Page.WaterMore: DrawWater(); break;
                case Page.ConfirmVideo: DrawVideoConfirmation(); break;
                case Page.Sound: DrawSound(); break;
                case Page.Controls: DrawControls(); break;
                case Page.Quit:
                    Heading(T("Main_Menu_0006"));
                    Row(247, "confirm-quit", "Выйти", Application.Quit);
                    Back(ResetPage);
                    break;
            }
            string notice = string.IsNullOrEmpty(error) ? PlayerSettings.SaveError : error;
            if (!string.IsNullOrEmpty(notice)) GUI.Box(new Rect(197, 542, 363, 42), notice);
            GUI.matrix = previous;

            int selected = controls.FindIndex(c => c.Id == focus);
            if (selected < 0)
            {
                selected = controls.FindIndex(c => c.Id == focusDefault);
                if (selected < 0) selected = 0;
                focus = controls[selected].Id;
            }
            if (clicked != null) Activate(clicked);
            else if (key != KeyCode.None) Navigate(key, shift, selected);
        }

        private static bool IsNavigationKey(KeyCode key) => key == KeyCode.Tab || key == KeyCode.Escape ||
            key == KeyCode.Return || key == KeyCode.KeypadEnter || key == KeyCode.Space ||
            key == KeyCode.LeftArrow || key == KeyCode.RightArrow || key == KeyCode.UpArrow || key == KeyCode.DownArrow;

        private void Activate(Action action)
        {
            if (action == null) return;
            if (click) speaker.PlayOneShot(click);
            action();
        }

        private void Navigate(KeyCode key, bool shift, int selected)
        {
            var current = controls[selected];
            switch (key)
            {
                case KeyCode.Escape:
                    Activate(controls.Find(c => c.Id == "back").Activate);
                    return;
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                case KeyCode.Space:
                    Activate(current.Activate);
                    return;
                case KeyCode.Tab:
                    focus = controls[(selected + (shift ? -1 : 1) + controls.Count) % controls.Count].Id;
                    return;
            }

            bool horizontal = key == KeyCode.LeftArrow || key == KeyCode.RightArrow;
            int direction = key == KeyCode.LeftArrow || key == KeyCode.UpArrow ? -1 : 1;
            if (horizontal && current.Adjust != null)
            {
                current.Adjust(direction);
                return;
            }

            float best = float.PositiveInfinity;
            foreach (var candidate in controls)
            {
                var delta = candidate.Bounds.center - current.Bounds.center;
                float forward = direction * (horizontal ? delta.x : delta.y);
                if (forward <= 1f) continue;
                float across = Mathf.Abs(horizontal ? delta.y : delta.x);
                float cost = forward + 3f * across;
                if (cost >= best) continue;
                best = cost;
                focus = candidate.Id;
            }
        }
    }
}
