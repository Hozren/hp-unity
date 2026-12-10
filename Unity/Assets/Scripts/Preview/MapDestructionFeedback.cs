using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Preview
{
    internal sealed class MapDestructionFeedback : MonoBehaviour, IMapCheckpoint
    {
        private const float Unit = .0254f;
        private const float Degrees = 360f / 65536f;
        private static readonly Vector3 Extent = Vector3.one * Unit;
        private static readonly Vector3[] PlacementOffsets = {
            Vector3.forward, Vector3.back, Vector3.right, Vector3.left, Vector3.up, Vector3.down
        };
        private static readonly bool Trace = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HP2_MECH_QA_FILE"));

        private sealed class Generator
        {
            internal string name;
            internal Vector3 start, gap;
            internal int count;
            internal bool once;
            internal float wait;
            internal double next;
            internal List<FragmentType> types = new List<FragmentType>();
        }

        private sealed class FragmentType
        {
            internal PackageExport mesh;
            internal string dust, sound;
            internal float scale, speed;
        }

        private sealed class Fragment
        {
            internal Transform model;
            internal FragmentType type;
            internal Vector3 velocity, angles, spin;
            internal float remaining = 1f;
            internal int bounces;
        }

        [Serializable] private sealed class Saved
        {
            public List<GeneratorState> rows = new List<GeneratorState>();
        }

        [Serializable] private sealed class GeneratorState
        {
            public string name;
            public bool consumed;
            public float remaining;
        }

        private readonly Dictionary<string, List<Vector3>> shakes = new Dictionary<string, List<Vector3>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<Generator>> generators = new Dictionary<string, List<Generator>>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Fragment> fragments = new List<Fragment>();
        private readonly RaycastHit[] hits = new RaycastHit[24];
        private readonly Collider[] overlaps = new Collider[24];
        private StandardFollowCamera follow;
        private MapParticleEffects particles;
        private MapSoundEffects sounds;
        private UnrealPackage models;

        internal static MapDestructionFeedback Install(UnrealPackage map, Transform root, string state,
            MapParticleEffects particles, MapSoundEffects sounds)
        {
            MapDestructionFeedback feedback = null;
            var properties = new MapLightSettings(map);
            UnrealPackage game = null;
            PackageExport shakeType = null, generatorType = null;
            string system = Path.Combine(Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName, "System");
            foreach (var actor in LevelActors.InLevel(map))
            {
                string name = map.ClassName(actor);
                if (name != "DebrisGenerator" && name != "TriggerShakeCamera") continue;
                var data = properties.Read(actor);
                if (!data.PresentIn(state) || string.IsNullOrEmpty(data.Tag)) continue;
                if (!feedback)
                {
                    game = UnrealPackage.Open(Path.Combine(system, "hgame.u"));
                    shakeType = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name == "TriggerShakeCamera");
                    generatorType = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name == "DebrisGenerator");
                    feedback = root.gameObject.AddComponent<MapDestructionFeedback>();
                    feedback.follow = root.GetComponentInChildren<StandardFollowCamera>(true);
                    feedback.particles = particles;
                    feedback.sounds = sounds;
                }
                float Number(PackageExport type, string key) => TaggedDefaults.TryFloat(map, actor, key, out float value) ||
                    TaggedDefaults.TryFloat(game, type, key, out value) ? value : 0f;
                if (name == "TriggerShakeCamera")
                {
                    Add(feedback.shakes, data.Tag, new Vector3(Number(shakeType, "fShakeTime"),
                        Number(shakeType, "fRollMagnitude"), Number(shakeType, "fVertMagnitude")));
                    continue;
                }
                string initialState = data.InitialState;
                if (initialState == null) TaggedDefaults.TryName(game, generatorType, "InitialState", out initialState);
                if (!string.Equals(initialState, "TriggerOpenTimed", StringComparison.OrdinalIgnoreCase)) continue;
                int count = TaggedDefaults.TryInt(map, actor, "NumDebris", out int authored) ||
                    TaggedDefaults.TryInt(game, generatorType, "NumDebris", out authored) ? authored : 0;
                if (count <= 0) continue;
                var generator = new Generator {
                    name = actor.Name,
                    count = count,
                    once = TaggedDefaults.TryBool(map, actor, "JustOnce", out bool once) && once,
                    wait = Mathf.Max(0f, Number(generatorType, "WaitingTime")),
                    start = data.Position + Vector3.up * (data.CollisionRadius - data.CollisionHeight),
                    // Native rotates (0, 0, Height * 2 / Count) by rotator(+Z).
                    gap = Vector3.back * (data.CollisionHeight * 2f / count)
                };
                feedback.models ??= UnrealPackage.Open(Path.Combine(system, "HPModels.u"));
                for (int i = 0; i < 8; i++)
                {
                    if (!TaggedDefaults.TryStruct(map, actor, "BaseDebris", "DebrisParams", i, out var bytes)) break;
                    var type = ReadType(map, feedback.models, bytes);
                    if (type == null) break;
                    generator.types.Add(type);
                }
                if (generator.types.Count > 0) Add(feedback.generators, data.Tag, generator);
            }
            return feedback;
        }

        private static void Add<T>(Dictionary<string, List<T>> groups, string tag, T value)
        {
            if (!groups.TryGetValue(tag, out var group)) groups.Add(tag, group = new List<T>());
            group.Add(value);
        }

        private static FragmentType ReadType(UnrealPackage map, UnrealPackage models, byte[] data)
        {
            // All placed generators in the two corridor maps use HPModels skeletal debris.
            using var reader = new BinaryReader(new MemoryStream(data, false));
            try
            {
                int mesh = UnrealPackage.Compact(reader);
                int dust = UnrealPackage.Compact(reader);
                int sound = UnrealPackage.Compact(reader);
                if (mesh >= 0 || mesh < -map.Imports.Length) return null;
                var import = map.Imports[-mesh - 1];
                if (import.ClassName != "SkeletalMesh" || map.ObjectName(import.OuterIndex) != "HPModels") return null;
                var export = Array.Find(models.Exports, e => e.Name == import.Name && models.ClassName(e) == "SkeletalMesh");
                if (export == null) return null;
                float scale = reader.ReadSingle();
                bool hasParticles = reader.ReadBoolean();
                // The deployed BaseDebris entries leave lifetime and emission overrides at zero.
                reader.ReadSingle(); reader.ReadSingle(); reader.ReadInt32();
                int speed = reader.ReadInt32();
                string key = null;
                if (sound < 0 && sound >= -map.Imports.Length)
                {
                    var cue = map.Imports[-sound - 1];
                    key = map.ObjectName(cue.OuterIndex) + "." + cue.Name;
                }
                return new FragmentType {
                    mesh = export, dust = hasParticles ? map.ObjectName(dust) : null, sound = key,
                    scale = scale == 0f ? 1f : scale, speed = (speed == 0 ? 250 : speed) * Unit
                };
            }
            catch (IOException) { return null; }
        }

        internal bool Receive(string tag)
        {
            bool handled = shakes.TryGetValue(tag, out var shakesOnTag);
            if (handled && follow)
                foreach (var shake in shakesOnTag)
                {
                    follow.StartEventShake(shake.x, shake.y, shake.z);
                    if (Trace) Debug.Log($"MAPSHAKE {tag} seconds={shake.x:F3} roll={shake.y:F1} vertical={shake.z:F1}");
                }
            if (!generators.TryGetValue(tag, out var debrisOnTag)) return handled;
            double now = Time.timeAsDouble;
            foreach (var generator in debrisOnTag)
            {
                if (generator.next > now) continue;
                generator.next = generator.once ? double.PositiveInfinity : now + generator.wait;
                var point = generator.start + generator.gap * .5f;
                int spawned = 0;
                for (int i = 0; i < generator.count; i++, point += generator.gap)
                    if (Spawn(generator, point, generator.types[Random.Range(0, generator.types.Count)])) spawned++;
                handled = true;
                if (Trace) Debug.Log($"MAPDEBRIS {tag} {generator.name} count={spawned} once={generator.once} requested={generator.count}");
            }
            return handled;
        }

        private bool Spawn(Generator generator, Vector3 position, FragmentType type)
        {
            var angles = RandomAngles();
            if (!FindPlacement(transform.TransformPoint(position), out var spawn)) return false;
            var chunk = CharacterModel.Create(models, type.mesh, transform);
            var root = chunk.transform;
            // Keep the imported mesh correction under the actor's authored placement, spin and scale.
            var actor = new GameObject(generator.name + " Debris").transform;
            actor.SetParent(transform, false);
            root.SetParent(actor, false);
            actor.SetPositionAndRotation(spawn, Quaternion.Euler(angles));
            actor.localScale = Vector3.one * (type.scale * Random.Range(.5f, 3f));
            var direction = Quaternion.Euler(RandomAngles()) * Vector3.forward;
            fragments.Add(new Fragment {
                model = actor, type = type, angles = angles, spin = RandomAngles() * .75f, bounces = Random.Range(1, 3),
                velocity = (direction + Vector3.up * 2f) * type.speed
            });
            return true;
        }

        // RotRand() is called without its optional roll argument.
        private static Vector3 RandomAngles()
        {
            int yaw = Random.Range(0, 65535), pitch = Random.Range(0, 65535);
            return new Vector3(-pitch, yaw, 0) * Degrees;
        }

        private bool CollidesWithMap(Collider collider) => collider && !(collider is CharacterController) &&
            !collider.GetComponent<PlayerOnlyBlocker>() && collider.transform.IsChildOf(transform);

        private bool Fits(Vector3 position)
        {
            Collider[] contacts = overlaps;
            int count = Physics.OverlapBoxNonAlloc(position, Extent, overlaps, Quaternion.identity,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length)
            {
                contacts = Physics.OverlapBox(position, Extent, Quaternion.identity, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore);
                count = contacts.Length;
            }
            for (int i = 0; i < count; i++)
                if (CollidesWithMap(contacts[i])) return false;
            return true;
        }

        private bool FindPlacement(Vector3 requested, out Vector3 position)
        {
            position = requested;
            if (Fits(position)) return true;
            // The native spawn uses ULevel.FindSpot with the one-UU collision extent.
            // Unity can check nearby clear placements without the native BSP hull adjustment.
            foreach (var axis in PlacementOffsets)
            {
                position = requested + axis * Unit * 1.01f;
                if (Fits(position)) return true;
            }
            return false;
        }

        private void Update()
        {
            float delta = Time.deltaTime;
            if (delta <= 0f) return;
            for (int i = fragments.Count - 1; i >= 0; i--)
            {
                var chunk = fragments[i];
                chunk.remaining -= delta;
                if (chunk.remaining >= 0f && Advance(chunk, delta)) continue;
                if (chunk.remaining < 0f) EmitDust(chunk);
                Destroy(chunk.model.gameObject);
                fragments.RemoveAt(i);
            }
        }

        private bool Advance(Fragment chunk, float delta)
        {
            var actor = chunk.model;
            var origin = actor.position;
            chunk.angles += chunk.spin * delta;
            actor.rotation = Quaternion.Euler(chunk.angles);
            Vector3 velocity = chunk.velocity + Vector3.down * (1000f * Unit * delta);
            Vector3 gravity = particles.MotionWorld.GravityAt(origin);
            Vector3 step = (velocity + gravity * (.5f * delta)) * delta;
            chunk.velocity = velocity + gravity * delta;
            float distance = step.magnitude;
            if (distance <= 0f) return true;
            Vector3 direction = step / distance;
            RaycastHit[] contacts = hits;
            int count = Physics.BoxCastNonAlloc(origin, Extent, direction, hits, Quaternion.identity, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                contacts = Physics.BoxCastAll(origin, Extent, direction, Quaternion.identity, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = contacts.Length;
            }
            RaycastHit nearest = default;
            float limit = distance;
            for (int i = 0; i < count; i++)
            {
                var hit = contacts[i];
                if (hit.distance > limit || !CollidesWithMap(hit.collider)) continue;
                nearest = hit;
                limit = hit.distance;
            }
            actor.position = origin + direction * limit;
            if (!nearest.collider) return true;
            actor.position += nearest.normal * .005f;
            chunk.velocity.y *= Random.Range(.2f, .5f);
            chunk.velocity = Vector3.Reflect(chunk.velocity, nearest.normal);
            if (chunk.type.sound != null)
                sounds.PlaySpatial(actor.position, chunk.type.sound, 100000f * Unit, .75f, pitch: Random.Range(.9f, 1.1f));
            EmitDust(chunk);
            return chunk.bounces-- > 0;
        }

        private void EmitDust(Fragment chunk)
        {
            if (string.IsNullOrEmpty(chunk.type.dust)) return;
            var effect = particles.CreateEmitter(chunk.type.dust, transform, transform.InverseTransformPoint(chunk.model.position), false);
            if (effect) effect.localScale *= chunk.type.scale;
        }

        public string CaptureCheckpoint()
        {
            var saved = new Saved();
            foreach (var group in generators.Values)
                foreach (var generator in group)
                    if (generator.next > Time.timeAsDouble)
                        saved.rows.Add(new GeneratorState { name = generator.name, consumed = double.IsPositiveInfinity(generator.next),
                            remaining = double.IsPositiveInfinity(generator.next) ? 0f : (float)(generator.next - Time.timeAsDouble) });
            return JsonUtility.ToJson(saved);
        }

        public void RestoreCheckpoint(string data)
        {
            var saved = JsonUtility.FromJson<Saved>(data);
            follow?.StartEventShake(0f, 0f, 0f);
            foreach (var fragment in fragments)
            {
                fragment.model.gameObject.SetActive(false);
                Destroy(fragment.model.gameObject);
            }
            fragments.Clear();
            foreach (var group in generators.Values)
                foreach (var generator in group)
                {
                    var state = saved?.rows?.Find(row => row.name == generator.name);
                    generator.next = state == null ? 0d : state.consumed ? double.PositiveInfinity : Time.timeAsDouble + state.remaining;
                }
        }
    }
}
