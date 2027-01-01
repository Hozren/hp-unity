using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class SmallSpiderEncounter : MonoBehaviour, IMapCheckpoint
    {
        private const float Unit = .0254f;
        private const float StillSpeed = 5f * Unit;
        private const float AttachDistance = 30f * Unit;
        private static readonly string[] CoatBones = { "Cloak01 Tail1", "Cloak02 Ponytail2", "Cloak02 Ponytail2" };
        private enum Mode { Waiting, Entry, Roaming, Chase, Attached, Squashed, Gone, Falling }

        [Serializable]
        private sealed class Spider
        {
            public string name, tag, group, visual;
            public Vector3 position, center, target, coatOffset;
            public Quaternion rotation;
            public Mode mode, afterFall;
            public float crawl, chase, sight, forward, scale, radius, height, floorOffset, corpseSeconds, timer, markerRadius;
            public bool placed, wanders, hasCenter, hasTarget, headingToCenter;
            public int coatBone;
            public float fallSpeed, fallOrigin;
            [NonSerialized] public Transform body;
            [NonSerialized] public CharacterModel model;
            [NonSerialized] public AudioSource audio;
        }

        private sealed class Spawner
        {
            public string name;
            public ActorProperties data;
            public int next = -1;
            public float timer;
        }

        private sealed class Marker
        {
            public ActorProperties data;
            public Spawner spawner;
            public float timer;
        }

        [Serializable]
        private sealed class Saved
        {
            public List<Spider> spiders;
            public int serial;
            public int[] next;
            public float[] spawnTimers, markerTimers;
        }

        private List<Spider> spiders = new List<Spider>();
        private readonly List<Spawner> spawners = new List<Spawner>();
        private readonly List<Marker> markers = new List<Marker>();
        private readonly Dictionary<string, ActorProperties> centers = new Dictionary<string, ActorProperties>(StringComparer.OrdinalIgnoreCase);
        private readonly RaycastHit[] floorHits = new RaycastHit[16];
        private CharacterController player;
        private CutsceneDirector cutscene;
        private MapSoundEffects sounds;
        private UnrealPackage models;
        private PackageExport mesh;
        private ActorProperties defaults;
        private int serial;

        internal static SmallSpiderEncounter Install(UnrealPackage map, Transform root,
            MapLightSettings settings, string stateAtLoad)
        {
            var actors = new List<(PackageExport actor, ActorProperties data)>();
            var spawners = new List<Spawner>();
            var markers = new List<Marker>();
            foreach (var actor in LevelActors.InLevel(map))
            {
                string type = map.ClassName(actor);
                if (type != "SpiderSmall" && type != "SpiderSpawner" && type != "SpiderMarker") continue;
                var data = settings.Read(actor);
                if (!data.PresentIn(stateAtLoad)) continue;
                if (type == "SpiderSmall") actors.Add((actor, data));
                else if (type == "SpiderSpawner" && data.SmallSpiders && data.SpiderVariants != null)
                    spawners.Add(new Spawner { name = actor.Name, data = data });
                else if (type == "SpiderMarker") markers.Add(new Marker { data = data, timer = data.SpiderCheckTime });
            }
            if (actors.Count == 0 && spawners.Count == 0) return null;
            var controller = root.GetComponentInChildren<CharacterController>(true);
            if (!controller) return null;
            string system = Path.Combine(Path.GetDirectoryName(map.Path), "../System");
            var models = UnrealPackage.Open(Path.Combine(system, "HPModels.u"));
            var game = UnrealPackage.Open(Path.Combine(system, "hgame.u"));
            if (!new ClassModelCatalog(game, models).TryFind("SpiderSmall", out var mesh) || mesh == null) return null;
            var encounter = root.gameObject.AddComponent<SmallSpiderEncounter>();
            encounter.player = controller;
            encounter.sounds = root.GetComponent<MapSoundEffects>();
            encounter.models = models;
            encounter.mesh = mesh;
            int smallClass = Array.FindIndex(game.Exports, type => type.ClassIndex == 0 && type.Name == "SpiderSmall") + 1;
            encounter.defaults = settings.Resolve(game, smallClass);
            encounter.spawners.AddRange(spawners);
            foreach (var marker in markers)
            {
                if (marker.data.SpiderCenter && !string.IsNullOrEmpty(marker.data.SpiderGroup) &&
                    !encounter.centers.ContainsKey(marker.data.SpiderGroup))
                    encounter.centers.Add(marker.data.SpiderGroup, marker.data);
                if (marker.data.SmallSpiderCount <= 0 || spawners.Count == 0) continue;
                float best = float.PositiveInfinity;
                foreach (var spawner in spawners)
                {
                    float distance = (spawner.data.Position - marker.data.Position).sqrMagnitude;
                    if (distance >= best) continue;
                    marker.spawner = spawner;
                    best = distance;
                }
                encounter.markers.Add(marker);
            }
            foreach (var (actor, data) in actors)
            {
                var body = root.Find(actor.Name);
                if (body) encounter.NewSpider(actor.Name, data, body);
            }
            Debug.Log($"Small spiders loaded: {encounter.spiders.Count} placed, {spawners.Count} spawners");
            return encounter;
        }

        private void Start() => cutscene = GetComponent<CutsceneDirector>();

        private void NewSpider(string name, ActorProperties data, Transform placed = null)
        {
            var spider = new Spider {
                name = name, placed = placed != null, tag = data.Tag, group = data.SpiderGroup,
                position = placed ? placed.position : data.Position, rotation = placed ? placed.rotation : data.Rotation,
                mode = data.SpiderWait ? Mode.Waiting : data.SpiderForwardDistance > 0f ? Mode.Entry : Mode.Roaming,
                crawl = (data.SpiderNormalSpeed + UnityEngine.Random.Range(0f, 10f)) * Unit,
                chase = data.SpiderAttackSpeed * Unit, sight = data.SpiderSightRadius * Unit,
                forward = data.SpiderForwardDistance, wanders = data.SpiderWanders, radius = data.CollisionRadius,
                corpseSeconds = data.SpiderCorpseSeconds, scale = placed ? placed.localScale.x : data.DrawScale,
                floorOffset = data.CollisionHeight, height = data.CollisionHeight
            };
            if (!string.IsNullOrEmpty(spider.group) && centers.TryGetValue(spider.group, out var center))
            {
                spider.hasCenter = spider.headingToCenter = true;
                spider.center = center.Position;
                spider.markerRadius = center.CollisionRadius;
            }
            else spider.center = spider.position;
            Bind(spider);
            if (spider.placed)
            {
                if (FloorAt(spider.position, out float authoredFloor))
                    spider.floorOffset = Mathf.Clamp(spider.position.y - authoredFloor, spider.height, spider.height + 10f * Unit);
            }
            else if (FloorAt(spider.position, out float floor, below: spider.height, above: 0f))
            {
                spider.body.position = new Vector3(spider.position.x, floor + spider.height, spider.position.z);
            }
            else
            {
                spider.afterFall = spider.mode;
                spider.mode = Mode.Falling;
                spider.fallOrigin = spider.position.y;
                SetMoving(spider, false);
            }
            spiders.Add(spider);
        }

        private void Bind(Spider spider)
        {
            spider.body = spider.placed ? transform.Find(spider.name) : new GameObject(spider.name).transform;
            if (!spider.body) return;
            spider.body.SetParent(transform, false);
            spider.body.SetPositionAndRotation(spider.position, spider.rotation);
            spider.body.localScale = Vector3.one * spider.scale;
            spider.body.gameObject.SetActive(spider.mode != Mode.Gone);
            spider.model = spider.body.GetComponentInChildren<CharacterModel>(true);
            if (!spider.model)
            {
                spider.model = CharacterModel.Create(models, mesh, spider.body);
                spider.model.SetPlacement(true, spider.height, Vector3.zero, false);
            }
            spider.model.CancelSettle();
            spider.model.SetSurfaceContact(false);
            spider.audio = spider.body.GetComponent<AudioSource>();
            if (!spider.audio) spider.audio = spider.body.gameObject.AddComponent<AudioSource>();
            spider.audio.playOnAwake = false;
            spider.audio.spatialBlend = 1f;
            if (!string.IsNullOrEmpty(spider.visual)) spider.model.RestoreCheckpoint(spider.visual);
            else SetMoving(spider, spider.mode == Mode.Entry || spider.mode == Mode.Chase);
        }

        internal bool Receive(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return false;
            bool handled = false;
            foreach (var spider in spiders)
            {
                bool waiting = spider.mode == Mode.Waiting || (spider.mode == Mode.Falling && spider.afterFall == Mode.Waiting);
                if (!waiting || !string.Equals(tag, spider.tag, StringComparison.OrdinalIgnoreCase)) continue;
                var next = spider.forward > 0f ? Mode.Entry : Mode.Roaming;
                if (spider.mode == Mode.Falling) spider.afterFall = next;
                else spider.mode = next;
                Debug.Log($"Small spider {spider.name} woke from {tag}");
                handled = true;
            }
            foreach (var spawner in spawners)
            {
                if (spawner.next >= 0 || !string.Equals(tag, spawner.data.Tag, StringComparison.OrdinalIgnoreCase)) continue;
                spawner.next = 0;
                spawner.timer = 0f;
                handled = true;
            }
            return handled;
        }

        private void Update()
        {
            if (!player || (cutscene && cutscene.PlayerCaptured) || Time.deltaTime <= 0f) return;
            AdvanceSpawners(Time.deltaTime);
            for (int i = spiders.Count - 1; i >= 0; i--)
            {
                var spider = spiders[i];
                if (spider.body && !(cutscene && cutscene.HoldsActor(spider.tag))) Advance(spider, Time.deltaTime);
                if (spider.mode != Mode.Gone || spider.placed) continue;
                if (spider.body) Destroy(spider.body.gameObject);
                spiders.RemoveAt(i);
            }
        }

        private void AdvanceSpawners(float dt)
        {
            foreach (var spawner in spawners)
            {
                if (spawner.next < 0 || (spawner.timer -= dt) > 0f) continue;
                int count = Mathf.Min(spawner.data.SpawnerSpiderCount, spawner.data.SpiderVariants.Length);
                if (spawner.next >= count) { spawner.next = -1; continue; }
                Spawn(spawner, spawner.next++);
                // SpawnSomeSpiders increments Counter before reading the next row's delay.
                if (TryVariant(spawner, spawner.next, out var next))
                    spawner.timer = Mathf.Max(0f, BitConverter.ToSingle(next, next.Length - 20));
                else spawner.timer = 0f;
            }
            foreach (var marker in markers)
            {
                if ((marker.timer -= dt) > 0f) continue;
                marker.timer = marker.data.SpiderCheckTime;
                int present = spiders.FindAll(spider => spider.mode != Mode.Gone &&
                    string.Equals(spider.group, marker.data.SpiderGroup, StringComparison.OrdinalIgnoreCase)).Count;
                int count = Mathf.Min(marker.spawner.data.SpawnerSpiderCount, marker.spawner.data.SpiderVariants.Length);
                for (int i = present; i < marker.data.SmallSpiderCount && count > 0; i++)
                    Spawn(marker.spawner, UnityEngine.Random.Range(0, count));
            }
        }

        private static bool TryVariant(Spawner spawner, int index, out byte[] row)
        {
            row = (uint)index < (uint)spawner.data.SpiderVariants.Length ? spawner.data.SpiderVariants[index] : null;
            return row != null && row.Length >= 39 && row.Length == 15 + row[14] + 24;
        }

        private void Spawn(Spawner spawner, int index)
        {
            if (!TryVariant(spawner, index, out var row)) return;
            int tail = row.Length - 24;
            var data = defaults.CloneLighting();
            data.SpiderNormalSpeed = BitConverter.ToSingle(row, 0);
            data.SpiderAttackSpeed = BitConverter.ToSingle(row, 4);
            data.SpiderWanders = row[8] != 0;
            data.SpiderWait = row[9] != 0;
            data.SpiderForwardDistance = BitConverter.ToSingle(row, 10) * Unit;
            data.SpiderGroup = row[14] == 0 ? "" : System.Text.Encoding.ASCII.GetString(row, 15, row[14] - 1);
            data.Position = spawner.data.Position;
            data.Rotation = spawner.data.Rotation * Quaternion.Euler(0f, -BitConverter.ToInt32(row, tail), 0f);
            data.DrawScale = BitConverter.ToSingle(row, tail + 8);
            if (defaults.DrawScale > 0f)
            {
                data.CollisionRadius *= data.DrawScale / defaults.DrawScale;
                data.CollisionHeight *= data.DrawScale / defaults.DrawScale;
            }
            data.SpiderCorpseSeconds = BitConverter.ToSingle(row, tail + 20);
            var name = "SpawnedSpiderSmall" + serial++;
            NewSpider(name, data);
            Debug.Log($"Small spider {name} spawned from {spawner.name} ({spawner.data.Tag})");
        }

        private void Advance(Spider spider, float dt)
        {
            if (spider.mode == Mode.Gone) return;
            if (spider.mode == Mode.Falling)
            {
                Vector3 point = spider.body.position;
                float gravity = 512f * Unit;
                float drop = (spider.fallSpeed + gravity * .5f * dt) * dt;
                spider.fallSpeed += gravity * dt;
                if (FloorAt(point, out float floor, below: drop + spider.floorOffset, above: 0f))
                {
                    point.y = floor + spider.floorOffset;
                    spider.body.position = point;
                    spider.mode = spider.afterFall;
                    Debug.Log($"Small spider {spider.name} landed at {point:F3}");
                }
                else
                {
                    spider.body.position = point - Vector3.up * drop;
                    if (spider.fallOrigin - spider.body.position.y > 4096f * Unit) spider.mode = Mode.Gone;
                }
                return;
            }
            if (spider.mode == Mode.Squashed)
            {
                if ((spider.timer -= dt) <= 0f)
                {
                    spider.mode = Mode.Gone;
                    spider.body.gameObject.SetActive(false);
                }
                return;
            }
            float playerSpeedSquared = player.velocity.sqrMagnitude;
            bool playerStill = playerSpeedSquared < StillSpeed * StillSpeed;
            Vector3 playerCenter = player.transform.TransformPoint(player.center);
            Vector3 toHarry = playerCenter - spider.body.position;
            if (spider.mode == Mode.Attached)
            {
                if (playerStill)
                {
                    if ((spider.timer -= dt) <= 0f)
                    {
                        spider.timer = .18f;
                        sounds?.PlayAt(spider.audio, "HPSounds.spider_small_movement",
                            UnityEngine.Random.Range(.6f, 1f), UnityEngine.Random.Range(.8f, 1.2f));
                    }
                    UpdateAttachment(spider);
                    return;
                }
                spider.audio.Stop();
                spider.mode = Mode.Roaming;
                spider.hasTarget = false;
                spider.headingToCenter = spider.hasCenter;
                spider.timer = 0f;
                var drop = player.transform.position + player.transform.right * (player.radius + spider.radius);
                if (FloorAt(drop, out float floor)) drop.y = floor + spider.floorOffset;
                spider.body.position = drop;
                return;
            }
            float contactRadius = player.radius + spider.radius;
            float horizontalGap = Flat(toHarry).sqrMagnitude;
            bool sameHeight = Mathf.Abs(toHarry.y) <= player.height * .5f + spider.height;
            bool squashesSpider = spider.mode == Mode.Chase ? !playerStill : playerSpeedSquared > 0f;
            if (squashesSpider && sameHeight && horizontalGap <= contactRadius * contactRadius && !WallBetween(spider, toHarry))
            {
                spider.mode = Mode.Squashed;
                spider.timer = spider.corpseSeconds;
                SetMoving(spider, false);
                sounds?.PlayAt(spider.audio, UnityEngine.Random.value < .5f
                    ? "HPSounds.spider_small_squish" : "HPSounds.spider_small_squish2");
                Debug.Log($"Small spider {spider.name} squashed");
                return;
            }
            if (spider.mode == Mode.Waiting) return;
            if (spider.mode == Mode.Entry)
            {
                float next = Mathf.Min(spider.forward, spider.crawl * dt);
                if (!Step(spider, spider.body.forward, next) || (spider.forward -= next) <= 0f)
                    spider.mode = Mode.Roaming;
                return;
            }
            if (playerStill && toHarry.sqrMagnitude < spider.sight * spider.sight) spider.mode = Mode.Chase;
            if (spider.mode == Mode.Chase)
            {
                if (playerStill && sameHeight && horizontalGap <= AttachDistance * AttachDistance && !WallBetween(spider, toHarry))
                {
                    spider.mode = Mode.Attached;
                    Debug.Log($"Small spider {spider.name} attached");
                    spider.coatBone = UnityEngine.Random.Range(0, CoatBones.Length);
                    spider.coatOffset = spider.coatBone == 0
                        ? new Vector3(-UnityEngine.Random.Range(0f, 2f), 17f, UnityEngine.Random.Range(0f, 12f)) * Unit
                        : new Vector3(spider.coatBone == 1 ? -2f : 2f, 19f, UnityEngine.Random.Range(0f, 16f)) * Unit;
                    spider.timer = .18f;
                    SetMoving(spider, false);
                    UpdateAttachment(spider);
                    return;
                }
                float speed = spider.chase > 0f ? spider.chase : spider.crawl;
                if (!Step(spider, toHarry, Mathf.Min(Mathf.Sqrt(horizontalGap), speed * dt)) ||
                    (!playerStill && (spider.timer += dt) >= .2f))
                {
                    spider.mode = Mode.Roaming;
                    spider.timer = 0f;
                }
                return;
            }
            Roam(spider, dt);
        }

        private void Roam(Spider spider, float dt)
        {
            if (spider.timer > 0f)
            {
                spider.timer -= dt;
                SetMoving(spider, false);
                return;
            }
            if (!spider.hasTarget)
            {
                if (spider.headingToCenter)
                    spider.target = spider.center;
                else if (spider.wanders)
                {
                    Vector3 toward = Flat(spider.center - spider.body.position);
                    var across = Vector3.Cross(toward.normalized, Vector3.up);
                    if (across == Vector3.zero) across = spider.body.right;
                    spider.target = spider.center + toward.normalized * spider.markerRadius +
                        across * (UnityEngine.Random.Range(-200f, 200f) * Unit);
                }
                else { SetMoving(spider, false); return; }
                spider.hasTarget = true;
            }
            Vector3 direction = Flat(spider.target - spider.body.position);
            float distance = direction.magnitude;
            float arrival = spider.headingToCenter ? Mathf.Max(.1f, spider.markerRadius) : .1f;
            if (distance > arrival && Step(spider, direction, Mathf.Min(distance, spider.crawl * dt))) return;
            spider.headingToCenter = false;
            spider.hasTarget = false;
            spider.timer = UnityEngine.Random.Range(0f, 2f);
            SetMoving(spider, false);
        }

        private bool Step(Spider spider, Vector3 direction, float distance)
        {
            direction = Flat(direction).normalized;
            if (distance <= 0f || direction == Vector3.zero) return false;
            var start = spider.body.position;
            var next = start + direction * distance;
            if (Physics.Raycast(start + Vector3.up * .1f, direction, out var wall, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && wall.collider != player) return false;
            if (!FloorAt(next, out float floor)) return false;
            next.y = floor + spider.floorOffset;
            if (Mathf.Abs(next.y - start.y) > .45f) return false;
            spider.body.SetPositionAndRotation(next, Quaternion.LookRotation(direction));
            SetMoving(spider, true);
            return true;
        }

        private static Vector3 Flat(Vector3 direction) => new Vector3(direction.x, 0f, direction.z);

        private bool WallBetween(Spider spider, Vector3 toHarry)
        {
            return Physics.Raycast(spider.body.position, toHarry.normalized, out var hit, toHarry.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.collider != player;
        }

        private bool FloorAt(Vector3 point, out float height, float below = 1f, float above = .3f)
        {
            var ray = new Ray(point + Vector3.up * above, Vector3.down);
            int count = Physics.RaycastNonAlloc(ray, floorHits, above + below, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            height = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
                if (floorHits[i].collider != player && floorHits[i].normal.y > .5f)
                    height = Mathf.Max(height, floorHits[i].point.y);
            return !float.IsNegativeInfinity(height);
        }

        private void UpdateAttachment(Spider spider)
        {
            var visual = player.GetComponent<PlayableHarryVisual>();
            var bone = visual && visual.Model
                ? Array.Find(visual.Model.Bones, item => item.name.Equals(CoatBones[spider.coatBone], StringComparison.OrdinalIgnoreCase))
                : null;
            Vector3 point = bone ? bone.TransformPoint(spider.coatOffset) :
                player.transform.TransformPoint(0f, player.height * .45f, -player.radius);
            spider.body.SetPositionAndRotation(point, player.transform.rotation * Quaternion.Euler(0f, 180f, 0f));
        }

        private static void SetMoving(Spider spider, bool moving)
        {
            string clip = moving ? "Walk" : "Idle";
            if (spider.model && !spider.model.IsLoopingSequence(clip))
                spider.model.PlaySequence(clip, true, moving && spider.mode == Mode.Roaming ? .85f : 1f);
        }

        public string CaptureCheckpoint()
        {
            foreach (var spider in spiders)
            {
                if (!spider.body) continue;
                spider.position = spider.body.position;
                spider.rotation = spider.body.rotation;
                if (!spider.placed) spider.visual = spider.model.CaptureVisualState();
            }
            return JsonUtility.ToJson(new Saved {
                spiders = spiders, serial = serial,
                next = spawners.ConvertAll(spawner => spawner.next).ToArray(),
                spawnTimers = spawners.ConvertAll(spawner => spawner.timer).ToArray(),
                markerTimers = markers.ConvertAll(marker => marker.timer).ToArray()
            });
        }

        public void RestoreCheckpoint(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            var saved = JsonUtility.FromJson<Saved>(json);
            if (saved?.spiders == null) return;
            foreach (var spider in spiders)
                if (!spider.placed && spider.body) Destroy(spider.body.gameObject);
            spiders = saved.spiders;
            serial = saved.serial;
            int spawnCount = Math.Min(saved.next?.Length ?? 0, saved.spawnTimers?.Length ?? 0);
            for (int i = 0; i < spawners.Count && i < spawnCount; i++)
            {
                spawners[i].next = saved.next[i];
                spawners[i].timer = saved.spawnTimers[i];
            }
            int markerCount = saved.markerTimers?.Length ?? 0;
            for (int i = 0; i < markers.Count && i < markerCount; i++) markers[i].timer = saved.markerTimers[i];
            foreach (var spider in spiders) Bind(spider);
        }
    }
}
