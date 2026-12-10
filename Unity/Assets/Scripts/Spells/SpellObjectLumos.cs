using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Geometry;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Spells
{
    // The light follows the socket after gameplay and scripted bone animation update it.
    [DefaultExecutionOrder(110)]
    public sealed class SpellObjectLumos : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private const float Unit = .0254f;
        private const float SoundRange = 1600f * Unit;
        private static readonly float SoundGate = SoundRange / Mathf.Sqrt(1.3f);
        private static readonly int WandLight = Shader.PropertyToID("_Hp2WandLight");
        private static readonly int WandColor = Shader.PropertyToID("_Hp2WandColor");
        private static readonly int WandBspBrightness = Shader.PropertyToID("_Hp2WandBspBrightness");
        internal const byte MeshLightBrightness = 144;
        internal const float LightRadiusInner = 5f;
        private static readonly Color LightColor = LightPalette.Color(32, 72, 255) * (MeshLightBrightness / 255f);
        private sealed class Gargoyle
        {
            public ActorProperties Data;
            public CharacterModel Model;
            public AudioSource Source;
            public Coroutine Sounds;
            public int ArmedPlayback = -1;
        }

        private sealed class Sensor
        {
            public ActorProperties Data;
            public AudioSource Source;
            public bool Waiting, Inside, Sent;
        }

        private sealed class Shutoff
        {
            public ActorProperties Data;
            public bool Touching;
        }

        private readonly List<Gargoyle> gargoyles = new List<Gargoyle>();
        private readonly List<Sensor> sensors = new List<Sensor>();
        private readonly List<Shutoff> shutoffs = new List<Shutoff>();
        private Transform player;
        private CharacterController capsule;
        private AudioListener listener;
        private PlayableHarryVisual visual;
        private MapSoundEffects sounds;
        private Func<string, bool> dispatch;
        private float duration, elapsed;
        private float bspBrightness = 1f;
        private bool infinite, initialLightFrame, lightSubmitted;
        private Texture2D glowTexture;
        private Material glowMaterial;
        private ParticleSystem glow;
        private float glowSize;
        public bool IsLit { get; private set; }
        [Serializable] private sealed class Saved
        {
            public bool lit, infinite;
            public float elapsed;
            public List<int> sensors = new List<int>();
        }
        public string CaptureCheckpoint()
        {
            var saved=new Saved{lit=IsLit,infinite=infinite,elapsed=elapsed};
            foreach(var sensor in sensors) saved.sensors.Add((sensor.Waiting?1:0)|(sensor.Inside?2:0)|(sensor.Sent?4:0));
            return JsonUtility.ToJson(saved);
        }
        public void RestoreCheckpoint(string data)
        {
            var saved=JsonUtility.FromJson<Saved>(data);
            IsLit=saved.lit && glow;infinite=saved.infinite;elapsed=saved.elapsed;
            initialLightFrame = false;
            for(int i=0;i<sensors.Count && i<saved.sensors.Count;i++)
            {
                int bits=saved.sensors[i];
                sensors[i].Waiting=(bits&1)!=0;sensors[i].Inside=(bits&2)!=0;sensors[i].Sent=(bits&4)!=0;
            }
            if (IsLit) glow.Play();
            else DisableLight();
            if (gargoyles.Count > 0) StartCoroutine(ResumeStatueAnimations());
        }

        public static void Install(UnrealPackage map, Transform root, SpellInteraction caster, Func<string,bool> dispatch, string stateAtLoad)
        {
            var lumos = root.gameObject.AddComponent<SpellObjectLumos>();
            lumos.dispatch = dispatch;
            lumos.visual = root.GetComponentInChildren<PlayableHarryVisual>(true);
            lumos.capsule = root.GetComponentInChildren<CharacterController>(true);
            lumos.player = lumos.capsule ? lumos.capsule.transform : null;
            root.GetComponentInChildren<LumosBspPanels>(true)?.Bind(lumos, lumos.player);
            lumos.sounds = root.GetComponent<MapSoundEffects>();
            var settings = new MapLightSettings(map);
            var level = Array.Find(map.Exports, item => map.ClassName(item) == "LevelInfo");
            if (level != null) lumos.bspBrightness = settings.Read(level).LevelBrightness;
            foreach (var actor in LevelActors.InLevel(map))
            {
                string type = map.ClassName(actor);
                bool isStatue = type.Equals("gargoyle", StringComparison.OrdinalIgnoreCase);
                if (type == "MessageTrigger" && TaggedDefaults.TryName(map, actor, "nOnEvent", out string message) &&
                    message.Equals("LumosOff", StringComparison.OrdinalIgnoreCase))
                {
                    var shutoff = settings.Read(actor);
                    if (!shutoff.PresentIn(stateAtLoad) || !shutoff.InitiallyActive || !shutoff.CollideActors) continue;
                    // The native CT_Box primitive uses depth when the serialized width is zero.
                    if (shutoff.CollideType == 2 && shutoff.CollisionWidth == 0f)
                        shutoff.CollisionWidth = shutoff.CollisionRadius;
                    lumos.shutoffs.Add(new Shutoff { Data = shutoff });
                    continue;
                }
                if (!isStatue && type != "LumosTrigger") continue;
                var data = settings.Read(actor);
                if (!data.PresentIn(stateAtLoad)) continue;
                var node = root.Find(actor.Name);
                if (!node)
                {
                    node = new GameObject(actor.Name).transform;
                    node.SetParent(root, false);
                    node.localPosition = data.Position;
                }
                var source = node.gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 1f;
                source.maxDistance = SoundRange;
                if (isStatue)
                {
                    var statue = new Gargoyle { Data = data, Model = node.GetComponentInChildren<CharacterModel>(true), Source = source };
                    statue.Model?.PlaySequence("Red", true);
                    lumos.gargoyles.Add(statue);
                    caster.Register(actor, data, now => { lumos.TurnOn(statue); return true; });
                }
                else lumos.sensors.Add(new Sensor { Data = data, Source = source });
            }
            if (lumos.gargoyles.Count == 0) return;
            string system = Path.Combine(Path.GetDirectoryName(map.Path), "../System");
            var game = UnrealPackage.Open(Path.Combine(system, "hgame.u"));
            var cls = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name == "LumosLight");
            if (!TaggedDefaults.TryFloat(game, cls, "fLumosTimeToTurnOff", out lumos.duration) || lumos.duration <= 0)
                throw new InvalidDataException("Missing LumosLight.fLumosTimeToTurnOff");
            var holder = new GameObject("LumosLight");
            holder.transform.SetParent(root, false);
            lumos.glow = holder.AddComponent<ParticleSystem>();
            lumos.SetupGlow(system);
            LumosSparkles.Install(map, game, lumos, settings, stateAtLoad);
        }

        private void SetupGlow(string system)
        {
            var pack = UnrealPackage.Open(Path.Combine(system, "HPParticle.u"));
            var cls = Array.Find(pack.Exports, e => e.ClassIndex == 0 && e.Name == "LumosLightFX");
            TaggedDefaults.TryObject(pack, cls, "Textures", out int texture);
            TaggedDefaults.TryStruct(pack, cls, "SizeWidth", "FloatParams", 0, out var width);
            TaggedDefaults.TryStruct(pack, cls, "SpinRate", "FloatParams", 0, out var rate);
            TaggedDefaults.TryStruct(pack, cls, "Lifetime", "FloatParams", 0, out var lifetime);
            TaggedDefaults.TryStruct(pack, cls, "ColorStart", "ColorParams", 0, out var start);
            TaggedDefaults.TryStruct(pack, cls, "ColorEnd", "ColorParams", 0, out var end);
            var image = new SurfaceTextures(pack).Read(texture, false);
            glowTexture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false) { name = image.Name };
            glowTexture.LoadRawTextureData(image.Rgba);
            glowTexture.Apply(false, true);
            glowMaterial = new Material(Resources.Load<Shader>("Hp2LumosFlare")) { mainTexture = glowTexture };
            glow.GetComponent<ParticleSystemRenderer>().sharedMaterial = glowMaterial;
            glow.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = glow.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            // LumosLightFX inherits 15 births per second from Engine.ParticleFX.
            const int birthsPerSecond = 15;
            main.startLifetime = lifetime == null ? 1f : BitConverter.ToSingle(lifetime, 0);
            main.maxParticles = Mathf.CeilToInt(main.startLifetime.constant * birthsPerSecond) + 2;
            main.startSpeed = 0f;
            glowSize = BitConverter.ToSingle(width, 0) * Unit;
            main.startSize = glowSize;
            var emission = glow.emission;
            emission.enabled = true;
            emission.rateOverTime = birthsPerSecond;
            var shape = glow.shape;
            shape.enabled = false;
            var rotation = glow.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = BitConverter.ToSingle(rate, 0);
            var colors = glow.colorOverLifetime;
            colors.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color32(start[0], start[1], start[2], 255), 0f),
                    new GradientColorKey(new Color32(end[0], end[1], end[2], 255), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            colors.color = gradient;
        }

        private void TurnOn(Gargoyle statue)
        {
            elapsed = 0;
            infinite |= statue.Data.InfiniteLumos;
            if (!IsLit)
            {
                IsLit = true;
                initialLightFrame = true;
                foreach (var s in sensors) s.Waiting = !s.Sent;
            }
            Animate(statue);
            if (statue.Data.SpellCausesTrigger) Send(statue.Data.Event);
        }

        private void Animate(Gargoyle statue)
        {
            if (statue.Model && statue.Model.PlaySequence("change2green", tween: .5f,
                onFinished: () => PlayGreen(statue), holdAtEnd: true))
                statue.ArmedPlayback = statue.Model.PlaybackVersion;
            if (statue.Sounds != null) StopCoroutine(statue.Sounds);
            statue.Sounds = StartCoroutine(PlayStatueSounds(statue));
        }

        private IEnumerator ResumeStatueAnimations()
        {
            // MapBookSnapshot restores this controller before the individual models.
            yield return null;
            foreach (var statue in gargoyles)
            {
                var model = statue.Model;
                if (!model || statue.ArmedPlayback == model.PlaybackVersion) continue;
                if (model.OnSequenceFinished("change2green", () => PlayGreen(statue), completeIfHeld: true) ||
                    model.OnSequenceFinished("Green", () => PlayRed(statue), completeIfHeld: true))
                    statue.ArmedPlayback = model.PlaybackVersion;
            }
        }

        private static void PlayGreen(Gargoyle statue)
        {
            if (!statue.Model.PlaySequence("Green", tween: .5f, onFinished: () => PlayRed(statue), holdAtEnd: true))
                PlayRed(statue);
            statue.ArmedPlayback = statue.Model.PlaybackVersion;
        }

        private static void PlayRed(Gargoyle statue) => statue.Model.PlaySequence("Red", true, 1f, 2f);

        private IEnumerator PlayStatueSounds(Gargoyle statue)
        {
            yield return new WaitForSeconds(1f);
            PlaySpatial(statue.Source, "Critters_sfx.Fawkes_wing_flap", 2f, 1.75f);
            yield return new WaitForSeconds(.25f);
            PlaySpatial(statue.Source, "Critters_sfx.owl_wing_flap", 2f, 1.75f);
            yield return new WaitForSeconds(73f/30f - 1.5f);
            PlaySpatial(statue.Source, "General.dragon_statue_roar", 2f);
        }

        internal Vector3 ListenerPosition
        {
            get
            {
                if (!listener || !listener.isActiveAndEnabled)
                    listener = Array.Find(GetComponentsInChildren<AudioListener>(true), item => item.isActiveAndEnabled);
                return listener ? listener.transform.position : player.position;
            }
        }

        private void PlaySpatial(AudioSource source, string sound, float gain, float pitch = 1f)
        {
            if ((source.transform.position - ListenerPosition).sqrMagnitude >= SoundGate * SoundGate) return;
            sounds?.PlayAt(source, sound, gain, pitch);
        }

        public bool ReceiveTrigger(string tag)
        {
            bool handled = false;
            foreach (var statue in gargoyles)
            {
                if (!string.Equals(tag, statue.Data.Tag, StringComparison.OrdinalIgnoreCase)) continue;
                Animate(statue);
                Send(statue.Data.Event);
                handled = true;
            }
            return handled;
        }

        private void Send(string tag)
        {
            if (!string.IsNullOrEmpty(tag) && !tag.Equals("None",StringComparison.OrdinalIgnoreCase)) dispatch(tag);
        }

        private void Update()
        {
            if (!player) return;
            var p = transform.InverseTransformPoint(player.position);
            foreach (var shutoff in shutoffs)
            {
                bool touching = TriggerVolume.Overlaps(shutoff.Data, p, capsule.radius, capsule.height * .5f);
                bool entered = touching && !shutoff.Touching;
                shutoff.Touching = touching;
                if (entered && IsLit) TurnOff();
            }
            if (!IsLit) return;
            elapsed += Time.deltaTime;
            if (!infinite && elapsed > duration)
            {
                TurnOff();
                return;
            }
            foreach (var sensor in sensors)
            {
                var data = sensor.Data;
                Vector3 delta = data.Position - p;
                bool within = delta.sqrMagnitude < data.LumosDistance * data.LumosDistance;
                if (sensor.Inside && !within) Leave(sensor);
                else if (sensor.Waiting && within && (!data.LumosUseZ || Mathf.Abs(delta.y) < data.LumosZDistance))
                {
                    sensor.Waiting = false;
                    sensor.Inside = true;
                    if (data.LumosEnter && !sensor.Sent) { sensor.Sent = true; Send(data.Event); }
                    PlaySpatial(sensor.Source, "Magic_sfx.Lumos_hit01", 125f / 128f);
                }
            }
        }

        private void Leave(Sensor sensor)
        {
            if (sensor.Inside && sensor.Data.LumosLeave && !sensor.Sent) { sensor.Sent = true; Send(sensor.Data.Event); }
            sensor.Waiting = false;
            sensor.Inside = false;
        }

        private void LateUpdate()
        {
            if (!IsLit) return;
            if (!visual || !visual.TryLumosWandTip(out var tip)) { DisableLight(); return; }
            float scale = initialLightFrame ? 1f : infinite
                ? .75f - .5f * Mathf.Abs(Mathf.Sin(elapsed * .25f))
                : Mathf.Clamp01(1f - elapsed / duration);
            initialLightFrame = false;
            float radius = (6f + 10f * scale) * 25f * Unit;
            glow.transform.position = tip;
            var main = glow.main;
            main.startSize = glowSize * scale;
            if (!glow.isPlaying) glow.Play();
            lightSubmitted = true;
            Shader.SetGlobalVector(WandLight, new Vector4(tip.x, tip.y, tip.z, radius));
            Shader.SetGlobalVector(WandColor, new Vector4(LightColor.r, LightColor.g, LightColor.b, 1f / (radius * (1f - LightRadiusInner / 256f))));
            Shader.SetGlobalFloat(WandBspBrightness, bspBrightness);
        }

        private void TurnOff()
        {
            IsLit = false;
            infinite = false;
            foreach (var sensor in sensors) Leave(sensor);
            DisableLight();
        }

        private void DisableLight()
        {
            if (glow) glow.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (!lightSubmitted) return;
            lightSubmitted = false;
            Shader.SetGlobalVector(WandLight, Vector4.zero);
            Shader.SetGlobalVector(WandColor, Vector4.zero);
        }

        private void OnDisable() { if (IsLit) DisableLight(); }
        private void OnDestroy()
        {
            if (glowMaterial) Destroy(glowMaterial);
            if (glowTexture) Destroy(glowTexture);
        }
    }
}
