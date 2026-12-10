using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    [DefaultExecutionOrder(120)]
    internal sealed class LumosSparkles : MonoBehaviour
    {
        private const float Unit = .0254f;
        private const float SoundRange = 1600f * Unit;
        private sealed class Volume
        {
            public string Name, AreaClass, EdgeClass, Sound;
            public Vector3 Position, AreaSize, EdgeExtent;
            public Quaternion Rotation;
            public float AreaRange, EdgeRange, BaseRate, Thickness, Gain;
            public bool Active;
            public AudioSource Loop;
            public OriginalParticleEmitter Area;
            public OriginalParticleEmitter[] Edges;
        }

        private readonly List<Volume> volumes = new List<Volume>();
        private readonly Dictionary<Texture, Material> glowMaterials = new Dictionary<Texture, Material>();
        private SpellObjectLumos light;
        private MapParticleEffects particles;
        private MapSoundEffects sounds;
        private Shader sparkleShader;

        internal static void Install(UnrealPackage map, UnrealPackage game, SpellObjectLumos light,
            MapLightSettings settings, string state)
        {
            var defaults = Array.Find(game.Exports, type => type.ClassIndex == 0 && type.Name == "LumosSparkles");
            var root = light.transform;
            var particles = root.GetComponent<MapParticleEffects>();
            if (defaults == null || !particles) return;
            LumosSparkles sparkles = null;
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (map.ClassName(actor) != "LumosSparkles") continue;
                var data = settings.Read(actor);
                if (!data.PresentIn(state)) continue;
                if (!sparkles)
                {
                    sparkles = root.gameObject.AddComponent<LumosSparkles>();
                    sparkles.light = light;
                    sparkles.particles = particles;
                    sparkles.sounds = root.GetComponent<MapSoundEffects>();
                    sparkles.sparkleShader = Resources.Load<Shader>("Hp2LumosFlare");
                }

                float ReadFloat(string name)
                {
                    if (TaggedDefaults.TryFloat(map, actor, name, out float value)) return value;
                    TaggedDefaults.TryFloat(game, defaults, name, out value);
                    return value;
                }

                string ReadObject(string name, bool isSound = false)
                {
                    if (TaggedDefaults.TryObject(map, actor, name, out int reference, includeClass: !isSound))
                        return isSound ? SoundKey(map, reference) : map.ObjectName(reference);
                    if (TaggedDefaults.TryObject(game, defaults, name, out reference, includeClass: !isSound))
                        return isSound ? SoundKey(game, reference) : game.ObjectName(reference);
                    return null;
                }

                float width = data.CollideType <= 1 || data.CollisionWidth == 0f
                    ? data.CollisionRadius : data.CollisionWidth;
                var halfSize = new Vector3(width, data.CollisionHeight, data.CollisionRadius);
                sparkles.volumes.Add(new Volume
                {
                    Name = actor.Name,
                    Position = data.Position,
                    Rotation = data.Rotation,
                    AreaClass = ReadObject("fxAreaSparklesClass"),
                    EdgeClass = ReadObject("fxEdgeSparklesClass"),
                    Sound = ReadObject("SparklesSound", true),
                    Gain = ReadFloat("SparklesSoundVolume"),
                    AreaRange = ReadFloat("fDistanceForAreaEffects") * Unit,
                    EdgeRange = ReadFloat("fDistanceForEdgeEffects") * Unit,
                    BaseRate = halfSize.magnitude / Unit * ReadFloat("fAreaSparklesPerSquareGameUnit"),
                    Thickness = ReadFloat("fEdgeSparklesThickness") * Unit,
                    AreaSize = data.Rotation * halfSize * 2f,
                    EdgeExtent = CollisionExtent(data, halfSize)
                });
            }
        }

        private static string SoundKey(UnrealPackage source, int reference)
        {
            if (reference >= 0) return null;
            var import = source.Imports[-reference - 1];
            string key = import.Name;
            int outer = import.OuterIndex;
            while (outer < 0)
            {
                var owner = source.Imports[-outer - 1];
                if (owner.OuterIndex == 0)
                    return owner.Name.Equals("HPSounds", StringComparison.OrdinalIgnoreCase) ? key : null;
                key = owner.Name + "." + key;
                outer = owner.OuterIndex;
            }
            return null;
        }

        private static Vector3 CollisionExtent(ActorProperties data, Vector3 halfSize)
        {
            var rotation = data.Rotation;
            if (data.CollideType == 0) return halfSize;
            var x = rotation * Vector3.right * halfSize.x;
            var y = rotation * Vector3.up * halfSize.y;
            var z = rotation * Vector3.forward * halfSize.z;
            // The original asks for the transformed collision box even for an oriented cylinder.
            return Abs(x) + Abs(y) + Abs(z);
        }

        private static Vector3 Abs(Vector3 value) =>
            new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));

        private void LateUpdate()
        {
            bool lit = light.IsLit;
            Vector3 camera = lit ? transform.InverseTransformPoint(light.ListenerPosition) : Vector3.zero;
            foreach (var volume in volumes)
            {
                if (!lit)
                {
                    if (volume.Active) Stop(volume);
                    continue;
                }
                float distance = Vector3.Distance(camera, volume.Position);
                if (!volume.Active)
                {
                    // StateWaitingToTurnOn only transitions here. Emission starts on the next tick.
                    volume.Active = distance < volume.AreaRange;
                    continue;
                }
                if (distance < volume.EdgeRange)
                {
                    if (volume.Edges == null) StartEdges(volume);
                }
                else StopEdges(volume);

                if (distance < volume.AreaRange)
                {
                    if (!volume.Area) volume.Area = Create(volume.AreaClass, volume.Position, volume.AreaSize, volume.Rotation);
                    if (volume.Area) volume.Area.SetEmissionRateBase(Mathf.Max(.025f, volume.BaseRate - distance / Unit * .015f));
                }
                else StopArea(volume);
            }
        }

        private OriginalParticleEmitter Create(string effect, Vector3 position, Vector3 size, Quaternion rotation)
        {
            if (string.IsNullOrEmpty(effect)) return null;
            var node = particles.CreateEmitter(effect, transform, position, true);
            if (!node) return null;
            // Spawn inherits the calling volume's rotation when SpawnRotation is omitted.
            node.localRotation = rotation;
            var emitter = node.GetComponent<OriginalParticleEmitter>();
            emitter.SetSourceSize(size.x, size.y, size.z);
            var renderer = node.GetComponent<ParticleSystemRenderer>();
            if (sparkleShader && renderer && renderer.sharedMaterial && renderer.sharedMaterial.mainTexture)
            {
                var texture = renderer.sharedMaterial.mainTexture;
                if (!glowMaterials.TryGetValue(texture, out var material))
                {
                    material = new Material(sparkleShader) { mainTexture = texture };
                    glowMaterials.Add(texture, material);
                }
                renderer.sharedMaterial = material;
            }
            return emitter;
        }

        private void StartEdges(Volume volume)
        {
            var bounds = volume.EdgeExtent;
            float t = volume.Thickness;
            volume.Edges = new OriginalParticleEmitter[12];
            int index = 0;
            for (int first = 1; first >= -1; first -= 2)
                for (int second = 1; second >= -1; second -= 2)
                {
                    volume.Edges[index++] = Create(volume.EdgeClass,
                        volume.Position + new Vector3(0f, first * bounds.y, second * bounds.z),
                        new Vector3(2f * bounds.x, t, t), volume.Rotation);
                    volume.Edges[index++] = Create(volume.EdgeClass,
                        volume.Position + new Vector3(first * bounds.x, second * bounds.y, 0f),
                        new Vector3(t, t, 2f * bounds.z), volume.Rotation);
                    volume.Edges[index++] = Create(volume.EdgeClass,
                        volume.Position + new Vector3(first * bounds.x, 0f, second * bounds.z),
                        new Vector3(t, 2f * bounds.y, t), volume.Rotation);
                }

            if (!sounds || string.IsNullOrEmpty(volume.Sound)) return;
            if (!volume.Loop)
            {
                var holder = new GameObject(volume.Name + " loop");
                holder.transform.SetParent(transform, false);
                holder.transform.localPosition = volume.Position;
                volume.Loop = holder.AddComponent<AudioSource>();
                volume.Loop.playOnAwake = false;
                volume.Loop.spatialBlend = 1f;
                volume.Loop.maxDistance = SoundRange;
                volume.Loop.volume = volume.Gain;
            }
            sounds.PlayLoop(volume.Loop, volume.Sound);
        }

        private static void StopArea(Volume volume)
        {
            if (volume.Area) volume.Area.Shutdown();
            volume.Area = null;
        }

        private static void StopEdges(Volume volume)
        {
            if (volume.Edges == null) return;
            foreach (var edge in volume.Edges)
                if (edge) edge.Shutdown();
            volume.Edges = null;
            if (volume.Loop) volume.Loop.Stop();
        }

        private static void Stop(Volume volume)
        {
            volume.Active = false;
            StopArea(volume);
            StopEdges(volume);
        }

        private void OnDisable()
        {
            foreach (var volume in volumes) Stop(volume);
        }

        private void OnDestroy()
        {
            foreach (var material in glowMaterials.Values) Destroy(material);
        }
    }
}
