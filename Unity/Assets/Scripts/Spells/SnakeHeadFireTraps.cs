using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Spells
{
    internal sealed class SnakeHeadFireTraps : MonoBehaviour, IMapCheckpoint
    {
        private const float Unit = .0254f;
        private const float Radius = 30f * Unit;
        private const float HalfHeight = 30f * Unit;
        private const float Speed = 500f * Unit;
        private const float Lifetime = 8f;
        private const int Damage = 10;
        // The two 50-particle impacts emit at 500/s. Their longest particles live 1.5 s and 3 s.
        private const float HitEffectDuration = .1f + 1.5f;
        private const float WallEffectDuration = .1f + 3f;
        private const float TrailTailDuration = .9f + .5f;

        private sealed class Head
        {
            internal string Name, Tag, Marker;
            internal Vector3 Location, Origin;
            internal Quaternion Rotation;
            internal float Radius, HalfHeight, InitialDelay, FirstDelay, Scalar;
            internal float[] Delays;
            internal bool Collides, PlaysFlame;
        }

        [Serializable] private sealed class Timer
        {
            public string name;
            public bool shooting, starting;
            public int stage;
            public float remaining, firstDelay;
        }

        [Serializable] private sealed class Shot
        {
            public string source;
            public Vector3 position;
            public Quaternion rotation;
            public float remaining;
            public OriginalParticleEmitter.PlacedState trail;
        }

        [Serializable] private sealed class Saved
        {
            public List<Timer> timers = new List<Timer>();
            public List<Shot> shots = new List<Shot>();
        }

        private Saved state = new Saved();
        private readonly List<Head> heads = new List<Head>();
        private readonly HashSet<string> pawnNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<Shot, OriginalParticleEmitter> trails = new Dictionary<Shot, OriginalParticleEmitter>();
        private readonly RaycastHit[] worldContacts = new RaycastHit[32];
        private CharacterController player;
        private Transform effectsRoot;
        private MapParticleEffects particles;
        private MapSoundEffects sounds;
        internal readonly HashSet<PackageExport> ConsumedMarkers = new HashSet<PackageExport>();

        internal static SnakeHeadFireTraps Install(UnrealPackage map, Transform root, CharacterController player, string gameState)
        {
            var actors = new List<PackageExport>(LevelActors.InLevel(map));
            if (!actors.Exists(actor => map.ClassName(actor) == "SnakeHead")) return null;
            var settings = new MapLightSettings(map);
            var headClass = GetHeadClass(map, out var game);
            var headRows = new List<(PackageExport actor, ActorProperties data)>();
            var markers = new List<(PackageExport actor, Vector3 position)>();
            foreach (var actor in actors)
            {
                string kind = map.ClassName(actor);
                if (kind == "SnakeHead")
                {
                    var data = settings.Read(actor);
                    if (data.PresentIn(gameState)) headRows.Add((actor, data));
                }
                else if (kind == "TorchFire03")
                {
                    var data = settings.Read(actor);
                    if (data.PresentIn(gameState)) markers.Add((actor, data.Position));
                }
            }
            if (headRows.Count == 0) return null;

            var traps = root.gameObject.AddComponent<SnakeHeadFireTraps>();
            traps.player = player;
            traps.effectsRoot = new GameObject("SnakeHeadFire Effects").transform;
            traps.effectsRoot.SetParent(root, false);
            foreach (var actor in actors)
                if (settings.IsSubclassOf(map, actor.ClassIndex, "Pawn")) traps.pawnNames.Add(actor.Name);

            // Each PostBeginPlay destroys its chosen marker. Match in the level's actor order.
            foreach (var (actor, data) in headRows)
            {
                float nearest = float.PositiveInfinity;
                int selected = -1;
                for (int i = 0; i < markers.Count; i++)
                {
                    float distance = (data.Position - markers[i].position).sqrMagnitude;
                    if (distance < nearest) { nearest = distance; selected = i; }
                }
                if (selected < 0)
                {
                    Debug.LogWarning($"SnakeHeadFire {actor.Name} has no TorchFire03 marker");
                    continue;
                }
                var (marker, origin) = markers[selected];
                markers.RemoveAt(selected);
                traps.ConsumedMarkers.Add(marker);
                var head = new Head
                {
                    Name = actor.Name, Tag = data.Tag, Location = data.Position, Marker = marker.Name,
                    Origin = origin, Rotation = data.Rotation, Collides = data.CollideActors,
                    Radius = data.CollisionRadius, HalfHeight = data.CollisionHeight,
                    InitialDelay = ReadNumber(map, actor, game, headClass, "InitialDelayTime"),
                    Scalar = ReadNumber(map, actor, game, headClass, "SpeedScalar"),
                    PlaysFlame = TaggedDefaults.TryBool(map, actor, "bPlayFlameSound", out var plays) ? plays :
                        TaggedDefaults.TryBool(game, headClass, "bPlayFlameSound", out plays) && plays,
                    Delays = new float[20]
                };
                for (int i = 0; i < head.Delays.Length; i++)
                    head.Delays[i] = ReadNumber(map, actor, game, headClass, "TimeToNextShot", i);
                head.FirstDelay = head.Delays[0] == 0f ? Random.Range(1.2f, 1.5f) : head.Delays[0];
                traps.heads.Add(head);
                Debug.Log($"SnakeHeadFire origin {head.Name} consumed {head.Marker} at {origin:F3}");
            }
            traps.state = traps.InitialState();
            return traps;
        }

        private static PackageExport GetHeadClass(UnrealPackage map, out UnrealPackage game)
        {
            string root = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
            game = UnrealPackage.Open(Path.Combine(root, "System", "hgame.u"));
            return Array.Find(game.Exports, item => item.ClassIndex == 0 && item.Name == "SnakeHead");
        }

        private static float ReadNumber(UnrealPackage map, PackageExport actor, UnrealPackage game,
            PackageExport headClass, string name, int index = 0)
        {
            if (TaggedDefaults.TryFloat(map, actor, name, out var value, index)) return value;
            return TaggedDefaults.TryFloat(game, headClass, name, out value, index) ? value : 0f;
        }

        internal void Bind(MapParticleEffects effects, MapSoundEffects audio)
        {
            particles = effects;
            sounds = audio;
        }

        internal bool Receive(string tag)
        {
            int count = 0;
            for (int i = 0; i < heads.Count; i++)
            {
                var head = heads[i];
                if (head.Scalar <= 0f || !string.Equals(tag, head.Tag, StringComparison.OrdinalIgnoreCase)) continue;
                var timer = state.timers[i];
                timer.shooting = !timer.shooting;
                timer.stage = 0;
                timer.starting = timer.shooting;
                timer.remaining = timer.shooting ? head.InitialDelay / head.Scalar : 0f;
                count++;
            }
            if (count != 0) Debug.Log($"SnakeHeadFire event {tag} toggled {count} heads");
            return count != 0;
        }

        private Saved InitialState()
        {
            var saved = new Saved();
            foreach (var head in heads)
                saved.timers.Add(new Timer { name = head.Name, firstDelay = head.FirstDelay });
            return saved;
        }

        // Map bookkeeping is restored first. Older saves only recorded their one-shot trigger events.
        internal void RestoreTriggerHistory(IEnumerable<string> completedEvents)
        {
            ClearTrails();
            state = InitialState();
            foreach (string tag in completedEvents) Receive(tag);
        }

        private void Update()
        {
            float delta = Time.deltaTime;
            if (delta <= 0f) return;
            var current = state;
            for (int i = 0; i < current.shots.Count;)
            {
                var shot = current.shots[i];
                shot.remaining -= delta;
                if (shot.remaining >= 0f)
                {
                    EnsureTrail(shot);
                    bool flying = AdvanceShot(shot, delta);
                    if (trails.TryGetValue(shot, out var trail) && trail) trail.transform.position = shot.position;
                    if (flying) { i++; continue; }
                    if (state != current || !isActiveAndEnabled) return;
                }
                EndTrail(shot);
                current.shots.RemoveAt(i);
            }

            for (int i = 0; i < heads.Count; i++)
            {
                var timer = current.timers[i];
                if (!timer.shooting) continue;
                timer.remaining -= delta;
                if (timer.remaining > 0f) continue;
                var head = heads[i];
                if (timer.starting) timer.starting = false;
                else
                {
                    SpawnShot(head);
                    timer.stage++;
                    if (timer.stage == head.Delays.Length || head.Delays[timer.stage] == 0f)
                        timer.stage = 0;
                }
                timer.remaining = (timer.stage == 0 ? timer.firstDelay : head.Delays[timer.stage]) / head.Scalar;
            }
        }

        private void SpawnShot(Head head)
        {
            var shot = new Shot
            {
                source = head.Name, position = head.Origin, rotation = head.Rotation, remaining = Lifetime
            };
            state.shots.Add(shot);
            EnsureTrail(shot);
            if (head.PlaysFlame)
                sounds?.PlaySpatial(shot.position, $"Adv11_COS.flame_shoot{Random.Range(1, 4)}", 1600f * Unit, .666f);
            Debug.Log($"SnakeHeadFire shot {head.Name} at {shot.position:F3}, direction={head.Rotation * Vector3.forward:F3}");
        }

        private Transform SpawnEffect(string cue, Vector3 position)
        {
            if (!particles) return null;
            return particles.CreateEmitter(cue, effectsRoot, effectsRoot.InverseTransformPoint(position),
                placedEmitter: true);
        }

        private void SpawnImpact(Vector3 position, bool usesHitEffect)
        {
            var effect = SpawnEffect(usesHitEffect ? "Flip_hit" : "DustCloud02_small", position);
            if (effect) Destroy(effect.gameObject, (usesHitEffect ? HitEffectDuration : WallEffectDuration) + Time.deltaTime);
            if (usesHitEffect) sounds?.PlayAt(position, "Magic_sfx.spell_hit", 2000f * Unit);
        }

        private void EnsureTrail(Shot shot)
        {
            if (trails.ContainsKey(shot)) return;
            var view = SpawnEffect("TorchFire04", shot.position);
            if (!view) return;
            view.rotation = shot.rotation;
            var trail = view.GetComponent<OriginalParticleEmitter>();
            trails.Add(shot, trail);
            if (shot.trail != null) trail.RestorePlaced(shot.trail);
        }

        private bool AdvanceShot(Shot shot, float delta)
        {
            var ray = new Ray(shot.position, shot.rotation * Vector3.forward);
            float distance = Speed * delta;
            bool wallHit = FindWorldContact(ray, ref distance, out var wall);
            Head touched = null;
            foreach (var head in heads)
            {
                // The authored markers start within the shooter's cylinder and face away from it.
                if (!head.Collides || head.Name == shot.source ||
                    !ActorCollision.IntersectsCylinder(ray, transform.TransformPoint(head.Location),
                        head.Radius + Radius, head.HalfHeight + HalfHeight, distance, out float contact)) continue;
                touched = head;
                distance = contact;
            }
            float hit = 0f;
            bool playerHit = player && player.enabled && ActorCollision.IntersectsCylinder(ray,
                player.transform.TransformPoint(player.center), player.radius + Radius, player.height * .5f + HalfHeight,
                distance, out hit);
            if (playerHit) distance = hit;
            shot.position = ray.GetPoint(distance);
            if (playerHit)
            {
                var snapshot = state;
                GetComponent<MapSavePoints>()?.Hurt(Damage);
                if (state == snapshot && isActiveAndEnabled)
                {
                    SpawnImpact(shot.position, true);
                    Debug.Log($"SnakeHeadFire {shot.source} hit Harry, raw={Damage} at {shot.position:F3}");
                }
                return false;
            }
            if (touched != null)
            {
                Debug.Log($"SnakeHeadFire {shot.source} stopped by {touched.Name}");
                return false;
            }
            if (!wallHit) return true;
            bool gridMover = wall.collider.GetComponentInParent<GridSpellMovers>();
            SpawnImpact(shot.position, gridMover);
            Debug.Log($"SnakeHeadFire {shot.source} hit {wall.collider.name}, effect={(gridMover ? "Flip_hit" : "DustCloud02_small")}");
            return false;
        }

        private bool FindWorldContact(Ray ray, ref float distance, out RaycastHit nearest)
        {
            nearest = default;
            Vector3 half = new Vector3(Radius, HalfHeight, Radius);
            int count = Physics.BoxCastNonAlloc(ray.origin, half, ray.direction, worldContacts, Quaternion.identity,
                distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var hits = worldContacts;
            if (count == worldContacts.Length)
            {
                hits = Physics.BoxCastAll(ray.origin, half, ray.direction, Quaternion.identity, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (!hit.collider || hit.distance > distance || hit.collider is CharacterController ||
                    hit.collider.GetComponent<PlayerOnlyBlocker>() || !hit.transform.IsChildOf(transform) ||
                    IsPlacedPawn(hit.transform)) continue;
                distance = hit.distance;
                nearest = hit;
            }
            return nearest.collider;
        }

        private bool IsPlacedPawn(Transform node)
        {
            for (; node && node != transform; node = node.parent)
                if (pawnNames.Contains(node.name)) return true;
            return false;
        }

        private void EndTrail(Shot shot)
        {
            if (!trails.TryGetValue(shot, out var trail)) return;
            if (trail)
            {
                trail.Shutdown();
                Destroy(trail.gameObject, TrailTailDuration + Time.deltaTime);
            }
            trails.Remove(shot);
        }

        private void ClearTrails()
        {
            foreach (Transform effect in effectsRoot)
            {
                effect.gameObject.SetActive(false);
                Destroy(effect.gameObject);
            }
            trails.Clear();
        }

        public string CaptureCheckpoint()
        {
            foreach (var shot in state.shots)
                if (trails.TryGetValue(shot, out var trail) && trail) shot.trail = trail.CapturePlaced();
            return JsonUtility.ToJson(state);
        }

        public void RestoreCheckpoint(string data)
        {
            var saved = JsonUtility.FromJson<Saved>(data);
            if (saved?.timers == null || saved.shots == null) return;
            ClearTrails();
            var restored = InitialState();
            for (int i = 0; i < heads.Count; i++)
            {
                var row = saved.timers.Find(timer => timer != null && timer.name == heads[i].Name);
                if (row != null && row.stage >= 0 && row.stage < heads[i].Delays.Length)
                    restored.timers[i] = row;
            }
            foreach (var shot in saved.shots)
                if (shot != null && shot.remaining >= 0f && heads.Exists(head => head.Name == shot.source))
                    restored.shots.Add(shot);
            state = restored;
        }
    }
}
