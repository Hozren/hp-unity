using System;
using System.Collections;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class PlacedSpellTargets : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private enum Reaction { Chest, Cauldron, Lock, Snail, Crab }
        private CharacterModel model;
        private ActorProperties data;
        private ContainerDrops drops;
        private MapSoundEffects sounds;
        private Transform player;
        private AudioSource audioSource;
        private Func<string, bool> send;
        private Reaction reaction;
        private int hitsLeft;
        private Coroutine recovery;
        private Vector3 push;
        private bool moving, staysFlipped;
        private float pushStartHeight;
        private Transform support;
        private Vector3 supportPoint;
        private Transform authoredBase;
        private Hp2.Preview.ToggleMover baseMover;
        private Vector3 baseOffset;
        private Quaternion baseRotation;
        private bool attached;
        private string actorClass;
        private bool LargeCrab => actorClass == "firecrablarge";
        private Dictionary<string,ActorProperties> patrolPoints;
        private string patrolTarget;
        private float patrolAt;
        private bool walking, openingContainer, dispensing;
        internal ContainerLoot ChestLoot => reaction == Reaction.Chest ? data.Loot : null;
        private int nextDrop;
        private float nextDropAt;
        private string[] contents;
        private CampaignState campaignState;
        private string candyKey;
        private int candyCycle;
        private long candyReadyTicks;
        private byte initialVulnerability;
        private bool candyRespawn;
        private float recoveryDue;
        private int recoveryStep;
        private Hp2.Preview.MapSavePoints health;
        private const float SnailUnit = .0254f;
        private const int SnailAwaitingLanding = 2;
        private enum SnailPhase { Patrol, Ram, RamPause, AboutFace, Retreat }
        private CharacterController playerBody;
        private AudioSource snailRamCue;
        private SnailTrailPool snailTrail;
        private SnailPhase snailPhase;
        private EctoplasmTargets[] snailEctoplasm;
        private static readonly bool VerifyScenes = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
        private int lastSnailEctoCount = -1;
        private float lastSnailGroundSpeed;
        private float nextContact, snailPatrolTime, snailPhaseTime, snailCutRelease;
        private Vector3 snailGoal, snailLastStep;
        private bool snailOverlapsHarry, snailCutHeld;
        private FireCrabVolley volley;
        private const float CrabUnit = .0254f;
        private const float CrabLedgeTrace = 35f * CrabUnit;
        private const float CrabLedgeVelocity = 5f * CrabUnit;
        private MeshCollider crabWorld;
        private Transform creatureBody;
        private Vector2 placedCrabCylinder, defaultCrabCylinder;
        private Vector3 crabLedgeDirection;
        private bool crabLedgeFall, crabHasEnteredLedgeFall;
        private float crabBackDuration;
        private ActorProperties crabDefaults;

        private bool SmallCrab => reaction == Reaction.Crab && !LargeCrab;

        [Serializable]
        private sealed class Snapshot
        {
            public Vector3 position, push, supportPoint, baseOffset;
            public Quaternion baseRotation;
            public bool hasAttachmentState, attached;
            public Quaternion rotation;
            public string patrol, supportPath;
            public bool active, opened, moving, flipped, walking, openingContainer, dispensing, hasContents;
            public int hits, recoveryStep, nextDrop;
            public string[] contents;
            public byte vulnerability;
            public float patrolWait, recoveryWait, pushHeight, nextDropWait;
            public SnailPhase snailPhase;
            public float snailDamageWait, snailPatrolTime, snailPhaseTime, snailCutWait;
            public Vector3 snailGoal, snailLastStep;
            public bool snailOverlapsHarry, snailCutHeld;
            public SnailTrailPool.SavedState snailTrail;
            public Vector2 crabCylinder;
            public Vector3 crabLedgeDirection;
            public bool crabLedgeFall, crabHasEnteredLedgeFall;
            public float crabBackDuration;
        }

        public string CaptureCheckpoint()
        {
            string supportPath = null;
            for (Transform node = support; node && node != transform.parent; node = node.parent)
                supportPath = supportPath == null ? node.name : node.name + "/" + supportPath;
            return JsonUtility.ToJson(new Snapshot {
                position = transform.position, rotation = transform.rotation, active = gameObject.activeSelf,
                hits = hitsLeft, opened = data.Opened, vulnerability = data.VulnerableToSpell,
                push = push, moving = moving, flipped = staysFlipped, walking = walking, pushHeight = pushStartHeight,
                supportPath = supportPath, supportPoint = supportPoint, patrol = patrolTarget,
                hasAttachmentState = true, attached = attached, baseOffset = baseOffset, baseRotation = baseRotation,
                patrolWait = Mathf.Max(0, patrolAt - Time.time), recoveryStep = recoveryStep,
                recoveryWait = Mathf.Max(0, recoveryDue - Time.time), openingContainer = openingContainer,
                dispensing = dispensing, nextDrop = nextDrop, nextDropWait = Mathf.Max(0f, nextDropAt - Time.time),
                hasContents = contents != null, contents = contents,
                snailPhase = snailPhase, snailDamageWait = Mathf.Max(0f, nextContact - Time.time),
                snailPatrolTime = snailPatrolTime, snailPhaseTime = snailPhaseTime,
                snailCutWait = Mathf.Max(0f, snailCutRelease - Time.time), snailGoal = snailGoal,
                snailLastStep = snailLastStep, snailOverlapsHarry = snailOverlapsHarry, snailCutHeld = snailCutHeld,
                snailTrail = snailTrail?.Capture(),
                crabCylinder = SmallCrab ? new Vector2(data.CollisionRadius, data.CollisionHeight) : default,
                crabLedgeDirection = crabLedgeDirection, crabLedgeFall = crabLedgeFall,
                crabHasEnteredLedgeFall = crabHasEnteredLedgeFall, crabBackDuration = crabBackDuration
            });
        }

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            if (snailRamCue) snailRamCue.Stop();
            StopAllCoroutines();
            recovery = null;
            transform.SetPositionAndRotation(saved.position, saved.rotation);
            data.Opened = saved.opened;
            data.VulnerableToSpell = saved.opened && (reaction is Reaction.Chest or Reaction.Cauldron)
                ? (byte)0 : saved.vulnerability;
            push = saved.push;
            moving = saved.moving;
            staysFlipped = saved.flipped;
            walking = saved.walking;
            if (SmallCrab)
            {
                ResizeCrabCylinder(saved.crabCylinder.x > 0f ? saved.crabCylinder : placedCrabCylinder);
                crabLedgeFall = saved.crabLedgeFall;
                crabHasEnteredLedgeFall = saved.crabHasEnteredLedgeFall;
                crabLedgeDirection = saved.crabLedgeDirection;
                crabBackDuration = saved.crabBackDuration;
            }
            pushStartHeight = saved.pushHeight;
            support = string.IsNullOrEmpty(saved.supportPath) ? null : transform.parent.Find(saved.supportPath);
            supportPoint = saved.supportPoint;
            if (authoredBase && saved.hasAttachmentState)
            {
                attached = saved.attached;
                baseOffset = saved.baseOffset;
                baseRotation = saved.baseRotation;
            }
            else if (authoredBase)
            {
                // Older books recorded floor contact and velocity but no explicit mover attachment.
                attached = !moving && (!support || support.IsChildOf(authoredBase)) &&
                    Vector3.ProjectOnPlane(saved.position - data.Position, Vector3.up).magnitude < data.CollisionRadius;
            }
            hitsLeft = saved.hits;
            patrolTarget = saved.patrol;
            patrolAt = Time.time + saved.patrolWait;
            recoveryStep = saved.recoveryStep;
            recoveryDue = Time.time + saved.recoveryWait;
            snailPhase = saved.snailPhase;
            nextContact = Time.time + saved.snailDamageWait;
            snailPatrolTime = saved.snailPatrolTime;
            snailPhaseTime = saved.snailPhaseTime;
            snailCutRelease = Time.time + saved.snailCutWait;
            snailGoal = saved.snailGoal;
            snailLastStep = saved.snailLastStep;
            snailOverlapsHarry = saved.snailOverlapsHarry;
            snailCutHeld = saved.snailCutHeld;
            openingContainer = saved.openingContainer;
            dispensing = saved.dispensing;
            nextDrop = saved.nextDrop;
            nextDropAt = Time.time + saved.nextDropWait;
            contents = saved.hasContents ? saved.contents : null;
            if (reaction == Reaction.Chest && candyRespawn)
                RestoreCandyState(saved.opened, saved.openingContainer, saved.dispensing);
            gameObject.SetActive(saved.active);
            snailTrail?.Restore(saved.snailTrail, saved.active && !moving && !staysFlipped && recoveryStep == 0);
            if (!saved.active) return;
            if (reaction == Reaction.Chest || reaction == Reaction.Cauldron)
            {
                bool chest = reaction == Reaction.Chest;
                if (openingContainer) StartCoroutine(ResumeOpening(chest));
                else if (dispensing) StartCoroutine(Empty(chest));
                else if (data.Opened) model.SetIdle(chest ? "End" : "tipped");
            }
            if (reaction == Reaction.Snail || reaction == Reaction.Crab)
            {
                model.SetSurfaceContact(!moving);
                if (recoveryStep > 0) Restart(ResumeRecovery());
                else if (staysFlipped || crabLedgeFall) model.SetIdle("onback");
            }
        }

        private CutsceneDirector director;

        internal bool Triggers(ActorProperties volume)
        {
            if (reaction != Reaction.Crab && reaction != Reaction.Snail) return false;
            if (!volume.CollideActors) return false;
            if (volume.TriggerType == 1 || volume.TriggerType == 3) return true;
            if (volume.TriggerType != 2 || (volume.MatchTag &&
                !string.Equals(volume.Tag,data.Event,StringComparison.OrdinalIgnoreCase))) return false;
            string type = volume.ClassProximityType?.ToLowerInvariant();
            return type == actorClass || type == "actor" || type == "pawn" || type == "hpawn" || type == "hchar" ||
                (reaction == Reaction.Crab && (type == "firecrab" || (!LargeCrab && type == "firecrabsmall"))) ||
                (reaction == Reaction.Snail && type == "orangesnail");
        }

        internal bool Inside(ActorProperties volume)
        {
            return isActiveAndEnabled && TriggerVolume.Overlaps(volume,transform.position,data.CollisionRadius,data.CollisionHeight);
        }


        internal static void Install(UnrealPackage map, Transform root, SpellInteraction spells,
            Func<string, bool> dispatch, Func<string, bool> dispatchWithoutInstigator, string stateAtLoad,
            CampaignState state, MapMoverAttachments moverAttachments)
        {
            var settings = new MapLightSettings(map);
            string mapName = System.IO.Path.GetFileNameWithoutExtension(map.Path);
            var pickups = MapBeanPickups.Install(map, root, state, settings, stateAtLoad, dispatch);
            var cards = WizardCardPickups.Install(map, root, state, settings, stateAtLoad, dispatch);
            var drops = new ContainerDrops(map, root, pickups, cards, state, stateAtLoad, dispatch);
            TriggeredItemSpawns.Install(map, root, drops, settings, stateAtLoad);
            GenericSpellSpawner.Install(map, root, spells, drops, settings, stateAtLoad, state, dispatch);
            PeevesEncounter.Install(map, root, spells, settings, stateAtLoad, dispatch);
            EctoplasmTargets.Install(map, root, spells, settings, stateAtLoad, dispatch, dispatchWithoutInstigator);
            var ectoplasm = root.GetComponentsInChildren<EctoplasmTargets>(true);
            var trailAssets = new Lazy<SnailTrailPool.Assets>(() => SnailTrailPool.Assets.Load(map, root));
            PotionIngredientPickup.Install(map, root, settings, stateAtLoad, state, dispatch);
            HealthPickup.Install(map, root, settings, stateAtLoad, state, dispatch);
            TentaculaMotion.Install(map, root, spells, settings, stateAtLoad);
            BowtruckleMotion.Install(map, root, spells, settings, stateAtLoad, drops);
            PixieAI.Install(map, root, spells, settings, stateAtLoad);
            SpikyPlantBehavior.Install(map, root, spells, settings, stateAtLoad);
            var soundSystem = root.GetComponent<MapSoundEffects>();
            var player = root.GetComponentInChildren<CharacterController>(true);
            var points = new Dictionary<string,ActorProperties>(StringComparer.OrdinalIgnoreCase);
            UnrealPackage fireCrabClasses = null;
            Dictionary<Transform, ActorProperties> firePawns = null, fireTriggers = null;
            foreach (var actor in LevelActors.InLevel(map))
                if (map.ClassName(actor) == "PatrolPoint") points[actor.Name] = ActorProperties.Read(map,actor);
            foreach (var actor in LevelActors.InLevel(map))
            {
                Reaction type;
                if (settings.IsSubclassOf(map, actor.ClassIndex, "chestbronze")) type = Reaction.Chest;
                else if (settings.IsSubclassOf(map, actor.ClassIndex, "bronzecauldron")) type = Reaction.Cauldron;
                else switch (map.ClassName(actor).ToLowerInvariant())
                {
                    case "horklumps":
                        HorklumpsPoison.Register(actor, root, spells, settings, stateAtLoad);
                        continue;
                    case "padlock": case "halohomora": type = Reaction.Lock; break;
                    case "orangesnail": case "orangesnailsp1": type = Reaction.Snail; break;
                    case "firecrablarge": case "firecrabsmall": case "firecrabsmallnofallcheck": case "firecrabsmallnostrafe": type = Reaction.Crab; break;
                    default: continue;
                }
                var data = settings.Read(actor).CloneLighting();
                if (!data.PresentIn(stateAtLoad)) continue;
                var placed = root.Find(actor.Name);
                if (!placed) continue;
                var model = placed.GetComponentInChildren<CharacterModel>(true);
                if (!model) continue;
                var obj = placed.gameObject.AddComponent<PlacedSpellTargets>();
                obj.model = model;
                obj.drops = drops;
                obj.data = data;
                obj.reaction = type;
                obj.initialVulnerability = data.VulnerableToSpell;
                obj.campaignState = state;
                if (type == Reaction.Chest)
                {
                    obj.candyRespawn = ContainerDrops.CanYieldBeans(data, true);
                    if (obj.candyRespawn)
                    {
                        obj.candyKey = CandyRegeneration.Key(mapName, actor.Name);
                        obj.InitializeCandy();
                    }
                }
                if (type == Reaction.Snail)
                {
                    obj.snailEctoplasm = ectoplasm;
                    if (trailAssets.Value != null)
                    {
                        obj.snailTrail = new SnailTrailPool(trailAssets.Value, root, actor.Name, obj.TouchSnailTrail);
                        obj.snailTrail.Begin();
                    }
                }
                obj.actorClass = map.ClassName(actor).ToLowerInvariant();
                if (type == Reaction.Crab || type == Reaction.Snail)
                {
                    obj.patrolPoints = points;
                    obj.patrolTarget = data.FirstPatrolPoint;
                    obj.authoredBase = moverAttachments ? moverAttachments.GetParent(actor) : null;
                    if (obj.authoredBase)
                    {
                        moverAttachments.DisableTransformFollow(actor);
                        obj.attached = true;
                        obj.baseMover = obj.authoredBase.GetComponent<Hp2.Preview.ToggleMover>();
                        obj.baseOffset = obj.authoredBase.InverseTransformPoint(placed.position);
                        obj.baseRotation = Quaternion.Inverse(obj.authoredBase.rotation) * placed.rotation;
                    }
                }
                obj.send = dispatch;
                obj.sounds = soundSystem;
                obj.player = player ? player.transform : null;
                obj.health = Hp2.Preview.MapSavePoints.Current;
                obj.hitsLeft = Math.Max(1, data.HitsToFlip);
                if (type == Reaction.Crab)
                {
                    fireCrabClasses ??= UnrealPackage.Open(System.IO.Path.Combine(
                        System.IO.Path.GetDirectoryName(map.Path), "../System/hgame.u"));
                    if (firePawns == null)
                    {
                        firePawns = new Dictionary<Transform, ActorProperties>();
                        fireTriggers = new Dictionary<Transform, ActorProperties>();
                        foreach (var possibleTarget in LevelActors.InLevel(map))
                        {
                            bool pawn = settings.IsSubclassOf(map, possibleTarget.ClassIndex, "HPawn");
                            if (!pawn && !settings.IsSubclassOf(map, possibleTarget.ClassIndex, "spellTrigger")) continue;
                            var target = root.Find(possibleTarget.Name);
                            if (!target) continue;
                            var properties = settings.Read(possibleTarget);
                            if (properties.PresentIn(stateAtLoad))
                                (pawn ? firePawns : fireTriggers)[target] = properties;
                        }
                    }
                    if (obj.SmallCrab)
                        obj.InitializeCrabLedge(root, settings.Resolve(map, actor.ClassIndex));
                    obj.volley = FireCrabVolley.Install(map, actor, fireCrabClasses, root, obj, model, data, obj.LargeCrab,
                        firePawns, fireTriggers);
                }
                if (type == Reaction.Crab || type == Reaction.Snail)
                {
                    model.SetIdle("Idle");
                    if (data.CollideActors && data.BlocksPlayers) obj.CreateBody();
                }
                if (type == Reaction.Chest) model.SetIdle(data.Opened ? "End" : "Start");
                if (type == Reaction.Cauldron && data.Opened) model.SetIdle("tipped");
                Func<Quaternion> hitRotation = moverAttachments && moverAttachments.GetParent(actor) ? () => placed.rotation : null;
                spells.Register(actor, data, obj.Hit, () => placed.position,
                    () => placed && placed.gameObject.activeInHierarchy && !data.Opened, hitRotation,
                    onUnmatchedPawnHit: type == Reaction.Snail ? obj.RepeatSnailStun : null,
                    onPoisonThrow: type == Reaction.Crab ? obj.HitByThrownPoison : null,
                    destroyedOnOpen: type == Reaction.Lock);
            }
        }

        private void CreateBody()
        {
            var body = new GameObject("Creature cylinder");
            body.layer = LayerMask.NameToLayer("Ignore Raycast");
            body.transform.SetParent(transform,false);
            body.transform.localScale = new Vector3(data.CollisionRadius*2,data.CollisionHeight,data.CollisionRadius*2) / transform.lossyScale.y;
            creatureBody = body.transform;
            var collider = body.AddComponent<MeshCollider>();
            collider.sharedMesh = Hp2.Preview.MapBlockers.CylinderMesh;
            collider.convex = true;
        }

        private AudioSource GetSoundSource()
        {
            if (!audioSource)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 1;
            }
            return audioSource;
        }

        private bool Sound(string name) => sounds && sounds.PlayAt(GetSoundSource(), name);

        private void ContainerSound(string cue)
        {
            const float defaultDistance = 1600f * .0254f;
            const float maximumDistanceSquared = defaultDistance * defaultDistance / 1.3f;
            if (!sounds || !player || (player.position - transform.position).sqrMagnitude >= maximumDistanceSquared)
                return;
            var source = GetSoundSource();
            source.maxDistance = defaultDistance;
            sounds.PlayAt(source, cue, 2f);
        }

        private void Update()
        {
            if (reaction == Reaction.Chest)
            {
                if (candyRespawn && candyReadyTicks > 0 && !openingContainer && !dispensing &&
                    CandyRegeneration.ReadyAt(candyReadyTicks) <= CandyRegeneration.NowUtc)
                    RestockCandy(true);
                return;
            }
            if (player == null && Hp2.Preview.MapSavePoints.Current != null)
                player = Hp2.Preview.MapSavePoints.Current.Player;
            if (health == null) health = Hp2.Preview.MapSavePoints.Current;
            if (reaction != Reaction.Snail) return;
            if (!playerBody && player) playerBody = player.GetComponent<CharacterController>();
            if (!director) director = GetComponentInParent<CutsceneDirector>();
            bool held = director && (director.PlayerCaptured || director.HoldsActor(data.CutName));
            if (held)
            {
                snailCutHeld = true;
                if (snailPhase == SnailPhase.Ram) BeginSnailPatrol();
            }
            else if (snailCutHeld)
            {
                snailCutHeld = false;
                snailCutRelease = Time.time + 3f;
            }
            bool canDamage = health && !held && Time.time >= snailCutRelease;
            if (canDamage && playerBody && playerBody.enabled && !staysFlipped && !moving && recoveryStep == 0)
                UpdateSnailBodyContact();
            if (this && isActiveAndEnabled)
                snailTrail?.Tick(transform.position, data.CollisionHeight, playerBody, canDamage);
        }

        private void UpdateSnailBodyContact()
        {
            var offset = playerBody.transform.TransformPoint(playerBody.center) - transform.position;
            float radius = data.CollisionRadius + playerBody.radius;
            bool overlap = Mathf.Abs(offset.y) <= data.CollisionHeight + playerBody.height * .5f &&
                offset.x * offset.x + offset.z * offset.z <= radius * radius;
            if (overlap && !snailOverlapsHarry && snailPhase != SnailPhase.AboutFace)
            {
                if (TrySnailDamage(snailPhase == SnailPhase.Ram ? data.SnailRamDamage : data.SnailBodyDamage))
                    sounds?.PlayAt(GetSoundSource(), "Critters_sfx.snail_ouch2", UnityEngine.Random.Range(.8f, 1f),
                        UnityEngine.Random.Range(.8f, 1.1f));
                if (!this || !isActiveAndEnabled) return;
                if (snailRamCue) snailRamCue.Stop();
                snailTrail?.End("body bump");
                snailTrail?.Begin();
                snailPhase = SnailPhase.AboutFace;
                snailGoal = transform.position - snailLastStep.normalized * (15f * SnailUnit);
            }
            snailOverlapsHarry = overlap;
        }

        private bool TrySnailDamage(int damage)
        {
            if (Time.time < nextContact || !health) return false;
            nextContact = Time.time + data.SnailDamageWait;
            health.Hurt(damage);
            return this && isActiveAndEnabled;
        }

        private void TouchSnailTrail()
        {
            if (!TrySnailDamage(snailTrail.Damage)) return;
            sounds?.PlaySpatial(transform.position, $"FootSteps.HAR_acid_burn{UnityEngine.Random.Range(1, 4)}",
                1600f * SnailUnit);
            if (VerifyScenes) Debug.Log($"Snail {name} trail touch raw={snailTrail.Damage}");
        }

        private void OnEnable()
        {
            if (!moving && !staysFlipped && recoveryStep == 0) snailTrail?.Begin();
        }

        private void OnDisable() => snailTrail?.End();
        private void OnDestroy() => snailTrail?.Dispose();

        private void BeginSnailPatrol()
        {
            if (snailRamCue) snailRamCue.Stop();
            snailTrail?.Begin();
            snailPhase = SnailPhase.Patrol;
            snailPatrolTime = 0f;
            walking = false;
        }

        private float SnailGroundSpeed(bool ram)
        {
            int contacts = 0;
            foreach (var blob in snailEctoplasm)
                if (blob && blob.OverlapsSnail(transform.position, data.CollisionRadius, data.CollisionHeight))
                    contacts++;

            float normalSpeed = ram ? data.SnailRamSpeed : data.SnailPatrolSpeed;
            float? ectoSpeed = ram ? data.SnailEctoRamSpeed : data.SnailEctoPatrolSpeed;
            float speed = contacts == 0 ? normalSpeed : ectoSpeed ?? normalSpeed;
            if (VerifyScenes && (contacts != lastSnailEctoCount || speed != lastSnailGroundSpeed))
            {
                Debug.Log($"Snail {name} ectoplasm contacts={contacts} mode={snailPhase} speed={speed:F2} UU/s");
                lastSnailEctoCount = contacts;
                lastSnailGroundSpeed = speed;
            }
            return speed;
        }

        // Returns false when the authored waypoint patrol should advance.
        private bool AdvanceSnail()
        {
            float dt = Time.fixedDeltaTime;
            if (snailPhase == SnailPhase.Patrol)
            {
                snailPatrolTime += dt;
                if (!playerBody || !data.SnailAllowsRam || snailPatrolTime < 3f || Time.time < snailCutRelease) return false;
                var target = playerBody.transform.TransformPoint(playerBody.center);
                var ray = target - transform.position;
                float distance = ray.magnitude - playerBody.radius;
                if (distance > .02f && Physics.Raycast(transform.position, ray.normalized, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
                snailPhase = SnailPhase.Ram;
                snailTrail?.Begin();
                snailGoal = target;
                if (sounds)
                {
                    if (!snailRamCue)
                    {
                        snailRamCue = gameObject.AddComponent<AudioSource>();
                        snailRamCue.playOnAwake = false;
                        snailRamCue.spatialBlend = 1f;
                    }
                    sounds.PlayControlled(snailRamCue, UnityEngine.Random.value < .5f ? "Critters_sfx.snail_attack_cry" :
                        "Critters_sfx.snail_warning_cry", UnityEngine.Random.Range(.8f, 1f),
                        UnityEngine.Random.Range(.8f, 1.1f), false);
                }
            }
            if (snailPhase == SnailPhase.RamPause)
            {
                if ((snailPhaseTime -= dt) <= 0f) BeginSnailPatrol();
                return true;
            }
            var gap = Vector3.ProjectOnPlane(snailGoal - transform.position, Vector3.up);
            float speed = SnailGroundSpeed(snailPhase == SnailPhase.Ram);
            float step = Mathf.Min(gap.magnitude, speed * SnailUnit * dt);
            if (step > .001f && TryFindPatrolFloor(gap.normalized, step, out var destination, out _))
            {
                snailLastStep = destination - transform.position;
                transform.position = destination;
                transform.rotation = Quaternion.LookRotation(gap);
                if (!walking)
                {
                    walking = true;
                    model.SetIdle(string.IsNullOrEmpty(data.WalkAnimName) ? "Walk" : data.WalkAnimName);
                }
                return true;
            }
            if (snailPhase == SnailPhase.AboutFace)
            {
                snailPhase = SnailPhase.Retreat;
                snailGoal = transform.position + snailLastStep.normalized *
                    (UnityEngine.Random.Range((float)data.SnailRetreatMin, data.SnailRetreatMax) * SnailUnit);
            }
            else if (snailPhase == SnailPhase.Ram && step <= .001f)
            {
                snailPhase = SnailPhase.RamPause;
                snailPhaseTime = .5f;
                model.SetIdle("Idle");
            }
            else BeginSnailPatrol();
            return true;
        }

        private bool RepeatSnailStun(byte spell) => spell == 22 && data.VulnerableToSpell == 13 && HitSpell(spell);

        private bool Hit(double now) => HitSpell(data.VulnerableToSpell);

        private void HitByThrownPoison()
        {
            hitsLeft = 1;
            if (SmallCrab) crabBackDuration = data.TimeOnBack * 4f;
            HitSpell(22);
        }

        private bool HitSpell(byte spell)
        {
            walking = false;
            switch (reaction)
            {
                case Reaction.Lock:
                    data.Opened = true;
                    if (!string.IsNullOrEmpty(data.Event) && data.Event != "None") send(data.Event);
                    gameObject.SetActive(false);
                    break;
                case Reaction.Chest:
                case Reaction.Cauldron:
                    bool chest = reaction == Reaction.Chest;
                    if (chest && (data.Opened || openingContainer || dispensing)) break;
                    openingContainer = true;
                    data.Opened = true;
                    data.VulnerableToSpell = 0;
                    ContainerSound(chest ? "General.wood_chest_open" : "General.cauldron_flip");
                    if (!model.PlaySequence(chest ? "Open" : "tipover",
                        onFinished: () => FinishOpening(chest), holdAtEnd: true))
                        FinishOpening(chest);
                    if (data.SpellCausesTrigger && !string.IsNullOrEmpty(data.Event) &&
                        !data.Event.Equals("None", StringComparison.OrdinalIgnoreCase))
                        send(data.Event);
                    break;
                case Reaction.Snail:
                    if (snailRamCue) snailRamCue.Stop();
                    int cry = UnityEngine.Random.Range(0, 4);
                    Sound(cry == 3 ? "Critters_sfx.snail_ouch2_A" :
                        "Critters_sfx.snail_ouch1_" + (char)('A' + cry));
                    if (spell == 13)
                    {
                        Push();
                        if (moving) recoveryStep = SnailAwaitingLanding;
                        model.PlaySequence("Idle");
                    }
                    else
                    {
                        // Stunned.Begin resets velocity even if a second bolt arrives during a push.
                        snailTrail?.End("Rictusempra");
                        push = Vector3.zero;
                        data.VulnerableToSpell = 13;
                        if (!model.PlaySequence("spin", onFinished: SetStunnedLoop))
                            SetStunnedLoop();
                        recoveryStep = 1;
                        recoveryDue = Time.time + Mathf.Max(model.SequenceDuration("spin"), data.StunDuration);
                        Restart(Recover());
                    }
                    break;
                case Reaction.Crab:
                    if (spell == 13) Push();
                    bool repeatLargeFlip = staysFlipped && LargeCrab && spell == 13;
                    bool repeatSmallFlip = staysFlipped && SmallCrab && !CrabOnLedge(transform.position);
                    if (staysFlipped && !repeatLargeFlip && !repeatSmallFlip) break;
                    if (repeatSmallFlip)
                    {
                        ResizeCrabCylinder(defaultCrabCylinder);
                        if (VerifyScenes)
                            Debug.Log($"Small crab {name} replayed {(spell == 13 ? "Flipendo" : "Rictusempra")} on supported floor");
                    }
                    if ((!LargeCrab || spell != 13) && --hitsLeft > 0)
                    {
                        if (!LargeCrab)
                        {
                            if (volley) volley.Recoil();
                            else model.PlaySequence("KnockBack", false, 1, 0, () => model.PlaySequence("Look"));
                        }
                    }
                    else
                    {
                        bool ouchPlayed = Sound("Critters_sfx.firecrab_ouch_" + (char)('A' + UnityEngine.Random.Range(0, 3)));
                        bool hitPlayed = Sound("Critters_sfx.firecrab_hit");
                        if (volley)
                        {
                            if (SmallCrab) volley.BeginSmallRecovery();
                            else volley.Interrupt();
                        }
                        if (SmallCrab)
                        {
                            crabLedgeFall = false;
                            if (model.IsPlayingSequence("flip2back") || model.IsPlayingSequence("onback"))
                                crabBackDuration = Mathf.Max(5f, Mathf.Max(crabBackDuration, data.TimeOnBack));
                            else
                            {
                                push = Vector3.zero;
                                pushStartHeight = transform.position.y;
                            }
                        }
                        staysFlipped = false;
                        data.VulnerableToSpell = 13;
                        recoveryStep = 1;
                        recoveryDue = Time.time + 1f;
                        if (repeatLargeFlip && VerifyScenes)
                            Debug.Log($"Crab repeat Flipendo {name} clip=flip2back ouch={ouchPlayed} hit={hitPlayed} time={Time.time:F3}");
                        Restart(Recover(traceRepeatLargeFlip: repeatLargeFlip && VerifyScenes));
                    }
                    break;
            }
            Debug.Log($"Spell {spell} hit {name} ({reaction})");
            return true;
        }

        private IEnumerator ResumeOpening(bool chest)
        {
            // The parent component restores before the child model in the checkpoint traversal.
            yield return null;
            if (openingContainer && !model.OnSequenceFinished(chest ? "Open" : "tipover", () => FinishOpening(chest)))
                FinishOpening(chest);
        }

        private void FinishOpening(bool chest)
        {
            if (!openingContainer) return;
            openingContainer = false;
            dispensing = true;
            StartCoroutine(Empty(chest));
        }

        private IEnumerator Empty(bool chest)
        {
            contents ??= drops.PlanContents(data, chest, chest && candyCycle > 0);
            yield return drops.Eject(transform, data, chest, ContainerSound, contents, nextDrop,
                Mathf.Max(0f, nextDropAt - Time.time), (index, interval) =>
                {
                    nextDrop = index;
                    nextDropAt = Time.time + interval;
                }, chest ? candyCycle : 0, chest && candyCycle > 0);
            dispensing = false;
            contents = null;
            model.SetIdle(chest ? "End" : "tipped");
            if (chest && candyRespawn) StartCandyCooldown();
        }

        private void InitializeCandy()
        {
            candyCycle = campaignState?.GetCandyGeneration(candyKey) ?? 0;
            candyReadyTicks = campaignState?.GetCandyReadyTicks(candyKey) ?? 0;
            if (candyReadyTicks > 0)
            {
                // Leave the expiry to Update/RestoreCandyState. A saved world snapshot
                // is applied after Install and still describes the depleted chest.
                data.Opened = true;
                data.VulnerableToSpell = 0;
            }
        }

        private void RestoreCandyState(bool opened, bool opening, bool dispensingNow)
        {
            candyCycle = campaignState?.GetCandyGeneration(candyKey) ?? 0;
            candyReadyTicks = campaignState?.GetCandyReadyTicks(candyKey) ?? 0;
            if (candyReadyTicks > 0)
            {
                if (CandyRegeneration.ReadyAt(candyReadyTicks) <= CandyRegeneration.NowUtc)
                    RestockCandy(false);
                else if (!opening && !dispensingNow)
                {
                    data.Opened = true;
                    data.VulnerableToSpell = 0;
                }
            }
            else if (opened && !opening && !dispensingNow)
            {
                // Older saves recorded an opened chest but had no respawn schedule.
                StartCandyCooldown();
            }
        }

        private void StartCandyCooldown()
        {
            if (!candyRespawn || campaignState == null || string.IsNullOrEmpty(candyKey)) return;
            candyReadyTicks = CandyRegeneration.Ticks(
                CandyRegeneration.NowUtc.AddSeconds(CandyRegeneration.CooldownSeconds));
            campaignState.SetCandyReadyTicks(candyKey, candyReadyTicks);
            Debug.Log($"Candy cooldown chest {name} cycle={candyCycle} seconds={CandyRegeneration.CooldownSeconds}");
        }

        private void RestockCandy(bool play)
        {
            candyReadyTicks = 0;
            candyCycle++;
            campaignState?.SetCandyGeneration(candyKey, candyCycle);
            campaignState?.SetCandyReadyTicks(candyKey, 0);
            data.Opened = false;
            data.VulnerableToSpell = initialVulnerability;
            openingContainer = false;
            dispensing = false;
            contents = null;
            nextDrop = 0;
            nextDropAt = 0f;
            model?.SetIdle("Start");
            if (play) Debug.Log($"Candy restock chest {name} cycle={candyCycle}");
        }

        private void Restart(IEnumerator next)
        {
            if (recovery != null) StopCoroutine(recovery);
            recovery = StartCoroutine(next);
        }

        private void SetStunnedLoop() => model.SetIdle("Stunned");

        private IEnumerator ResumeRecovery()
        {
            // The child CharacterModel restores after its owning actor.
            yield return null;
            if (reaction == Reaction.Snail)
            {
                // Older saves use the ordinary stun recovery step for a push and save its Idle clip.
                if (moving && model.IsPlayingSequence("Idle"))
                    recoveryStep = SnailAwaitingLanding;
                else if (!moving && recoveryStep == SnailAwaitingLanding)
                    recoveryStep = 1;

                if (recoveryStep != SnailAwaitingLanding &&
                    !model.OnSequenceFinished("spin", SetStunnedLoop, completeIfHeld: true) &&
                    !model.IsPlayingSequence("Stunned"))
                    SetStunnedLoop();
            }
            yield return Recover(recoveryStep);
        }

        private IEnumerator Recover(int restoredStep = 0, bool traceRepeatLargeFlip = false)
        {
            if (reaction == Reaction.Snail)
            {
                while (Time.time < recoveryDue) yield return null;
                if (recoveryStep == SnailAwaitingLanding &&
                    Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0)
                    Debug.Log($"Snail {name} stun expired during Flipendo push; waiting for landing");
                while (recoveryStep == SnailAwaitingLanding) yield return null;
                BeginSnailPatrol();
            }
            else
            {
                if (recoveryStep <= 1)
                {
                    if (restoredStep != 1 || !model.IsPlayingSequence("flip2back"))
                        model.PlaySequence("flip2back", holdAtEnd: true);
                    while (Time.time < recoveryDue) yield return null;
                    bool landingPlayed = !moving && Sound("Critters_sfx.SPI_large_LandOnBack");
                    if (traceRepeatLargeFlip)
                        Debug.Log($"Crab repeat Flipendo {name} landing={landingPlayed} airborne={moving} time={Time.time:F3}");
                    recoveryStep = 2;
                    recoveryDue = Time.time + 1f;
                }
                if (recoveryStep == 2)
                {
                    if (restoredStep == 2 && !model.IsPlayingSequence("flip2back") &&
                        model.PlaySequence("flip2back", holdAtEnd: true))
                        model.SeekNormalizedPhase(1f);
                    while (Time.time < recoveryDue) yield return null;
                    if (LargeCrab)
                    {
                        staysFlipped = true;
                        data.VulnerableToSpell = 13;
                        recoveryStep = 0;
                        recovery = null;
                        model.SetIdle("onback");
                        if (traceRepeatLargeFlip)
                            Debug.Log($"Crab repeat Flipendo {name} clip=onback time={Time.time:F3}");
                        yield break;
                    }
                    recoveryStep = 3;
                    recoveryDue = Time.time + Mathf.Max(data.TimeOnBack, crabBackDuration);
                }
                if (recoveryStep == 3)
                {
                    if (restoredStep != 3 || !model.IsPlayingSequence("onback")) model.SetIdle("onback");
                    while (Time.time < recoveryDue) yield return null;
                    recoveryStep = 4;
                    recoveryDue = Time.time + 1f;
                }
                if (recoveryStep == 4)
                {
                    if (restoredStep != 4 || !model.IsPlayingSequence("recover")) model.SetIdle("recover");
                    while (Time.time < recoveryDue) yield return null;
                    Sound("Critters_sfx.firecrab_ss_fcb_turn_01E");
                    hitsLeft = Math.Max(1, data.HitsToFlip);
                    data.VulnerableToSpell = 22;
                    recoveryStep = 5;
                    recoveryDue = Time.time + 1.1f;
                }
                if (recoveryStep == 5)
                {
                    while (Time.time < recoveryDue) yield return null;
                    if (!moving) Sound("Critters_sfx.SPI_large_LandOnBack");
                    recoveryStep = 6;
                    recoveryDue = Time.time + .5f;
                }
                if (recoveryStep == 6)
                {
                    while (Time.time < recoveryDue) yield return null;
                    model.PlaySequence("Look", holdAtEnd: true);
                    recoveryStep = 7;
                    recoveryDue = Time.time + model.SequenceDuration("Look");
                }
                while (Time.time < recoveryDue) yield return null;
            }
            data.VulnerableToSpell = 22;
            crabBackDuration = 0f;
            model.SetIdle("Idle");
            if (SmallCrab && volley) volley.FinishSmallRecovery();
            recoveryStep = 0;
            recovery = null;
        }

        private void Push()
        {
            if (!player || !data.FlipPushable) return;
            attached = false;
            support = null;
            pushStartHeight = transform.position.y;
            push = (transform.position - player.position).normalized * (data.FlipPushXY * .0254f * (staysFlipped && !LargeCrab ? .5f : 1f));
            push.y = data.FlipPushZ * .0254f * (staysFlipped && !LargeCrab ? .4f : 1f);
            model.SetSurfaceContact(false);
            snailTrail?.End("falling");
            moving = true;
        }

        internal bool StartPatrol(string tag,string destination)
        {
            if (patrolPoints==null || !string.Equals(tag,data.Tag,StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrEmpty(destination) || !patrolPoints.ContainsKey(destination)) return false;
            patrolTarget=destination;
            patrolAt=Time.time;
            walking=false;
            return true;
        }

        internal bool CanFire => !moving && !staysFlipped && !crabLedgeFall && recoveryStep == 0;
        internal void RestoreCrabRictusempraVulnerability() => data.VulnerableToSpell = 22;
        internal bool HasCrabBase => attached && authoredBase;
        internal void ResumeCrabPatrol() => walking = false;

        internal void FollowCrabBase()
        {
            if (attached && authoredBase)
                transform.SetPositionAndRotation(authoredBase.TransformPoint(baseOffset), authoredBase.rotation * baseRotation);
        }

        internal void FaceCrab(Quaternion rotation)
        {
            transform.rotation = rotation;
            if (attached && authoredBase) baseRotation = Quaternion.Inverse(authoredBase.rotation) * rotation;
        }

        internal void MoveCrabAlongFloor(Vector3 position, Transform floor)
        {
            transform.position = position;
            if (attached && authoredBase)
            {
                // The authored carrier may be separate from the bucket's collision surface.
                baseOffset = authoredBase.InverseTransformPoint(position);
                return;
            }
            support = floor;
            supportPoint = floor.InverseTransformPoint(position);
        }

        internal bool MoveCrabOnBase(Vector3 direction, float step, out RaycastHit contact)
        {
            if (!TryFindPatrolFloor(direction, step, out var destination, out contact)) return false;
            MoveCrabAlongFloor(destination, contact.transform);
            return true;
        }

        internal string DescribeCrabBaseStep(Vector3 direction, float step)
        {
            bool clear = TryFindPatrolFloor(direction, step, out var destination, out var contact);
            string collider = contact.collider ? contact.collider.transform.parent?.name + "/" + contact.collider.name : "none";
            return $"clear={clear} direction={direction:F3} destination={destination:F3} contact={collider} normal={contact.normal:F3}";
        }

        private void AdvancePatrol()
        {
            if (volley && volley.Busy) return;
            if (!director) director = GetComponentInParent<CutsceneDirector>();
            if (Time.time < patrolAt || (director && director.HoldsActor(data.CutName))) return;
            if (!patrolPoints.TryGetValue(patrolTarget,out var point))
            {
                patrolTarget = null;
                model.SetIdle("Idle");
                return;
            }
            Vector3 offset = point.Position - transform.position;
            Vector3 gap = Vector3.ProjectOnPlane(offset, Vector3.up);
            const float stepHeight = .635f;
            // A patrol marker on another floor cannot be reached by walking toward its projection.
            if (Mathf.Abs(offset.y) > gap.magnitude + stepHeight + data.CollisionHeight) return;
            if (attached && Mathf.Abs(offset.y) > stepHeight + data.CollisionHeight) return;
            float speed = reaction == Reaction.Snail ? SnailGroundSpeed(false) : data.GroundSpeed.GetValueOrDefault();
            float step = speed * .0254f * Time.fixedDeltaTime;
            if (gap.magnitude <= Mathf.Max(step,.0254f))
            {
                patrolTarget = point.NextPatrolName;
                patrolAt = Time.time + point.PatrolPause;
                if (point.PatrolPause > 0 || string.IsNullOrEmpty(patrolTarget)) { walking=false; model.SetIdle("Idle"); }
                return;
            }
            if (step <= 0) return;
            var direction = gap.normalized;
            if (!TryFindPatrolFloor(direction, step, out var destination, out var floor)) return;
            if (reaction == Reaction.Snail) snailLastStep = destination - transform.position;
            support = null;
            transform.position = destination;
            transform.rotation = Quaternion.LookRotation(direction);
            if (attached)
            {
                attached = floor.transform.IsChildOf(authoredBase);
                if (attached)
                {
                    baseOffset = authoredBase.InverseTransformPoint(destination);
                    baseRotation = Quaternion.Inverse(authoredBase.rotation) * transform.rotation;
                }
            }
            if (!walking)
            {
                model.SetIdle(string.IsNullOrEmpty(data.WalkAnimName) ? "Walk" : data.WalkAnimName);
                walking = true;
            }
        }

        private bool TryFindPatrolFloor(Vector3 direction, float step, out Vector3 destination, out RaycastHit floor)
        {
            const float stepHeight = .635f;
            destination = transform.position + direction * step;
            floor = default;
            float radius = Mathf.Min(data.CollisionRadius, data.CollisionHeight) * .9f;
            Vector3 from = transform.position + Vector3.up * (data.CollisionHeight * .25f);
            if (Physics.SphereCast(from, radius, direction, out floor, step,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            Vector3 foot = destination - Vector3.up * data.CollisionHeight;
            if (!Physics.Raycast(foot + Vector3.up * stepHeight, Vector3.down, out floor, stepHeight * 2f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || floor.normal.y < .7f) return false;
            destination.y = floor.point.y + data.CollisionHeight;
            return true;
        }

        private void FixedUpdate()
        {
            if (reaction != Reaction.Crab && reaction != Reaction.Snail) return;
            float dt = Time.fixedDeltaTime;
            if (!moving || (SmallCrab && (crabLedgeFall || recoveryStep > 0)))
            {
                if (!director) director = GetComponentInParent<CutsceneDirector>();
                if (director && director.HoldsActor(data.CutName)) return;
            }
            if (SmallCrab) AdvanceCrabLedge(dt);
            if (!moving)
            {
                if (attached)
                {
                    FollowCrabBase();
                    if ((!baseMover || !baseMover.Moving) && !string.IsNullOrEmpty(patrolTarget) && recovery == null && !staysFlipped)
                        AdvancePatrol();
                    return;
                }
                if (support)
                {
                    var position = transform.position;
                    position.y = support.TransformPoint(supportPoint).y;
                    transform.position = position;
                }
                if (Physics.Raycast(transform.position, Vector3.down, out var floor, data.CollisionHeight + .05f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && floor.normal.y > .5f)
                {
                    if (recovery == null && !staysFlipped && !crabLedgeFall &&
                        !(reaction == Reaction.Snail && AdvanceSnail()) &&
                        patrolPoints != null && !string.IsNullOrEmpty(patrolTarget)) AdvancePatrol();
                    return;
                }
                support = null;
                push = Vector3.zero;
                if (!crabLedgeFall) pushStartHeight = transform.position.y;
                moving = true;
                snailTrail?.End("falling");
                model.SetSurfaceContact(false);
            }
            if (crabLedgeFall)
            {
                var motion = GetComponentInParent<MapParticleEffects>()?.MotionWorld;
                push += (motion?.GravityAt(transform.position) ?? Vector3.down * (512f * CrabUnit)) * dt;
            }
            else push.y -= 950f * .0254f * dt;
            var nearest = MovePushedActor(push * dt);
            if (!nearest.collider) return;
            if (nearest.normal.y > .5f && push.y <= 0)
            {
                moving = false;
                support = nearest.transform;
                supportPoint = support.InverseTransformPoint(transform.position);
                model.SetSurfaceContact(true);
                if (reaction == Reaction.Snail && recoveryStep == 0 &&
                    (snailPhase == SnailPhase.Patrol || snailPhase == SnailPhase.Ram || snailPhase == SnailPhase.RamPause))
                    snailTrail?.Begin();
                if (reaction == Reaction.Snail && data.VulnerableToSpell == 13)
                {
                    Sound("Critters_sfx.snail_land");
                    if (recoveryStep == SnailAwaitingLanding)
                    {
                        recoveryStep = 1;
                        SetStunnedLoop();
                    }
                }
                if (reaction == Reaction.Crab && (data.VulnerableToSpell == 13 || recoveryStep > 0 || staysFlipped) &&
                    data.FallDistanceCheck && pushStartHeight - transform.position.y > 25f * CrabUnit)
                {
                    staysFlipped = true;
                    if (crabLedgeFall && VerifyScenes)
                        Debug.Log($"Small crab {name} stayed flipped after ledge fall at {transform.position:F3}");
                    crabLedgeFall = false;
                    recoveryStep = 0;
                    if (recovery != null) StopCoroutine(recovery);
                    recovery = null;
                    data.VulnerableToSpell = 13;
                    model.SetIdle("onback");
                }
            }
            else push = crabLedgeFall ? Vector3.zero : Vector3.ProjectOnPlane(push, nearest.normal);
        }

        private void InitializeCrabLedge(Transform root, ActorProperties defaults)
        {
            crabWorld = root.Find("Map geometry")?.GetComponent<MeshCollider>();
            crabDefaults = defaults;
            placedCrabCylinder = new Vector2(data.CollisionRadius, data.CollisionHeight);
            // All shipped small-crab classes inherit DrawScale=2 except the NoStrafe class (2.6).
            float defaultScale = actorClass == "firecrabsmallnostrafe" ? 2.6f : 2f;
            float scale = data.HasDrawScaleOverride ? data.DrawScale / defaultScale : 1f;
            defaultCrabCylinder = new Vector2(defaults.CollisionRadius, defaults.CollisionHeight) * scale;
        }

        private void ResizeCrabCylinder(Vector2 size)
        {
            data.CollisionRadius = size.x;
            data.CollisionHeight = size.y;
            if (creatureBody)
                creatureBody.localScale = new Vector3(size.x * 2f, size.y, size.x * 2f) / transform.lossyScale.y;
        }

        // Actor.FastTrace calls UModel.FastLineCheck on the level model, excluding mover and actor support.
        private bool CrabOnLedge(Vector3 origin) => crabWorld &&
            !crabWorld.Raycast(new Ray(origin, Vector3.down), out _, CrabLedgeTrace);

        private Vector3 CrabLedgeSteering()
        {
            var toHarry = player ? (player.position - transform.position).normalized : Vector3.forward;
            float planar = new Vector2(toHarry.x, toHarry.z).magnitude;
            Span<int> directions = stackalloc int[16];
            int supported = 0;
            for (int i = 1; i <= 16; i++)
                if (!CrabOnLedge(transform.position + CrabLedgeSample(planar, toHarry.y, i) * data.CollisionRadius))
                    directions[supported++] = i;
            if (supported <= 2) return Vector3.down;
            if (supported <= 9) return -CrabLedgeSample(planar, toHarry.y, directions[supported / 2]);
            return Vector3.zero;
        }

        private static Vector3 CrabLedgeSample(float planar, float height, int step)
        {
            float angle = step * (Mathf.PI / 8f);
            return new Vector3(planar * Mathf.Sin(angle), height, planar * Mathf.Cos(angle));
        }

        private void AdvanceCrabLedge(float dt)
        {
            if (!crabLedgeFall && recoveryStep > 0 && (!moving || push.sqrMagnitude <= CrabLedgeVelocity * CrabLedgeVelocity))
            {
                if (CrabOnLedge(transform.position))
                {
                    crabLedgeDirection = CrabLedgeSteering();
                    ResizeCrabCylinder(new Vector2(Mathf.Max(CrabUnit, data.CollisionRadius - 10f * CrabUnit), data.CollisionHeight));
                    if (crabHasEnteredLedgeFall) crabLedgeDirection = CrabLedgeSteering();
                    crabHasEnteredLedgeFall = crabLedgeFall = true;
                    pushStartHeight = transform.position.y;
                    attached = false;
                    support = null;
                    if (recovery != null) StopCoroutine(recovery);
                    recovery = null;
                    recoveryStep = 0;
                    model.SetIdle("onback");
                    if (VerifyScenes)
                        Debug.Log($"Small crab {name} entered FallOverLedge at {transform.position:F3} " +
                            $"direction={crabLedgeDirection:F3} radius={data.CollisionRadius:F3}");
                }
                else
                {
                    data.FlipPushXY = crabDefaults.FlipPushXY;
                    data.FlipPushZ = crabDefaults.FlipPushZ;
                }
            }
            if (crabLedgeFall) MoveCrabOverLedge(dt);
        }

        private void MoveCrabOverLedge(float dt)
        {
            // MoveSmooth spends the unused part of its step along the blocking surface.
            // Inset the sweep by the same skin used on contact so a resting floor supplies a real normal.
            const float slideSkin = .001f;
            var delta = crabLedgeDirection * (3f * data.GroundSpeed.GetValueOrDefault() * CrabUnit * dt);
            var first = MovePushedActor(delta, slideSkin);
            if (!first.collider) return;
            if (first.normal.y <= .5f) push = Vector3.zero;

            var slide = Vector3.ProjectOnPlane(delta, first.normal) * (1f - first.distance / delta.magnitude);
            if (Vector3.Dot(slide, delta) <= 0f) return;
            var second = MovePushedActor(slide, slideSkin);
            if (!second.collider) return;
            if (second.normal.y <= .5f) push = Vector3.zero;

            float unused = 1f - second.distance / slide.magnitude;
            if (Vector3.Dot(first.normal, second.normal) <= 0f)
            {
                // MoveSmooth's TwoWallAdjust follows the intersection at a corner.
                var edge = Vector3.Cross(first.normal, second.normal).normalized;
                slide = Vector3.Project(slide, edge) * unused;
                if (Vector3.Dot(slide, delta) < 0f) slide = -slide;
            }
            else
            {
                slide = Vector3.ProjectOnPlane(slide, second.normal) * unused;
                if (Vector3.Dot(slide, delta) <= 0f) return;
            }
            MovePushedActor(slide, slideSkin);
        }

        private RaycastHit MovePushedActor(Vector3 delta, float skin = 0f)
        {
            float travel = delta.magnitude;
            if (travel <= 0f) return default;
            var direction = delta / travel;
            float radius = Mathf.Min(data.CollisionRadius, data.CollisionHeight) * .95f;
            var vertical = Vector3.up * (data.CollisionHeight - radius);
            RaycastHit nearest = default;
            foreach (var hit in Physics.CapsuleCastAll(transform.position - vertical, transform.position + vertical,
                radius - skin, direction, travel + .005f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider is CharacterController || hit.collider.TryGetComponent<PlayerOnlyBlocker>(out _) ||
                    hit.transform.IsChildOf(transform) || !hit.transform.IsChildOf(transform.parent) || hit.distance > travel) continue;
                nearest = hit;
                travel = hit.distance;
            }
            transform.position += direction * Mathf.Max(0, travel - .001f);
            return nearest;
        }
    }
}
