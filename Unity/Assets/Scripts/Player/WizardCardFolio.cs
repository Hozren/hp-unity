using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Cutscenes;
using Hp2.Dialogue;
using Hp2.Geometry;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Player
{
    internal sealed class WizardCardFolio : IDisposable
    {
        private const int PageSize = 10;
        private const int Gold = 2;
        private const int HarryCardId = 100;
        private static readonly string[] Series = { "Бронзовые", "Серебряные", "Золотые" };
        private static readonly string[] Metals = { "Bronze", "Silver", "Gold" };

        private sealed class Card
        {
            internal int Id, Series;
            internal string Description, Picture, SmallPicture;
            internal string FrontLayer, MiddleLayer, BackLayer;
            internal bool FixedBackground;
        }

        private readonly Dictionary<int, Card> catalog = new Dictionary<int, Card>();
        private readonly Dictionary<string, Texture2D> images = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Card>[] collected = { new List<Card>(), new List<Card>(), new List<Card>() };
        private readonly int[] capacity = new int[3];
        private readonly UnrealPackage game;
        private readonly SurfaceTextures textures;
        private readonly UnrealPackage menu;
        private readonly SurfaceTextures menuTextures;
        private string emptyLarge, emptySmall;
        private int series, page, slot;
        private Card special;
        private bool showSpecial;
        private Vector2 descriptionScroll;
        private GUIStyle descriptionStyle;

        internal WizardCardFolio(string data)
        {
            try
            {
                game = UnrealPackage.Open(Path.Combine(data, "System", "hgame.u"));
                textures = new SurfaceTextures(game);
                var captions = DialogueTable.Load(Path.Combine(data, "System", "HPMenu.rus"));
                foreach (var entry in game.Exports)
                {
                    if (entry.ClassIndex != 0 || entry.SuperIndex == 0) continue;
                    int group = game.ObjectName(entry.SuperIndex) switch
                    {
                        "BronzeCards" => 0,
                        "SilverCards" => 1,
                        "Goldcards" => Gold,
                        _ => -1
                    };
                    if (group < 0 || !TaggedDefaults.TryInt(game, entry, "Id", out int id)) continue;
                    string description = null;
                    if (TaggedDefaults.TryString(game, entry, "strDescriptionId", out var key) &&
                        captions.TryGet(key, out var line))
                        description = line.Text;
                    catalog.Add(id, new Card
                    {
                        Id = id,
                        Series = group,
                        Description = description,
                        Picture = TextureName(entry, "textureBig"),
                        SmallPicture = TextureName(entry, "Skin"),
                        FrontLayer = TextureName(entry, "textureLayers", 0),
                        MiddleLayer = TextureName(entry, "textureLayers", 1),
                        BackLayer = TextureName(entry, "textureLayers", 2),
                        FixedBackground = TaggedDefaults.TryBool(game, entry, "bLastLayerIsFire", out bool fire) && fire
                    });
                    capacity[group]++;
                }

                var folio = Array.Find(game.Exports, entry => entry.ClassIndex == 0 && entry.Name == "FEFolioPage");
                if (folio != null)
                {
                    emptyLarge = TextureName(folio, "textureBigEmptyCard");
                    emptySmall = TextureName(folio, "textureSmallEmptyCard");
                }
            }
            catch (Exception error) { Debug.LogWarning("Коллекция карточек: " + error.Message); }
            try
            {
                menu = UnrealPackage.Open(Path.Combine(data, "Textures", "HP2_Menu.utx"));
                menuTextures = new SurfaceTextures(menu);
            }
            catch (Exception error) { Debug.LogWarning("Оформление коллекции: " + error.Message); }
        }

        private string TextureName(PackageExport entry, string property, int index = 0) =>
            TaggedDefaults.TryObject(game, entry, property, out int reference, index) ? game.ObjectName(reference) : null;

        internal void Open(CampaignState state)
        {
            foreach (var group in collected) group.Clear();
            special = null;
            Card latest = null;
            foreach (int id in state.WizardCardOrder)
            {
                if (!catalog.TryGetValue(id, out var card)) continue;
                if (id == HarryCardId && card.Series == Gold) special = card;
                else collected[card.Series].Add(card);
                latest = card;
            }

            series = latest?.Series ?? 0;
            int lastIndex = Mathf.Max(0, collected[series].Count - 1);
            page = lastIndex / PageSize;
            slot = lastIndex % PageSize;
            showSpecial = special != null && latest == special;
            descriptionScroll = Vector2.zero;
        }

        private Texture2D Image(string name, bool fromMenu = false)
        {
            var package = fromMenu ? menu : game;
            if (package == null || string.IsNullOrEmpty(name)) return null;
            if (images.TryGetValue(name, out var image)) return image;
            try
            {
                image = BeanRoomTimer.ReadIcon(package, fromMenu ? menuTextures : textures, name,
                    trimPadding: fromMenu, luminous: name.StartsWith("CardGlow", StringComparison.Ordinal));
            }
            catch (Exception error) { Debug.LogWarning($"Изображение карточки {name}: {error.Message}"); }
            images.Add(name, image);
            return image;
        }

        private Texture2D Picture(Card card) => card == null ? Image(emptyLarge) :
            Image(card.Picture) ?? Image(card.SmallPicture);

        internal void Draw(GUIStyle heading, GUIStyle countStyle, float sideSpace)
        {
            GUI.Label(new Rect(0, 23, 640, 30), "Карточки волшебников", heading);
            if (catalog.Count == 0)
            {
                GUI.Label(new Rect(0, 85, 640, 44), "Коллекция недоступна", countStyle);
                return;
            }

            descriptionStyle ??= new GUIStyle(GUI.skin.label)
            {
                wordWrap = true, fontSize = 15, alignment = TextAnchor.UpperCenter
            };
            descriptionStyle.normal.textColor = Color.white;
            float railX = 29 - Mathf.Min(sideSpace * .7f, 68f);
            for (int i = Gold; i >= 0; i--)
            {
                float y = 78 + (Gold - i) * 54;
                int found = collected[i].Count + (i == Gold && special != null ? 1 : 0);
                var icon = Image("HP2Folio" + Metals[i] + (series == i ? "Hilite" : "Normal"), fromMenu: true);
                if (icon) DrawPicture(new Rect(railX, y, 47, 47), icon);
                GUI.Label(new Rect(railX + 44, y + 2, 110, 21), Series[i], countStyle);
                GUI.Label(new Rect(railX + 44, y + 25, 110, 18), $"{found}/{capacity[i]}", countStyle);
                if (InvisibleButton(new Rect(railX, y, 154, 47)) && series != i)
                {
                    series = i;
                    page = 0;
                    Select(0);
                }
            }

            if (series == Gold && special != null)
            {
                var specialBounds = new Rect(510, 111, 85, 85);
                if (CardButton(specialBounds, Picture(special), showSpecial, countStyle, "Карточка Гарри", large: true))
                {
                    showSpecial = true;
                    descriptionScroll = Vector2.zero;
                }
                GUI.Label(new Rect(488, 200, 128, 24), "Карточка Гарри", countStyle);
            }

            int first = page * PageSize;
            var cards = collected[series];
            int index = first + slot;
            Card selected = showSpecial ? special : index < cards.Count ? cards[index] : null;
            DrawSelected(selected, countStyle);

            float stripWidth = 592 + Mathf.Min(sideSpace * 1.25f, 120f);
            float step = stripWidth / PageSize;
            for (int i = 0; i < PageSize; i++)
            {
                Card card = first + i < cards.Count ? cards[first + i] : null;
                var bounds = new Rect((640 - stripWidth) / 2 + i * step + (step - 58) / 2, 307, 58, 63);
                var image = card == null ? Image(emptySmall) : Picture(card);
                if (CardButton(bounds, image, !showSpecial && slot == i, countStyle,
                    card == null ? "?" : $"№{card.Id}")) Select(i);
            }

            int regularCapacity = capacity[series] - (series == Gold && catalog.ContainsKey(HarryCardId) ? 1 : 0);
            int last = Mathf.Min(first + PageSize, regularCapacity);
            if (first > 0 && PageButton(new Rect(175, 396, 38, 35), true, $"{first - PageSize + 1}–{first}",
                countStyle)) ChangePage(-1);
            if (last < regularCapacity && PageButton(new Rect(427, 396, 38, 35), false,
                $"{last + 1}–{Mathf.Min(last + PageSize, regularCapacity)}", countStyle)) ChangePage(1);
            GUI.Label(new Rect(240, 396, 160, 35), $"{first + 1}–{last}", countStyle);

            var evt = Event.current;
            if (evt.type != EventType.KeyDown) return;
            if (HandleKey(evt.keyCode)) evt.Use();
        }

        internal string KeyboardState =>
            $"series={series} page={page} slot={slot} special={(showSpecial ? 1 : 0)}";

        internal bool HandleKey(KeyCode key)
        {
            if (catalog.Count == 0) return false;
            switch (key)
            {
                case KeyCode.LeftArrow: MoveCard(-1); return true;
                case KeyCode.RightArrow: MoveCard(1); return true;
                case KeyCode.UpArrow: ChangeSeries(1); return true;
                case KeyCode.DownArrow: ChangeSeries(-1); return true;
                case KeyCode.PageUp:
                    if (page * PageSize > 0) ChangePage(-1);
                    return true;
                case KeyCode.PageDown:
                    if ((page + 1) * PageSize < RegularCapacity) ChangePage(1);
                    return true;
                default: return false;
            }
        }

        private int RegularCapacity =>
            capacity[series] - (series == Gold && catalog.ContainsKey(HarryCardId) ? 1 : 0);

        private void MoveCard(int direction)
        {
            int first = page * PageSize;
            int count = Mathf.Clamp(collected[series].Count - first, 0, PageSize);
            if (series == Gold && special != null)
            {
                if (showSpecial)
                {
                    if (direction < 0 && count > 0)
                    {
                        showSpecial = false;
                        Select(Mathf.Max(0, count - 1));
                    }
                    return;
                }
                if (count == 0 || (direction > 0 && slot >= count - 1))
                {
                    if (direction > 0)
                    {
                        showSpecial = true;
                        descriptionScroll = Vector2.zero;
                    }
                    return;
                }
            }
            if (count <= 0) return;
            if (slot >= count) Select(count - 1);
            int next = slot + direction;
            if (next < 0 || next >= count) return;
            Select(next);
        }

        private void ChangeSeries(int direction)
        {
            int next = Mathf.Clamp(series + direction, 0, Gold);
            if (next == series) return;
            series = next;
            page = 0;
            Select(0);
        }

        private bool PageButton(Rect bounds, bool previous, string range, GUIStyle style)
        {
            var image = Image(previous ? "HP2FolioLeftOver" : "HP2FolioRightOver", fromMenu: true);
            if (image) DrawPicture(bounds, image);
            else GUI.Label(bounds, previous ? "‹" : "›", style);
            var label = new Rect(previous ? bounds.xMax + 3 : bounds.x - 66, bounds.y, 63, bounds.height);
            GUI.Label(label, range, style);
            return InvisibleButton(bounds);
        }

        private bool CardButton(Rect bounds, Texture2D image, bool selected, GUIStyle style, string text, bool large = false)
        {
            var glow = Image("CardGlow" + Metals[series] + (large ? "Big" : ""));
            if (glow && (selected || bounds.Contains(Event.current.mousePosition)))
            {
                Color old = GUI.color;
                if (!selected) GUI.color = new Color(1f, 1f, 1f, .48f);
                var light = new Rect(bounds.x - 16, bounds.y - 16, bounds.width + 32, bounds.height + 32);
                DrawPicture(light, glow);
                GUI.color = old;
            }
            if (image) DrawPicture(bounds, image);
            else GUI.Label(bounds, text, style);
            return InvisibleButton(bounds);
        }

        private static bool InvisibleButton(Rect bounds)
        {
            Color old = GUI.color;
            GUI.color = Color.clear;
            bool pressed = GUI.Button(bounds, GUIContent.none);
            GUI.color = old;
            return pressed;
        }

        private void DrawSelected(Card card, GUIStyle countStyle)
        {
            var frame = new Rect(231, 53, 178, 178);
            if (!DrawLayered(frame, card))
            {
                var image = Picture(card);
                if (image) DrawPicture(frame, image);
                else if (card != null) GUI.Label(frame, $"№{card.Id}", countStyle);
            }

            if (card == null) return;
            var bounds = new Rect(122, 238, 396, 62);
            var content = new GUIContent(card.Description ?? $"Карточка №{card.Id}");
            float height = descriptionStyle.CalcHeight(content, bounds.width);
            if (height <= bounds.height)
            {
                GUI.Label(bounds, content, descriptionStyle);
                return;
            }
            float width = bounds.width - 18f;
            var scrollContent = new Rect(0, 0, width, descriptionStyle.CalcHeight(content, width));
            descriptionScroll = GUI.BeginScrollView(bounds, descriptionScroll, scrollContent);
            GUI.Label(scrollContent, content, descriptionStyle);
            GUI.EndScrollView();
        }

        private bool DrawLayered(Rect frame, Card card)
        {
            if (card == null || card.BackLayer == null) return false;
            var front = Image(card.FrontLayer);
            var middle = Image(card.MiddleLayer);
            var back = Image(card.BackLayer);
            if (!front || !middle || !back) return false;

            Vector2 pointer = Event.current.mousePosition - new Vector2(320, 240);
            var offset = new Vector2(Mathf.Clamp(pointer.x / 320, -1f, 1f),
                Mathf.Clamp(pointer.y / 240, -1f, 1f)) * 6f;
            var canvas = new Rect(7, 7, frame.width - 14, frame.height - 14);
            GUI.BeginGroup(frame);
            var backBounds = canvas;
            if (!card.FixedBackground) backBounds.position += offset * 2f;
            DrawPicture(backBounds, back);
            var middleBounds = canvas;
            middleBounds.position += offset;
            DrawPicture(middleBounds, middle);
            DrawPicture(canvas, front);
            GUI.EndGroup();
            return true;
        }

        private static void DrawPicture(Rect bounds, Texture2D texture)
        {
            float scale = Mathf.Min(bounds.width / texture.width, bounds.height / texture.height);
            var size = new Vector2(texture.width * scale, texture.height * scale);
            BeanRoomTimer.DrawIcon(new Rect(bounds.center - size * .5f, size), texture);
        }

        private void ChangePage(int direction)
        {
            page += direction;
            int first = page * PageSize;
            int count = Mathf.Clamp(collected[series].Count - first, 0, PageSize);
            Select(Mathf.Clamp(slot, 0, Mathf.Max(0, count - 1)));
        }

        private void Select(int index)
        {
            slot = index;
            showSpecial = false;
            descriptionScroll = Vector2.zero;
        }

        public void Dispose()
        {
            foreach (var image in images.Values)
                if (image) UnityEngine.Object.Destroy(image);
        }
    }
}
