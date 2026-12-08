using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    // Placed actors that wait use the map's tagged Trigger event to begin moving.
    internal sealed class ForestSpiders : MonoBehaviour, IMapCheckpoint
    {
        private const float Unit = .0254f;
        private enum Mode { Wait, Chase, Attack, Down, Fall, Dead, Forward }
        [Serializable]
        private sealed class State
        {
            public string name;
            public Vector3 position;
            public Quaternion rotation;
            public Mode mode;
            public int hits;
            public bool active;
            public float hideAt;
            public float forwardRemaining;
        }
        [Serializable]
        private sealed class Snapshot
        {
            public List<State> placed = new List<State>();
            public List<string> fired = new List<string>();
        }
        private sealed class Spider
        {
            public State state;
            public ActorProperties data;
            public Transform body;
            public CharacterModel model;
            public AudioSource voice;
            public Action unregister;
            public float speed, attackSpeed, damage, sight, stun, attackAt, downAt, fallSpeed;
            public int hitsToFlip;
            public bool jumper, placed;
        }
        private sealed class Spawner
        {
            public string name, tag;
            public Vector3 position;
            public Quaternion rotation;
            public string[] groups;
            public bool fired;
        }
        private readonly List<Spider> spiders = new List<Spider>();
        private readonly List<Spawner> spawners = new List<Spawner>();
        private CharacterController player;
        private MapSavePoints health;
        private MapSoundEffects sounds;
        private SpellInteraction spells;
        private UnrealPackage models;
        private PackageExport mesh;
        private ActorProperties template;
        private float defaultNormalSpeed, defaultAttackSpeed, defaultDamage, defaultStun, defaultSight;
        private int defaultHits, serial;
        private byte vulnerable = 22;

        internal static ForestSpiders Install(UnrealPackage map, Transform root, SpellInteraction spells,
            MapLightSettings settings, string stateAtLoad, Func<string, bool> dispatch)
        {
            bool any = false;
            foreach (var actor in LevelActors.InLevel(map))
            {
                string type = map.ClassName(actor);
                if (type == "SpiderLarge") any = true;
            }
            if (!any) return null;
            var fight = root.gameObject.AddComponent<ForestSpiders>();
            fight.spells = spells;
            fight.player = root.GetComponentInChildren<CharacterController>(true);
            string gameData = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
            var game = UnrealPackage.Open(Path.Combine(gameData, "System", "hgame.u"));
            fight.models = UnrealPackage.Open(Path.Combine(gameData, "System", "HPModels.u"));
            new ClassModelCatalog(game, fight.models).TryFind("SpiderLarge", out fight.mesh);
            PackageExport Defaults(string name) => Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name == name);
            var cls = Defaults("SpiderLarge");
            float Number(string name, float fallback) => TaggedDefaults.TryFloat(game, cls, name, out var value) ? value : fallback;
            fight.defaultNormalSpeed = Number("NormalSpeed", 70f) * Unit;
            fight.defaultAttackSpeed = Number("attackSpeed", 130f) * Unit;
            fight.defaultDamage = Number("fDamageAmount", 25f);
            fight.defaultStun = Number("timeStunnedWhenHit", 2f);
            fight.defaultSight = Number("SightRadius", 600f) * Unit;
            fight.defaultHits = TaggedDefaults.TryInt(game, cls, "numSpellsDefault", out int hits) ? hits : 2;
            TaggedDefaults.TryByte(game, cls, "eVulnerableToSpell", ref fight.vulnerable);
            if (fight.vulnerable == 0) fight.vulnerable = 22;

            foreach (var actor in LevelActors.InLevel(map))
            {
                string type = map.ClassName(actor);
                var data = settings.Read(actor);
                if (!data.PresentIn(stateAtLoad)) continue;
                if (type == "SpiderSpawner")
                {
                    fight.spawners.Add(new Spawner {
                        name = actor.Name, tag = data.Tag, position = data.Position, rotation = data.Rotation,
                        groups = RowGroups(data.SpiderVariants)
                    });
                    continue;
                }
                if (type != "SpiderLarge") continue;
                var body = root.Find(actor.Name);
                if (!body) continue;
                var spider = fight.NewSpider(actor.Name, data, body, body.GetComponentInChildren<CharacterModel>(true));
                spider.placed = true;
                fight.spiders.Add(spider);
                var capture = actor;
                spells.Register(capture, data, _ => fight.Hit(spider), () => spider.body.position, () => ForestSpiders.CanHit(spider));
                spider.data.CollideActors = spider.data.ProjTarget = true;
            }
            if (fight.spiders.Count > 0) fight.template = fight.spiders[0].data;
            if (fight.template == null) fight.template = new ActorProperties { CollideActors = true, ProjTarget = true };
            fight.template.VulnerableToSpell = fight.vulnerable;
            Debug.Log($"Forest spiders loaded: placed={fight.spiders.Count} spawners={fight.spawners.Count} vuln={fight.vulnerable}");
            return fight;
        }

        private static string[] RowGroups(byte[][] rows)
        {
            if (rows == null) return Array.Empty<string>();
            var result = new List<string>();
            foreach (var row in rows)
            {
                if (row == null || row.Length < 16) continue;
                int length = row[14];
                if (length <= 0 || 15 + length > row.Length) continue;
                string text = Encoding.ASCII.GetString(row, 15, length).TrimEnd('\0');
                if (!string.IsNullOrEmpty(text)) result.Add(text);
            }
            return result.ToArray();
        }

        private Spider NewSpider(string name, ActorProperties data, Transform body, CharacterModel model)
        {
            float normal = data.SpiderNormalSpeed > 0 ? data.SpiderNormalSpeed : data.GroundSpeed ?? 0;
            float attack = data.SpiderAttackSpeed > 0 ? data.SpiderAttackSpeed : 0;
            bool wait = data.SpiderWait;
            var spider = new Spider {
                data = data, body = body, model = model,
                speed = (normal > 0 ? normal : 70f) * Unit,
                attackSpeed = (attack > 0 ? attack : 130f) * Unit,
                damage = Mathf.Max(1, data.ImpDamage ?? defaultDamage),
                sight = (data.SpiderSightRadius > 0 ? data.SpiderSightRadius : 600f) * Unit,
                stun = Mathf.Max(.5f, data.SpiderStunSeconds > 0 ? data.SpiderStunSeconds : defaultStun),
                hitsToFlip = Mathf.Max(1, data.SpiderHitsToFlip > 0 ? data.SpiderHitsToFlip : defaultHits),
                jumper = data.SpiderJumper,
                state = new State { name = name, position = body.position, rotation = body.rotation,
                    mode = wait ? Mode.Wait : EntryMode(data.SpiderForwardDistance), active = !wait,
                    forwardRemaining = Mathf.Max(0f, data.SpiderForwardDistance) }
            };
            body.gameObject.SetActive(true);
            spider.voice = body.gameObject.AddComponent<AudioSource>();
            spider.voice.playOnAwake = false;
            spider.voice.spatialBlend = 1;
            if (spider.model) spider.model.PlaySequence(wait ? "Idle" : "Walk", true);
            return spider;
        }

        private void Start()
        {
            health = GetComponent<MapSavePoints>();
            sounds = GetComponent<MapSoundEffects>();
        }

        internal bool Receive(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return false;
            bool handled = false;
            foreach (var spider in spiders)
            {
                if (!string.Equals(spider.data?.Tag, tag, StringComparison.OrdinalIgnoreCase)) continue;
                if (!spider.state.active) Wake(spider);
                handled = true;
            }
            foreach (var spawner in spawners)
            {
                if (spawner.fired || !string.Equals(spawner.tag, tag, StringComparison.OrdinalIgnoreCase)) continue;
                Spawn(spawner);
                handled = true;
            }
            return handled;
        }

        private void Update()
        {
            if (!player) return;
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            foreach (var spider in spiders) Advance(spider, dt);
        }

        private void Wake(Spider spider)
        {
            if (spider.state.active) return;
            spider.state.active = true;
            spider.state.mode = spider.jumper ? Mode.Fall : EntryMode(spider.state.forwardRemaining);
            if (spider.model) spider.model.PlaySequence("Walk", true);
            Debug.Log($"Forest spider {spider.state.name} woke (group {spider.data.SpiderGroup}, tag {spider.data.Tag})");
        }

        private void Spawn(Spawner spawner)
        {
            spawner.fired = true;
            int spawned = 0;
            foreach (var group in spawner.groups)
            {
                if (string.IsNullOrEmpty(group) || group == "None") continue;
                if (mesh == null) continue;
                var body = new GameObject("SpiderLarge" + serial++).transform;
                body.SetParent(transform, false);
                Vector3 offset = UnityEngine.Random.insideUnitSphere * .8f;
                offset.y = 0;
                body.position = spawner.position + offset;
                body.rotation = spawner.rotation;
                var model = CharacterModel.Create(models, mesh, body);
                var data = template.CloneLighting();
                data.CollideActors = data.ProjTarget = true;
                data.VulnerableToSpell = vulnerable;
                data.Tag = "SpiderLarge";
                data.SpiderGroup = group;
                data.SpiderWait = false;
                data.SpiderForwardDistance = 0f;
                data.CollisionRadius = .7f;
                data.CollisionHeight = .55f;
                var spider = NewSpider(body.name, data, body, model);
                spider.placed = false;
                spiders.Add(spider);
                var reference = spider;
                spider.unregister = spells.RegisterSpawned(body.name, data, _ => Hit(reference),
                    () => reference.body.position, () => ForestSpiders.CanHit(reference));
                spawned++;
            }
            Debug.Log($"Forest spider spawner {spawner.name} ({spawner.tag}) spawned {spawned} spiders");
        }

        private static bool CanHit(Spider spider) =>
            spider.state.active && !spider.state.mode.Equals(Mode.Dead) && spider.body;

        private bool Hit(Spider spider)
        {
            if (spider.state.mode == Mode.Dead) return false;
            if (spider.state.mode == Mode.Down)
            {
                spider.state.mode = Mode.Dead;
                spider.state.hideAt = .9f;
                sounds?.PlayAt(spider.voice, "SPI_hit");
                if (spider.model) spider.model.PlaySequence("flippedOver", false, 1.4f, .1f);
                Debug.Log($"Forest spider defeated: {spider.state.name}");
                return true;
            }
            spider.state.hits++;
            sounds?.PlayAt(spider.voice, "SPI_hit");
            Debug.Log($"Forest spider {spider.state.name} Rictusempra hit {spider.state.hits}/{spider.hitsToFlip}");
            if (spider.state.hits >= spider.hitsToFlip)
            {
                spider.state.mode = Mode.Down;
                spider.downAt = spider.stun * 3f;
                if (spider.model) spider.model.PlaySequence("flippedOver", false, 1.4f, .1f,
                    () => { spider.model?.PlaySequence("idleOnBack", true); });
                Debug.Log($"Forest spider stunned: {spider.state.name}");
            }
            else if (spider.model) spider.model.PlaySequence("flippedOver", false, 1.4f, .1f,
                () => { spider.model?.PlaySequence("Walk", true); });
            return true;
        }

        private void Advance(Spider spider, float dt)
        {
            if (!spider.body || spider.state.mode == Mode.Dead)
            {
                if (spider.body && spider.state.mode == Mode.Dead)
                {
                    if ((spider.state.hideAt -= dt) <= 0) Hide(spider);
                }
                return;
            }
            var state = spider.state;
            if (state.mode == Mode.Wait) return;
            Vector3 delta = player.transform.position - spider.body.position;
            float height = Mathf.Abs(delta.y);
            delta.y = 0;
            if (state.mode == Mode.Down)
            {
                state.mode = Mode.Down;
                if ((spider.downAt -= dt) > 0) return;
                state.mode = Mode.Chase;
                if (spider.model) spider.model.PlaySequence("Walk", true);
                Debug.Log($"Forest spider recovered: {state.name}");
            }
            if (state.mode == Mode.Fall)
            {
                spider.fallSpeed += 9.8f * dt;
                Vector3 next = spider.body.position + Vector3.down * spider.fallSpeed * dt;
                if (Physics.Raycast(next + Vector3.up * .2f, Vector3.down, out var floor, 1f, ~0, QueryTriggerInteraction.Ignore))
                { next.y = floor.point.y; state.mode = EntryMode(state.forwardRemaining); spider.fallSpeed = 0; }
                spider.body.position = next;
                return;
            }
            if (state.mode == Mode.Forward)
            {
                Vector3 direction = Vector3.ProjectOnPlane(spider.body.forward, Vector3.up).normalized;
                float step = Mathf.Min(state.forwardRemaining, spider.speed * dt);
                if (TryWalk(spider, direction, step))
                    state.forwardRemaining = Mathf.Max(0f, state.forwardRemaining - step);
                state.mode = EntryMode(state.forwardRemaining);
                return;
            }
            if (delta.magnitude > spider.sight || height > 3f)
            {
                if (state.mode == Mode.Attack)
                {
                    state.mode = Mode.Chase;
                    if (spider.model) spider.model.PlaySequence("Walk", true);
                }
                return;
            }
            if (state.mode == Mode.Attack)
            {
                if (Time.time < spider.attackAt) return;
                if (delta.magnitude < player.radius + .7f + .45f && height < player.height)
                {
                    health?.Hurt((int)spider.damage);
                    Debug.Log($"Forest spider {state.name} bit Harry for {(int)spider.damage}");
                }
                state.mode = Mode.Chase;
                spider.attackAt = Time.time + 1.1f;
                if (spider.model) spider.model.PlaySequence("Walk", true);
                return;
            }
            if (delta.magnitude < player.radius + .65f && Time.time >= spider.attackAt)
            {
                state.mode = Mode.Attack;
                spider.attackAt = Time.time + .45f;
                sounds?.PlayAt(spider.voice, "SPI_large_preattack");
                if (spider.model) spider.model.PlaySequence("Attack", false, 1.4f);
                return;
            }
            TryWalk(spider, delta.normalized, spider.speed * dt);
        }

        private static Mode EntryMode(float remaining) => remaining > 0f ? Mode.Forward : Mode.Chase;

        private static bool TryWalk(Spider spider, Vector3 direction, float distance)
        {
            if (distance <= 0f || direction == Vector3.zero) return false;
            Vector3 position = spider.body.position;
            if (Physics.Raycast(position + Vector3.up * .3f, direction, distance + .4f, ~0, QueryTriggerInteraction.Ignore))
                return false;
            Vector3 dest = position + direction * distance;
            if (!Physics.Raycast(dest + Vector3.up * .5f, Vector3.down, out var ground, 1.4f, ~0, QueryTriggerInteraction.Ignore) ||
                ground.normal.y < .55f) return false;
            dest.y = ground.point.y;
            spider.body.SetPositionAndRotation(dest, Quaternion.LookRotation(direction));
            spider.state.position = dest;
            return true;
        }

        private void Hide(Spider spider)
        {
            spider.unregister?.Invoke();
            spider.unregister = null;
            if (spider.body)
            {
                if (spider.placed) spider.body.gameObject.SetActive(false);
                else Destroy(spider.body.gameObject);
            }
        }

        public string CaptureCheckpoint()
        {
            var snapshot = new Snapshot();
            foreach (var spider in spiders)
                if (spider.placed)
                {
                    spider.state.position = spider.body ? spider.body.position : spider.state.position;
                    spider.state.rotation = spider.body ? spider.body.rotation : spider.state.rotation;
                    snapshot.placed.Add(spider.state);
                }
            foreach (var spawner in spawners) if (spawner.fired) snapshot.fired.Add(spawner.name);
            return JsonUtility.ToJson(snapshot);
        }

        public void RestoreCheckpoint(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            var saved = JsonUtility.FromJson<Snapshot>(json);
            if (saved == null) return;
            foreach (var row in saved.placed)
            {
                var spider = spiders.Find(s => s.placed && s.state.name == row.name);
                if (spider == null) continue;
                if (row.mode == Mode.Wait) row.forwardRemaining = Mathf.Max(0f, spider.data.SpiderForwardDistance);
                spider.state = row;
                if (spider.body) spider.body.SetPositionAndRotation(row.position, row.rotation);
                if (spider.body) spider.body.gameObject.SetActive(row.mode != Mode.Dead);
                if (spider.model)
                    spider.model.PlaySequence(row.mode == Mode.Wait ? "Idle" :
                        row.mode == Mode.Down ? "idleOnBack" : "Walk", true);
            }
            foreach (var name in saved.fired)
            {
                var spawner = spawners.Find(s => s.name == name);
                if (spawner == null) continue;
                spawner.fired = true;
            }
        }
    }
}
