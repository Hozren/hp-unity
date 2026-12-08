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
    public sealed class SpellObjectLumos : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private const float Unit = .0254f;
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

        private readonly List<Gargoyle> gargoyles = new List<Gargoyle>();
        private readonly List<Sensor> sensors = new List<Sensor>();
        private Transform player;
        private PlayableHarryVisual visual;
        private MapSoundEffects sounds;
        private Func<string, bool> dispatch;
        private float duration, elapsed;
        private bool infinite;
        private Light lamp;
        private Texture2D glowTexture;
        private Material glowMaterial;
        private ParticleSystem glow;
        private float glowSize, spin;
        private Color32 glowColor;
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
            IsLit=saved.lit;infinite=saved.infinite;elapsed=saved.elapsed;
            for(int i=0;i<sensors.Count && i<saved.sensors.Count;i++)
            {
                int bits=saved.sensors[i];
                sensors[i].Waiting=(bits&1)!=0;sensors[i].Inside=(bits&2)!=0;sensors[i].Sent=(bits&4)!=0;
            }
            if(IsLit && glow) glow.Play();
            if (gargoyles.Count > 0) StartCoroutine(ResumeStatueAnimations());
        }

        public static void Install(UnrealPackage map, Transform root, SpellInteraction caster, Func<string,bool> dispatch, string stateAtLoad)
        {
            var lumos = root.gameObject.AddComponent<SpellObjectLumos>();
            lumos.dispatch = dispatch;
            lumos.visual = root.GetComponentInChildren<PlayableHarryVisual>(true);
            lumos.player = root.GetComponentInChildren<CharacterController>(true)?.transform;
            lumos.sounds = root.GetComponent<MapSoundEffects>();
            var settings = new MapLightSettings(map);
            foreach (var actor in LevelActors.InLevel(map))
            {
                string type = map.ClassName(actor);
                bool isStatue = type.Equals("gargoyle", StringComparison.OrdinalIgnoreCase);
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
            lumos.lamp = holder.AddComponent<Light>();
            lumos.lamp.type = LightType.Point;
            lumos.lamp.enabled = false;
            lumos.lamp.color = LightPalette.Color(32,72,255);
            // LumosLight.TurnDynamicLightOn assigns 400 to the engine byte LightBrightness.
            lumos.lamp.intensity = unchecked((byte)400) / 255f;
            lumos.glow = holder.AddComponent<ParticleSystem>();
            lumos.SetupGlow(system);
        }

        private void SetupGlow(string system)
        {
            var pack = UnrealPackage.Open(Path.Combine(system, "HPParticle.u"));
            var cls = Array.Find(pack.Exports, e => e.ClassIndex == 0 && e.Name == "LumosLightFX");
            TaggedDefaults.TryObject(pack, cls, "Textures", out int texture);
            TaggedDefaults.TryStruct(pack, cls, "SizeWidth", "FloatParams", 0, out var width);
            TaggedDefaults.TryStruct(pack, cls, "SpinRate", "FloatParams", 0, out var rate);
            TaggedDefaults.TryStruct(pack, cls, "ColorStart", "ColorParams", 0, out var color);
            var image = new SurfaceTextures(pack).Read(texture, false);
            glowTexture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false) { name = image.Name };
            glowTexture.LoadRawTextureData(image.Rgba);
            glowTexture.Apply(false, true);
            glowMaterial = new Material(Resources.Load<Shader>("Hp2Particle")) { mainTexture = glowTexture };
            glow.GetComponent<ParticleSystemRenderer>().sharedMaterial = glowMaterial;
            glow.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = glow.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 1;
            var emission = glow.emission;
            emission.enabled = false;
            var shape = glow.shape;
            shape.enabled = false;
            glowSize = BitConverter.ToSingle(width,0) * Unit;
            spin = BitConverter.ToSingle(rate,0) * 360f;
            glowColor = new Color32(color[0],color[1],color[2],255);
        }

        private void TurnOn(Gargoyle statue)
        {
            elapsed = 0;
            infinite |= statue.Data.InfiniteLumos;
            if (!IsLit)
            {
                IsLit = true;
                foreach (var s in sensors) s.Waiting = !s.Sent;
                glow.Play();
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
            sounds.PlayAt(statue.Source, "Critters_sfx.Fawkes_wing_flap", 1f, 1.75f);
            yield return new WaitForSeconds(.25f);
            sounds.PlayAt(statue.Source, "Critters_sfx.owl_wing_flap", 1f, 1.75f);
            yield return new WaitForSeconds(73f/30f - 1.5f);
            sounds.PlayAt(statue.Source, "General.dragon_statue_roar");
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
            if (!IsLit || !player) return;
            elapsed += Time.deltaTime;
            if (!infinite && elapsed > duration)
            {
                foreach (var sensor in sensors) Leave(sensor);
                IsLit = false;
                DisableLight();
                return;
            }
            var p = transform.InverseTransformPoint(player.position);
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
                    sounds.PlayAt(sensor.Source, "Magic_sfx.Lumos_hit01");
                }
            }
        }

        private void Leave(Sensor sensor)
        {
            if (sensor.Inside && sensor.Data.LumosLeave && !sensor.Sent) { sensor.Sent = true; Send(sensor.Data.Event); }
            sensor.Waiting = false;
            sensor.Inside = false;
        }

        private readonly ParticleSystem.Particle[] spark = new ParticleSystem.Particle[1];
        private void LateUpdate()
        {
            if (!IsLit) return;
            if (!visual || !visual.TryWandTip(out var tip)) { DisableLight(); return; }
            lamp.enabled = true;
            float scale = infinite ? .75f - .5f * Mathf.Abs(Mathf.Sin(elapsed * .25f)) : Mathf.Clamp01(1f - elapsed / duration);
            lamp.transform.position = tip;
            lamp.range = (5f + 10f * scale) * 25f * Unit;
            var color = lamp.color * lamp.intensity;
            Shader.SetGlobalVector("_Hp2WandLight", new Vector4(tip.x, tip.y, tip.z, lamp.range));
            Shader.SetGlobalVector("_Hp2WandColor", new Vector4(color.r,color.g,color.b,1f/(lamp.range*(1f-5f/256f))));
            spark[0] = new ParticleSystem.Particle { startSize = glowSize * scale, startColor = glowColor,
                startLifetime = 1f, remainingLifetime = 1f, rotation = spin * elapsed };
            glow.SetParticles(spark, 1);
        }

        private void DisableLight()
        {
            if (!lamp) return;
            lamp.enabled = false;
            glow.Clear();
            Shader.SetGlobalVector("_Hp2WandLight", Vector4.zero);
            Shader.SetGlobalVector("_Hp2WandColor", Vector4.zero);
        }

        private void OnDisable() { if (IsLit) DisableLight(); }
        private void OnDestroy()
        {
            if (glowMaterial) Destroy(glowMaterial);
            if (glowTexture) Destroy(glowTexture);
        }
    }
}
