using System;
using System.IO;
using Hp2.Cutscenes;
using Hp2.Geometry;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class DuelHud : MonoBehaviour
    {
        private readonly Texture2D[,] spells = new Texture2D[3,2];
        private Texture2D portrait, meter;
        private const float SpellIconSize = 64f;
        private const float EnemyHealthSize = 128f;
        private Func<bool> active;
        private Func<int> selected;
        private Func<float> health;
        private static readonly GUIContent[] Keys = { new GUIContent("1"), new GUIContent("2"), new GUIContent("3") };
        private static Font keyFont;
        private GUIStyle keyStyle;

        internal static void Install(GameObject host, string mapPath, Func<bool> active, Func<int> selected, Func<float> health)
        {
            var hud = host.AddComponent<DuelHud>();
            hud.active = active;
            hud.selected = selected;
            hud.health = health;
            string data = Directory.GetParent(Path.GetDirectoryName(mapPath)).FullName;
            var menu = UnrealPackage.Open(Path.Combine(data, "Textures", "HP2_Menu.utx"));
            var textures = new SurfaceTextures(menu);
            Texture2D Icon(string name) => BeanRoomTimer.ReadIcon(menu, textures, name);
            string[] names = { "Rictusempra", "Mimblewimble", "Expelliarmus" };
            for (int i = 0; i < names.Length; i++)
            {
                string name = "HP2Spell" + names[i];
                hud.spells[i,0] = Icon(name);
                hud.spells[i,1] = Icon(name + "Select");
            }
            hud.portrait = Icon("HP2EnemyHealthWizard");
            hud.meter = Icon("HP2EnemyHealthEmpty");
        }

        private void OnGUI()
        {
            if (!active() || Event.current.type != EventType.Repaint) return;
            float scale = Screen.height / 480f;
            if (keyStyle == null)
            {
                if (!keyFont)
                {
                    keyFont = Font.CreateDynamicFontFromOSFont(
                        new[] { "Times New Roman", "Liberation Serif", "DejaVu Serif", "Arial" }, 14);
                    if (!keyFont) keyFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                }
                keyStyle = new GUIStyle { font = keyFont, alignment = TextAnchor.UpperLeft };
                keyStyle.normal.textColor = new Color32(206, 200, 190, 255);
            }

            int viewportWidth = Screen.width;
            keyStyle.fontSize = viewportWidth <= 512 ? 10 : viewportWidth <= 640 ? 12 : 14;
            // UnrealScript stores each arithmetic result as a single before the next operator.
            float widthScale = (float)(viewportWidth / 640f);
            float viewportAspect = (float)(viewportWidth / (float)Screen.height);
            float aspectScale = (float)((4f / 3f) / viewportAspect);
            float heightScale = Mathf.Min(1f, aspectScale);
            float iconScale = (float)(widthScale * heightScale);
            int iconX = (int)(float)((int)(float)(2f * widthScale) * aspectScale);
            int iconY = (int)(float)((float)(175f * widthScale) * heightScale);

            for (int i = 0; i < Keys.Length; i++)
            {
                var icon = spells[i,i == selected() ? 1 : 0];
                if (!icon || !spells[i,0]) continue;
                GUI.DrawTextureWithTexCoords(new Rect(iconX, iconY, SpellIconSize * iconScale, SpellIconSize * iconScale),
                    icon, new Rect(0,1,1,-1));

                GUIContent key = Keys[i];
                Vector2 textSize = keyStyle.CalcSize(key);
                // SpellSelector offsets both axes by half the measured key width.
                float halfWidth = (float)(textSize.x / 2f);
                float offsetX = (float)((float)(20f * widthScale) - halfWidth);
                int textX = iconX + (int)(float)(offsetX * heightScale);
                float offsetY = (float)((float)(50f * widthScale) - halfWidth);
                int textY = iconY + (int)(float)(offsetY * heightScale);
                GUI.Label(new Rect(textX, textY, textSize.x, textSize.y), key, keyStyle);
                float rowHeight = (float)((SpellIconSize + 4f) * widthScale);
                iconY += (int)(float)(rowHeight * heightScale);
            }
            if (!portrait || !meter) return;
            float top = Screen.height-110f*scale;
            GUI.DrawTextureWithTexCoords(new Rect(4f*scale,top,EnemyHealthSize*scale,EnemyHealthSize*scale),
                portrait,new Rect(0,1,1,-1));
            float width = 116f*Mathf.Clamp01(health()/100f);
            GUI.DrawTextureWithTexCoords(new Rect(9f*scale,top+83f*scale,width*scale,EnemyHealthSize*scale),
                meter,new Rect(0,1,width/EnemyHealthSize,-1));
        }

        private void OnDestroy()
        {
            foreach (var texture in spells) if (texture) Destroy(texture);
            if (portrait) Destroy(portrait);
            if (meter) Destroy(meter);
        }
    }
}
