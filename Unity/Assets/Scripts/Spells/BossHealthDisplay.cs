using System.IO;
using Hp2.Geometry;
using Hp2.Packages;
using Hp2.Cutscenes;
using UnityEngine;
namespace Hp2.Spells
{
    internal sealed class BossHealthDisplay
    {
        private Texture2D portrait,meter;
        internal void Draw(string gameData,string icon,float fraction)
        {
            if (!portrait)
            {
                var menu = UnrealPackage.Open(Path.Combine(gameData,"Textures","HP2_Menu.utx"));
                var textures = new SurfaceTextures(menu);
                portrait = BeanRoomTimer.ReadIcon(menu,textures,icon);
                meter = BeanRoomTimer.ReadIcon(menu,textures,"HP2EnemyHealthEmpty");
            }
            if (!portrait || !meter) return;
            float scale = Screen.height / 480f;
            float x = 4f*scale, y = Screen.height-110f*scale;
            BeanRoomTimer.DrawIcon(new Rect(x,y,portrait.width*scale,portrait.height*scale),portrait);
            float width = 116f*Mathf.Clamp01(fraction);
            GUI.DrawTextureWithTexCoords(new Rect(x+5f*scale,y+83f*scale,width*scale,meter.height*scale),
                meter,new Rect(0,1,width/meter.width,-1));
        }

        internal void Dispose()
        {
            if(portrait) Object.Destroy(portrait);
            if(meter) Object.Destroy(meter);
        }
    }
}

