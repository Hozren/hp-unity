using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Hp2.Actors;
using Hp2.Cutscenes;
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
        private const float BiteWindup = .3f, BiteContactDelay = .04f, BiteRetreatPause = .15f;
        private const float BiteRate = 2f, BiteRetreatRate = 1.3f;
        private const string BiteClip = "Attack", BiteRetreatClip = "lungeAttackend";
        private enum Mode { Wait, Chase, Attack, Down, Fall, Dead, Forward, JumpWindup, JumpPose, JumpRecover,
            Rear, RearPause, WallLaunch, WallLanding, OpeningHit, OpeningStunned, BiteContact, BiteRetreat }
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
            public float phaseTime, fallSpeed, wallDistance, terminalTime;
            public Vector3 wallNormal;
            public bool prepared;
            public Vector3 retreatDirection;
            public float retreatSpeed;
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
            public Transform webEffect, dustEffect;
            public bool terminalParticlesStarted;
            public float speed, attackSpeed, damage, sight, stun;
            public float biteRadius, biteHalfHeight;
            public int hitsToFlip;
            public bool jumper, placed, restartLegacyBite;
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
        private readonly RaycastHit[] landingHits = new RaycastHit[16];
        private CharacterController player;
        private CutsceneDirector cutscene;
        private MapSavePoints health;
        private MapSoundEffects sounds;
        private SpellInteraction spells;
        private Func<string, bool> dispatch;
        private MapParticleEffects effects;
        private bool aragogPresent;
        private UnrealPackage models;
        private PackageExport mesh;
        private ActorProperties template;
        private float defaultNormalSpeed, defaultAttackSpeed, defaultDamage, defaultStun, defaultSight;
        private float defaultCollisionRadius, defaultCollisionHeight;
        private int defaultHits, serial;
        private byte vulnerable = 22;

        internal static ForestSpiders Install(UnrealPackage map, Transform root, SpellInteraction spells,
            MapLightSettings settings, string stateAtLoad, Func<string, bool> dispatch)
        {
            bool any = false, aragogPresent = false;
            foreach (var actor in LevelActors.InLevel(map))
            {
                string type = map.ClassName(actor);
                if (type == "SpiderLarge") any = true;
                else if (type == "Aragog") aragogPresent = true;
            }
            if (!any) return null;
            var fight = root.gameObject.AddComponent<ForestSpiders>();
            fight.spells = spells;
            fight.dispatch = dispatch;
            fight.aragogPresent = aragogPresent;
            fight.player = root.GetComponentInChildren<CharacterController>(true);
            string gameData = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
            var game = UnrealPackage.Open(Path.Combine(gameData, "System", "hgame.u"));
            fight.models = UnrealPackage.Open(Path.Combine(gameData, "System", "HPModels.u"));
            new ClassModelCatalog(game, fight.models).TryFind("SpiderLarge", out fight.mesh);
            PackageExport Defaults(string name) => Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name == name);
            var cls = Defaults("SpiderLarge");
            float Number(string name, float fallback) => TaggedDefaults.TryFloat(game, cls, name, out var value) ? value : fallback;
            var spiderClass = Defaults("Spider");
            float Cylinder(string name, float fallback) =>
                Number(name, TaggedDefaults.TryFloat(game, spiderClass, name, out var value) ? value : fallback) * Unit;
            fight.defaultCollisionRadius = Cylinder("CollisionRadius", 40f);
            fight.defaultCollisionHeight = Cylinder("CollisionHeight", 30f);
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
                    if (!data.SmallSpiders) fight.spawners.Add(new Spawner {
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
            fight.template = fight.template.CloneLighting();
            fight.template.VulnerableToSpell = fight.vulnerable;
            fight.template.SpiderDoTerminalEvent = false;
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
            // InitSpider replaces the authored cylinder with the scaled class defaults when DrawScale changes.
            bool scaled = !Mathf.Approximately(data.DrawScale, 1f);
            var spider = new Spider {
                data = data, body = body, model = model,
                speed = (normal > 0 ? normal : 70f) * Unit,
                attackSpeed = (attack > 0 ? attack : 130f) * Unit,
                biteRadius = scaled ? defaultCollisionRadius * data.DrawScale : data.CollisionRadius,
                biteHalfHeight = scaled ? defaultCollisionHeight * data.DrawScale : data.CollisionHeight,
                damage = Mathf.Max(1, data.ImpDamage ?? defaultDamage),
                sight = (data.SpiderSightRadius > 0 ? data.SpiderSightRadius : 600f) * Unit,
                stun = Mathf.Max(.5f, data.SpiderStunSeconds > 0 ? data.SpiderStunSeconds : defaultStun),
                hitsToFlip = Mathf.Max(1, data.SpiderHitsToFlip > 0 ? data.SpiderHitsToFlip : defaultHits),
                jumper = data.SpiderJumper,
                state = new State { name = name, position = body.position, rotation = body.rotation,
                    mode = wait ? Mode.Wait : EntryMode(data.SpiderForwardDistance), active = !wait,
                    forwardRemaining = Mathf.Max(0f, data.SpiderForwardDistance) }
            };
            SetAimCylinder(spider, false);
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
            cutscene = GetComponent<CutsceneDirector>();
            effects = GetComponent<MapParticleEffects>();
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
            if (spider.jumper)
            {
                spider.state.wallNormal = spider.body.up;
                spider.state.wallDistance = spider.data.SpiderWallJumpDistance ?? 75f * Unit;
                spider.state.mode = Mode.WallLaunch;
                if (spider.model) spider.model.PlaySequence("walk2jump", holdAtEnd: true);
            }
            else BeginWalk(spider, EntryMode(spider.state.forwardRemaining));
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
            spider.state.active && spider.state.mode != Mode.Dead && spider.state.mode != Mode.Down && spider.body;

        private bool Hit(Spider spider)
        {
            if (!CanHit(spider)) return false;
            spider.restartLegacyBite = false;
            spider.state.prepared = false;
            spider.state.hits++;
            PlayHitSound(spider, "Critters_sfx.SPI_hit", 2000f);
            PlayHitSound(spider, UnityEngine.Random.value < .5f ? "Critters_sfx.SPI_large_ouch1" : "Critters_sfx.SPI_large_ouch2", 2000f);
            Debug.Log($"Forest spider {spider.state.name} Rictusempra hit {spider.state.hits}/{spider.hitsToFlip}");
            if (spider.state.hits < spider.hitsToFlip)
            {
                SetAimCylinder(spider, false);
                AnimateOpening(spider, Mode.OpeningHit, "jump2walk", 2.5f);
                return true;
            }

            spider.state.mode = Mode.Down;
            spider.state.terminalTime = 0f;
            SetAimCylinder(spider, false);
            if (spider.data.SpiderDoTerminalEvent) dispatch?.Invoke("OutForTheCount");
            if (spider.body && spider.model) spider.model.PlaySequence("flippedOver", false, 1.4f, holdAtEnd: true);
            Debug.Log($"Forest spider stunned: {spider.state.name}");
            return true;
        }

        private void PlayHitSound(Spider spider, string cue, float radius) =>
            sounds?.PlaySpatial(spider.body.position, cue, radius * Unit, UnityEngine.Random.Range(.9f, 1f),
                AudioRolloffMode.Logarithmic, UnityEngine.Random.Range(.8f, 1.2f));

        private void SetAimCylinder(Spider spider, bool attacking)
        {
            bool down = spider.state.mode == Mode.Down || spider.state.mode == Mode.Dead;
            float scale = spider.data.DrawScale;
            float reduction = scale >= 1f ? 14f * scale : 17f;
            // AttackHarry narrows the scaled class defaults, even when a placed actor has its own bite radius.
            spider.data.CollisionRadius = down ? 15f * Unit : attacking
                ? Mathf.Max(0f, defaultCollisionRadius * scale - reduction * Unit) : spider.biteRadius;
            spider.data.CollisionHeight = down ? 20f * Unit :
                attacking ? defaultCollisionHeight * scale : spider.biteHalfHeight;
        }

        private void AdvanceTerminal(Spider spider, float dt)
        {
            var state = spider.state;
            float before = state.terminalTime;
            state.terminalTime += dt;
            if (before < .72f && state.terminalTime >= .72f)
                PlayHitSound(spider, "Critters_sfx.SPI_large_LandOnBack", 200000f);
            if (before < 1.22f && state.terminalTime >= 1.22f && spider.model)
                spider.model.PlaySequence("idleOnBack", true);
            if (!aragogPresent) return;
            if (!spider.terminalParticlesStarted && before < 1.52f && state.terminalTime >= 1.42f && effects)
            {
                spider.terminalParticlesStarted = true;
                var offset = transform.InverseTransformPoint(spider.body.position);
                spider.webEffect = effects.CreateEmitter("WebFx", transform, offset, true);
                spider.dustEffect = effects.CreateEmitter("WebDust", transform, offset, true);
            }
            if (before < 1.52f && state.terminalTime >= 1.52f)
                DrainTerminalParticles(spider);
            if (state.terminalTime >= 1.57f)
            {
                state.mode = Mode.Dead;
                Hide(spider);
            }
        }

        private static void DrainTerminalParticles(Spider spider)
        {
            if (spider.webEffect) spider.webEffect.GetComponent<OriginalParticleEmitter>()?.Shutdown();
            if (spider.dustEffect) spider.dustEffect.GetComponent<OriginalParticleEmitter>()?.Shutdown();
            spider.webEffect = spider.dustEffect = null;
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
                AdvanceTerminal(spider, dt);
                return;
            }
            if (state.mode == Mode.Fall)
            {
                float gravity = 512f * Unit;
                float drop = (state.fallSpeed + gravity * .5f * dt) * dt;
                state.fallSpeed += gravity * dt;
                var position = spider.body.position;
                if (TryFindLanding(position, drop, out var floor))
                {
                    spider.body.position = floor + Vector3.up * spider.biteHalfHeight;
                    state.fallSpeed = 0f;
                    string landing = spider.model && spider.model.HasSequence("Landed") ? "Landed" : "jump2walk";
                    AnimateOpening(spider, Mode.WallLanding, landing);
                    Debug.Log($"Forest spider {state.name} landed after wall jump");
                }
                else spider.body.position = position - Vector3.up * drop;
                return;
            }
            if (IsBiting(state.mode))
            {
                if (spider.restartLegacyBite)
                    BeginBite(spider, delta);
                else
                    AdvanceBite(spider, delta, dt);
                return;
            }
            if (AdvanceOpening(spider, delta, dt)) return;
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
                state.prepared = false;
                SetAimCylinder(spider, false);
                return;
            }
            float readyDistance = BiteRange(spider) - 9f * spider.data.DrawScale * Unit;
            if (!(cutscene && cutscene.PlayerCaptured) && readyDistance > 0f &&
                delta.sqrMagnitude < readyDistance * readyDistance && BiteOffset(spider).sqrMagnitude < readyDistance * readyDistance)
            {
                BeginBite(spider, delta);
                return;
            }
            if (!state.prepared && (spider.data.SpiderPreAttack == 1 || spider.data.SpiderPreAttack == 2))
            {
                state.prepared = true;
                if (delta.magnitude > (spider.data.SpiderPreAttackDistance ?? 250f * Unit))
                {
                    if (delta.sqrMagnitude > .0001f) spider.body.rotation = Quaternion.LookRotation(delta);
                    bool jumping = spider.data.SpiderPreAttack == 1;
                    if (!jumping) sounds?.PlayAt(spider.voice, UnityEngine.Random.value < .5f ? "SPI_large_Hiss1" : "SPI_large_Hiss2");
                    AnimateOpening(spider, jumping ? Mode.JumpWindup : Mode.Rear, jumping ? "walk2jump" : "webattack");
                    Debug.Log($"Forest spider {state.name} started {(jumping ? "walk2jump" : "webattack")}");
                    return;
                }
            }
            SetAimCylinder(spider, true);
            TryWalk(spider, delta.normalized, (state.prepared ? spider.attackSpeed : spider.speed) * dt);
        }

        private static bool IsBiting(Mode mode) =>
            mode == Mode.Attack || mode == Mode.BiteContact || mode == Mode.BiteRetreat;

        private float BiteRange(Spider spider) => spider.biteRadius + player.radius;

        private Vector3 BiteOffset(Spider spider)
        {
            var center = spider.body.position;
            // Older checkpoints can still have a walking root at floor height.
            const float probe = .05f;
            if (TryFindLanding(center + Vector3.up * probe, 2f * probe, out _))
                center += Vector3.up * spider.biteHalfHeight;
            return player.transform.TransformPoint(player.center) - center;
        }

        private void BeginBite(Spider spider, Vector3 toHarry)
        {
            spider.restartLegacyBite = false;
            spider.state.mode = Mode.Attack;
            SetAimCylinder(spider, true);
            spider.state.phaseTime = BiteWindup;
            if (toHarry.sqrMagnitude > .0001f) spider.body.rotation = Quaternion.LookRotation(toHarry);
            sounds?.PlayAt(spider.voice, "Critters_sfx.SPI_large_jump",
                UnityEngine.Random.Range(.9f, 1f), UnityEngine.Random.Range(.8f, 1.2f));
            if (spider.model) spider.model.PlaySequence(BiteClip, playbackRate: BiteRate, holdAtEnd: true);
            Debug.Log($"Forest spider {spider.state.name} started {BiteClip}");
        }

        private void AdvanceBite(Spider spider, Vector3 toHarry, float dt)
        {
            var state = spider.state;
            if (state.mode == Mode.BiteRetreat)
            {
                float step = Mathf.Min(dt, state.phaseTime);
                float acceleration = spider.attackSpeed * 2f;
                TryWalk(spider, state.retreatDirection, (state.retreatSpeed + acceleration * step * .5f) * step,
                    faceTravel: false);
                state.retreatSpeed += acceleration * step;
                if ((state.phaseTime -= dt) <= 0f)
                {
                    state.prepared = false;
                    BeginWalk(spider, Mode.Chase);
                }
                return;
            }
            if ((state.phaseTime -= dt) > 0f) return;
            if (state.mode == Mode.Attack)
            {
                sounds?.PlayAt(spider.voice,
                    UnityEngine.Random.value < .5f ? "Critters_sfx.SPI_large_bite1" : "Critters_sfx.SPI_large_bite2",
                    UnityEngine.Random.Range(.9f, 1f), UnityEngine.Random.Range(.8f, 1.2f));
                state.mode = Mode.BiteContact;
                state.phaseTime += BiteContactDelay;
                return;
            }
            float radius = BiteRange(spider);
            if (!(cutscene && cutscene.PlayerCaptured) && BiteOffset(spider).sqrMagnitude < radius * radius)
            {
                health?.Hurt((int)spider.damage);
                Debug.Log($"Forest spider {state.name} bit Harry for {(int)spider.damage}");
            }
            state.retreatDirection = toHarry.sqrMagnitude > .0001f ? -toHarry.normalized : -spider.body.forward;
            state.retreatSpeed = spider.attackSpeed;
            AnimateOpening(spider, Mode.BiteRetreat, BiteRetreatClip, BiteRetreatRate);
            state.phaseTime += BiteRetreatPause;
            Debug.Log($"Forest spider {state.name} started {BiteRetreatClip}");
        }

        private static bool IsPreAttack(Mode mode) =>
            (mode >= Mode.JumpWindup && mode <= Mode.RearPause) || mode == Mode.OpeningHit || mode == Mode.OpeningStunned;

        private bool TryFindLanding(Vector3 position, float drop, out Vector3 floor)
        {
            var ray = new Ray(position, Vector3.down);
            int count = Physics.RaycastNonAlloc(ray, landingHits, drop, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            floor = default;
            for (int i = 0; i < count; i++)
            {
                var hit = landingHits[i];
                if (hit.collider == player || hit.normal.y <= .5f || hit.distance >= nearest) continue;
                nearest = hit.distance;
                floor = hit.point;
            }
            return !float.IsPositiveInfinity(nearest);
        }

        private bool AdvanceOpening(Spider spider, Vector3 toHarry, float dt)
        {
            var state = spider.state;
            if (state.mode == Mode.WallLaunch)
            {
                float distance = Mathf.Min(state.wallDistance, 200f * Unit * dt);
                spider.body.position += state.wallNormal * distance;
                state.wallDistance -= distance;
                if (state.wallDistance <= 0f)
                {
                    state.mode = Mode.Fall;
                    if (toHarry.sqrMagnitude > .0001f) spider.body.rotation = Quaternion.LookRotation(toHarry);
                }
                return true;
            }
            if (state.mode < Mode.JumpWindup) return false;
            if ((state.phaseTime -= dt) > 0f) return true;
            switch (state.mode)
            {
                case Mode.JumpWindup:
                    sounds?.PlayAt(spider.voice, "SPI_large_preattack", UnityEngine.Random.Range(.6f, 1f),
                        UnityEngine.Random.Range(3.5f, 4.4f));
                    if (spider.model) spider.model.PlaySequence("Jump", true);
                    state.mode = Mode.JumpPose;
                    state.phaseTime = .3f;
                    break;
                case Mode.JumpPose:
                    AnimateOpening(spider, Mode.JumpRecover, "jump2walk");
                    break;
                case Mode.Rear:
                    state.mode = Mode.RearPause;
                    state.phaseTime = .4f;
                    break;
                case Mode.OpeningHit:
                    if (spider.model) spider.model.PlaySequence("Idle", true);
                    state.mode = Mode.OpeningStunned;
                    state.phaseTime = spider.stun;
                    break;
                case Mode.WallLanding:
                    BeginWalk(spider, EntryMode(state.forwardRemaining));
                    break;
                default:
                    BeginWalk(spider, Mode.Chase);
                    break;
            }
            return true;
        }

        private static void AnimateOpening(Spider spider, Mode next, string clip, float rate = 1f)
        {
            spider.state.mode = next;
            spider.state.phaseTime = 0f;
            if (spider.model && spider.model.PlaySequence(clip, playbackRate: rate, holdAtEnd: true))
                spider.state.phaseTime = spider.model.SequenceDuration(clip) / rate;
        }

        private static void BeginWalk(Spider spider, Mode mode)
        {
            spider.state.mode = mode;
            if (spider.model) spider.model.PlaySequence("Walk", true);
        }

        private static Mode EntryMode(float remaining) => remaining > 0f ? Mode.Forward : Mode.Chase;

        private static bool TryWalk(Spider spider, Vector3 direction, float distance, bool faceTravel = true)
        {
            if (distance <= 0f || direction == Vector3.zero) return false;
            Vector3 position = spider.body.position;
            if (Physics.Raycast(position + Vector3.up * .3f, direction, distance + .4f, ~0, QueryTriggerInteraction.Ignore))
                return false;
            Vector3 dest = position + direction * distance;
            if (!Physics.Raycast(dest + Vector3.up * .5f, Vector3.down, out var ground, 1.4f, ~0, QueryTriggerInteraction.Ignore) ||
                ground.normal.y < .55f) return false;
            dest.y = ground.point.y + spider.biteHalfHeight;
            spider.body.SetPositionAndRotation(dest, faceTravel ? Quaternion.LookRotation(direction) : spider.body.rotation);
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
                DrainTerminalParticles(spider);
                spider.terminalParticlesStarted = false;
                if (row.mode == Mode.Wait) row.forwardRemaining = Mathf.Max(0f, spider.data.SpiderForwardDistance);
                spider.state = row;
                SetAimCylinder(spider, row.mode == Mode.Chase || IsBiting(row.mode));
                if (spider.body) spider.body.SetPositionAndRotation(row.position, row.rotation);
                if (spider.body) spider.body.gameObject.SetActive(row.mode != Mode.Dead);
                // Legacy attack snapshots have no timer. Restart after the model's own checkpoint has been restored.
                spider.restartLegacyBite = row.mode == Mode.Attack && row.phaseTime <= 0f;
                if (spider.model && IsBiting(row.mode))
                {
                    bool retreating = row.mode == Mode.BiteRetreat;
                    spider.model.PlaySequence(retreating ? BiteRetreatClip : BiteClip,
                        playbackRate: retreating ? BiteRetreatRate : BiteRate, holdAtEnd: true);
                }
                else if (spider.model && row.mode == Mode.Down)
                {
                    if (row.terminalTime >= 1.22f) spider.model.PlaySequence("idleOnBack", true);
                    else if (spider.model.PlaySequence("flippedOver", false, 1.4f, holdAtEnd: true))
                        spider.model.SeekNormalizedPhase(row.terminalTime * 1.4f /
                            Mathf.Max(.01f, spider.model.SequenceDuration("flippedOver")));
                }
                else if (spider.model && row.mode < Mode.JumpWindup && row.mode != Mode.Fall)
                    spider.model.PlaySequence(row.mode == Mode.Wait ? "Idle" : "Walk", true);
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
