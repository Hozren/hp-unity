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
        private Func<bool> active;
        private Func<int> selected;
        private Func<float> health;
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
                keyStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
                keyStyle.normal.textColor = new Color32(206,200,190,255);
            }
            keyStyle.fontSize = Mathf.Max(1, Mathf.RoundToInt(13f * scale));
            float y = 175f;
            for (int i = 0; i < 3; i++)
            {
                var icon = spells[i,i == selected() ? 1 : 0];
                if (!icon || !spells[i,0]) continue;
                GUI.DrawTextureWithTexCoords(new Rect(2f*scale, y*scale, icon.width*scale, icon.height*scale),
                    icon, new Rect(0,1,1,-1));
                GUI.Label(new Rect(2f*scale, (y+40f)*scale, 40f*scale, 20f*scale), (i+1).ToString(), keyStyle);
                y += spells[i,0].height + 4f;
            }
            if (!portrait || !meter) return;
            float top = Screen.height-110f*scale;
            GUI.DrawTextureWithTexCoords(new Rect(4f*scale,top,portrait.width*scale,portrait.height*scale),
                portrait,new Rect(0,1,1,-1));
            float width = 116f*Mathf.Clamp01(health()/100f);
            GUI.DrawTextureWithTexCoords(new Rect(9f*scale,top+83f*scale,width*scale,meter.height*scale),
                meter,new Rect(0,1,width/meter.width,-1));
        }

        private void OnDestroy()
        {
            foreach (var texture in spells) if (texture) Destroy(texture);
            if (portrait) Destroy(portrait);
            if (meter) Destroy(meter);
        }
    }
}
