using System.Collections.Generic;
using System.IO;
using Hp2.Cutscenes;
using Hp2.Dialogue;
using Hp2.Geometry;
using Hp2.Packages;
using Hp2.Preview;
using Hp2.Spells;
using UnityEngine;

namespace Hp2.Player
{
    [DefaultExecutionOrder(-100)]
    internal sealed class CampaignPauseMenu : MonoBehaviour
    {
        private static CampaignPauseMenu current;
        internal static bool DebugOpen => current && current.debugOpen;
        internal static bool BlocksDebugInput => MapLoadingScreen.Active || CampaignSaveNotice.Active || WizardCardPickups.Celebrating || (current && (current.debugOpen || current.debugClosedFrame == Time.frameCount));
        internal static bool BlocksGameplayInput => MapLoadingScreen.Active || CampaignSaveNotice.Active || WizardCardPickups.Celebrating || (current && (current.open || current.debugOpen || current.toggledFrame == Time.frameCount));

        private CampaignPlayer owner;
        private bool open;
        private int page;
        private int toggledFrame = -1;
        private float previousTimeScale;
        private bool previousAudioPause, previousCursorVisible;
        private CursorLockMode previousCursorLock;
        private Texture2D potion, mucus, bark, beans, secrets, crest, challenges, duel, folio, quidditch, quit, sound, back;
        private Texture2D sky, topLeft, topMiddle, topRight, bottomLeft, bottomMiddle, bottomRight;
        private Texture2D header, headerLeft, headerRight, footer, footerLeft, footerRight;
        private Texture2D crestGryf, crestHuff, crestRave, crestSlyth;
        private Texture2D map, challengeScore, controls;
        private Texture2D confirmBackground, confirmButton, confirmButtonHover;
        private Texture2D wandCursor, cursorSpark;
        private CursorFireTexture cursorFire;
        private bool cursorLoaded;
        private GUIStyle countStyle, headingStyle, footerStyle, confirmMessageStyle, confirmButtonStyle;
        private GUIStyle matchLabelStyle, matchScoreStyle, matchResultStyle;
        private WizardCardFolio cardFolio;
        private bool debugOpen;
        private int debugClosedFrame = -1;
        private bool SettingsOpen => page == 3 || page == 9;
        private DialogueTable objectiveTexts;
        private string hoverText, footerMessage;
        private Vector2 footerScroll;
        private bool focusFromKeyboard;
        private bool mouseFrameInitialized;
        private Vector3 lastPauseMouse;

        private struct FocusControl
        {
            internal string Id;
            internal Rect Bounds;
            internal string Tooltip;
            internal System.Action Activate;
        }

        private readonly List<FocusControl> focusControls = new List<FocusControl>();
        private string pauseFocus = "back";
        private string frameFocus;
        private string frameHoverId;
        private int framePage = -1;
        private Vector2 qaPointer;
        private bool qaPointerActive;
        private Vector2 Pointer => qaPointerActive ? qaPointer : Event.current.mousePosition;
        internal void QaHover(float x, float y, bool active = true)
        {
            qaPointer = new Vector2(x, y);
            qaPointerActive = active;
        }
        internal string FocusId => pauseFocus;
        internal string FolioState => page == 2 ? cardFolio?.KeyboardState : null;

        internal void Initialize(CampaignPlayer player)
        {
            owner = player;
            current = this;
        }

