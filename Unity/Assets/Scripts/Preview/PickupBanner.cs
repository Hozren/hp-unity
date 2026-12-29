using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Hp2.Cutscenes;
using Hp2.Geometry;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class PickupBanner : MonoBehaviour
    {
        internal enum Kind { Beans, Bark, Mucus, Bicorn, Boomslang, Potion, Card, Health, Star }
        internal static PickupBanner Current { get; private set; }

        private readonly Dictionary<Kind, Texture2D> icons = new Dictionary<Kind, Texture2D>();
        private Texture2D shownIcon;
        private Kind shownKind;
        private int shownCount;
        private float until, shownAt, fadeIn, fadeOut;
        private CampaignState tradeBalance;
        private GUIStyle countStyle;

        internal static PickupBanner Install(GameObject host, string gameData)
        {
            var banner = host.AddComponent<PickupBanner>();
            Current = banner;
            banner.Load(gameData);
            return banner;
        }

        private void Load(string gameData)
        {
            try
            {
                var menu = UnrealPackage.Open(Path.Combine(gameData, "Textures", "HP2_Menu.utx"));
                var textures = new SurfaceTextures(menu);
                void Add(Kind kind, string name)
                {
                    var icon = BeanRoomTimer.ReadIcon(menu, textures, name);
                    if (icon) icons[kind] = icon;
                }
                Add(Kind.Beans, "HP2beancounter");
                Add(Kind.Bark, "HP2WiggentreeBark");
                Add(Kind.Mucus, "HP2FlobberwormMucus");
                Add(Kind.Bicorn, "HP2Bicorn");
                Add(Kind.Boomslang, "HP2boomslang");
                Add(Kind.Potion, "HP2WiggenwellPotion");
                Add(Kind.Card, "HP2CardFolio");
                Add(Kind.Star, "HP2StarCounter");
            }
            catch (System.Exception error) { Debug.LogWarning("Pickup banner textures: " + error.Message); }
        }

        internal void Show(Kind kind, int count)
        {
            if (!icons.TryGetValue(kind, out var icon) || !icon) return;
            shownIcon = icon;
            shownKind = kind;
            shownCount = count;
            shownAt = Time.time;
            // StatusGroupWizardCards: fTotalEffectInTime=0.50 (fade 127 -> 255),
            // fTotalHoldTime=3.00, fTotalEffectOutTime=0.20 (fade 255 -> 127).
            fadeIn = kind == Kind.Card ? .5f : 0f;
            fadeOut = kind == Kind.Card ? .2f : .4f;
            until = shownAt + (kind == Kind.Card ? fadeIn + 3f + fadeOut : 3.4f);
        }

        internal void SetTradeBalance(CampaignState state)
        {
            if (state == null && tradeBalance != null && shownKind == Kind.Beans)
                shownCount = tradeBalance.BeanCount;
            tradeBalance = state;
        }

        internal static Rect IconRect(Kind kind)
        {
            // The original HUD groups use a 640x480 base and draw their 64x64
            // status icons at the group position. Pickups fly to that same spot:
            // beans top-left, potion ingredients bottom-left, polyjuice
            // ingredients top-right, potions bottom-right, cards at 416,4.
            float sx = Screen.width / 640f;
            float sy = Screen.height / 480f;
            float border = Screen.height / 8f;
            float x, y, width = 64f, height = 64f;
            switch (kind)
            {
                case Kind.Beans:
                    x = 4f * sx;
                    y = 70f * sy;
                    break;
                case Kind.Health:
                    return new Rect(8f * sy, 8f * sy, 22f * sy, 22f * sy);
                case Kind.Card:
                    x = 416f * sx;
                    y = 4f * sy;
                    // HP2CardFolio is a 128x128 source texture whose 52x64 card art
                    // sits in its top-left corner (StatusItemWizardCards XScale/YScale).
                    width = height = 128f;
                    break;
                case Kind.Star:
                    x = 490f * sx;
                    y = 4f * sy;
                    break;
                case Kind.Bicorn:
                case Kind.Boomslang:
                    x = Screen.width - 64f * sx - 4f * sx;
                    y = 166f * sy;
                    break;
                case Kind.Bark:
                case Kind.Mucus:
                    x = 4f * sx;
                    y = Screen.height - height * sy - border;
                    break;
                default: // potion
                    x = Screen.width - 64f * sx - 4f * sx;
                    y = Screen.height - height * sy - border;
                    break;
            }
            return new Rect(x, y, width * sy, height * sy);
        }

        internal static Vector2 FlyTarget(Kind kind)
        {
            Rect icon = IconRect(kind);
            if (kind != Kind.Card) return icon.center;
            // StatusItemWizardCards.nActualIconW/H: the card art is 52x64 inside
            // the 128x128 tile, so the pickup targets the top-left artwork.
            float sy = Screen.height / 480f;
            return new Vector2(icon.x + 26f * sy, icon.y + 32f * sy);
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            bool showBalance = tradeBalance != null && !Hp2.Player.CampaignPauseMenu.BlocksGameplayInput;
            if (showBalance && icons.TryGetValue(Kind.Beans, out var beanIcon))
                DrawStatus(beanIcon, Kind.Beans, tradeBalance.BeanCount, 1f);
            if (!shownIcon || Time.time >= until || (showBalance && shownKind == Kind.Beans)) return;
            float age = Time.time - shownAt;
            if (shownKind == Kind.Card)
            {
                float holdEnd = fadeIn + 3f;
                float brightness = age < fadeIn ? Mathf.Lerp(.5f, 1f, age / fadeIn) :
                    age < holdEnd ? 1f : Mathf.Lerp(1f, .5f, Mathf.Clamp01((age - holdEnd) / fadeOut));
                DrawStatus(shownIcon, shownKind, shownCount, 1f, brightness);
            }
            else DrawStatus(shownIcon, shownKind, shownCount, Mathf.Clamp01((until - Time.time) / fadeOut));
        }

        private void DrawStatus(Texture2D texture, Kind kind, int count, float alpha) =>
            DrawStatus(texture, IconRect(kind), count.ToString(CultureInfo.InvariantCulture), alpha, ref countStyle);

        private void DrawStatus(Texture2D texture, Kind kind, int count, float alpha, float brightness) =>
            DrawStatus(texture, IconRect(kind), count.ToString(CultureInfo.InvariantCulture), alpha, ref countStyle, brightness);

        internal static void DrawStatus(Texture2D texture, Rect icon, string number, float alpha, ref GUIStyle style,
            float brightness = 1f)
        {
            float x = icon.x, y = icon.y;
            float sy = Screen.height / 480f;
            var old = GUI.color;
            GUI.color = new Color(brightness, brightness, brightness, alpha);
            BeanRoomTimer.DrawIcon(icon, texture);
            // StatusItem.DrawCount anchors the number at (50,58) from the icon's
            // top-left. The card tile is 128x128, but its count still uses this
            // same unscaled anchor because the card art occupies its top-left 52x64.
            style ??= new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            style.fontSize = Mathf.RoundToInt(18f * sy);
            var rect = new Rect(x + 50f * sy - 24f * sy, y + 58f * sy - 14f * sy, 48f * sy, 28f * sy);
            style.normal.textColor = new Color(0f, 0f, 0f, alpha);
            GUI.Label(new Rect(rect.x + 2f * sy, rect.y + 2f * sy, rect.width, rect.height),
                number, style);
            style.normal.textColor = new Color(206f / 255f, 200f / 255f, 190f / 255f, alpha);
            GUI.Label(rect, number, style);
            GUI.color = old;
        }

        private void OnDestroy()
        {
            foreach (var icon in icons.Values) if (icon) Destroy(icon);
            if (Current == this) Current = null;
        }
    }
}
