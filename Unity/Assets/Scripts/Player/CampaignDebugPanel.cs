using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Geometry;
using Hp2.Packages;
using Hp2.Preview;
using Hp2.Spells;
using UnityEngine;

namespace Hp2.Player
{
    internal sealed class CampaignDebugPanel
    {
        private static readonly string[] Tabs = { "Уровень", "Гарри", "Заклинания", "Прогресс" };
        private static readonly string[] SpellModes = { "По сюжету", "Вкл.", "Выкл." };
        private static readonly string[] ProgressPages = { "Факультеты и испытания", "Карточки" };
        private static readonly string[] CardGroups = { "Все", "Бронзовые", "Серебряные", "Золотые" };
        private static readonly Color Accent = new Color(.96f, .78f, .43f);
        private static readonly Color Gold = new Color(1f, .87f, .54f);
        private static readonly Color Muted = new Color(.76f, .79f, .84f);
        private static readonly Color Error = new Color(1f, .54f, .48f);

        private readonly CampaignPlayer owner;
        private CampaignDebugDraft draft;
        private Action pendingAction;
        private string status, error;
        private int tab, progressPage, cardGroup, stateIndex, startIndex, starIndex;
        private string mapSearch = "", cardSearch = "", selectedMap, dataFolder;
        private string[] starts = { null };
        private bool playStory = true;
        private Vector2 scroll, mapScroll;
        private (int Id, int Group, string Name)[] cards;
        private string cardDataFolder;
        private GUIStyle heading, caption, section, mapRow, checkButton, toggleLabel, tabButton, tabActive;
        private Texture2D keyUp, keyDown, keyHover, checkOn, checkOff;
        private GUISkin skin;

        internal CampaignDebugPanel(CampaignPlayer owner) => this.owner = owner;

        internal void Open()
        {
            dataFolder = owner.GameDataFolder;
            if (owner.Active)
            {
                stateIndex = Math.Max(0, Array.FindIndex(owner.DebugStates, x => x == owner.Active.StateAtLoad));
                SelectMap(owner.Active.MapPath, owner.Active.SelectedStartAtLoad);
            }
            else
            {
                tab = 0;
                if (selectedMap == null || !owner.DebugMaps.Contains(selectedMap))
                    SelectMap(owner.DebugMaps.FirstOrDefault());
            }
            ReadDraft();
        }

        internal void Close()
        {
            pendingAction = null;
            draft = null;
            status = error = null;
        }

        internal void ShowTab(int index, int progress = 0)
        {
            if (index >= 0 && index < Tabs.Length)
            {
                tab = index;
                scroll = Vector2.zero;
            }
            if (progress >= 0 && progress < ProgressPages.Length) progressPage = progress;
        }

        internal void Update()
        {
            var action = pendingAction;
            pendingAction = null;
            if (action == null) return;
            try
            {
                error = null;
                action();
            }
            catch (Exception exception)
            {
                error = exception.Message;
                Debug.LogException(exception);
            }
        }

        private void ReadDraft()
        {
            draft = owner.Active ? new CampaignDebugDraft(owner.Active) : null;
            starIndex = 0;
        }

        private void SelectMap(string path, string start = null)
        {
            selectedMap = path;
            startIndex = 0;
            starts = new string[] { null };
            if (path == null) return;
            try
            {
                var package = UnrealPackage.Open(path);
                starts = LevelActors.InLevel(package).Where(actor => MapStart.IsDebugStart(package, actor))
                    .Select(actor => actor.Name).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Prepend(null).ToArray();
                startIndex = Math.Max(0, Array.IndexOf(starts, start));
            }
            catch (Exception exception)
            {
                error = exception.Message;
                Debug.LogException(exception);
            }
        }