        private void Load()
        {
            if (beans) return;
            try
            {
                var menu = UnrealPackage.Open(Path.Combine(owner.GameDataFolder, "Textures", "HP2_Menu.utx"));
                var textures = new SurfaceTextures(menu);
                // Selection glow follows the icon alpha, so these textures must
                // keep their CPU copy readable (see MagicFocus.Silhouette).
                Texture2D Icon(string name) => BeanRoomTimer.ReadIcon(menu, textures, name, trimPadding: true, readable: true);
                Texture2D Tile(string name) => BeanRoomTimer.ReadIcon(menu, textures, name, readable: true);
                potion = Icon("HP2MenuWPotion");
                mucus = Icon("HP2MenuFMucus");
                bark = Icon("HP2MenuWBark");
                beans = Icon("HP2MenuJellybeans");
                secrets = Icon("HP2MenuSecrets");
                crest = Icon("HP2GriffindorCrest");
                challenges = Icon("HP2MenuChallenges");
                duel = Icon("HP2MenuWizardDuel");
                folio = Icon("HP2MenuFolioButtonIdle");
                quidditch = Icon("HP2MenuQuidditch");
                quit = Icon("HP2MenuQuit");
                sound = Icon("HP2MenuSoundOptions");
                controls = Icon("HP2Options");
                back = Icon("HP2MenuBackToGame");
                var game = UnrealPackage.Open(Path.Combine(owner.GameDataFolder, "System", "hgame.u"));
                var gameTextures = new SurfaceTextures(game);
                sky = BeanRoomTimer.ReadIcon(game, gameTextures, "FEBack", masked: false);
                if (SystemInfo.SupportsTextureFormat(TextureFormat.DXT5))
                {
                    header = BeanRoomTimer.ReadDxt5Icon(game, gameTextures, "FETop");
            headerLeft = FadeInnerEdge(BeanRoomTimer.ReadDxt5Icon(game, gameTextures, "FETLeft"), true);
            headerRight = FadeInnerEdge(BeanRoomTimer.ReadDxt5Icon(game, gameTextures, "FETRight"), false);
                    footer = BeanRoomTimer.ReadDxt5Icon(game, gameTextures, "FEBottom");
            footerLeft = FadeInnerEdge(BeanRoomTimer.ReadDxt5Icon(game, gameTextures, "FEBLeft"), true);
            footerRight = FadeInnerEdge(BeanRoomTimer.ReadDxt5Icon(game, gameTextures, "FEBRight"), false);
                }
                if (!sky)
                {
                    topLeft = Tile("HP2TopLeft");
                    topMiddle = Tile("HP2TopMiddle");
                    topRight = Tile("HP2TopRight");
                    bottomLeft = Tile("HP2BottomLeft");
                    bottomMiddle = Tile("HP2BottomMiddle");
                    bottomRight = Tile("HP2BottomRight");
                }
                // Per-house crests (small) for the house-points page — the page used to be plain text
                // with no art at all.
                crestGryf = crest;
                // Use the full 128x128 crests (same resolution as the Gryffindor
                // icon) for the house-points page; the SM sheets are only 64x64
                // and were visibly worse on 1080p displays.
                crestHuff = Icon("HP2HufflepuffCrest");
                crestRave = Icon("HP2RavenclawCrest");
                crestSlyth = Icon("HP2SlytherinCrest");
                map = Icon("HP2Maps");
                challengeScore = Icon("HP2ChallengeScore");
                confirmBackground = Tile("HP2confirmload");
                confirmButton = Tile("HP2confirmYes");
                confirmButtonHover = Tile("HP2confirmYes_HighLight");
            }
            catch (System.Exception error) { Debug.LogWarning("Pause menu textures: " + error.Message); }
        }

        private void Update()
        {
            if (!Input.GetKeyDown(KeyCode.Escape) || owner == null || owner.Active == null) return;
            if (MapLoadingScreen.Active || CampaignSaveNotice.Active || WizardCardPickups.Celebrating) return;
            if (debugOpen) return;
            if (!open) Open();
            else if (SettingsOpen) owner.FrontEnd.HandlePauseEscape();
            else if (page != 0) page = 0;
            else Close();
        }

        private void Open()
        {
            Load();
            LoadCursor();
            open = true;
            page = 0;
            pauseFocus = "back";
            focusFromKeyboard = false;
            PauseGameplay();
            Cursor.visible = !wandCursor || !Application.isFocused;
        }

        private void PauseGameplay()
        {
            toggledFrame = Time.frameCount;
            previousTimeScale = Time.timeScale;
            previousAudioPause = AudioListener.pause;
            previousCursorLock = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            Cursor.lockState = CursorLockMode.None;
        }

        internal void OpenDebug()
        {
            Close();
            debugOpen = true;
            PauseGameplay();
            Cursor.visible = true;
        }

        internal void CloseDebug()
        {
            if (!debugOpen) return;
            debugOpen = false;
            debugClosedFrame = Time.frameCount;
            RestoreGameplay();
        }

        internal void Close()
        {
            if (!open) return;
            owner.FrontEnd.ClosePauseSettings();
            open = false;
            page = 0;
            RestoreGameplay();
        }

        private void RestoreGameplay()
        {
            toggledFrame = Time.frameCount;
            Time.timeScale = previousTimeScale;
            AudioListener.pause = previousAudioPause;
            Cursor.lockState = previousCursorLock;
            Cursor.visible = previousCursorVisible;
        }

