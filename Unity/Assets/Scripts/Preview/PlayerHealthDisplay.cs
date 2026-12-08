using System.IO;
using Hp2.Cutscenes;
using Hp2.Geometry;
using Hp2.Packages;
using Hp2.Spells;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class PlayerHealthDisplay : MonoBehaviour
    {
        private MapSavePoints owner;
        private Texture2D empty, fill, border;

        internal void Initialize(MapSavePoints points, string gameData)
        {
            owner = points;
            try
            {
                var menu = UnrealPackage.Open(Path.Combine(gameData, "Textures", "HP2_Menu.utx"));
                var textures = new SurfaceTextures(menu);
                empty = BeanRoomTimer.ReadIcon(menu, textures, "HP2HealthEmpty");
                fill = BeanRoomTimer.ReadIcon(menu, textures, "HP2HealthOrangeInside");
                border = BeanRoomTimer.ReadIcon(menu, textures, "HP2HealthBorder");
            }
            catch (System.Exception error) { Debug.LogWarning("Health HUD textures: " + error.Message); }
        }

        private void OnGUI()
        {
            if (!owner) return;
            var duel = owner.GetComponentInChildren<DuelEncounter>(true);
            if (duel && duel.Active) return;
            if (Event.current.type != EventType.Repaint) return;
            float scale = Screen.height / 480f;
            int cards = owner.State.WizardCards.Length;
            int icons = 1 + cards / 10;
            if (icons <= 0) return;
            float health = Mathf.Clamp(owner.State.Health, 0, 100) / 100f * icons;
            float x = 8f * scale, y = 8f * scale;
            if (empty && fill)
            {
                float w = empty.width * scale, h = empty.height * scale;
                float step = w + 2f * scale;
                var uv = new Rect(0, 1, 1, -1);
                for (int i = 0; i < icons; i++)
                {
                    float left = x + i * step;
                    GUI.DrawTextureWithTexCoords(new Rect(left, y, w, h), empty, uv);
                    float part = Mathf.Clamp01(health - i);
                    if (part > 0f)
                        GUI.DrawTextureWithTexCoords(new Rect(left, y, w * part, h), fill,
                            new Rect(0, 1, part, -1));
                    if (border) GUI.DrawTextureWithTexCoords(new Rect(left, y, w, h), border, uv);
                }
                return;
            }
            for (int i = 0; i < icons; i++)
            {
                float left = x + i * 22f * scale;
                GUI.color = i < health ? new Color(.95f, .55f, .05f, 1f) : new Color(0f, 0f, 0f, .55f);
                GUI.DrawTexture(new Rect(left, y + 4f * scale, 7f * scale, 18f * scale), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(left + 3f * scale, y + 10f * scale, 10f * scale, 6f * scale), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
        }

        private void OnDestroy()
        {
            if (empty) Destroy(empty);
            if (fill) Destroy(fill);
            if (border) Destroy(border);
        }
    }
}
