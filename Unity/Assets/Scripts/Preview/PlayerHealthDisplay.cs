using System.Collections.Generic;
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
        private const int MaxIcons = 6;
        private const float IconSize = 64f;
        private const float IconStep = 21f;
        private const float FillTop = 1f;
        private const float FillBottomMargin = 11f;

        private readonly List<int> bronzeCardIds = new List<int>();
        private MapSavePoints owner;
        private Texture2D fill, border;

        internal void Initialize(MapSavePoints points, string gameData)
        {
            owner = points;
            UnrealPackage game = null;
            try
            {
                game = UnrealPackage.Open(Path.Combine(gameData, "System", "hgame.u"));
                foreach (var card in game.Exports)
                {
                    if (card.ClassIndex == 0 && game.ObjectName(card.SuperIndex) == "BronzeCards" &&
                        TaggedDefaults.TryInt(game, card, "Id", out int id))
                        bronzeCardIds.Add(id);
                }
            }
            catch (System.Exception error) { Debug.LogWarning("Health HUD bronze cards: " + error.Message); }

            if (game != null && SystemInfo.SupportsTextureFormat(TextureFormat.DXT5))
            {
                try
                {
                    var textures = new SurfaceTextures(game);
                    fill = BeanRoomTimer.ReadDxt5Icon(game, textures, "HP2HealthOrangeInside");
                    border = BeanRoomTimer.ReadDxt5Icon(game, textures, "HP2HealthBorder");
                }
                catch (System.Exception error) { Debug.LogWarning("Health HUD DXT5 textures: " + error.Message); }
            }

            if (fill && border) return;
            try
            {
                var menu = UnrealPackage.Open(Path.Combine(gameData, "Textures", "HP2_Menu.utx"));
                var textures = new SurfaceTextures(menu);
                if (!fill) fill = BeanRoomTimer.ReadIcon(menu, textures, "HP2HealthOrangeInside");
                if (!border) border = BeanRoomTimer.ReadIcon(menu, textures, "HP2HealthBorder");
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
            int bronzeCards = 0;
            foreach (int id in bronzeCardIds)
                if (owner.State.HasWizardCard(id)) bronzeCards++;
            int icons = Mathf.Min(MaxIcons, 1 + bronzeCards / 10);
            float health = Mathf.Clamp(owner.State.Health, 0, 100) / 100f * icons;
            float x = 5f * scale, y = 4f * scale;
            if (border && fill)
            {
                float size = IconSize * scale;
                float fillBottom = IconSize - FillBottomMargin;
                for (int i = 0; i < icons; i++)
                {
                    float left = x + i * IconStep * scale;
                    float part = Mathf.Clamp01(health - i);
                    if (part > 0f)
                    {
                        float segmentHeight = (fillBottom - FillTop) * part;
                        float segmentTop = fillBottom - segmentHeight;
                        GUI.DrawTextureWithTexCoords(
                            new Rect(left, y + segmentTop * scale, size, segmentHeight * scale), fill,
                            new Rect(0f, fillBottom / IconSize, 1f, -segmentHeight / IconSize));
                    }
                    BeanRoomTimer.DrawIcon(new Rect(left, y, size, size), border);
                }
                return;
            }
            for (int i = 0; i < icons; i++)
            {
                float left = x + i * IconStep * scale;
                GUI.color = i < health ? new Color(.95f, .55f, .05f, 1f) : new Color(0f, 0f, 0f, .55f);
                GUI.DrawTexture(new Rect(left, y + 4f * scale, 7f * scale, 18f * scale), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(left + 3f * scale, y + 10f * scale, 10f * scale, 6f * scale), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
        }

        private void OnDestroy()
        {
            if (fill) Destroy(fill);
            if (border) Destroy(border);
        }
    }
}