        private void OnGUI()
        {
            if (!open || owner == null || owner.Active == null) return;
            if (page != framePage)
            {
                framePage = page;
                pauseFocus = page == 4 ? "quit-no" : "back";
                frameHoverId = null;
            }
            else
            {
                frameHoverId = null;
                float hoverScale = Mathf.Min(Screen.width / 640f, Screen.height / 480f);
                Vector2 hoverPointer;
                if (qaPointerActive) hoverPointer = qaPointer;
                else
                {
                    Vector3 screenMouse = Input.mousePosition;
                    hoverPointer = (new Vector2(screenMouse.x, Screen.height - screenMouse.y) -
                        new Vector2((Screen.width - 640f * hoverScale) * .5f,
                            (Screen.height - 480f * hoverScale) * .5f)) / hoverScale;
                }
                for (int i = focusControls.Count - 1; i >= 0; i--)
                    if (focusControls[i].Bounds.Contains(hoverPointer))
                    {
                        frameHoverId = focusControls[i].Id;
                        break;
                    }
            }
            frameFocus = ResolveFrameFocus();
            focusControls.Clear();
            var state = owner.Active.State;
            Vector3 mouse = Input.mousePosition;
            if (mouseFrameInitialized && (mouse - lastPauseMouse).sqrMagnitude > 4f) focusFromKeyboard = false;
            lastPauseMouse = mouse;
            mouseFrameInitialized = true;
            var pointer = new Vector2(mouse.x, Screen.height - mouse.y);
            float scale = Mathf.Min(Screen.width / 640f, Screen.height / 480f);
            if (qaPointerActive)
                pointer = new Vector2((Screen.width - 640f * scale) * .5f + qaPointer.x * scale,
                    (Screen.height - 480f * scale) * .5f + qaPointer.y * scale);
            float sideSpace = (Screen.width / scale - 640f) * .5f;
            var old = GUI.matrix;
            int oldDepth = GUI.depth;
            Color oldColor = GUI.color;
            GUI.depth = -3000;
            GUI.color = new Color(.04f, .05f, .10f, .92f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Screen.width / 640f, Screen.height / 480f, 1f));
            DrawBackground();
            if (SettingsOpen)
            {
                GUI.matrix = old;
                owner.FrontEnd.Draw(null, drawBackground: false);
                DrawCursor(pointer, scale);
                GUI.depth = oldDepth;
                GUI.color = oldColor;
                return;
            }
            GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 640f * scale) * .5f, (Screen.height - 480f * scale) * .5f, 0f), Quaternion.identity, Vector3.one * scale);
            if (countStyle == null) countStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            countStyle.fontSize = 15;
            countStyle.normal.textColor = new Color(1f, .9f, .65f);
            if (headingStyle == null) headingStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold, fontSize = 20 };
            headingStyle.normal.textColor = Color.white;

            switch (page)
            {
                case 1: HousePoints(state, sideSpace); break;
                case 2: Folio(sideSpace); break;
                case 4:
                    Main(state, sideSpace, false);
                    QuitPage();
                    break;
                case 5: ChallengesPage(state); break;
                case 6: DuelPage(state); break;
                case 7: QuidditchPage(state); break;
                case 8: MapPage(); break;
                default: Main(state, sideSpace); break;
            }
            if (page == 0 || page == 4) DrawFooter(state, new Rect(44f, 399f, 552f, 62f));
            HandleFocusKeys();
            GUI.matrix = old;
            DrawCursor(pointer, scale);
            GUI.depth = oldDepth;
            GUI.color = oldColor;
        }

        private void LoadCursor()
        {
            if (cursorLoaded) return;
            cursorLoaded = true;
            try
            {
                var windows = UnrealPackage.Open(Path.Combine(owner.GameDataFolder, "System", "UWindow.u"));
                wandCursor = BeanRoomTimer.ReadIcon(windows, new SurfaceTextures(windows), "MouseCursor");
                var menu = UnrealPackage.Open(Path.Combine(owner.GameDataFolder, "Textures", "HP2_Menu.utx"));
                var textures = new SurfaceTextures(menu);
                int fire = System.Array.FindIndex(menu.Exports, export =>
                    menu.ClassName(export) == "FireTexture" && export.Name == "WandSpark");
                if (fire < 0) return;
                try { cursorFire = new CursorFireTexture(textures, fire + 1); }
                catch (System.Exception error)
                {
                    Debug.LogWarning("Анимация WandSpark: " + error.Message);
                    cursorSpark = BeanRoomTimer.ReadIcon(menu, textures, "WandSpark", textureClass: "FireTexture");
                }
            }
            catch (System.Exception error) { Debug.LogWarning("Курсор меню: " + error.Message); }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (open && wandCursor) Cursor.visible = !focused;
        }

        private void DrawCursor(Vector2 pointer, float scale)
        {
            if (!wandCursor || !Application.isFocused || Event.current.type != EventType.Repaint ||
                !new Rect(0, 0, Screen.width, Screen.height).Contains(pointer)) return;
            float size = 38f * scale;
            BeanRoomTimer.DrawIcon(new Rect(pointer.x, pointer.y, size, size), wandCursor);
            var spark = cursorFire?.Frame(Time.unscaledTime) ?? cursorSpark;
            if (spark) BeanRoomTimer.DrawIcon(Slot(pointer.x, pointer.y, 64f * scale), spark);
        }

        private void DrawBackground()
        {
            if (sky)
            {
                float aspect = (float)Screen.width / Screen.height;
                float uvWidth = Mathf.Min(1f, aspect);
                float uvHeight = Mathf.Min(1f, 1f / aspect);
                GUI.DrawTextureWithTexCoords(new Rect(0f, 0f, 640f, 480f), sky,
                    new Rect((1f - uvWidth) * .5f, (1f + uvHeight) * .5f, uvWidth, -uvHeight));
                return;
            }
            DrawTile(topLeft, new Rect(0f, 0f, 256f, 256f));
            DrawTile(topMiddle, new Rect(256f, 0f, 256f, 256f));
            DrawTile(topRight, new Rect(512f, 0f, 128f, 256f));
            DrawTile(bottomLeft, new Rect(0f, 256f, 256f, 224f));
            DrawTile(bottomMiddle, new Rect(256f, 256f, 256f, 224f));
            DrawTile(bottomRight, new Rect(512f, 256f, 128f, 224f));
        }

        private static void DrawTile(Texture2D texture, Rect bounds)
        {
            if (!texture) return;
            // The rightmost column and bottom row are padded to 256 pixels in the package.
            // HD overrides keep the same logical 256x256 tile geometry.
            GUI.DrawTextureWithTexCoords(bounds, texture,
                new Rect(0f, 1f, bounds.width / 256f, -bounds.height / 256f));
        }

        private void Main(CampaignState state, float sideSpace, bool interactive = true)
        {
            const float center = 320f, actionStep = 146f;
            const float status = 48f, upper = 146f, lower = 280f, footerY = 362f;
            float left = -sideSpace, right = 640f + sideSpace;
            hoverText = null;
            DrawPanel(new Rect(left + 3f, 3f, right - left - 6f, 101f), header, headerLeft, headerRight, false);
            var footerBounds = new Rect(left + 3f, 383f, right - left - 6f, 94f);
            DrawPanel(footerBounds, footer, footerLeft, footerRight, true);

            Status(potion, left + 64f, status, state.WiggenwellPotions.ToString(), "Рябиновый отвар", interactive);
            Status(mucus, left + 144f, status, state.FlobberMucus.ToString(), "Слизь книжных червей", interactive);
            Status(bark, left + 224f, status, state.WiggenBark.ToString(), "Кора рябины", interactive);
            Status(beans, right - 176f, status, state.BeanCount.ToString(), "Конфетки-драже «Берти Боттс»", interactive);
            var (found, total) = owner.Active.SecretProgress;
            Status(secrets, right - 64f, status, $"{found}/{total}", "Тайники", interactive);
            IconButton(crest, Slot(center, 50f, 84f), () => page = 1, "Очки факультетов", interactive, "pa-main-houses");
            GUI.Label(new Rect(center - 48f, 92f, 96f, 24f), state.HousePoints[0].ToString(), countStyle);

            IconButton(challenges, Slot(center - actionStep, upper, 64f), () => page = 5, "Испытания", interactive, "pa-main-challenges");
            IconButton(map, Slot(center + actionStep, upper, 64f), () => page = 8, "Карта", interactive, "pa-main-map");
            IconButton(duel, Slot(center - actionStep, lower, 64f), () => page = 6, "Дуэльный клуб", interactive, "pa-main-duel");
            IconButton(quidditch, Slot(center + actionStep, lower, 64f), () => page = 7, "Квиддич", interactive, "pa-main-quidditch");
            IconButton(folio, new Rect(center - 68f, 134f, 136f, 168f), () => OpenFolio(state),
                "Карточки волшебников: " + state.WizardCards.Length, interactive, "pa-main-folio");

            IconButton(quit, Slot(left + 42f, footerY, 46f), () => page = 4, "Выход", interactive, "pa-main-quit");
            IconButton(controls, Slot(left + 100f, footerY, 46f), () => ShowSettings(true), "Управление", interactive, "pa-main-controls");
            IconButton(sound, Slot(right - 100f, footerY, 46f), () => ShowSettings(false), "Звук и видео", interactive, "pa-main-sound");
            IconButton(back, Slot(right - 42f, footerY, 46f), Close, "Продолжить игру", interactive, "back");
        }

        private static void DrawPanel(Rect bounds, Texture2D center, Texture2D left, Texture2D right, bool bottom)
        {
            if (center && left && right)
            {
                // The caps are drawn over a full-width centre.  Their inner
                // edge is alpha-faded in FadeInnerEdge so the cap pattern
                // blends into the centre instead of showing a vertical seam.
                const float capSpan = 470f / 512f;
                const float railSpan = 416f / 512f;
                float top = bottom ? 1f : railSpan;
                float capWidth = bounds.height * capSpan / railSpan;
                GUI.DrawTextureWithTexCoords(bounds, center, new Rect(0f, top, 1f, -railSpan));
                GUI.DrawTextureWithTexCoords(new Rect(bounds.x, bounds.y, capWidth, bounds.height),
                    left, new Rect(0f, top, capSpan, -railSpan));
                GUI.DrawTextureWithTexCoords(new Rect(bounds.xMax - capWidth, bounds.y, capWidth, bounds.height),
                    right, new Rect(1f - capSpan, top, capSpan, -railSpan));
                return;
            }
            Color oldColor = GUI.color;
            GUI.color = new Color(.09f, .12f, .25f, .94f);
            GUI.DrawTexture(bounds, Texture2D.whiteTexture);
            DrawOutline(bounds, 5f, new Color(.54f, .35f, .16f));
            DrawOutline(new Rect(bounds.x + 1f, bounds.y + 1f, bounds.width - 2f, bounds.height - 2f),
                1f, new Color(.78f, .60f, .34f));
            DrawOutline(new Rect(bounds.x + 4f, bounds.y + 4f, bounds.width - 8f, bounds.height - 8f),
                1f, new Color(.25f, .17f, .10f));
            GUI.color = oldColor;
        }

        private static void DrawOutline(Rect bounds, float width, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(bounds.x, bounds.y, bounds.width, width), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(bounds.x, bounds.yMax - width, bounds.width, width), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(bounds.x, bounds.y + width, width, bounds.height - 2f * width), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(bounds.xMax - width, bounds.y + width, width, bounds.height - 2f * width), Texture2D.whiteTexture);
        }

        private static void Fill(Rect bounds, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(bounds, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private void DrawFooter(CampaignState state, Rect content)
        {
            string hint = hoverText;
            if (focusFromKeyboard)
            {
                int index = FocusIndex();
                if (index >= 0 && !string.IsNullOrEmpty(focusControls[index].Tooltip))
                    hint = focusControls[index].Tooltip;
            }
            if (hint != null)
            {
                DrawFooterMessage(content, hint);
                return;
            }
            if (!string.IsNullOrEmpty(state.ObjectiveId))
            {
                objectiveTexts ??= DialogueTable.Load(Path.Combine(owner.GameDataFolder, "System", "HPDialog.rus"));
                if (objectiveTexts.TryGet(state.ObjectiveId, out var objective))
                {
                    GUI.Label(new Rect(content.x, content.y, content.width, 20f), "Задание", countStyle);
                    content.yMin += 23f;
                    DrawFooterMessage(content, objective.Text);
                    return;
                }
            }
            DrawFooterMessage(content, "Карточки: " + state.WizardCards.Length);
        }

        private void DrawFooterMessage(Rect bounds, string message)
        {
            footerStyle ??= new GUIStyle(countStyle) { wordWrap = true };
            if (message != footerMessage)
            {
                footerMessage = message;
                footerScroll = Vector2.zero;
            }

            var text = new GUIContent(message);
            footerStyle.fontSize = countStyle.fontSize;
            while (footerStyle.fontSize > 11 && footerStyle.CalcHeight(text, bounds.width) > bounds.height)
                footerStyle.fontSize--;
            if (footerStyle.CalcHeight(text, bounds.width) <= bounds.height)
            {
                GUI.Label(bounds, text, footerStyle);
                return;
            }

            float width = bounds.width - 18f;
            var scrollContent = new Rect(0f, 0f, width, footerStyle.CalcHeight(text, width));
            footerScroll = GUI.BeginScrollView(bounds, footerScroll, scrollContent, false, true);
            GUI.Label(scrollContent, text, footerStyle);
            GUI.EndScrollView();
        }

        private void HousePoints(CampaignState state, float sideSpace)
        {
            GUI.Label(new Rect(0f, 32f, 640f, 32f), "Очки факультетов", headingStyle);
            string[] names = { "Гриффиндор", "Когтевран", "Пуффендуй", "Слизерин" };
            Texture2D[] crests = { crestGryf, crestRave, crestHuff, crestSlyth };
            for (int i = 0; i < 4 && i < state.HousePoints.Length; i++)
            {
                float x = 182f + (i % 2) * 276f;
                float y = 150f + (i / 2) * 142f;
                DrawCenteredIcon(crests[i], Slot(x, y, 90f));
                GUI.Label(new Rect(x - 90f, y + 47f, 180f, 24f), names[i] + ": " + state.HousePoints[i], countStyle);
            }
            Back(sideSpace);
        }

        private void OpenFolio(CampaignState state)
        {
            cardFolio ??= new WizardCardFolio(owner.GameDataFolder);
            cardFolio.Open(state);
            page = 2;
        }

        private void Folio(float sideSpace)
        {
            // QA can open a pause page directly.
            if (cardFolio == null) OpenFolio(owner.Active.State);
            cardFolio.Draw(headingStyle, countStyle, sideSpace);
            Back(sideSpace);
        }

        private void OnDestroy()
        {
            if (open) Cursor.visible = previousCursorVisible;
            cardFolio?.Dispose();
            cursorFire?.Dispose();
            if (wandCursor) Destroy(wandCursor);
            if (cursorSpark) Destroy(cursorSpark);
        }

        private void ChallengesPage(CampaignState state)
        {
            GUI.Label(new Rect(0f, 20f, 640f, 30f), "Испытания", headingStyle);
            var records = state.ChallengeRecords;
            if (records.Length == 0)
            {
                GUI.Label(new Rect(0f, 100f, 640f, 30f), "Пока нет пройденных испытаний", countStyle);
            }
            else
            {
                for (int i = 0; i < records.Length && i < 8; i++)
                {
                    float y = 70f + i * 34f;
                    DrawCenteredIcon(challengeScore, new Rect(160f, y, 28f, 28f));
                    GUI.Label(new Rect(180f, y + 2f, 360f, 26f),
                        owner.FrontEnd.LocationFor(records[i].level) + ": " + records[i].score, countStyle);
                }
            }
            Back();
        }

        private void DuelPage(CampaignState state)
        {
            GUI.Label(new Rect(0f, 20f, 640f, 30f), "Изученные заклинания", headingStyle);
            var spells = state.LearnedSpells;
            for (int i = 0; i < spells.Length && i < 10; i++)
            {
                string name = SpellTitle(spells[i]);
                GUI.Label(new Rect(220f, 70f + i * 28f, 200f, 26f), name, countStyle);
            }
            Back();
        }

        // The pause page used internal effect identifiers (Alohomora, Flipendo, ...)
        // while the challenges page and F1 panel already use the Russian UI names.
        private static string SpellTitle(byte type)
        {
            switch (type)
            {
                case 1: return "Алохомора";
                case 4: return "Люмос";
                case 13: return "Флипендо";
                case 19: return "Диффиндо";
                case 20: return "Скурж";
                case 21: return "Спонгифай";
                case 22: return "Риктусемпра";
                case 23: return "Эктоплазма";
                case 25: return "Риктусемпра";
                case 26: return "Мимблвимбл";
                case 27: return "Экспеллиармус";
                case SpellInteraction.SwordEffect: return "Снаряд меча";
                default: return SpellVisuals.Name(type) ?? ("#" + type);
            }
        }

        private void QuidditchPage(CampaignState state)
        {
            GUI.Label(new Rect(0f, 20f, 640f, 30f), "Кубок школы по квиддичу", headingStyle);
            var results = state.QuidditchResults;
            int played = 0, wins = 0;
            if (matchLabelStyle == null)
            {
                matchLabelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
                matchScoreStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                matchResultStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
            }
            matchLabelStyle.fontSize = 12;
            matchLabelStyle.normal.textColor = countStyle.normal.textColor;
            matchScoreStyle.fontSize = 22;
            matchScoreStyle.normal.textColor = Color.white;
            matchResultStyle.fontSize = 12;
            for (int i = 0; i < results.Length; i++)
                if (results[i].gryffindor != 0 || results[i].opponent != 0)
                {
                    played++;
                    if (results[i].gryffindor > results[i].opponent) wins++;
                }
            GUI.Label(new Rect(0f, 53f, 640f, 24f),
                played == 0 ? "Матчи ещё не сыграны" : "Сыграно матчей: " + played + "    Побед: " + wins, countStyle);

            Texture2D[] opponents = { crestHuff, crestRave, crestSlyth };
            for (int i = 0; i < results.Length && i < 6; i++)
            {
                float x = 36f + (i % 2) * 288f, y = 88f + (i / 2) * 96f;
                var card = new Rect(x, y, 280f, 88f);
                Fill(card, new Color(.035f, .045f, .085f, .86f));
                DrawOutline(card, 1f, new Color(.78f, .60f, .34f, .62f));
                GUI.Label(new Rect(x + 9f, y + 4f, 120f, 18f), "Матч " + (i + 1), matchLabelStyle);
                var match = results[i];
                bool wasPlayed = match.gryffindor != 0 || match.opponent != 0;
                if (!wasPlayed)
                {
                    matchResultStyle.normal.textColor = new Color(.72f, .75f, .84f);
                    GUI.Label(new Rect(x + 9f, y + 36f, 262f, 24f), "Не сыгран", matchResultStyle);
                    continue;
                }

                Texture2D rival = opponents[i % opponents.Length];
                DrawCenteredIcon(crestGryf, new Rect(x + 38f, y + 28f, 38f, 38f));
                DrawCenteredIcon(rival, new Rect(x + 204f, y + 28f, 38f, 38f));
                GUI.Label(new Rect(x + 78f, y + 26f, 124f, 42f),
                    match.gryffindor + " : " + match.opponent, matchScoreStyle);
                string result = match.gryffindor > match.opponent ? "Победа" :
                    match.gryffindor < match.opponent ? "Поражение" : "Ничья";
                matchResultStyle.normal.textColor = match.gryffindor > match.opponent ? new Color(.58f, .92f, .62f) :
                    match.gryffindor < match.opponent ? new Color(1f, .62f, .55f) : countStyle.normal.textColor;
                GUI.Label(new Rect(x + 9f, y + 66f, 262f, 19f), result, matchResultStyle);
            }
            Back();
        }

        private void MapPage()
        {
            GUI.Label(new Rect(0f, 20f, 640f, 30f), "Карта", headingStyle);
            DrawCenteredIcon(map, new Rect(288f, 70f, 64f, 64f));
            string current = owner.FrontEnd.LocationFor(owner.Active.MapPath, owner.Active.State.Current);
            string previous = owner.Active.PreviousLevelAtLoad;
            GUI.Label(new Rect(0f, 150f, 640f, 26f), "Текущая локация: " + current, countStyle);
            if (!string.IsNullOrEmpty(previous))
                GUI.Label(new Rect(0f, 180f, 640f, 26f),
                    "Прибыли из: " + owner.FrontEnd.LocationFor(previous), countStyle);
            Back();
        }

        private void ShowSettings(bool input)
        {
            page = input ? 9 : 3;
            owner.FrontEnd.OpenPauseSettings(input, () => page = 0);
        }

        private void QuitPage()
        {
            // Original HPMessageBox (FEInGamePage.ConfirmQuit): 246x150 modal at
            // ((640-246)/2, (480-102)/2), HP2confirmload background, the message in
            // RGB(215,0,215), and two 92x25 Hp2ConfirmYes plates (highlight on hover).
            const float x = 197f, y = 189f;
            const float width = 246f;
            if (confirmBackground)
                BeanRoomTimer.DrawIcon(new Rect(x, y, 256f, 256f),
                    confirmBackground);
            else
                DrawPanel(new Rect(x, y, width, 150f), null, null, null, false);

            confirmMessageStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                fontSize = 14
            };
            confirmMessageStyle.fontSize = 14;
            confirmMessageStyle.normal.textColor = new Color(215f / 255f, 0f, 215f / 255f);
            GUI.Label(new Rect(x + 26f, y + 27f, 194f, 48f),
                "Вы действительно хотите выйти из игры?", confirmMessageStyle);

            confirmButtonStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 14
            };
            confirmButtonStyle.fontSize = 14;
            ConfirmButton(new Rect(x + 18f, y + 78f, 92f, 25f), "Да", true, "quit-yes");
            ConfirmButton(new Rect(x + 138f, y + 78f, 92f, 25f), "Нет", false, "quit-no");
            hoverText = null;
        }

        private void ConfirmButton(Rect hit, string caption, bool quit, string focusId)
        {
            bool hover = hit.Contains(Pointer);
            var texture = hover && confirmButtonHover ? confirmButtonHover : confirmButton;
            var visual = new Rect(hit.x, hit.y, 128f, 128f);
            bool hot = hover || (frameFocus == focusId && frameHoverId == null);
            if (hot && texture) MagicFocus.Silhouette(visual, texture, flipY: true);
            if (texture)
                BeanRoomTimer.DrawIcon(visual, texture);
            else
                DrawPanel(new Rect(hit.x, hit.y, hit.width, hit.height), null, null, null, false);
            if (hot && texture) MagicFocus.Sparkles(visual, .7f);
            confirmButtonStyle.normal.textColor = Color.black;
            GUI.Label(new Rect(hit.x + 1f, hit.y + 1f, hit.width, hit.height), caption, confirmButtonStyle);
            confirmButtonStyle.normal.textColor = Color.white;
            GUI.Label(hit, caption, confirmButtonStyle);
            focusControls.Add(new FocusControl
            {
                Id = focusId,
                Bounds = hit,
                Tooltip = caption,
                Activate = () => { if (quit) Application.Quit(); else page = 0; }
            });
            if (GUI.Button(hit, GUIContent.none, GUIStyle.none))
            {
                focusFromKeyboard = false;
                pauseFocus = focusId;
                if (quit) Application.Quit();
                else page = 0;
            }
        }

        private static Texture2D FadeInnerEdge(Texture2D source, bool leftCap)
        {
            if (!source) return source;
            try
            {
                int width = source.width, height = source.height;
                int fade = Mathf.Min(150, width / 3);
                var pixels = source.GetPixels32();
                for (int y = 0; y < height; y++)
                {
                    int row = y * width;
                    for (int x = 0; x < width; x++)
                    {
                        float t = leftCap ? Mathf.Clamp01((width - 1 - x) / (float)fade)
                                          : Mathf.Clamp01(x / (float)fade);
                        pixels[row + x].a = (byte)(pixels[row + x].a * t * t * (3f - 2f * t));
                    }
                }
                var faded = new Texture2D(width, height, TextureFormat.RGBA32, false);
                faded.SetPixels32(pixels);
                faded.Apply();
                return faded;
            }
            catch (UnityException)
            {
                // A non-readable fallback texture keeps the original caps.
                return source;
            }
        }

        private void Back(float sideSpace = 0f)
        {
            var slot = new Rect(578f + sideSpace, 420f, 48f, 48f);
            if (back) IconButton(back, slot, () => page = 0, "Назад", focusId: "back");
            else
            {
                if (slot.Contains(Pointer) || (frameFocus == "back" && frameHoverId == null))
                    MagicFocus.Rounded(slot, 8f);
                focusControls.Add(new FocusControl
                {
                    Id = "back", Bounds = slot, Tooltip = "Назад", Activate = () => page = 0
                });
                if (GUI.Button(slot, "Назад")) { focusFromKeyboard = false; pauseFocus = "back"; page = 0; }
            }
        }

        private static Rect Slot(float x, float y, float size) => new Rect(x - size * .5f, y - size * .5f, size, size);

        private void Status(Texture2D texture, float x, float y, string count, string tooltip, bool interactive = true)
        {
            var slot = Slot(x, y, 56f);
            DrawCenteredIcon(texture, slot);
            if (interactive && slot.Contains(Pointer)) hoverText = tooltip;
            GUI.Label(new Rect(x - 32f, y + 27f, 64f, 22f), count, countStyle);
        }

        private static void DrawCenteredIcon(Texture2D texture, Rect slot)
        {
            if (!texture) return;
            BeanRoomTimer.DrawIcon(IconRect(texture, slot), texture);
        }

        private static Rect IconRect(Texture2D texture, Rect slot)
        {
            if (!texture) return slot;
            float scale = Mathf.Min(slot.width / texture.width, slot.height / texture.height);
            var size = new Vector2(texture.width * scale, texture.height * scale);
            return new Rect(slot.center - size * .5f, size);
        }

        private string FallbackFocusId => page == 4 ? "quit-no" : "back";

        private string ResolveFrameFocus()
        {
            if (focusControls.Count == 0) return pauseFocus;
            if (focusControls.Exists(control => control.Id == pauseFocus)) return pauseFocus;
            var fallback = focusControls.Find(control => control.Id == FallbackFocusId);
            if (!string.IsNullOrEmpty(fallback.Id)) return fallback.Id;
            return focusControls[0].Id;
        }

        private int FocusIndex()
        {
            int index = focusControls.FindIndex(control => control.Id == pauseFocus);
            if (index >= 0) return index;
            index = focusControls.FindIndex(control => control.Id == FallbackFocusId);
            if (index < 0 && focusControls.Count > 0) index = 0;
            if (index >= 0) pauseFocus = focusControls[index].Id;
            return index;
        }

        private void HandleFocusKeys()
        {
            var evt = Event.current;
            if (evt.type != EventType.KeyDown) return;
            KeyCode key = evt.keyCode;
            if (key != KeyCode.Tab && key != KeyCode.UpArrow && key != KeyCode.DownArrow &&
                key != KeyCode.LeftArrow && key != KeyCode.RightArrow && key != KeyCode.Return &&
                key != KeyCode.KeypadEnter && key != KeyCode.Space) return;
            evt.Use();
            NavigateFocus(key, evt.shift);
        }

        internal void NavigateFocus(KeyCode key, bool shift = false)
        {
            if (page == 2 && cardFolio != null && cardFolio.HandleKey(key)) return;
            int selected = FocusIndex();
            if (selected < 0) return;
            focusFromKeyboard = true;
            if (key == KeyCode.Return || key == KeyCode.KeypadEnter || key == KeyCode.Space)
            {
                var action = focusControls[selected].Activate;
                if (action != null) action();
                return;
            }
            if (key == KeyCode.Tab)
            {
                int count = focusControls.Count;
                pauseFocus = focusControls[(selected + (shift ? -1 : 1) + count) % count].Id;
                return;
            }
            bool horizontal = key == KeyCode.LeftArrow || key == KeyCode.RightArrow;
            if (!horizontal && key != KeyCode.UpArrow && key != KeyCode.DownArrow) return;
            int direction = key == KeyCode.LeftArrow || key == KeyCode.UpArrow ? -1 : 1;
            float best = float.PositiveInfinity;
            string next = null;
            var current = focusControls[selected].Bounds.center;
            foreach (var control in focusControls)
            {
                var delta = control.Bounds.center - current;
                float forward = direction * (horizontal ? delta.x : delta.y);
                if (forward <= 1f) continue;
                float across = Mathf.Abs(horizontal ? delta.y : delta.x);
                float cost = forward + 6f * across;
                if (cost >= best) continue;
                best = cost;
                next = control.Id;
            }
            if (next != null) pauseFocus = next;
        }

        private void IconButton(Texture2D texture, Rect slot, System.Action action, string tooltip = null,
            bool interactive = true, string focusId = null)
        {
            var visual = IconRect(texture, slot);
            bool hot = interactive && (slot.Contains(Pointer) ||
                                       (focusId != null && frameFocus == focusId && frameHoverId == null));
            if (hot) MagicFocus.Silhouette(visual, texture, flipY: true);
            DrawCenteredIcon(texture, slot);
            if (hot) MagicFocus.Sparkles(visual);
            if (!interactive) return;
            if (focusId != null)
                focusControls.Add(new FocusControl { Id = focusId, Bounds = slot, Tooltip = tooltip, Activate = action });
            if (tooltip != null && slot.Contains(Pointer)) hoverText = tooltip;
            if (GUI.Button(slot, GUIContent.none, GUIStyle.none))
            {
                focusFromKeyboard = false;
                if (focusId != null) pauseFocus = focusId;
                action();
            }
        }
    }
}
