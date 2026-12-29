using System;
using System.Collections;
using System.Globalization;
using System.IO;
using Hp2.Models;
using Hp2.Packages;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hp2.Player
{
    // Offline bake source for the animated loading screen. Run the Windows player
    // with --render-loading-clip <frames-dir>; the script renders fixed time-step
    // PNG frames from a dedicated black studio scene, using the live Harry model,
    // his Cast bone animation, an Alohomora-palette glow without the key sprite,
    // and a separate blue cloud.
    internal static class LoadingClipCapture
    {
        private const string CastBone = "bip01 Spine1";

        private enum SpellStyle { Cloud, Light, Streaks, Bubbles, Sparks, Globs }

        private sealed class SpellProfile
        {
            public string Key;
            public int Id;
            public SpellStyle Style = SpellStyle.Cloud;
            public Color CloudStart, CloudEnd, WispStart, WispEnd, CoreStart, CoreEnd, GlowStart, GlowEnd;
            public Vector4 WarmLight, CoolLight;
            public float RateScale = 1f, SpeedScale = 1f, SizeScale = 1f, NoiseScale = 1f, Stretch;
            public float GlowRate = 1f, GlowSize = 1f;
            public int Seed = 1831, WispSeed = 2713, CoreSeed = 3307, GlowSeed = 91;
        }

        private static Color Rgb(int r, int g, int b, float a = 1f) =>
            new Color(r / 255f, g / 255f, b / 255f, a);

        // Palettes are taken from the original *_fly particle classes in
        // HPParticle.u (for example Aloh_Fly FD9800 -> FFCA28, Skurge_fly
        // 2243FF -> 7106A4). The Alohomora clip keeps the blue cloud and the
        // separately requested red-gold wand glow. No spell glyph or icon is
        // drawn in any clip.
        private static readonly SpellProfile[] SpellProfiles =
        {
            new SpellProfile
            {
                Key = "Alohomora", Id = 1, Style = SpellStyle.Cloud,
                CloudStart = new Color(.035f, .22f, .95f, .62f), CloudEnd = new Color(.08f, .45f, 1f, .2f),
                WispStart = new Color(.2f, .65f, 1f, 1f), WispEnd = new Color(.4f, .85f, 1f, .1f),
                CoreStart = new Color(.05f, .3f, 1f, .5f), CoreEnd = new Color(.1f, .5f, 1f, .08f),
                GlowStart = Rgb(255, 112, 23), GlowEnd = Rgb(255, 184, 61),
                WarmLight = new Vector4(4.2f, 1.8f, .55f, .55f),
                CoolLight = new Vector4(.25f, .7f, 2.2f, .35f)
            },
            new SpellProfile
            {
                Key = "Lumos", Id = 4, Style = SpellStyle.Light,
                CloudStart = Rgb(255, 224, 81, .6f), CloudEnd = Rgb(255, 183, 46, .14f),
                WispStart = Rgb(255, 248, 210, 1f), WispEnd = Rgb(255, 216, 122, .12f),
                CoreStart = Rgb(255, 237, 124, .62f), CoreEnd = Rgb(255, 204, 88, .12f),
                GlowStart = Rgb(255, 245, 185), GlowEnd = Rgb(255, 203, 64),
                WarmLight = new Vector4(4.6f, 3.8f, 1.6f, .55f),
                CoolLight = new Vector4(1f, 1.2f, 2f, .32f),
                RateScale = 1.15f, SizeScale = 1.05f, NoiseScale = .75f, Stretch = 1.9f,
                GlowRate = 1.35f, GlowSize = 1.25f, Seed = 2131, WispSeed = 3013, CoreSeed = 3607, GlowSeed = 167
            },
            new SpellProfile
            {
                Key = "Flipendo", Id = 13, Style = SpellStyle.Cloud,
                CloudStart = Rgb(254, 142, 61, .6f), CloudEnd = Rgb(201, 85, 46, .2f),
                WispStart = Rgb(255, 182, 104, 1f), WispEnd = Rgb(255, 120, 75, .14f),
                CoreStart = Rgb(255, 160, 80, .56f), CoreEnd = Rgb(255, 105, 40, .12f),
                GlowStart = Rgb(255, 188, 98), GlowEnd = Rgb(255, 110, 45),
                WarmLight = new Vector4(4.4f, 2.2f, 1f, .55f),
                CoolLight = new Vector4(.4f, .55f, 1.8f, .33f),
                RateScale = 1.15f, SpeedScale = 1.25f, NoiseScale = 1.35f,
                Seed = 2431, WispSeed = 3313, CoreSeed = 3907, GlowSeed = 243
            },
            new SpellProfile
            {
                Key = "Diffindo", Id = 19, Style = SpellStyle.Streaks,
                CloudStart = Rgb(121, 255, 11, .56f), CloudEnd = Rgb(10, 92, 32, .18f),
                WispStart = Rgb(209, 255, 176, 1f), WispEnd = Rgb(88, 255, 104, .1f),
                CoreStart = Rgb(121, 255, 105, .52f), CoreEnd = Rgb(26, 153, 62, .1f),
                GlowStart = Rgb(190, 255, 134), GlowEnd = Rgb(89, 255, 91),
                WarmLight = new Vector4(1.8f, 3.8f, 1f, .55f),
                CoolLight = new Vector4(.25f, .75f, 1.8f, .32f),
                RateScale = 1.05f, SpeedScale = 1.35f, SizeScale = .95f, NoiseScale = .85f, Stretch = 2.8f,
                Seed = 2731, WispSeed = 3613, CoreSeed = 4207, GlowSeed = 319
            },
            new SpellProfile
            {
                Key = "Skurge", Id = 20, Style = SpellStyle.Bubbles,
                CloudStart = Rgb(34, 67, 255, .58f), CloudEnd = Rgb(113, 6, 164, .18f),
                WispStart = Rgb(112, 159, 255, 1f), WispEnd = Rgb(155, 74, 255, .12f),
                CoreStart = Rgb(61, 87, 255, .5f), CoreEnd = Rgb(113, 6, 164, .1f),
                GlowStart = Rgb(134, 183, 255), GlowEnd = Rgb(125, 63, 255),
                WarmLight = new Vector4(1.5f, 1.8f, 4.4f, .55f),
                CoolLight = new Vector4(.6f, .28f, 1.7f, .35f),
                RateScale = 1f, NoiseScale = 1.2f,
                Seed = 3031, WispSeed = 3913, CoreSeed = 4507, GlowSeed = 395
            },
            new SpellProfile
            {
                Key = "Spongify", Id = 21, Style = SpellStyle.Bubbles,
                CloudStart = Rgb(143, 63, 192, .58f), CloudEnd = Rgb(43, 62, 138, .18f),
                WispStart = Rgb(225, 167, 255, 1f), WispEnd = Rgb(118, 84, 220, .12f),
                CoreStart = Rgb(177, 100, 235, .52f), CoreEnd = Rgb(65, 62, 170, .1f),
                GlowStart = Rgb(247, 192, 255), GlowEnd = Rgb(160, 96, 255),
                WarmLight = new Vector4(2.5f, 1.4f, 4.2f, .52f),
                CoolLight = new Vector4(.5f, .55f, 2f, .32f),
                RateScale = .95f, SpeedScale = .8f, SizeScale = 1.15f, NoiseScale = .85f,
                Seed = 3331, WispSeed = 4213, CoreSeed = 4807, GlowSeed = 471
            },
            new SpellProfile
            {
                Key = "Rictusempra", Id = 22, Style = SpellStyle.Sparks,
                CloudStart = Rgb(207, 46, 50, .58f), CloudEnd = Rgb(255, 111, 55, .2f),
                WispStart = Rgb(255, 164, 112, 1f), WispEnd = Rgb(255, 75, 62, .12f),
                CoreStart = Rgb(255, 94, 75, .55f), CoreEnd = Rgb(255, 138, 64, .1f),
                GlowStart = Rgb(255, 112, 80), GlowEnd = Rgb(255, 168, 83),
                WarmLight = new Vector4(4.4f, 1.5f, 1.05f, .55f),
                CoolLight = new Vector4(.35f, .46f, 2f, .33f),
                RateScale = 1.1f, SpeedScale = 1.15f, SizeScale = .95f, NoiseScale = 1.1f,
                Seed = 3631, WispSeed = 4513, CoreSeed = 5107, GlowSeed = 547
            },
            new SpellProfile
            {
                Key = "Ecto", Id = 23, Style = SpellStyle.Globs,
                CloudStart = Rgb(104, 167, 78, .62f), CloudEnd = Rgb(66, 167, 37, .18f),
                WispStart = Rgb(181, 235, 141, 1f), WispEnd = Rgb(91, 180, 58, .1f),
                CoreStart = Rgb(118, 184, 86, .5f), CoreEnd = Rgb(66, 150, 40, .1f),
                GlowStart = Rgb(186, 255, 126), GlowEnd = Rgb(79, 188, 63),
                WarmLight = new Vector4(2f, 3.5f, 1.1f, .5f),
                CoolLight = new Vector4(.28f, .85f, 1.4f, .32f),
                RateScale = .8f, SpeedScale = .75f, SizeScale = 1.15f,
                GlowRate = .75f, GlowSize = 1.1f,
                Seed = 3931, WispSeed = 4813, CoreSeed = 5407, GlowSeed = 623
            },
            new SpellProfile
            {
                Key = "DuelRictusempra", Id = 25, Style = SpellStyle.Light,
                CloudStart = Rgb(186, 27, 37, .62f), CloudEnd = Rgb(255, 79, 42, .2f),
                WispStart = Rgb(255, 220, 184, 1f), WispEnd = Rgb(255, 95, 65, .12f),
                CoreStart = Rgb(255, 106, 82, .6f), CoreEnd = Rgb(255, 144, 67, .12f),
                GlowStart = Rgb(255, 137, 95), GlowEnd = Rgb(255, 194, 120),
                WarmLight = new Vector4(4.7f, 1.8f, 1f, .56f),
                CoolLight = new Vector4(.4f, .5f, 2f, .33f),
                RateScale = 1.3f, SpeedScale = 1.15f, SizeScale = 1.05f, NoiseScale = 1f, Stretch = 2.4f,
                GlowRate = 1.25f, GlowSize = 1.1f,
                Seed = 4231, WispSeed = 5113, CoreSeed = 5707, GlowSeed = 699
            },
            new SpellProfile
            {
                Key = "DuelMimblewimble", Id = 26, Style = SpellStyle.Sparks,
                CloudStart = Rgb(34, 67, 255, .58f), CloudEnd = Rgb(113, 6, 164, .18f),
                WispStart = Rgb(104, 226, 255, 1f), WispEnd = Rgb(141, 79, 255, .12f),
                CoreStart = Rgb(68, 94, 255, .58f), CoreEnd = Rgb(113, 6, 164, .12f),
                GlowStart = Rgb(163, 226, 255), GlowEnd = Rgb(133, 74, 255),
                WarmLight = new Vector4(1.6f, 1.8f, 4.5f, .55f),
                CoolLight = new Vector4(.55f, .3f, 1.8f, .35f),
                RateScale = 1.3f, SpeedScale = 1.2f, SizeScale = .95f, NoiseScale = 1.2f,
                Seed = 4531, WispSeed = 5413, CoreSeed = 6007, GlowSeed = 773
            },
            new SpellProfile
            {
                Key = "DuelExpelliarmus", Id = 27, Style = SpellStyle.Streaks,
                CloudStart = Rgb(255, 237, 15, .55f), CloudEnd = Rgb(255, 191, 60, .18f),
                WispStart = Rgb(255, 253, 224, 1f), WispEnd = Rgb(255, 215, 110, .12f),
                CoreStart = Rgb(255, 242, 140, .6f), CoreEnd = Rgb(255, 188, 76, .12f),
                GlowStart = Rgb(255, 250, 220), GlowEnd = Rgb(255, 194, 72),
                WarmLight = new Vector4(4.8f, 3.9f, 1.6f, .56f),
                CoolLight = new Vector4(.7f, 1.1f, 2.2f, .3f),
                RateScale = 1.25f, SpeedScale = 1.3f, NoiseScale = .85f, Stretch = 3f,
                GlowRate = 1.3f, GlowSize = 1.15f,
                Seed = 4831, WispSeed = 5713, CoreSeed = 6307, GlowSeed = 851
            }
        };

        private static SpellProfile Profile(string value)
        {
            if (string.IsNullOrEmpty(value)) value = "Alohomora";
            foreach (var item in SpellProfiles)
                if (item.Key.Equals(value, StringComparison.OrdinalIgnoreCase) ||
                    item.Id.ToString(CultureInfo.InvariantCulture) == value)
                    return item;
            throw new ArgumentException("Unknown loading clip spell: " + value);
        }

        private static string Option(string name, string fallback = null) =>
            CampaignPlayer.Option(name) ?? fallback;

        private static Vector3 Vector(string value, Vector3 fallback)
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            string[] parts = value.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 3 ||
                !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
                !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y) ||
                !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
                throw new ArgumentException(value + " requires x y z");
            return new Vector3(x, y, z);
        }

        private static float Number(string name, float fallback) =>
            float.TryParse(Option(name), NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
                ? value : fallback;

        internal static IEnumerator Render(string gameData, string output)
        {
            Directory.CreateDirectory(output);
            var profile = Profile(Option("--clip-spell", "Alohomora"));
            int fps = Mathf.Clamp(Mathf.RoundToInt(Number("--clip-fps", 30f)), 1, 60);
            float seconds = Mathf.Clamp(Number("--clip-seconds", 5f), .1f, 30f);
            int width = 1280, height = 720;
            string size = Option("--clip-size", "1280x720");
            string[] dimensions = size.Split('x');
            if (dimensions.Length == 2 &&
                int.TryParse(dimensions[0], out int parsedWidth) &&
                int.TryParse(dimensions[1], out int parsedHeight))
            {
                width = Mathf.Clamp(parsedWidth, 64, 3840);
                height = Mathf.Clamp(parsedHeight, 64, 2160);
            }
            float yaw = Number("--clip-yaw", 0f);
            float fov = Number("--clip-fov", 42f);
            Vector3 cameraPosition = Vector(Option("--clip-camera"), new Vector3(0f, .95f, 4.4f));
            Vector3 cameraTarget = Vector(Option("--clip-target"), new Vector3(.56f, .95f, 0f));
            float warmup = Mathf.Clamp(Number("--clip-warmup", 2.5f), 0f, 10f);
            float castRate = Mathf.Clamp(Number("--clip-cast-rate", 1.4f), .1f, 4f);
            int prewarmFrames = Mathf.CeilToInt(warmup * fps);
            int frameCount = Mathf.Max(1, Mathf.RoundToInt(seconds * fps));

            Time.captureFramerate = fps;
            var scene = new GameObject("Loading clip studio").transform;
            var harryActor = new GameObject("Harry clip actor").transform;
            harryActor.SetParent(scene, false);
            harryActor.localPosition = Vector3.zero;
            harryActor.localRotation = Quaternion.Euler(0f, yaw, 0f);

            var cameraObject = new GameObject("Loading clip camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.fieldOfView = fov;
            camera.nearClipPlane = .05f;
            camera.farClipPlane = 60f;
            camera.depth = 10f;
            camera.allowHDR = false;
            camera.allowMSAA = true;
            camera.transform.position = cameraPosition;
            camera.transform.rotation = Quaternion.LookRotation((cameraTarget - cameraPosition).normalized, Vector3.up);
            Debug.Log($"Loading clip camera={cameraPosition.ToString("F2")} target={cameraTarget.ToString("F2")} fov={fov:F1}");
            Debug.Log($"Loading clip spell={profile.Key} id={profile.Id} style={profile.Style}");

            var game = UnrealPackage.Open(Path.Combine(gameData, "System", "hgame.u"));
            var models = UnrealPackage.Open(Path.Combine(gameData, "System", "HPModels.u"));
            var mesh = Array.Find(models.Exports, e => e.Name.Equals("skharryMesh", StringComparison.OrdinalIgnoreCase) &&
                models.ClassName(e) == "SkeletalMesh");
            if (mesh == null) throw new InvalidDataException("skharryMesh is missing from HPModels.u");
            var visual = harryActor.gameObject.AddComponent<PlayableHarryVisual>();
            visual.Initialize(game, models, mesh, harryActor, 1.8f, null);
            visual.SetGameplay(true);
            CharacterModel model = visual.Model;
            if (!model) throw new InvalidDataException("Harry model did not initialize");
            Debug.Log($"Loading clip model bounds={model.Renderer.bounds} forward={harryActor.forward}");

            var glow = CreateWandGlow(scene, profile);
            var field = CreateSpellField(scene, profile);
            PaintHarry(scene, Vector3.zero, Vector3.zero, profile);

            var targets = new[] { glow, field[0], field[1], field[2] };
            var renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
                { name = "Loading clip target", antiAliasing = 4 };
            renderTexture.Create();
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            camera.targetTexture = renderTexture;

            try
            {
                yield return null;
                if (!model.PlayBoneSequence(CastBone, "Cast", true, castRate, .25f, null))
                    Debug.LogWarning("Loading clip: Harry Cast bone animation could not start");

                for (int i = 0; i < prewarmFrames; i++)
                {
                    UpdateEmission(camera, visual, targets, profile);
                    yield return new WaitForEndOfFrame();
                }

                for (int frame = 0; frame < frameCount; frame++)
                {
                    UpdateEmission(camera, visual, targets, profile);
                    yield return new WaitForEndOfFrame();
                    Render(camera, renderTexture, pixels, Path.Combine(output, $"frame_{frame:0000}.png"));
                }
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = null;
                renderTexture.Release();
                UnityEngine.Object.Destroy(renderTexture);
                UnityEngine.Object.Destroy(pixels);
                if (scene) UnityEngine.Object.Destroy(scene.gameObject);
            }
            Debug.Log($"Loading clip rendered {frameCount} frames at {width}x{height}, {fps} fps to {output}");
            Application.Quit(0);
        }

        private static void UpdateEmission(Camera camera, PlayableHarryVisual visual, Transform[] targets,
            SpellProfile profile)
        {
            Vector3 tip = visual.transform.position + Vector3.up * 1.1f;
            if (visual.Model && visual.TryWandTip(out Vector3 tipFromSocket)) tip = tipFromSocket;
            Vector3 left = -camera.transform.right;
            Quaternion emitRotation = Quaternion.LookRotation(left, Vector3.up);
            foreach (var target in targets)
            {
                if (!target) continue;
                target.position = tip;
                target.rotation = emitRotation;
            }
            PaintHarry(visual.transform.parent, tip, left, profile);
        }

        private static Transform[] CreateSpellField(Transform parent, SpellProfile profile)
        {
            float rate = profile.RateScale, speed = profile.SpeedScale, size = profile.SizeScale;
            float noise = profile.NoiseScale;
            Transform smoke, wisps, core;
            switch (profile.Style)
            {
                case SpellStyle.Light:
                    smoke = CreateCloud(parent, "Loading clip light cloud", profile.Seed, 1.7f, 3.3f,
                        .48f * size, 1.02f * size, 1.0f * speed, 2.2f * speed, 34f * rate,
                        profile.CloudStart, profile.CloudEnd, true, false, 0f, 0f, .38f * noise);
                    wisps = CreateCloud(parent, "Loading clip light rays", profile.WispSeed, .8f, 1.9f,
                        .12f * size, .34f * size, 1.9f * speed, 3.6f * speed, 80f * rate,
                        profile.WispStart, profile.WispEnd, true, profile.Stretch > 0f, .15f,
                        profile.Stretch > 0f ? profile.Stretch : 2f, .38f * noise);
                    core = CreateCloud(parent, "Loading clip light core", profile.CoreSeed, 1.1f, 2.3f,
                        .48f * size, 1.0f * size, .45f * speed, 1.15f * speed, 34f * rate,
                        profile.CoreStart, profile.CoreEnd, true, false, 0f, 0f, .3f * noise);
                    break;
                case SpellStyle.Streaks:
                    smoke = CreateCloud(parent, "Loading clip streak cloud", profile.Seed, 1.1f, 2.3f,
                        .25f * size, .66f * size, 1.9f * speed, 3.7f * speed, 42f * rate,
                        profile.CloudStart, profile.CloudEnd, false, true, .18f, profile.Stretch, .38f * noise);
                    wisps = CreateCloud(parent, "Loading clip streak sparks", profile.WispSeed, .65f, 1.5f,
                        .09f * size, .27f * size, 2.4f * speed, 4.4f * speed, 92f * rate,
                        profile.WispStart, profile.WispEnd, true, true, .2f, profile.Stretch + .6f, .34f * noise);
                    core = CreateCloud(parent, "Loading clip streak core", profile.CoreSeed, .9f, 1.8f,
                        .45f * size, .9f * size, .45f * speed, 1.1f * speed, 28f * rate,
                        profile.CoreStart, profile.CoreEnd, true, false, 0f, 0f, .3f * noise);
                    break;
                case SpellStyle.Bubbles:
                    smoke = CreateCloud(parent, "Loading clip bubble cloud", profile.Seed, 1.7f, 3.3f,
                        .36f * size, .95f * size, .82f * speed, 1.95f * speed, 34f * rate,
                        profile.CloudStart, profile.CloudEnd, false, false, 0f, 0f, .5f * noise, .42f);
                    wisps = CreateCloud(parent, "Loading clip bubble glints", profile.WispSeed, 1.3f, 2.4f,
                        .15f * size, .38f * size, 1.0f * speed, 2.2f * speed, 28f * rate,
                        profile.WispStart, profile.WispEnd, true, false, 0f, 0f, .3f * noise, .5f);
                    core = CreateCloud(parent, "Loading clip bubble core", profile.CoreSeed, 1.4f, 2.8f,
                        .55f * size, 1.05f * size, .2f * speed, .65f * speed, 18f * rate,
                        profile.CoreStart, profile.CoreEnd, true, false, 0f, 0f, .22f);
                    break;
                case SpellStyle.Sparks:
                    smoke = CreateCloud(parent, "Loading clip spark cloud", profile.Seed, 1.2f, 2.4f,
                        .33f * size, .8f * size, 1.25f * speed, 2.5f * speed, 42f * rate,
                        profile.CloudStart, profile.CloudEnd, false, false, 0f, 0f, .42f * noise);
                    wisps = CreateCloud(parent, "Loading clip sparks", profile.WispSeed, .55f, 1.4f,
                        .07f * size, .21f * size, 2.0f * speed, 3.9f * speed, 115f * rate,
                        profile.WispStart, profile.WispEnd, true, profile.Stretch > 0f, .18f,
                        profile.Stretch > 0f ? profile.Stretch : 2f, .34f * noise);
                    core = CreateCloud(parent, "Loading clip spark core", profile.CoreSeed, .9f, 1.8f,
                        .47f * size, .92f * size, .4f * speed, 1.05f * speed, 28f * rate,
                        profile.CoreStart, profile.CoreEnd, true, false, 0f, 0f, .3f * noise);
                    break;
                case SpellStyle.Globs:
                    smoke = CreateCloud(parent, "Loading clip glob cloud", profile.Seed, 2.0f, 3.7f,
                        .58f * size, 1.2f * size, .7f * speed, 1.8f * speed, 20f * rate,
                        profile.CloudStart, profile.CloudEnd, false, false, 0f, 0f, .45f * noise);
                    wisps = CreateCloud(parent, "Loading clip glob glints", profile.WispSeed, 1.6f, 2.8f,
                        .22f * size, .48f * size, .8f * speed, 1.8f * speed, 16f * rate,
                        profile.WispStart, profile.WispEnd, true, false, 0f, 0f, .3f * noise);
                    core = CreateCloud(parent, "Loading clip glob core", profile.CoreSeed, 1.5f, 2.8f,
                        .62f * size, 1.2f * size, .2f * speed, .6f * speed, 12f * rate,
                        profile.CoreStart, profile.CoreEnd, true, false, 0f, 0f, .22f);
                    break;
                default:
                    smoke = CreateCloud(parent, "Loading clip blue smoke", profile.Seed, 1.8f, 3.6f,
                        .5f * size, 1.15f * size, 1.1f * speed, 2.3f * speed, 62f * rate,
                        profile.CloudStart, profile.CloudEnd, false, false, 0f, 0f, .38f * noise);
                    wisps = CreateCloud(parent, "Loading clip blue wisps", profile.WispSeed, 1.0f, 2.2f,
                        .16f * size, .48f * size, 1.5f * speed, 2.9f * speed, 60f * rate,
                        profile.WispStart, profile.WispEnd, true, false, 0f, 0f, .38f * noise);
                    core = CreateCloud(parent, "Loading clip blue core", profile.CoreSeed, 1.2f, 2.4f,
                        .35f * size, .75f * size, 1.2f * speed, 2.4f * speed, 24f * rate,
                        profile.CoreStart, profile.CoreEnd, true, false, 0f, 0f, .22f);
                    break;
            }
            return new[] { smoke, wisps, core };
        }

        private static Transform CreateWandGlow(Transform parent, SpellProfile profile)
        {
            var host = new GameObject("Loading clip " + profile.Key + " glow");
            host.transform.SetParent(parent, false);
            var system = host.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = true;
            main.playOnAwake = true;
            main.duration = 5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.42f, .95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.05f, .42f);
            main.startSize = new ParticleSystem.MinMaxCurve(.16f * profile.GlowSize, .4f * profile.GlowSize);
            main.startColor = new ParticleSystem.MinMaxGradient(profile.GlowStart);
            main.maxParticles = 96;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            system.useAutoRandomSeed = false;
            system.randomSeed = (uint)profile.GlowSeed;
            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .025f;
            var emission = system.emission;
            emission.rateOverTime = 42f * profile.GlowRate;
            var color = system.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(profile.GlowStart, 0f),
                    new GradientColorKey(profile.GlowEnd, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .1f),
                    new GradientAlphaKey(.7f, .5f), new GradientAlphaKey(0f, 1f) });
            color.color = new ParticleSystem.MinMaxGradient(gradient);
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, .35f), new Keyframe(.25f, 1f), new Keyframe(1f, 1.35f)));
            var noise = system.noise;
            noise.enabled = true;
            noise.strength = .08f;
            noise.frequency = .7f;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = ParticleMaterial(profile.Seed + 42, true);
            renderer.sortMode = ParticleSystemSortMode.Distance;
            system.Play();
            return system.transform;
        }

        private static Transform CreateCloud(Transform parent, string name, int seed,
            float lifeMin, float lifeMax, float minSize, float maxSize, float minSpeed, float maxSpeed,
            float rate, Color start, Color end, bool additive, bool stretch = false,
            float velocityScale = 0f, float lengthScale = 0f, float noiseStrength = .38f,
            float noiseFrequency = .55f)
        {
            var host = new GameObject(name);
            host.transform.SetParent(parent, false);
            var system = host.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = true;
            main.playOnAwake = true;
            main.duration = 5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startColor = new ParticleSystem.MinMaxGradient(start);
            main.maxParticles = 400;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            system.useAutoRandomSeed = false;
            system.randomSeed = (uint)seed;
            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 8f;
            shape.radius = .025f;
            shape.length = .04f;
            var emission = system.emission;
            emission.enabled = true;
            emission.rateOverTime = rate;
            var color = system.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .14f),
                    new GradientAlphaKey(.85f, .55f), new GradientAlphaKey(0f, 1f) });
            color.color = new ParticleSystem.MinMaxGradient(gradient);
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, .3f), new Keyframe(.3f, .8f), new Keyframe(1f, 1.45f)));
            var noise = system.noise;
            noise.enabled = true;
            noise.strength = noiseStrength;
            noise.frequency = noiseFrequency;
            noise.scrollSpeed = .18f;
            noise.octaveCount = 2;
            noise.quality = ParticleSystemNoiseQuality.Medium;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (stretch)
            {
                renderer.velocityScale = velocityScale;
                renderer.lengthScale = lengthScale;
                renderer.cameraVelocityScale = 0f;
            }
            renderer.sharedMaterial = ParticleMaterial(seed, additive);
            renderer.sortMode = ParticleSystemSortMode.Distance;
            renderer.minParticleSize = 0f;
            renderer.maxParticleSize = 4f;
            system.Play();
            return system.transform;
        }

        private static Material additiveCloudMaterial, alphaCloudMaterial;
        private static Texture2D cloudTexture;

        private static Material ParticleMaterial(int seed, bool additive = true)
        {
            var shader = Resources.Load<Shader>("Hp2Particle");
            if (!shader) throw new InvalidOperationException("Hp2Particle shader is missing");
            if (!cloudTexture)
            {
                cloudTexture = new Texture2D(256, 256, TextureFormat.RGBA32, false)
                    { name = "Loading clip blue smoke", wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color32[256 * 256];
                for (int y = 0; y < 256; y++)
                for (int x = 0; x < 256; x++)
                {
                    float dx = (x + .5f - 128f) / 128f, dy = (y + .5f - 128f) / 128f;
                    float radial = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    float n = Mathf.PerlinNoise((x + 1831f * 3.7f) * .032f, (y + 1831f * 1.9f) * .032f);
                    byte alpha = (byte)(Mathf.Pow(radial, 1.7f) * Mathf.Lerp(.45f, 1f, n) * 255f);
                    pixels[y * 256 + x] = new Color32(255, 255, 255, alpha);
                }
                cloudTexture.SetPixels32(pixels);
                cloudTexture.Apply(false, true);
            }
            if (additive && additiveCloudMaterial) return additiveCloudMaterial;
            if (!additive && alphaCloudMaterial) return alphaCloudMaterial;
            var material = new Material(shader) { mainTexture = cloudTexture };
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", additive ? (int)BlendMode.One : (int)BlendMode.OneMinusSrcAlpha);
            if (additive) additiveCloudMaterial = material;
            else alphaCloudMaterial = material;
            return material;
        }

        private static void PaintHarry(Transform actor, Vector3 wandTip, Vector3 left, SpellProfile profile)
        {
            var block = new MaterialPropertyBlock();
            block.SetVector("_ZoneAmbient", new Vector4(.95f, .9f, .88f, 1f));
            block.SetVector("_Specular", new Vector4(1.6f, 50f, 0f, 0f));
            block.SetVectorArray("_SourcePosition", new[]
            {
                new Vector4(wandTip.x, wandTip.y, wandTip.z, 3f),
                new Vector4(wandTip.x + left.x * 1.4f, wandTip.y + .12f, wandTip.z + left.z * 1.4f, 4.5f),
                Vector4.zero
            });
            block.SetVectorArray("_SourceColor", new[]
            {
                profile.WarmLight,
                profile.CoolLight,
                Vector4.zero
            });
            block.SetVectorArray("_SourceDirection", new[] { Vector4.zero, Vector4.zero, Vector4.zero });
            block.SetVector("_Hp2WandLight", Vector4.zero);
            block.SetVector("_Hp2WandSubject", Vector4.zero);
            foreach (var renderer in actor.GetComponentsInChildren<Renderer>(true))
                renderer.SetPropertyBlock(block);
        }

        private static void Render(Camera camera, RenderTexture target, Texture2D pixels, string path)
        {
            var previous = RenderTexture.active;
            camera.Render();
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
            pixels.Apply(false, false);
            File.WriteAllBytes(path, pixels.EncodeToPNG());
            RenderTexture.active = previous;
        }
    }
}