        internal void Draw()
        {
            if (heading == null) InitializeStyles();
            if (draft != null && Event.current.type == EventType.KeyDown && GUIUtility.keyboardControl == 0)
            {
                if (Event.current.keyCode == KeyCode.LeftArrow || Event.current.keyCode == KeyCode.RightArrow)
                {
                    tab = (tab + (Event.current.keyCode == KeyCode.LeftArrow ? Tabs.Length - 1 : 1)) % Tabs.Length;
                    scroll = Vector2.zero;
                    Event.current.Use();
                }
            }
            int previousDepth = GUI.depth;
            GUI.depth = -1000;
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, .62f));
            float width = Mathf.Min(880, Screen.width - 24);
            float height = Mathf.Min(700, Screen.height - 24);
            var panel = new Rect((Screen.width - width) / 2, (Screen.height - height) / 2, width, height);
            Fill(panel, new Color(.045f, .06f, .11f, .95f));
            Color edge = new Color(1f, .87f, .54f, .55f);
            Fill(new Rect(panel.x, panel.y, panel.width, 1f), edge);
            Fill(new Rect(panel.x, panel.yMax - 1f, panel.width, 1f), edge);
            Fill(new Rect(panel.x, panel.y, 1f, panel.height), edge);
            Fill(new Rect(panel.xMax - 1f, panel.y, 1f, panel.height), edge);
            Fill(new Rect(panel.x, panel.y, panel.width, 2f), Accent);
            var previousSkin = GUI.skin;
            GUI.skin = skin;
            try
            {
                GUILayout.BeginArea(new Rect(panel.x + 20, panel.y + 16, panel.width - 40, panel.height - 30));
                DrawHeader();
                int selectedTab = draft != null ? Segments(tab, Tabs, 32) : 0;
                if (selectedTab != tab)
                {
                    tab = selectedTab;
                    scroll = Vector2.zero;
                }
                GUILayout.Space(10);
                scroll = GUILayout.BeginScrollView(scroll);
                switch (tab)
                {
                    case 0: DrawLevel(); break;
                    case 1: DrawHarry(); break;
                    case 2: DrawSpells(); break;
                    case 3: DrawProgress(); break;
                }
                GUILayout.EndScrollView();
                DrawFooter();
                GUILayout.EndArea();
            }
            finally
            {
                GUI.skin = previousSkin;
                GUI.depth = previousDepth;
            }
        }

        private void InitializeStyles()
        {
            keyUp = Image("buttonUp");
            keyHover = Image("buttonHover") ?? keyUp;
            keyDown = Image("buttonDown");
            checkOn = Image("CheckBoxOn");
            checkOff = Image("CheckBoxOff");
            heading = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold };
            heading.normal.textColor = Gold;
            section = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold };
            section.normal.textColor = Accent;
            caption = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true };
            caption.normal.textColor = Muted;
            checkButton = new GUIStyle
            {
                fixedWidth = 24, fixedHeight = 24, fontSize = 0, imagePosition = ImagePosition.ImageOnly,
                alignment = TextAnchor.MiddleCenter, border = new RectOffset(0, 0, 0, 0), padding = new RectOffset(0, 0, 0, 0)
            };
            toggleLabel = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft, fontSize = 15, fontStyle = FontStyle.Normal, wordWrap = false
            };
            toggleLabel.normal.textColor = toggleLabel.focused.textColor = Color.white;
            toggleLabel.hover.textColor = toggleLabel.active.textColor = Gold;

            // A private skin copy lets every GUILayout control use the in-game style
            // without touching the global GUI.skin used by pause menu and front-end.
            var custom = ScriptableObject.CreateInstance<GUISkin>();
            foreach (var field in typeof(GUISkin).GetFields(BindingFlags.Public | BindingFlags.Instance))
                if (field.FieldType == typeof(GUIStyle)) field.SetValue(custom, field.GetValue(GUI.skin));
            custom.font = GUI.skin.font;

            var labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = false };
            labelStyle.normal.textColor = Color.white;
            custom.label = labelStyle;

            var button = new GUIStyle(GUI.skin.button)
            {
                fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(6, 6, 7, 7), padding = new RectOffset(8, 8, 2, 3)
            };
            if (keyUp) button.normal.background = keyUp;
            if (keyHover) button.hover.background = button.focused.background = keyHover;
            if (keyDown) button.active.background = keyDown;
            button.normal.textColor = button.active.textColor = button.focused.textColor = Color.white;
            button.hover.textColor = Gold;
            custom.button = button;
            mapRow = new GUIStyle(button) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(12, 8, 2, 3) };

            tabButton = button;
            tabActive = new GUIStyle(button);
            if (keyHover) tabActive.normal.background = tabActive.hover.background = keyHover;
            tabActive.normal.textColor = tabActive.hover.textColor = Gold;

            var input = new GUIStyle(GUI.skin.textField)
            {
                fontSize = 15, border = new RectOffset(2, 2, 2, 2), padding = new RectOffset(6, 6, 4, 4)
            };
            input.normal.background = input.hover.background = Border(new Color(.78f, .62f, .34f, .55f), new Color(.025f, .035f, .07f, .96f));
            input.focused.background = input.active.background = Border(Gold, new Color(.05f, .065f, .12f, 1f));
            input.normal.textColor = input.hover.textColor = input.active.textColor = Color.white;
            input.focused.textColor = Color.white;
            custom.textField = input;

            var scroll = new GUIStyle(GUI.skin.scrollView);
            scroll.normal.background = Solid(new Color(.02f, .03f, .065f, .42f));
            custom.scrollView = scroll;
            var scrollbar = new GUIStyle(GUI.skin.verticalScrollbar) { fixedWidth = 12 };
            scrollbar.normal.background = Solid(new Color(.03f, .045f, .085f, .95f));
            custom.verticalScrollbar = scrollbar;
            var scrollThumb = new GUIStyle(GUI.skin.verticalScrollbarThumb) { fixedWidth = 12 };
            scrollThumb.normal.background = Border(new Color(.62f, .48f, .25f, .9f), new Color(.28f, .22f, .13f, .95f));
            scrollThumb.hover.background = scrollThumb.active.background = Border(Gold, new Color(.42f, .33f, .18f, .98f));
            scrollThumb.normal.textColor = scrollThumb.hover.textColor = scrollThumb.active.textColor = Color.clear;
            custom.verticalScrollbarThumb = scrollThumb;
            if (custom.verticalScrollbarUpButton != null)
                custom.verticalScrollbarUpButton = new GUIStyle(custom.verticalScrollbarUpButton) { fixedHeight = 0 };
            if (custom.verticalScrollbarDownButton != null)
                custom.verticalScrollbarDownButton = new GUIStyle(custom.verticalScrollbarDownButton) { fixedHeight = 0 };
            skin = custom;
        }

        private static Texture2D Image(string name) =>
            UiTextureOverrides.TryLoad("FrontEnd", name, out var hd) ? hd : Resources.Load<Texture2D>("FrontEnd/" + name);

        private static Texture2D Solid(Color color)
        {
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }

        private static Texture2D Border(Color edge, Color fill)
        {
            const int size = 8;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    texture.SetPixel(x, y, x == 0 || y == 0 || x == size - 1 || y == size - 1 ? edge : fill);
            texture.Apply();
            return texture;
        }

        private bool ToggleCheck(bool value, string text)
        {
            GUILayout.BeginHorizontal();
            bool changed = Button(value ? checkOn : checkOff, checkButton, GUILayout.Width(24), GUILayout.Height(24));
            if (Button(text, toggleLabel)) changed = true;
            GUILayout.EndHorizontal();
            return changed ? !value : value;
        }

        private int Segments(int selected, string[] labels, float height)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < labels.Length; i++)
                if (Button(labels[i], i == selected ? tabActive : tabButton,
                        GUILayout.Height(height), GUILayout.ExpandWidth(true)))
                    selected = i;
            GUILayout.EndHorizontal();
            return selected;
        }

        private void DrawHeader()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Дебаг кампании", heading);
            GUILayout.FlexibleSpace();
            if (owner.LightingAvailable)
            {
                if (ToggleCheck(owner.LightingEnabled, "Экспериментальный свет") != owner.LightingEnabled)
                    owner.ToggleLighting();
                GUILayout.Space(12);
            }
            if (Button("Закрыть  ·  F1 / Esc", GUILayout.Height(30))) pendingAction = owner.CloseDebug;
            GUILayout.EndHorizontal();
            if (owner.Active)
            {
                var map = owner.Active;
                string gameState = map.StateAtLoad == map.State.Current ? map.State.Current : map.StateAtLoad + " → " + map.State.Current;
                string saveMode = CampaignSaves.HasOriginalSlot(map) ? "Обычный слот" :
                    CampaignSaves.HasDebugCopy(map) ? "Отладочная копия" : "Сессия без слота";
                GUILayout.Label($"{Path.GetFileNameWithoutExtension(map.MapPath)}   ·   {gameState}   ·   Пауза   ·   {saveMode}   ·   ←/→ — вкладки", caption);
            }
            else GUILayout.Label((string.IsNullOrEmpty(owner.BuildTime) ? "Выбор уровня" : "Сборка " + owner.BuildTime) + "   ·   ←/→ — вкладки", caption);
            GUILayout.Space(6);
        }

        private void DrawLevel()
        {
            if (owner.Active)
            {
                using (new EditorControls(CampaignSaves.HasDebugCheckpoint(owner.Active)))
                {
                    GUILayout.BeginHorizontal();
                    if (Button("Перезапустить карту", GUILayout.Height(29)))
                        pendingAction = () => RestoreLevel(restart: true);
                    if (Button("Загрузить чекпоинт", GUILayout.Height(29)))
                        pendingAction = () => RestoreLevel(restart: false);
                    GUILayout.EndHorizontal();
                }
                GUILayout.Space(12);
            }
            else
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Папка GameData", GUILayout.Width(140));
                dataFolder = GUILayout.TextField(dataFolder ?? "");
                if (Button("Прочитать карты", GUILayout.Width(132))) pendingAction = Rescan;
                GUILayout.EndHorizontal();
            }
            string search = mapSearch;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Поиск карты", GUILayout.Width(140));
            mapSearch = GUILayout.TextField(mapSearch, 120);
            GUILayout.EndHorizontal();
            if (search != mapSearch) mapScroll = Vector2.zero;
            // Keep the whole F1 layout inside short windows (800x600): at
            // 1920x1080 this stays 216 px, while 600 px of window height
            // yields a 96 px list so the load button and footer remain visible.
            mapScroll = GUILayout.BeginScrollView(mapScroll, GUILayout.Height(MapListHeight()));
            foreach (string path in owner.DebugMaps)
            {
                string name = Path.GetFileNameWithoutExtension(path);
                if (!Matches(name, mapSearch)) continue;
                var color = GUI.contentColor;
                if (path == selectedMap) GUI.contentColor = Accent;
                if (Button(name, mapRow, GUILayout.Height(30))) pendingAction = () => SelectMap(path);
                GUI.contentColor = color;
            }
            GUILayout.EndScrollView();
            if (!string.IsNullOrEmpty(owner.Message)) GUILayout.Label(owner.Message, caption);
            string[] states = owner.DebugStates.Length == 0 ? new[] { "GState000" } : owner.DebugStates;
            stateIndex = Choice("Сюжетное состояние", stateIndex, states.Length, states[stateIndex]);
            startIndex = Choice("Точка старта", startIndex, starts.Length, starts[startIndex] ?? "По карте");
            playStory = ToggleCheck(playStory, "Запускать сюжет карты");
            using (new EditorControls(selectedMap != null))
                if (Button(selectedMap == null ? "Загрузить уровень" :
                    "Загрузить " + Path.GetFileNameWithoutExtension(selectedMap), GUILayout.Height(33)))
                    pendingAction = () => owner.OpenDebugMap(selectedMap, playStory, states[stateIndex], starts[startIndex]);
        }

        private static float MapListHeight() => Mathf.Clamp(Screen.height - 504f, 96f, 216f);

        private void RestoreLevel(bool restart)
        {
            var map = owner.Active;
            if (restart) CampaignSaves.UseDebugCopy(map);
            bool restored = restart ? CampaignSaves.DebugRestart(map) : CampaignSaves.Respawn(map);
            if (!restored) throw new InvalidOperationException("Чекпоинт недоступен.");
            Debug.Log($"Campaign debug {(restart ? "restarted" : "restored")} {Path.GetFileNameWithoutExtension(map.MapPath)}");
            owner.CloseDebug();
        }

        private void Rescan()
        {
            owner.ScanDebugFolder(dataFolder);
            stateIndex = 0;
            SelectMap(owner.DebugMaps.FirstOrDefault());
        }

        private void DrawHarry()
        {
            GUILayout.Label("Здоровье", section);
            Field(draft.Health, "HP");
            GUILayout.BeginHorizontal();
            if (Button("Вылечить")) draft.Health.Set(draft.Health.Max);
            var map = owner.Active;
            var duel = map.DebugSceneComponent<DuelEncounter>();
            var flight = map.DebugSceneComponent<SnitchLesson>();
            using (new EditorControls(map.DebugSceneComponent<MapSavePoints>() || (duel && duel.Active) ||
                (flight && flight.DebugFlightActive)))
                if (Button("Обнулить HP")) pendingAction = KillHarry;
            GUILayout.EndHorizontal();
            draft.Invulnerable = ToggleCheck(draft.Invulnerable, "Неуязвимость");
            GUILayout.Space(10);
            GUILayout.Label("Инвентарь", section);
            Field(draft.Beans);
            foreach (var count in draft.Potions) Field(count);
        }

        private void KillHarry()
        {
            var map = owner.Active;
            CampaignSaves.UseDebugCopy(map);
            var duel = map.DebugSceneComponent<DuelEncounter>();
            var flight = map.DebugSceneComponent<SnitchLesson>();
            owner.CloseDebug();
            if (duel && duel.Active) duel.DebugLose();
            else if (flight && flight.DebugFlightActive) flight.DebugLoseFlight();
            else map.DebugSceneComponent<MapSavePoints>()?.DebugDie();
        }

        private void DrawSpells()
        {
            string group = null;
            foreach (var spell in draft.Spells)
            {
                if (spell.Group != group)
                {
                    GUILayout.Space(5);
                    GUILayout.Label(spell.Group, section);
                    group = spell.Group;
                }
                GUILayout.BeginHorizontal();
                var color = GUI.contentColor;
                if (spell.Mode != spell.Original) GUI.contentColor = Accent;
                GUILayout.Label(spell.Name, GUILayout.Width(145));
                GUI.contentColor = color;
                string availability = spell.Available ? "Доступно" :
                    spell.Mode == CampaignState.SpellOverride.Disabled ? "Отключено" : "Не изучено";
                GUILayout.Label(availability, caption, GUILayout.Width(96));
                spell.Mode = (CampaignState.SpellOverride)Segments((int)spell.Mode, SpellModes, 26);
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(8);
            if (Button("Все по сюжету", GUILayout.Height(27)))
                foreach (var spell in draft.Spells) spell.Mode = CampaignState.SpellOverride.Story;
        }

        private void DrawProgress()
        {
            progressPage = Segments(progressPage, ProgressPages, 28);
            if (progressPage == 1)
            {
                DrawCards();
                return;
            }
            GUILayout.Label("Баллы факультетов", section);
            foreach (var house in draft.HousePoints) Field(house);
            GUILayout.Space(8);
            GUILayout.Label("Текущее испытание", section);
            if (draft.Stars != null)
            {
                Field(draft.Stars, suffix: "/ " + draft.StarTotal);
                Field(draft.Score, suffix: draft.RunningChallenge ? "идёт" : "таймер остановлен");
            }
            else GUILayout.Label("На этой карте нет текущего испытания.", caption);
            DrawStarPickup();
            GUILayout.Space(8);
            GUILayout.Label("Лучшие результаты", section);
            foreach (var record in draft.Records) Field(record);
        }

        private void DrawStarPickup()
        {
            var pickups = owner.Active.DebugSceneComponent<ChallengeStarPickups>();
            if (!pickups) return;
            var stars = pickups.DebugAvailableStars().OrderBy(x => x.Final).ThenBy(x => x.Name).ToArray();
            if (stars.Length == 0) return;
            starIndex = Mathf.Clamp(starIndex, 0, stars.Length - 1);
            var selected = stars[starIndex];
            starIndex = Choice("Звезда на карте", starIndex, stars.Length, selected.Name);
            using (new EditorControls(draft.ChangedCount == 0))
                if (Button(selected.Final ? "Подобрать финальную звезду и продолжить" : "Подобрать звезду и продолжить"))
                    pendingAction = () => PickUpStar(pickups, selected.Name);
        }

        private void PickUpStar(ChallengeStarPickups pickups, string name)
        {
            CampaignSaves.UseDebugCopy(owner.Active);
            if (!pickups || !pickups.DebugPickUp(name))
                throw new InvalidOperationException("Звезда недоступна в текущей сцене.");
            owner.CloseDebug();
        }

        private void DrawCards()
        {
            if (cards == null || owner.GameDataFolder != cardDataFolder)
            {
                if (pendingAction == null && error == null) pendingAction = LoadCards;
                GUILayout.Label("Каталог карточек", caption);
                return;
            }
            cardGroup = Segments(cardGroup, CardGroups, 28);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Поиск по имени или номеру", GUILayout.Width(210));
            cardSearch = GUILayout.TextField(cardSearch, 80);
            GUILayout.EndHorizontal();
            foreach (var card in cards)
            {
                if (cardGroup > 0 && card.Group != cardGroup) continue;
                string label = $"№{card.Id}  {card.Name}";
                if (!Matches(label, cardSearch)) continue;
                bool owned = draft.Cards.Contains(card.Id);
                bool value = ToggleCheck(owned, label);
                if (value == owned) continue;
                if (value) draft.Cards.Add(card.Id);
                else draft.Cards.Remove(card.Id);
            }
        }

        private void LoadCards()
        {
            var game = UnrealPackage.Open(Path.Combine(owner.GameDataFolder, "System", "hgame.u"));
            cards = game.Exports.Where(entry => entry.ClassIndex == 0 && entry.SuperIndex != 0)
                .Select(entry => (Entry: entry, Group: game.ObjectName(entry.SuperIndex) switch
                {
                    "BronzeCards" => 1, "SilverCards" => 2, "Goldcards" => 3, _ => 0
                }))
                .Where(x => x.Group != 0)
                .Select(x => (Id: TaggedDefaults.TryInt(game, x.Entry, "Id", out int id) ? id : 0, x.Group, x.Entry.Name))
                .Where(x => x.Id > 0).OrderBy(x => x.Group).ThenBy(x => x.Id).ToArray();
            cardDataFolder = owner.GameDataFolder;
        }

        private void DrawFooter()
        {
            string note = error ?? status;
            if (draft?.InvalidNumber is CampaignDebugDraft.Number invalid)
                note = $"{invalid.Label} — введите целое от {invalid.Min} до {invalid.Max}.";
            if (!string.IsNullOrEmpty(note))
                GUILayout.Label(note, caption);
            if (draft == null) return;
            int changed = draft.ChangedCount;
            GUILayout.BeginHorizontal();
            if (changed > 0) GUILayout.Label("Изменено полей  " + changed, caption);
            GUILayout.FlexibleSpace();
            using (new EditorControls(changed > 0))
                if (Button("Сбросить правки", GUILayout.Height(30)))
                    pendingAction = ReadDraft;
            using (new EditorControls(changed > 0 && draft.InvalidNumber == null))
            {
                if (Button("Применить", GUILayout.Height(30))) pendingAction = () => Apply(close: false);
                if (Button("Применить и выйти", GUILayout.Height(30))) pendingAction = () => Apply(close: true);
            }
            GUILayout.EndHorizontal();
        }

        private void Apply(bool close)
        {
            if (draft.ChangedCount == 0 || draft.InvalidNumber != null) return;
            var map = owner.Active;
            CampaignSaves.UseDebugCopy(map);
            draft.Apply();
            Debug.Log($"Campaign debug applied {draft.ChangedCount} changes on {Path.GetFileNameWithoutExtension(map.MapPath)}");
            status = "Изменения применены.";
            if (close) owner.CloseDebug();
            else ReadDraft();
        }

        private void Field(CampaignDebugDraft.Number field, string label = null, string suffix = null)
        {
            GUILayout.BeginHorizontal();
            var color = GUI.contentColor;
            if (field.Changed) GUI.contentColor = field.Valid ? Accent : Error;
            GUILayout.Label(label ?? field.Label, GUILayout.Width(210));
            field.Text = GUILayout.TextField(field.Text, 12, GUILayout.Width(110), GUILayout.Height(23));
            GUI.contentColor = color;
            if (!string.IsNullOrEmpty(suffix)) GUILayout.Label(suffix, caption);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        private int Choice(string label, int index, int count, string name)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(144));
            using (new EditorControls(count > 1))
                if (Button("‹", GUILayout.Width(34), GUILayout.Height(28))) index = (index + count - 1) % count;
            GUILayout.Label(name, GUILayout.ExpandWidth(true));
            using (new EditorControls(count > 1))
                if (Button("›", GUILayout.Width(34), GUILayout.Height(28))) index = (index + 1) % count;
            GUILayout.EndHorizontal();
            return index;
        }

        private static bool Matches(string text, string query) => text.IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;

        private static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private readonly struct EditorControls : IDisposable
        {
            private readonly bool previous;
            internal EditorControls(bool enabled)
            {
                previous = GUI.enabled;
                GUI.enabled = previous && enabled;
            }
            public void Dispose() => GUI.enabled = previous;
        }

        // F1 buttons keep the FrontEnd layout and click handling but get the
        // same rounded hover glow as the menu. GUILayout.Button is expanded
        // into GetRect + GUI.Button so the glow can be drawn underneath.
        private bool Button(string text, params GUILayoutOption[] options) =>
            Button(new GUIContent(text), GUI.skin.button, options);

        private bool Button(string text, GUIStyle style, params GUILayoutOption[] options) =>
            Button(new GUIContent(text), style, options);

        private bool Button(Texture2D image, GUIStyle style, params GUILayoutOption[] options) =>
            Button(new GUIContent(image), style, options);

        private bool Button(GUIContent content, GUIStyle style, params GUILayoutOption[] options)
        {
            var rect = GUILayoutUtility.GetRect(content, style, options);
            if (GUI.enabled && rect.Contains(Event.current.mousePosition))
                MagicFocus.Rounded(rect, 7f);
            return GUI.Button(rect, content, style);
        }

    }
}
