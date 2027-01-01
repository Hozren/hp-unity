using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Music;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Cutscenes
{
    internal sealed class BeanRoomTimer : MonoBehaviour
    {
        private static readonly (int lead, int seconds)[] Rewards =
        {
            (1500,400),(1200,370),(1000,350),(800,340),(600,330),(500,320),(450,310),(380,300),
            (330,280),(300,250),(280,220),(250,190),(220,170),(190,150),(175,140),(165,120),
            (150,110),(120,100),(100,90),(85,80),(70,70),(55,60),(40,50),(30,40),(20,35),(15,30),(10,25),(5,20)
        };
        private CutsceneDirector director;
        private CampaignState state;
        private Func<string, bool> dispatch;
        private ActorProperties actor;
        private float duration, remaining, lastTick, startAt, xOffset, yOffset;
        private bool active, scheduled;
        private string cutName;
        private Texture2D background, bar;
        private AudioSource audioSource;

        internal static BeanRoomTimer Install(UnrealPackage map, PackageExport item, CutsceneDirector owner,
            CampaignState state, Func<string, bool> dispatch)
        {
            var timer = owner.gameObject.AddComponent<BeanRoomTimer>();
            timer.director = owner;
            timer.state = state;
            timer.dispatch = dispatch;
            timer.actor = ActorProperties.Read(map, item);
            string root = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
            var game = UnrealPackage.Open(Path.Combine(root, "System", "hgame.u"));
            var cls = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name == "CountdownTimerManager");
            TaggedDefaults.TryBool(game, cls, "bStartOnLevelLoad", out bool start);
            timer.scheduled = timer.actor.TimerStartsOnLoad ?? start;
            timer.startAt = Time.time + .2f;
            TaggedDefaults.TryFloat(game, cls, "fDuration", out float seconds);
            timer.duration = timer.actor.TimerDuration ?? seconds;
            timer.cutName = string.IsNullOrEmpty(timer.actor.CutName) ? map.ClassName(item) : timer.actor.CutName;
            TaggedDefaults.TryFloat(game, cls, "fFULL_OFFSET_X", out timer.xOffset);
            TaggedDefaults.TryFloat(game, cls, "fFULL_OFFSET_Y", out timer.yOffset);
            TaggedDefaults.TryString(game, cls, "strTextureTimerEmpty", out string emptyTexture);
            TaggedDefaults.TryString(game, cls, "strTextureFullBar", out string fullTexture);
            var menu = UnrealPackage.Open(Path.Combine(root, "Textures", "HP2_Menu.utx"));
            var decoder = new SurfaceTextures(menu);
            timer.background = ReadIcon(menu, decoder, emptyTexture);
            timer.bar = ReadIcon(menu, decoder, fullTexture);
            timer.audioSource = owner.gameObject.AddComponent<AudioSource>();
            timer.audioSource.playOnAwake = false;
            return timer;
        }

        private void Begin()
        {
            if (duration == 0)
            {
                var points = state.HousePoints;
                int lead = points[0] - Math.Max(points[1], Math.Max(points[2], points[3]));
                duration = 10;
                foreach (var reward in Rewards)
                    if (lead > reward.lead) { duration = reward.seconds; break; }
            }
            remaining = duration;
            lastTick = 0;
            scheduled = false;
            active = true;
            Debug.Log($"Bean room countdown started for {duration} seconds");
        }

        internal bool Trigger(string tag)
        {
            if (!string.Equals(actor.Tag, tag, StringComparison.OrdinalIgnoreCase)) return false;
            if (active) active = false;
            else Begin();
            return true;
        }

        internal bool Command(string command, HashSet<string> cues)
        {
            string[] words = command.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 2) return false;
            if (words[1].Equals(cutName, StringComparison.OrdinalIgnoreCase))
                return words[0].Equals("Capture", StringComparison.OrdinalIgnoreCase) ||
                    words[0].Equals("ReCapture", StringComparison.OrdinalIgnoreCase) || words[0].Equals("Release", StringComparison.OrdinalIgnoreCase);
            if (!words[0].Equals(cutName, StringComparison.OrdinalIgnoreCase)) return false;
            if (words[1].Equals("StartCountdown", StringComparison.OrdinalIgnoreCase)) Begin();
            else if (words[1].Equals("StopCountdown", StringComparison.OrdinalIgnoreCase)) active = false;
            else return false;
            if (words.Length == 3 && words[2].StartsWith("*") && words[2].Length > 1) cues.Add(words[2].Substring(1));
            return true;
        }

        private void Update()
        {
            if (scheduled && Time.time >= startAt) Begin();
            if (!active || director.PlayerCaptured) return;
            remaining -= Time.deltaTime;
            if (remaining <= 0)
            {
                active = false;
                Debug.Log("Bean room countdown expired: " + actor.Event);
                dispatch(actor.Event);
            }
            else if (Mathf.Abs(lastTick - remaining) > 1f)
            {
                int sample = remaining > 30 ? 1 : remaining > 20 ? 2 : remaining > 15 ? 3 : remaining > 10 ? 4 : remaining > 5 ? 5 : 6;
                GetComponent<MapSoundEffects>()?.PlayAt(audioSource, "menu_sfx.timer_" + sample, .5f);
                lastTick = remaining;
            }
        }

        private void OnGUI()
        {
            if (!active || !background || !bar || director.PlayerCaptured) return;
            float scale = Screen.height / 480f;
            var origin = new Vector2(Screen.width - 213f * scale, Screen.height - 66f * scale);
            GUI.DrawTextureWithTexCoords(new Rect(origin.x, origin.y, background.width * scale, background.height * scale),
                background, new Rect(0,1,1,-1));
            float width = 118f * Mathf.Clamp01(remaining / duration);
            GUI.DrawTextureWithTexCoords(new Rect(origin.x + xOffset * scale, origin.y + yOffset * scale, width * scale, bar.height * scale),
                bar, new Rect(0,1,width / bar.width,-1));
        }

        internal static void DrawIcon(Rect bounds, Texture2D icon) =>
            GUI.DrawTextureWithTexCoords(bounds, icon, new Rect(0f, 1f, 1f, -1f));

        internal static Texture2D ReadDxt5Icon(UnrealPackage package, SurfaceTextures decoder, string name)
        {
            int index = System.Array.FindIndex(package.Exports, export =>
                export.Name == name && package.ClassName(export) == "Texture");
            if (index < 0) return null;
            if (UiTextureOverrides.TryLoad(package, name, out var hd)) return hd;
            var (width, height, blocks) = decoder.ReadDxt5(index + 1);
            var texture = new Texture2D(width, height, TextureFormat.DXT5, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.LoadRawTextureData(blocks);
            texture.Apply(false, true);
            return texture;
        }

        internal static Texture2D ReadIcon(UnrealPackage menu, SurfaceTextures decoder, string key,
            bool trimPadding = false, bool masked = true, string textureClass = "Texture", bool luminous = false,
            bool readable = false)
        {
            if (string.IsNullOrEmpty(key)) return null;
            string name = key.Substring(key.LastIndexOf('.') + 1);
            int index = Array.FindIndex(menu.Exports, e => menu.ClassName(e) == textureClass && e.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (index < 0) return null;
            // Optional UI-HD overrides (pause menu buttons, badges, plates...).
            // Luminous fire textures keep their original path.
            if (!luminous && UiTextureOverrides.TryLoad(menu, name, out var hd))
            {
                if (trimPadding) hd = TrimTransparentPadding(hd, readable);
                return hd;
            }
            var image = decoder.Read(index + 1, masked);
            if (luminous)
            {
                var pixels = image.Rgba;
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    int intensity = Mathf.Max(pixels[i], Mathf.Max(pixels[i + 1], pixels[i + 2]));
                    pixels[i + 3] = (byte)(pixels[i + 3] * intensity / 255);
                    if (intensity == 0) continue;
                    for (int channel = 0; channel < 3; channel++)
                        pixels[i + channel] = (byte)(pixels[i + channel] * 255 / intensity);
                }
            }
            if (trimPadding) TrimTransparentPadding(image);
            var icon = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp
            };
            icon.SetPixelData(image.Rgba, 0);
            icon.Apply(false, !readable);
            return icon;
        }

        private static void TrimTransparentPadding(SurfaceImage image)
        {
            int left = image.Width, top = image.Height, right = -1, bottom = -1;
            for (int y = 0; y < image.Height; y++)
                for (int x = 0; x < image.Width; x++)
                {
                    if (image.Rgba[(y * image.Width + x) * 4 + 3] == 0) continue;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }

            if (right < left || bottom < top) return;
            int width = right - left + 1, height = bottom - top + 1;
            if (width == image.Width && height == image.Height) return;
            var pixels = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
                Buffer.BlockCopy(image.Rgba, ((top + y) * image.Width + left) * 4, pixels, y * width * 4, width * 4);
            image.Width = width;
            image.Height = height;
            image.Rgba = pixels;
        }

        private static Texture2D TrimTransparentPadding(Texture2D source, bool keepReadable = false)
        {
            int width = source.width, height = source.height;
            var pixels = source.GetPixels32();
            int left = width, top = height, right = -1, bottom = -1;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    if (pixels[y * width + x].a == 0) continue;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            if (right < left || bottom < top) return source;
            int newWidth = right - left + 1, newHeight = bottom - top + 1;
            if (newWidth == width && newHeight == height) return source;
            var trimmed = new Texture2D(newWidth, newHeight, TextureFormat.RGBA32, false)
            {
                name = source.name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = source.filterMode,
            };
            var cropped = new Color32[newWidth * newHeight];
            for (int y = 0; y < newHeight; y++)
                Array.Copy(pixels, (top + y) * width + left, cropped, y * newWidth, newWidth);
            trimmed.SetPixels32(cropped);
            trimmed.Apply(false, !keepReadable);
            Destroy(source);
            return trimmed;
        }

        private void OnDestroy()
        {
            if (background) Destroy(background);
            if (bar) Destroy(bar);
        }
    }
}
