using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Cutscenes;
using Hp2.Dialogue;
using Hp2.Geometry;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;
using NativeVector = System.Numerics.Vector3;

namespace Hp2.Spells
{
    public sealed partial class SpellInteraction : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        // SpellCursor.fLOS_Distance in the local HGame class defaults.
        private const float SightDistance = 512f * .0254f;
        private const string WandAnimationBone = "bip01 Spine1";
        private const string PlantKnockBackClip = "KnockBack";
        private static readonly bool TracePlantSpike = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
        internal bool ExtendedSight { get; set; }
        private enum HallwaySightState { Waiting, Active, Finished }
        private HallwaySightState hallwaySightState;
        private ActorProperties hallwaySightTrigger;
        private float Reach => ExtendedSight || hallwaySightState == HallwaySightState.Active ? 1000f * .0254f :
            movement && movement.SpongifyExtendedAim ? 1024f * .0254f : SightDistance;
        private const float WallTolerance = 5f * .0254f;
        private const float ProjectileImpactSoundRadius = 2000f * .0254f;

        private enum NativeContact { Pawn, SpellTrigger, GridMover, Other }

        private readonly List<Target> touchableSpellTriggers = new List<Target>();
        private CharacterController triggerPlayer;

        private sealed class Target
        {
            public ActorProperties Data, Gesture;
            public string Name;
            public Collider Brush;
            public Action<Ray> Bump;
            public Func<double, bool> OnHit;
            public Func<byte, bool> OnUnmatchedPawnHit;
            public Action OnPoisonThrow;
            public Func<Vector3> GetPosition;
            public Func<Quaternion> GetRotation;
            public Func<Pose> GetAttachedPose;
            public Func<bool> IsActive;
            public Func<bool> AcceptsHit;
            public NativeContact Contact;
            public bool BossRail, SuppressProjectileHitFx, DestroyedOnOpen;
            public GenericSpellSpawner Spawner;
            public byte VulnerableSpell => Spawner ? Spawner.VulnerableSpell : Data.VulnerableToSpell;

            public bool PassesThrough(byte spell) => Data.VulnerableToSpell == spell && AcceptsHit != null && !AcceptsHit();
            public Pose Pose => GetAttachedPose != null ? GetAttachedPose() : new Pose(
                GetPosition == null ? Data.Position : GetPosition(), GetRotation == null ? Data.Rotation : GetRotation());
            public Vector3 Position => Pose.position;
            public bool Available => !Spent && (IsActive == null || IsActive());
            public bool CanAcquire => Available && (Contact != NativeContact.SpellTrigger || Data.InitiallyActive);
            public Func<Vector3> PaintedMark;
            public Vector3 CursorOffsetAtTarget { get; private set; }
            public Vector3 CursorOffset
            {
                get => ToWorldOffset(CursorOffsetAtTarget);
                set => CursorOffsetAtTarget = GetAttachedPose == null ? value : Quaternion.Inverse(Pose.rotation) * value;
            }
            public Vector3 ToWorldOffset(Vector3 local) => GetAttachedPose == null ? local : Pose.rotation * local;
            public bool Spent, PlayerTouching;
            public double? LastHit;
        }

        // UClass defaults of baseSpell: eight seconds of flight, two-UU collision cylinder.
        private const float SpellLifetime = 8f;
        private const float SpellRadius = 2f * .0254f;
        private const float CloseHitDistance = 128f * .0254f;
        private const float ProjectileMaxSpeed = 2000f * .0254f;
        // Shipped hgame.harry's EyeHeight and BaseEyeHeight, and its
        // empty UpdateEyeHeight override, make this an actor-space offset.
        private const float WandCasterEyeHeight = 40.75f * .0254f;
        private static readonly bool TraceCutsceneSpells = Array.IndexOf(Environment.GetCommandLineArgs(), "--trace-cutscene-lines") >= 0;

        private sealed class Projectile
        {
            public byte Type;
            public Target Aim;
            public Vector3 Position, Direction, Velocity, Acceleration, TargetOffset;
            public double LastTime, Expires;
            public float Speed, Seek;
            public bool WorldSpaceTargetOffset, TraceFirstCutsceneStep, PlayerInstigated;
            public Collider OwnerBody;
            public Transform Visual;
        }

        private readonly List<Projectile> flying = new List<Projectile>();
        private Projectile lastWandProjectile;
        private BspWorld wandBsp;
        private MeshCollider wandWorldCollider;
        private MapParticleEffects spellParticles;
        private OriginalParticleEmitter wandAimParticles;
        private Music.MapSoundEffects impactSounds;
        public int FlyingCount => flying.Count;

        private readonly List<Target> targets = new List<Target>();

        private MapLightSettings actorSettings;
        private Camera eyes;
        private StandardFollowCamera follow;
        private PreviewMovement movement;
        private Func<string, bool> send;
        private CampaignState state;
        private PlayableHarryVisual playable;
        private enum WandPhase { Idle, Aiming, CastPending, Recovering, InterruptedCast }
        private WandPhase wandPhase;
        private bool aimButtonHeld;
        private bool canMoveWhileAiming;
        private XboxInputState xboxInput;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private int nextXboxProbeFrame;
#endif
        internal bool WandAimActive => wandPhase != WandPhase.Idle;
        internal bool WandCastInProgress => wandPhase == WandPhase.CastPending || wandPhase == WandPhase.Recovering;
        internal int WandLaunchCount { get; private set; }
        private bool ShowingAim => wandPhase == WandPhase.Aiming || wandPhase == WandPhase.CastPending;
        private bool WaitingForWandRelease => wandPhase == WandPhase.Aiming || wandPhase == WandPhase.InterruptedCast;
        private byte currentWandSpell;
        public bool ReplayInput { get; set; }
        private Target locked;
        private Vector3 glyphPosition;
        private byte glyphSpell;
        private bool glyphVisible, glyphFallback;
        private GnomeAI carriedGnome;
        private HorklumpsPoison carriedHorklump;
        internal GnomeHabitat Gnomes { get; private set; }
        internal bool CarryingGnome => carriedGnome;
        internal bool CarryingHorklump => carriedHorklump;

        internal bool ClaimHorklump(HorklumpsPoison mushroom, bool restoring = false)
        {
            if (carriedHorklump) return carriedHorklump == mushroom;
            if (carriedGnome || (imps && imps.IsCarrying)) return false;
            if (!restoring && (!CanUseWand || !AllowsPickupAnimation || movement.IsMounting || movement.MixingPotion ||
                movement.NpcAlarm || playable.UsingSword || playable.DrinkingPotion || (duel && duel.Active))) return false;
            carriedHorklump = mushroom;
            StopWandAim(finishPending: true);
            return true;
        }

        internal void ReleaseHorklump(HorklumpsPoison mushroom)
        {
            if (carriedHorklump == mushroom) carriedHorklump = null;
        }
        internal void ReleaseHorklumpCarry(string reason, bool cancelPickup = false)
        {
            var mushroom = carriedHorklump;
            if (mushroom && !mushroom.DropFromHarry(reason) && cancelPickup)
                mushroom.CancelPickup();
        }

        internal bool AllowsPickupAnimation => !PlantKnockBackActive &&
            (!playable || (!playable.EctoplasmJumpActive && !playable.DrinkingPotion));

        internal bool TryCarryGnome(GnomeAI gnome)
        {
            if ((!carriedGnome && !AllowsPickupAnimation) || (carriedGnome && carriedGnome != gnome) ||
                CarryingHorklump || (imps && imps.IsCarrying)) return false;
            carriedGnome = gnome;
            return true;
        }

        internal bool ReleaseGnome(GnomeAI gnome)
        {
            if (carriedGnome != gnome) return false;
            carriedGnome = null;
            return true;
        }
        private SpellVisuals visuals;
        private SpellObjectLumos lumos;
        private SpellCursorFx cursor;

        public void Register(PackageExport actor, ActorProperties properties, Func<double, bool> onHit,
            Func<Vector3> getPosition = null, Func<bool> isActive = null, Func<Quaternion> getRotation = null,
            bool suppressProjectileHitFx = false, Func<byte, bool> onUnmatchedPawnHit = null, Action onPoisonThrow = null,
            bool destroyedOnOpen = false)
        {
            targets.Add(new Target { Name = actor.Name, Data = properties, Gesture = actorSettings.Read(actor), OnHit = onHit,
                OnUnmatchedPawnHit = onUnmatchedPawnHit, OnPoisonThrow = onPoisonThrow,
                GetPosition = getPosition, GetRotation = getRotation, IsActive = isActive,
                SuppressProjectileHitFx = suppressProjectileHitFx, DestroyedOnOpen = destroyedOnOpen,
                Contact = ClassifyContact(actor), BossRail = actorSettings.IsSubclassOf(swordMap, actor.ClassIndex, "BossRailMove") });
        }

        internal void ApplyThrownPoison(Vector3 position)
        {
            const float radius = 100f * .0254f;
            // Sending an actor's spell handler can remove or add registered targets.
            foreach (var target in targets.ToArray())
            {
                if (target.Contact != NativeContact.Pawn || !target.Available ||
                    (target.OnPoisonThrow == null && (!target.Data.ThrownObjectDamage || target.Data.VulnerableToSpell == 0))) continue;
                float reach = radius + target.Data.CollisionRadius;
                if ((target.Position - position).sqrMagnitude >= reach * reach) continue;
                Vector3 center = target.Position;
                if (target.OnPoisonThrow != null) target.OnPoisonThrow();
                else if (target.AcceptsHit?.Invoke() == false || target.OnHit?.Invoke(Time.timeAsDouble) != true) continue;
                if (TraceWandAudio) Debug.Log($"HORK POISON hit={target.Name} position={center:F3} reach={reach:F3}");
            }
        }

        internal Action RegisterSpawned(string name, ActorProperties data, Func<double,bool> hit, Func<Vector3> position,
            Func<bool> active, Func<bool> acceptsHit = null)
        {
            var target = new Target { Name = name, Data = data, Gesture = data, OnHit = hit, GetPosition = position,
                IsActive = active, AcceptsHit = acceptsHit, Contact = NativeContact.Pawn };
            targets.Add(target);
            return () => targets.Remove(target);
        }

        internal Action RegisterSpawner(string name, ActorProperties data, GenericSpellSpawner spawner)
        {
            var target = new Target
            {
                Name = name, Data = data, Gesture = data, Spawner = spawner,
                GetPosition = () => spawner.transform.position, IsActive = () => spawner && spawner.isActiveAndEnabled,
                Contact = NativeContact.Pawn
            };
            targets.Add(target);
            return () => targets.Remove(target);
        }

        public void RegisterBrush(PackageExport actor, ActorProperties properties, Collider collider, Action<Ray> onHit,
            Func<bool> acceptsHit = null)
        {
            targets.Add(new Target { Name = actor.Name, Data = properties, Gesture = actorSettings.Read(actor), Brush = collider, Bump = onHit,
                GetPosition = () => collider.bounds.center, IsActive = () => collider && collider.enabled,
                AcceptsHit = acceptsHit, Contact = ClassifyContact(actor) });
        }

        private NativeContact ClassifyContact(PackageExport actor)
        {
            if (actorSettings.IsSubclassOf(swordMap, actor.ClassIndex, "HPawn")) return NativeContact.Pawn;
            if (actorSettings.IsSubclassOf(swordMap, actor.ClassIndex, "GridMover")) return NativeContact.GridMover;
            return NativeContact.Other;
        }

        public static SpellInteraction Install(UnrealPackage map, Transform root,
            Func<string, bool> dispatch, Func<string, bool> dispatchWithoutInstigator, CampaignState state, string stateAtLoad)
        {
            Hp2.Player.PlayerSettings.Load(Path.GetDirectoryName(Path.GetDirectoryName(map.Path)));
            var caster = root.gameObject.AddComponent<SpellInteraction>();
            caster.actorSettings = new MapLightSettings(map);
            caster.wandBsp = root.GetComponent<MapSceneContents>()?.Bsp;
            caster.wandWorldCollider = root.Find("Map geometry")?.GetComponent<MeshCollider>();
            caster.swordMap = map;
            caster.spellParticles = root.GetComponent<MapParticleEffects>();
            caster.impactSounds = root.GetComponent<Music.MapSoundEffects>();
            caster.send = dispatch;
            caster.playable = root.GetComponentInChildren<PlayableHarryVisual>(true);
            caster.state = state;

            caster.eyes = root.GetComponentInChildren<Camera>(true);
            caster.follow = caster.eyes ? caster.eyes.GetComponent<StandardFollowCamera>() : null;
            caster.movement = root.GetComponentInChildren<PreviewMovement>(true);
            caster.triggerPlayer = root.GetComponentInChildren<CharacterController>(true);
            if (caster.movement) caster.movement.SwordCaster = caster;
            caster.cursor = SpellCursorFx.Create(root, Path.GetDirectoryName(Path.GetDirectoryName(map.Path)),
                caster.impactSounds, caster.movement ? caster.movement.transform : null);
            var actors = LevelActors.InLevel(map);
            caster.hallwaySightTrigger = FindHallwaySightTrigger(map, actors, stateAtLoad);
            var attachments = root.GetComponent<MapMoverAttachments>();
            foreach (var actor in actors)
            {
                if (!map.ClassName(actor).Equals("spellTrigger", StringComparison.OrdinalIgnoreCase)) continue;
                var properties = ActorProperties.Read(map, actor);
                if (!properties.PresentIn(stateAtLoad)) continue;
                var target = new Target { Name = actor.Name, Data = properties, Gesture = caster.actorSettings.Read(actor),
                    Contact = NativeContact.SpellTrigger };
                if (properties.Tag == "SaveRon" && properties.Event == "RonFree")
                    target.PaintedMark = WillowSpellMark.Find(root);
                if (attachments && attachments.GetParent(actor))
                    target.GetAttachedPose = () => attachments.TryGetPose(actor, properties.Position, properties.Rotation,
                        out var position, out var rotation) ? new Pose(position, rotation) : new Pose(properties.Position, properties.Rotation);
                caster.targets.Add(target);
                if (properties.CollideActors) caster.touchableSpellTriggers.Add(target);
            }
            caster.visuals = new SpellVisuals(map, root, caster.spellParticles);
            PlacedSpellTargets.Install(map, root, caster, dispatch, dispatchWithoutInstigator, stateAtLoad, state, attachments);
            GridSpellMovers.Install(map, root, caster, stateAtLoad);
            var lightFixtures = root.GetComponent<LumosLightFixtures>();
            if (lightFixtures)
            {
                lightFixtures.BindVisuals(root, caster.spellParticles);
                lightFixtures.RegisterTargets(caster);
            }
            SpellObjectLumos.Install(map, root, caster, dispatch, stateAtLoad);
            caster.lumos = root.GetComponent<SpellObjectLumos>();
            caster.spongify = SpongifyPads.Install(map, root, caster, stateAtLoad);
            caster.Gnomes = new GnomeHabitat(map, root, caster.actorSettings, stateAtLoad, dispatch);
            caster.imps = ImpEncounters.Install(map,root,caster,caster.actorSettings,stateAtLoad,dispatch);
            caster.basilisk = BasiliskEncounter.Install(map,root,caster.actorSettings,dispatch);
            caster.aragog = AragogEncounter.Install(map,root,caster,caster.actorSettings,stateAtLoad,dispatch);
            if (!caster.aragog)
                caster.smallSpiders = SmallSpiderEncounter.Install(map, root, caster.actorSettings, stateAtLoad);
            caster.diffindo=DiffindoObstacles.Install(map,root,caster,dispatchWithoutInstigator,stateAtLoad);
            caster.forestSpiders=ForestSpiders.Install(map,root,caster,caster.actorSettings,stateAtLoad,dispatch);
            return caster;
        }

        private static ActorProperties FindHallwaySightTrigger(UnrealPackage map,
            IEnumerable<PackageExport> actors, string stateAtLoad)
        {
            var bossTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var actor in actors)
            {
                if (map.ClassName(actor) != "HallwayRunBoss") continue;
                var boss = ActorProperties.Read(map, actor);
                if (boss.PresentIn(stateAtLoad) && !string.IsNullOrEmpty(boss.Tag)) bossTags.Add(boss.Tag);
            }
            if (bossTags.Count == 0) return null;
            foreach (var actor in actors)
            {
                if (map.ClassName(actor) != "BossEncounterTrigger" ||
                    !TaggedDefaults.TryBool(map, actor, "bExtendedTargetting", out bool extended) || !extended) continue;
                var trigger = ActorProperties.Read(map, actor);
                if (trigger.PresentIn(stateAtLoad) && bossTags.Contains(trigger.Event)) return trigger;
            }
            return null;
        }

        private bool ReceiveHallwaySightTrigger(string tag)
        {
            if (hallwaySightTrigger == null) return false;
            if (string.Equals(tag, hallwaySightTrigger.Tag, StringComparison.OrdinalIgnoreCase))
            {
                // CutScene9 sends the encounter tag after releasing Harry. The cutscene
                // itself is not a player toucher, so the start does not forward the stop event.
                if (hallwaySightState == HallwaySightState.Waiting)
                {
                    hallwaySightState = HallwaySightState.Active;
                    if (TraceCutsceneSpells) Debug.Log($"Hallway targeting enabled by {tag}, reach 1000 UU");
                }
                return true;
            }
            if (!string.Equals(tag, hallwaySightTrigger.Event, StringComparison.OrdinalIgnoreCase)) return false;
            if (hallwaySightState == HallwaySightState.Active)
            {
                hallwaySightState = HallwaySightState.Finished;
                if (TraceCutsceneSpells) Debug.Log($"Hallway targeting ended by {tag}, reach 512 UU");
            }
            return true;
        }

        [Serializable] private sealed class TriggerState
        {
            public string name;
            public bool active, spent, projectileTarget, playerTouching;
            public double cooldown;
        }
        [Serializable] private sealed class TriggerSnapshot
        {
            public List<TriggerState> targets = new List<TriggerState>();
            public HallwaySightState hallwaySight;
            public bool ectoplasmSlowdownReleased;
        }

        public string CaptureCheckpoint()
        {
            var snapshot = new TriggerSnapshot {
                hallwaySight = hallwaySightState,
                ectoplasmSlowdownReleased = movement && movement.EctoplasmSlowdownReleased
            };
            foreach (var target in targets)
                snapshot.targets.Add(new TriggerState {
                    name = target.Name, active = target.Data.InitiallyActive, spent = target.Spent, projectileTarget = target.Data.ProjTarget,
                    playerTouching = target.PlayerTouching,
                    cooldown = target.LastHit.HasValue ? Math.Max(0, target.LastHit.Value +
                        target.Data.ReTriggerDelay - Time.timeAsDouble) : 0
                });
            return JsonUtility.ToJson(snapshot);
        }

        public void RestoreCheckpoint(string json)
        {
            StopWandAim();
            var snapshot = JsonUtility.FromJson<TriggerSnapshot>(json);
            if (movement) movement.RestoreEctoplasmSlowdownReleased(snapshot.ectoplasmSlowdownReleased);
            hallwaySightState = hallwaySightTrigger == null ? HallwaySightState.Waiting : snapshot.hallwaySight;
            var saved = new Dictionary<string, TriggerState>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in snapshot.targets) saved[row.name] = row;
            foreach (var target in targets)
            {
                if (!saved.TryGetValue(target.Name, out var row)) continue;
                target.Data.InitiallyActive = row.active;
                target.PlayerTouching = row.playerTouching;
                target.Data.ProjTarget = row.projectileTarget; target.Spent = row.spent;
                target.LastHit = row.cooldown > 0 ? (double?)(Time.timeAsDouble + row.cooldown -
                    target.Data.ReTriggerDelay) : null;
            }
        }

        public bool ReceiveTrigger(string tag)
        {
            bool handled = ReceiveHallwaySightTrigger(tag);
            foreach (var target in targets)
            {
                var p = target.Data;
                if (target.OnHit != null || target.Bump != null) continue;
                if (!string.Equals(p.Tag, tag, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(p.InitialState, "OtherTriggerToggles", StringComparison.OrdinalIgnoreCase))
                {
                    p.InitiallyActive = !p.InitiallyActive;
                    p.ProjTarget = !p.ProjTarget;
                }
                else if (string.Equals(p.InitialState, "OtherTriggerTurnsOn", StringComparison.OrdinalIgnoreCase))
                {
                    p.InitiallyActive = true;
                    p.ProjTarget = true;
                }
                else if (string.Equals(p.InitialState, "OtherTriggerTurnsOff", StringComparison.OrdinalIgnoreCase))
                {
                    p.InitiallyActive = false;
                    p.ProjTarget = false;
                }
                else continue;
                handled = true;
            }
            if (lumos) handled |= lumos.ReceiveTrigger(tag);
            if (spongify) handled |= spongify.Trigger(tag);
            if (imps) handled |= imps.Receive(tag);
            if (basilisk) handled |= basilisk.Receive(tag);
            if (aragog) handled |= aragog.Receive(tag);
            if (diffindo) handled |= diffindo.Receive(tag);
            if (forestSpiders) handled |= forestSpiders.Receive(tag);
            if (smallSpiders) handled |= smallSpiders.Receive(tag);
            foreach (var pixie in pixies) if (pixie) handled |= pixie.Receive(tag);
            return handled;
        }

        private SpongifyPads spongify;
        private ImpEncounters imps;
        private readonly List<PixieAI> pixies = new List<PixieAI>();
        internal void TrackPixie(PixieAI pixie) => pixies.Add(pixie);
        private BasiliskEncounter basilisk;
        private AragogEncounter aragog;
        private DiffindoObstacles diffindo;
        private ForestSpiders forestSpiders;
        private SmallSpiderEncounter smallSpiders;
        private DuelEncounter duel;
        private void Start() { duel=GetComponent<DuelEncounter>(); }

        private AudioSource wandCastAudio;
        private static readonly bool TraceWandAudio = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
        private bool announcedAim;
        private string announcedLock;
        private void Update()
        {
            if (Hp2.Player.CampaignPauseMenu.BlocksGameplayInput)
            {
                // Opening the in-game book calls Harry.StopAiming. The cast state's
                // EndState still dispatches a committed shot before clearing its lock.
                StopWandAim(finishPending: true);
                if (swordPhase != SwordPhase.Idle) FinishSwordCast();
                return;
            }
            Advance(Time.timeAsDouble);
            if (!CanUseWand) StopWandAim();
            else if (WandCastInProgress && !(WandAnimationChannel()?.HasOwnedChannel(WandAnimationBone, "Cast") ?? false))
                StopWandAim(finishPending: true);
            if (!ReplayInput) ReadPlayerInput();
            TickSwordCharge();
            if (ShowingAim && CanUseWand) UpdateWandLock();
            string lockName = locked != null ? locked.Name : null;
            if (WandAimActive != announcedAim || lockName != announcedLock)
            {
                announcedAim = WandAimActive;
                announcedLock = lockName;
                if (WandAimActive && eyes)
                    Debug.Log("CURSOR " + (lockName != null ? "locked " + lockName : "free") + " at " + eyes.transform.position.ToString("F2") + " -> " + eyes.transform.forward.ToString("F2"));
            }
            if (cursor && !DrawSwordSight()) cursor.StopSword();
        }

        private void UpdateSpellTriggerPlayerContacts()
        {
            if (!triggerPlayer || Hp2.Player.CampaignPauseMenu.BlocksGameplayInput) return;
            Vector3 center = triggerPlayer.transform.TransformPoint(triggerPlayer.center);
            foreach (var target in touchableSpellTriggers)
            {
                var pose = target.Pose;
                bool touching = triggerPlayer.enabled && target.Available && target.Data.CollideActors &&
                    TriggerVolume.Overlaps(target.Gesture, pose.position, pose.rotation, center,
                        triggerPlayer.radius, triggerPlayer.height * .5f);
                bool entered = touching && !target.PlayerTouching;
                target.PlayerTouching = touching;
                if (entered) ArmSpellTriggerByActorTouch(target, "Harry");
            }
        }

        internal void CheckHarrySpellTriggerMovement(Vector3 start, Vector3 end, Vector3 requested, CollisionFlags collisions)
        {
            if (!isActiveAndEnabled || start.Equals(end) || !triggerPlayer || !triggerPlayer.enabled ||
                Hp2.Player.CampaignPauseMenu.BlocksGameplayInput) return;
            bool canSweep = CanSweepSpellTriggerMovement(requested, end - start, collisions);
            float radius = triggerPlayer.radius, halfHeight = triggerPlayer.height * .5f;
            foreach (var target in touchableSpellTriggers)
            {
                if (!target.Available || !target.Data.CollideActors) continue;
                var pose = target.Pose;
                bool startedInside = TriggerVolume.Overlaps(target.Gesture, pose.position, pose.rotation,
                    start, radius, halfHeight);
                bool endedInside = TriggerVolume.Overlaps(target.Gesture, pose.position, pose.rotation,
                    end, radius, halfHeight);
                // Leave stationary overlaps to the existing late update. A real
                // movement can enter and leave in two steps before that update.
                if (startedInside && endedInside) continue;
                target.PlayerTouching = endedInside;
                if (target.Data.InitiallyActive || startedInside) continue;
                if (!endedInside && (!canSweep ||
                    !TriggerVolume.Crosses(target.Gesture, pose, start, end, radius, halfHeight))) continue;
                ArmSpellTriggerByActorTouch(target, "Harry", TraceWandAudio
                    ? FormattableString.Invariant($" within movement {start:F7} -> {end:F7}") : "");
            }
        }

        internal void CheckCylinderSpellTriggerMovement(ActorProperties actor, string actorName,
            Vector3 start, Vector3 end)
        {
            if (!isActiveAndEnabled || !actor.CollideActors || actor.CollideType != 0 || start.Equals(end) ||
                Hp2.Player.CampaignPauseMenu.BlocksGameplayInput) return;
            float radius = actor.CollisionRadius, halfHeight = actor.CollisionHeight;
            foreach (var target in touchableSpellTriggers)
            {
                if (target.Data.InitiallyActive || !target.Available || !target.Data.CollideActors) continue;
                var pose = target.Pose;
                if (TriggerVolume.Overlaps(target.Gesture, pose.position, pose.rotation, start, radius, halfHeight))
                    continue;
                if (!TriggerVolume.Overlaps(target.Gesture, pose.position, pose.rotation, end, radius, halfHeight) &&
                    !TriggerVolume.Crosses(target.Gesture, pose, start, end, radius, halfHeight)) continue;
                ArmSpellTriggerByActorTouch(target, actorName, TraceWandAudio
                    ? FormattableString.Invariant($" within movement {start:F7} -> {end:F7}") : "");
            }
        }

        private static bool CanSweepSpellTriggerMovement(Vector3 requested, Vector3 travelled, CollisionFlags collisions)
        {
            if ((collisions & (CollisionFlags.Sides | CollisionFlags.Above)) == 0) return true;

            // PhysX can report Above and Below together even when a grounded
            // move travels its full horizontal distance. Retain that straight chord
            // and reject a path that lost planar motion or deflected vertically.
            const float tolerance = .0001f;
            Vector2 horizontalError = new Vector2(travelled.x - requested.x, travelled.z - requested.z);
            if (horizontalError.sqrMagnitude > tolerance * tolerance) return false;
            if (Mathf.Abs(travelled.y - requested.y) <= tolerance) return true;
            return (collisions & CollisionFlags.Below) != 0 && requested.y < 0f &&
                travelled.y >= requested.y - tolerance && travelled.y <= tolerance;
        }

        private static void ArmSpellTriggerByActorTouch(Target target, string actorName, string crossing = "")
        {
            if (target.Data.InitiallyActive) return;
            // spellTrigger.IsRelevant arms on a non-spell Touch. Both relevance
            // checks reject that actor, so only a later matching spell fires Event.
            target.Data.InitiallyActive = true;
            if (TraceWandAudio) Debug.Log($"Spell trigger {target.Name} armed by {actorName} touch{crossing}");
        }

        private void LateUpdate()
        {
            UpdateSpellTriggerPlayerContacts();
            if (visuals == null) return;
            bool drawGlyph = ShowingAim && glyphVisible && eyes && eyes.isActiveAndEnabled;
            glyphFallback = drawGlyph && !visuals.ShowGlyph(glyphSpell, glyphPosition, eyes);
            if (!drawGlyph) visuals.HideGlyph();
        }

        private bool CanUseWand => movement && movement.enabled && !movement.PickingIngredient &&
            eyes && playable && playable.Model && state != null && state.Health > 0;

        private CutsceneBoneAnimation WandAnimationChannel() =>
            playable && playable.Model ? playable.Model.GetComponent<CutsceneBoneAnimation>() : null;

        private void ReadPlayerInput()
        {
            bool mousePress = Input.GetMouseButtonDown(0);
            bool mouseRelease = Input.GetMouseButtonUp(0);
            if ((duel && duel.Active) || (playable && playable.UsingSword))
            {
                aimButtonHeld = false;
                ApplyInput(mousePress, mouseRelease);
                return;
            }

            xboxInput = ReadXboxInput();
            // WinDrv removes the first 30 trigger units and scales the remaining 225.
            // The original Button and AltFire threshold is 0.25, crossed at byte 87.
            bool triggerHeld = xboxInput.RightTrigger >= 87;
            bool held = Input.GetMouseButton(0) || Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) || triggerHeld;
            canMoveWhileAiming = Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
            bool press = triggerHeld ||
                (!aimButtonHeld && (mousePress || Input.GetKeyDown(KeyCode.LeftAlt) || Input.GetKeyDown(KeyCode.RightAlt)));
            bool release = !held && (aimButtonHeld || WaitingForWandRelease ||
                (press && (mouseRelease || Input.GetKeyUp(KeyCode.LeftAlt) || Input.GetKeyUp(KeyCode.RightAlt))));
            aimButtonHeld = held;
            ApplyInput(press, release);
        }

        internal bool TryReadWandLook(out float baseY)
        {
            baseY = 0f;
            if (!Hp2.Player.PlayerSettings.KeyboardLook || wandPhase != WandPhase.Aiming ||
                !aimButtonHeld || canMoveWhileAiming) return false;

            // DefUser's first MoveForward/MoveBackward aliases feed aBaseY.
            // Native held key axes become Speed * 20 after UInput normalizes the frame.
            const float keyboardAxis = 300f * 20f;
            if (Input.GetKey(KeyCode.W)) baseY += keyboardAxis;
            if (Input.GetKey(KeyCode.UpArrow)) baseY += keyboardAxis;
            if (Input.GetKey(KeyCode.S)) baseY -= keyboardAxis;
            if (Input.GetKey(KeyCode.DownArrow)) baseY -= keyboardAxis;

            float x = xboxInput.LeftStickX, y = xboxInput.LeftStickY;
            const float stickMaximum = 32767f, stickDeadZone = 7849f;
            float strength = Mathf.Max(0f, Mathf.Sqrt(x * x + y * y) - stickDeadZone) /
                (stickMaximum - stickDeadZone);
            baseY += 50f * strength * y / stickMaximum;
            return true;
        }

        [StructLayout(LayoutKind.Explicit, Size = 16)]
        private struct XboxInputState
        {
            [FieldOffset(7)] public byte RightTrigger;
            [FieldOffset(8)] public short LeftStickX;
            [FieldOffset(10)] public short LeftStickY;
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [DllImport("xinput9_1_0.dll", ExactSpelling = true)]
        private static extern uint XInputGetState(uint player, out XboxInputState state);
#endif

        private XboxInputState ReadXboxInput()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            int frame = Time.frameCount;
            if (Application.isFocused && Hp2.Player.PlayerSettings.UseXInput && frame >= nextXboxProbeFrame)
            {
                if (XInputGetState(0, out var state) == 0) return state;
                nextXboxProbeFrame = frame + 25;
            }
#endif
            return default;
        }

        public void ApplyInput(bool press, bool release)
        {
            if (Hp2.Player.CampaignPauseMenu.BlocksGameplayInput)
            {
                StopWandAim(finishPending: true);
                return;
            }
            if (duel && duel.Active)
            {
                StopWandAim();
                duel.ApplyInput(press, release);
                return;
            }

            if (!CanUseWand)
            {
                StopWandAim();
                CancelSwordCharge();
                return;
            }
            // stateCutIdle ignores new aim commands while the watcher speaks but
            // leaves an existing SpellCursor and the animation channel active.
            if (movement.NpcAlarm || playable.DrinkingPotion) return;
            if ((carriedGnome && carriedGnome.CarryInput(press)) || (imps && imps.CarryInput(press)) ||
                (carriedHorklump && carriedHorklump.CarryInput(press)))
            {
                StopWandAim();
                return;
            }
            if (playable && playable.UsingSword)
            {
                StopWandAim();
                ApplySwordInput(press, release);
                return;
            }

            // Climbing and brewing skip the ordinary walking aim input.
            // An active cursor and a committed cast can continue ticking.
            if (movement.IsMounting || movement.MixingPotion) return;

            // AltFire starts aiming; only a later cursor tick can acquire a target.
            if (press && wandPhase == WandPhase.Idle && playable.TryWandTip(out var tip))
            {
                wandPhase = WandPhase.Aiming;
                StartWandAimParticles(tip);
                if (cursor) cursor.StartAimAudio();
                playable.Model.PlayBoneSequence(WandAnimationBone, "CastAim", true, 1f, .2f, null);
            }
            if (!release || PlantKnockBackActive) return;
            if (wandPhase == WandPhase.Aiming) CommitWandRelease();
            else if (wandPhase == WandPhase.InterruptedCast) StopWandAim(blendToIdle: true);
        }

        private bool PlantKnockBackActive =>
            WandAnimationChannel()?.HasOwnedChannel(WandAnimationBone, PlantKnockBackClip) == true;

        internal void ReactToOrdinaryWandDamage()
        {
            bool interruptedCast = WandCastInProgress;
            if ((!interruptedCast && wandPhase != WandPhase.Aiming) || !CanUseWand || PlantKnockBackActive ||
                (duel && duel.Active) || playable.UsingSword || playable.InEctoplasm ||
                playable.EctoplasmJumpActive || carriedGnome || (imps && imps.IsCarrying))
                return;

            if (interruptedCast)
            {
                // stateCast.EndState casts before KnockBack replaces the animation channel.
                DispatchWandCast();
                if (!isActiveAndEnabled || !CanUseWand || wandPhase != WandPhase.Recovering) return;
            }

            bool started = playable.Model.PlayBoneSequence(WandAnimationBone, PlantKnockBackClip,
                false, 1f, .3f, FinishPlantKnockBack);
            if (started && interruptedCast) wandPhase = WandPhase.InterruptedCast;
        }

        internal void ReactToPlantSpike()
        {
            if (!playable || !playable.Model) return;
            // KnockBack is combined with locomotion on Harry's ordinary animation channel.
            // An existing knockback plays to completion, but each spike still makes a hurt sound.
            bool started = false;
            if (!PlantKnockBackActive && !(duel && duel.Active) && !carriedGnome && !carriedHorklump && !(imps && imps.IsCarrying))
            {
                bool interruptedCast = WandCastInProgress;
                if (interruptedCast)
                {
                    // stateCast.EndState offers the committed cast before KnockBack takes the channel.
                    DispatchWandCast();
                    if (!isActiveAndEnabled || !CanUseWand) return;
                }
                started = playable.Model.PlayBoneSequence(WandAnimationBone, PlantKnockBackClip,
                    false, 1f, .3f, FinishPlantKnockBack);
                // Harry.Cast turns the cursor off but leaves bIsAiming set until release.
                if (started && interruptedCast) wandPhase = WandPhase.InterruptedCast;
            }

            string cue = PlayableHarryVisual.PickHurtEmote(playable.GoyleAppearance);
            if (impactSounds && !impactSounds.PlayActorTalk(playable.gameObject, cue, 1f, this, spatial: false)) cue = null;
            if (TracePlantSpike)
                Debug.Log($"SPIKE FEEDBACK knockBack={started} cue={(impactSounds ? cue ?? "-" : "-")}");
        }

        internal void ReactToProjectileImpact(int healthDamage)
        {
            if (!playable || !playable.Model) return;
            var ectoplasm = playable.GetComponent<EctoplasmContactAudio>();
            bool playHurtEmote = !playable.InEctoplasm || !ectoplasm || ectoplasm.AllowHurtEmote();
            bool dropped = (carriedGnome && carriedGnome.DropFromHarryDamage()) ||
                (imps && imps.DropFromHarryDamage()) ||
                (carriedHorklump && carriedHorklump.DropFromHarry("damage"));
            bool started = false;
            if (!PlantKnockBackActive && !playable.InEctoplasm && !playable.EctoplasmJumpActive)
            {
                // KnockBack exits the pickup animation before its delayed attach.
                if (carriedGnome) carriedGnome.CancelPickupForProjectileImpact();
                if (imps) imps.CancelPickupForProjectileImpact();
                if (carriedHorklump) carriedHorklump.CancelPickup();
                bool interruptedCast = WandCastInProgress;
                if (playable.UsingSword)
                {
                    InterruptSwordCharge();
                    CancelSwordCharge();
                }
                else if (interruptedCast) DispatchWandCast();
                if (!isActiveAndEnabled || !playable || !playable.Model) return;
                started = playable.Model.PlayBoneSequence(WandAnimationBone, PlantKnockBackClip,
                    false, 1f, .3f, FinishPlantKnockBack);
                if (started && interruptedCast) wandPhase = WandPhase.InterruptedCast;
            }

            string cue = playHurtEmote ? PlayableHarryVisual.PickHurtEmote(playable.GoyleAppearance) : null;
            if (cue != null && (!impactSounds || !impactSounds.PlayActorTalk(playable.gameObject, cue, 1f, this, spatial: false)))
                cue = null;
            if (TracePlantSpike)
                Debug.Log($"PROJECTILE HURT damage={healthDamage} knockBack={started} drop={dropped} cue={cue ?? "-"}");
        }

        private void FinishPlantKnockBack()
        {
            WandAnimationChannel()?.StopOwnedChannel(WandAnimationBone, PlantKnockBackClip);
            if (WaitingForWandRelease && CanUseWand)
                playable.Model.PlayBoneSequence(WandAnimationBone, "CastAim", true, 1f, .2f, null);
        }

        private void StartWandAimParticles(Vector3 tip)
        {
            if (wandAimParticles) Destroy(wandAimParticles.gameObject);
            wandAimParticles = null;
            if (!spellParticles) return;
            // BaseWand.StartChargingSpell(false) uses the default effect for every ordinary spell.
            var source = spellParticles.CreateCampaignSpellEmitter("Skurge_fly", tip, null);
            if (!source) return;
            wandAimParticles = source.GetComponent<OriginalParticleEmitter>();
            wandAimParticles.FollowWandTip(WandAimTip);
        }

        private Vector3? WandAimTip() => ShowingAim && (!duel || !duel.Active) &&
            playable && !playable.UsingSword && playable.TryWandTip(out var tip) ? tip : null;

        private bool CommitWandRelease()
        {
            if (wandPhase != WandPhase.Aiming) return false;
            if (cursor) cursor.StopAimAudio();
            if (locked == null)
            {
                StopWandAim(blendToIdle: true);
                if (movement) movement.ReleaseEctoplasmSlowdown();
                return false;
            }

            wandPhase = WandPhase.CastPending;
            if (!playable.Model.PlayBoneSequence(WandAnimationBone, "Cast", false, 2f, .1f,
                () => FinishWandCast(blendToIdle: true), notify: OnWandCastNotify))
                FinishWandCast();
            return true;
        }

        internal bool CommitTrackedReplayCast(string target)
        {
            return ReplayInput && locked != null && string.Equals(locked.Name, target, StringComparison.Ordinal) &&
                CommitWandRelease();
        }

        private void UpdateWandLock()
        {
            bool wasLocked = locked != null;
            var picked = PickFromCamera(out var contact, out bool directContact, out var seekingOrigin, out bool seekingContact);
            if (picked != null)
            {
                bool changed = picked != locked;
                locked = picked;
                if (cursor)
                {
                    var pose = locked.Pose;
                    var origin = wasLocked ? pose.position : seekingOrigin;
                    cursor.Lock(origin, pose.rotation, LockSparkleSource(locked.Gesture), !wasLocked, changed);
                }
                locked.CursorOffset = contact - locked.Position;
                if (changed)
                {
                    glyphSpell = locked.VulnerableSpell;
                    SelectOrdinaryWandSpell(glyphSpell);
                    glyphPosition = locked.Gesture.HorizontalGesture ? GestureHome(locked) : contact;
                    if (!directContact && !locked.Gesture.HorizontalGesture) HideWandGlyph();
                }
                // The seeking tick stores the lock and assigns the texture. The
                // following locked tick can reveal the existing hidden sprite.
                if (!wasLocked) return;
            }
            else if (locked == null || !CanRetainWandLock(locked))
            {
                locked = null;
                HideWandGlyph();
                if (cursor) cursor.Seek(seekingOrigin, seekingContact);
                return;
            }
            else if (cursor)
            {
                var pose = locked.Pose;
                cursor.Lock(pose.position, pose.rotation, LockSparkleSource(locked.Gesture), false, false);
            }

            if (locked.Gesture.HorizontalGesture)
            {
                glyphPosition = GestureHome(locked);
                glyphVisible = true;
                return;
            }

            // A retained nonhorizontal mark can move without a hit, but only a ray contact reveals it.
            if (directContact)
            {
                glyphPosition = glyphVisible ? glyphPosition + (contact - glyphPosition) * (10f * Time.deltaTime) : contact;
                glyphVisible = true;
            }
            else
            {
                Vector3 home = GestureHome(locked);
                glyphPosition += (home - glyphPosition) * (8f * Time.deltaTime);
            }
            if (directContact || picked == null)
                locked.CursorOffset = glyphPosition - locked.Position;
        }

        private static Vector3 LockSparkleSource(ActorProperties target)
        {
            float width = target.CollideType < 2 || target.CollisionWidth == 0 ? target.CollisionRadius : target.CollisionWidth;
            // EmitParticles supplies SourceHeight, SourceWidth, SourceDepth to original X, Y, Z.
            return new Vector3(width, target.CollisionRadius, target.CollisionHeight) * (2.2f * target.GestureSize);
        }

        private Vector3 GestureHome(Target target)
        {
            var gesture = target.Gesture;
            float halfWidth = gesture.CollideType < 2 || gesture.CollisionWidth == 0 ? gesture.CollisionRadius :
                Mathf.Min(gesture.CollisionRadius, gesture.CollisionWidth);
            float distance = 1.1f * halfWidth * gesture.GestureSize + .0508f + gesture.GestureDistance;
            var direction = gesture.HorizontalGesture ? -movement.transform.forward : (movement.transform.position - target.Position).normalized;
            return target.Position + gesture.GestureCenter + direction * distance;
        }

        private void HideWandGlyph()
        {
            glyphVisible = glyphFallback = false;
            visuals?.HideGlyph();
        }

        private bool CanRetainWandLock(Target target)
        {
            if (target.Spent || !targets.Contains(target)) return false;
            Vector3 direction = target.Position - eyes.transform.position;
            float max = Reach * 1.25f;
            if (direction.sqrMagnitude > max * max) return false;
            if (target.Data.HitJustFromFront && Vector3.Dot(eyes.transform.forward, target.Pose.rotation * Vector3.forward) >= 0f)
                return false;
            Vector3 yawForward = Vector3.ProjectOnPlane(eyes.transform.forward, Vector3.up);
            // Native CanCameraSeeYouInFOV requires the target to pass both yaw planes.
            return Vector3.Dot(Quaternion.AngleAxis(-60f, Vector3.up) * yawForward, direction) > 0f &&
                Vector3.Dot(Quaternion.AngleAxis(60f, Vector3.up) * yawForward, direction) > 0f;
        }

        private void OnWandCastNotify(string name)
        {
            if (name.Equals("Cast", StringComparison.OrdinalIgnoreCase)) DispatchWandCast();
        }

        private void SelectOrdinaryWandSpell(byte type)
        {
            // SPELL_None maps to a null class. The normal spell book leaves the last class selected.
            if (type == 0 ? state.SpellBookCheckBypassed : state.CanCastWandSpell(type))
                currentWandSpell = type;
        }

        private void DispatchWandCast()
        {
            if (wandPhase != WandPhase.CastPending) return;
            wandPhase = WandPhase.Recovering;
            if (wandAimParticles) wandAimParticles.Shutdown();
            var target = locked;
            locked = null;
            HideWandGlyph();
            if (cursor) cursor.StopWand();
            if (aragog) aragog.ReleaseWebSlowdown();
            if (CanUseWand && target != null && !target.Spent && targets.Contains(target) &&
                playable.TryWandLaunchSocket(out var wandOrigin, out var spawnPoint))
            {
                SelectOrdinaryWandSpell(target.VulnerableSpell);
                if (currentWandSpell != 0 && state.CanCastWandSpell(currentWandSpell) &&
                    LaunchWand(wandOrigin, spawnPoint, eyes.transform.forward, target, Time.timeAsDouble, currentWandSpell))
                    WandLaunchCount++;
            }
            // TurnOffSpellCursor restores run speed without ending live ectoplasm contact.
            if (movement) movement.ReleaseEctoplasmSlowdown();
        }

        private void FinishWandCast(bool blendToIdle = false)
        {
            DispatchWandCast();
            StopWandAim(blendToIdle: blendToIdle);
        }

        private bool CanBlendWandPoseToIdle() => isActiveAndEnabled && CanUseWand &&
            playable.GroundedWandIdle && playable.TryWandTip(out _) && (!duel || !duel.Active) &&
            !Hp2.Player.CampaignPauseMenu.BlocksGameplayInput;

        private void StopWandAim(bool finishPending = false, bool blendToIdle = false)
        {
            var channel = WandAnimationChannel();
            if (!blendToIdle && channel)
            {
                channel.ClearOwnedPoseBlend(WandAnimationBone);
                if (Hp2.Player.CampaignPauseMenu.BlocksGameplayInput)
                    channel.StopOwnedChannel(WandAnimationBone, PlantKnockBackClip);
            }
            if (!WandAimActive) return;
            if (finishPending) DispatchWandCast();
            string outgoingPose = WaitingForWandRelease ? "CastAim" : "Cast";
            wandPhase = WandPhase.Idle;
            if (wandAimParticles) wandAimParticles.Shutdown();
            locked = null;
            HideWandGlyph();
            if (aragog) aragog.ReleaseWebSlowdown();
            if (cursor)
            {
                cursor.StopAimAudio();
                cursor.StopWand();
            }
            if (channel)
            {
                // cHarryAnimChannel.stateIdle asks Harry.PlayIdle for a .25 s tween.
                if (blendToIdle && CanBlendWandPoseToIdle())
                    channel.CaptureOwnedPoseBlend(WandAnimationBone, outgoingPose, .25f, CanBlendWandPoseToIdle);
                channel.StopOwnedChannel(WandAnimationBone, "CastAim");
                channel.StopOwnedChannel(WandAnimationBone, "Cast");
            }
        }

        internal void ReportWandForVerification()
        {
            Debug.Log($"MECH WAND phase={wandPhase} lock={locked?.Name ?? "-"} launches={WandLaunchCount}");
            if (cursor) cursor.ReportWandForVerification();
            float blend = WandAnimationChannel()?.OwnedPoseBlendRemaining ?? 0f;
            Debug.Log($"MECH WAND IDLE BLEND remaining={blend:F3} motion={(playable ? playable.ActiveMotion : "-")}");
            if (wandAimParticles)
                Debug.Log($"MECH WAND TIP emits={wandAimParticles.Emitting} live={wandAimParticles.LiveCount} " +
                    $"origin={wandAimParticles.transform.position.ToString("F3")}");
            else Debug.Log("MECH WAND TIP absent");
        }

        internal void StopOrdinaryAimForDrink()
        {
            if (duel && duel.Active) return;
            // Harry stops his aim before taking the bottle. A committed cast
            // still runs the cast state's exit callback.
            if (playable && playable.UsingSword) FinishSwordCast();
            else StopWandAim(finishPending: true);
            WandAnimationChannel()?.StopOwnedChannel(WandAnimationBone, PlantKnockBackClip);
            if (carriedGnome && !carriedGnome.DropFromHarryDamage()) carriedGnome.CancelPickupForProjectileImpact();
            if (imps && !imps.DropFromHarryDamage()) imps.CancelPickupForProjectileImpact();
            ReleaseHorklumpCarry("drink", cancelPickup: true);
        }

        internal void CancelPlayerAim()
        {
            StopWandAim();
            CancelSwordCharge();
            if (duel) duel.CancelPlayerCharge();
        }

        private void OnGUI()
        {
            if (!movement || !movement.enabled || !eyes) return;
            if (locked == null)
            {
                if (ShowingAim && Hp2.Player.PlayerSettings.Crosshair) DrawReticle();
                return;
            }
            if (!glyphFallback || !glyphVisible || !ShowingAim) return;
            var pixel = eyes.WorldToScreenPoint(glyphPosition);
            if (pixel.z > 0) visuals?.DrawFallbackGlyph(new Vector2(pixel.x, Screen.height - pixel.y), glyphSpell);
        }

        private static void DrawReticle()
        {
            float x = Screen.width * .5f, y = Screen.height * .5f;
            float pulse = 1f + .12f * Mathf.Sin(Time.time * 6f);
            float arm = Mathf.Clamp(Screen.height * .012f, 5f, 12f) * pulse;
            var previous = GUI.color;
            GUI.color = new Color(1f, .82f, .25f, .95f);
            GUI.DrawTexture(new Rect(x - arm, y - 1f, arm * 2f, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x - 1f, y - arm, 2f, arm * 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x - 2f, y - 2f, 4f, 4f), Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private void OnDisable()
        {
            StopWandAim();
            CancelSwordCharge();
            if (cursor) cursor.StopSword();
            aimButtonHeld = false;
        }

        private void OnDestroy()
        {
            if (wandAimParticles) Destroy(wandAimParticles.gameObject);
            visuals?.Dispose();
        }
        public bool Cast(Ray ray, double now, out string targetName)
        {
            var target = Pick(ray);
            targetName = target?.Name;
            if (target == null) return false;
            Launch(ray, target, now);
            return true;
        }

        private Target FindScriptedTarget(string name) => targets.Find(t => t.Available &&
            (string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.Data.CutName, name, StringComparison.OrdinalIgnoreCase)));

        internal bool CastFromActor(string name, Vector3 origin) => LaunchNamedSpell(FindScriptedTarget(name), origin);

        private bool LaunchNamedSpell(Target target, Vector3 origin)
        {
            if (target == null || target.VulnerableSpell == 0) return false;
            Launch(new Ray(origin, (target.Position + target.CursorOffset - origin).normalized), target, Time.timeAsDouble);
            Debug.Log($"Scripted spell {target.VulnerableSpell} aimed at {target.Name}");
            return true;
        }

        private static byte CutsceneSpellType(string name) => name?.ToLowerInvariant() switch
        {
            "alohomora" => 1,
            "lumos" => 4,
            "flipendo" => 13,
            "diffindo" => 19,
            "skurge" => 20,
            "spongify" => 21,
            "rictusempra" => 22,
            "duelrictusempra" => 25,
            "duelmimblewimble" => 26,
            "duelexpelliarmus" => 27,
            _ => 0
        };

        internal bool CastFromCutscene(string targetName, string spellName, CharacterModel caster, bool playerCaster)
        {
            if (string.IsNullOrEmpty(targetName)) return false;
            var target = FindScriptedTarget(targetName);
            if (target == null) return false;
            byte type = CutsceneSpellType(spellName);
            // SpawnSpell infers the class from the target only if name lookup returned no class.
            if (type == 0) type = CutsceneSpellType(SpellVisuals.Name(target.VulnerableSpell));
            if (type == 0) return false;

            var actor = playerCaster && playable ? playable.CutsceneCasterTransform : caster.transform.parent;
            var actorSpawn = new Pose(actor.position, actor.rotation);
            Vector3 tip = default;
            bool wand = playerCaster && playable && playable.TryCutsceneWandTip(out tip);
            Vector3 origin = wand ? tip : actorSpawn.position + Vector3.up * (caster.CutsceneEyeHeight ?? WandCasterEyeHeight);
            var shot = NewProjectile(new Ray(origin, actor.forward), target, Time.timeAsDouble, type, false, false, actorSpawn);
            // InitSpell sets Owner. The original ProcessTouch declines that pawn contact.
            shot.OwnerBody = GetComponent<PawnBumpLines>()?.BodyFor(caster);
            shot.TraceFirstCutsceneStep = TraceCutsceneSpells && type == 20;
            if (TraceCutsceneSpells)
                Debug.Log($"Cutscene CastSpell caster={actor.name} target={target.Name} type={type} " +
                    $"requested={spellName ?? "-"} source={(wand ? "wand" : "eyes")} actor={actorSpawn.position:F4} origin={origin:F4}");
            if (shot.TraceFirstCutsceneStep)
            {
                string emitter = shot.Visual ? shot.Visual.position.ToString("F4") : "-";
                string emitterForward = shot.Visual ? shot.Visual.forward.ToString("F4") : "-";
                Debug.Log($"Cutscene Skurge launch target={target.Name} frame={Time.frameCount} " +
                    $"actor={actorSpawn.position:F4} emitter={emitter} emitterForward={emitterForward} origin={origin:F4} " +
                    $"forward={actor.forward:F4} velocity={shot.Velocity:F4} seed={shot.Direction:F4} offset={shot.TargetOffset:F4}");
            }
            Debug.Log($"Scripted spell {shot.Type} aimed at {target.Name}");
            return true;
        }

        private bool LaunchWand(Vector3 wandOrigin, Vector3 spawnPoint, Vector3 direction, Target target, double now, byte type)
        {
            // Both attempts use the camera rotation. Only a successful first
            // attempt receives the early BossRailMove seek adjustment.
            bool firstSpawn = TryFindWandSpawnSpot(spawnPoint, out var placedPoint);
            bool spawned = firstSpawn || TryFindWandSpawnSpot(
                movement.transform.position + Vector3.up * WandCasterEyeHeight, out placedPoint);
            var shot = spawned
                ? NewProjectile(new Ray(placedPoint, direction), target, now, type, true, firstSpawn && target.BossRail)
                : lastWandProjectile;
            if (shot == null) return false;
            if (spawned)
                lastWandProjectile = shot;
            else
            {
                shot.Aim = target;
                shot.TargetOffset = target.CursorOffset;
                if (shot.Type == 22) SeedRictusempra(shot);
            }
            PlayOrdinaryWandAudio(shot.Type);
            if (target.Contact == NativeContact.Pawn && (target.Position - wandOrigin).sqrMagnitude < CloseHitDistance * CloseHitDistance)
            {
                Vector3 center = target.Position;
                if (ResolveProjectileContact(shot, target, new Ray(shot.Position, direction), center, shot.Position, now) != Impact.None)
                    RetireProjectile(shot);
            }
            return spawned;
        }

        private void PlayOrdinaryWandAudio(byte type)
        {
            if (!impactSounds || !playable) return;
            // The story flag changes before the disguise mesh during HarryToGoyleTrigger.
            bool goyle = state.IsGoyle;
            string cue = goyle ? PickGoyleIncantation(type) : SpellVisuals.PickProjectileIncantation(type);
            if (cue == null && !(goyle && type == 21)) return;
            bool spoke = cue != null &&
                impactSounds.PlayActorTalk(playable.gameObject, "AllDialog." + cue, .75f, this, spatial: true, noOverride: true);
            // SLOT_None allows independent cast effects even when speech is busy.
            if (!wandCastAudio) wandCastAudio = Music.MapSoundEffects.CreateActorSoundSource(playable.gameObject);
            string castCue = "Magic_sfx.cast_" + SpellVisuals.Name(type);
            bool cast = impactSounds.PlayAt(wandCastAudio, castCue);
            if (TraceWandAudio)
                Debug.Log($"WAND AUDIO type={type} effect={castCue} played={cast} talk={cue ?? "-"} spoke={spoke} gain=0.75 radiusUU=1600");
        }

        private static string PickGoyleIncantation(byte type)
        {
            var cues = type switch
            {
                1 => ("PC_AsG_Adv7aSlyth_20", "PC_AsG_Emote_12"), // Alohomora
                4 => ("PC_AsG_Adv7aSlyth_21", "PC_AsG_Emote_09"), // Lumos
                13 => ("PC_AsG_Adv7aSlyth_19", "PC_AsG_Emote_08"), // Flipendo
                19 => ("PC_AsG_Adv7aSlyth_22", "PC_AsG_Emote_11"), // Diffindo
                20 => ("PC_AsG_Adv7aSlyth_23", "PC_AsG_Emote_10"), // Skurge
                22 => ("PC_AsG_Adv7aSlyth_18", "PC_AsG_Emote_07"), // Rictusempra
                _ => (null, null)
            };
            if (cues.Item1 == null) return null;
            // Native Rand(2) reaches the first case 1; its break skips the duplicate.
            return UnityEngine.Random.Range(0, 2) == 0 ? cues.Item1 : cues.Item2;
        }

        private bool TryFindWandSpawnSpot(Vector3 requested, out Vector3 placed)
        {
            placed = requested;
            if (wandBsp != null)
            {
                NativeVector point = ToNative(transform.InverseTransformPoint(requested));
                if (!wandBsp.TryFindSpawnSpot(point, new NativeVector(2f), TraceWandSpawnMover, out var adjusted))
                    return false;
                if (point != adjusted) placed = transform.TransformPoint(ToUnity(adjusted));
            }

            // Actor encroachment follows the BSP check. The static collision mesh
            // has already been accounted for by FindSpot when loaded.
            foreach (var collider in Physics.OverlapBox(placed, Vector3.one * SpellRadius, Quaternion.identity,
                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (IsProjectileWorld(collider) && (wandBsp == null || collider != wandWorldCollider) &&
                    !collider.GetComponent<PlayerOnlyBlocker>() &&
                    !targets.Exists(target => target.Brush == collider && target.Contact == NativeContact.Pawn)) return false;
            return true;
        }

        private (float time, NativeVector normal) TraceWandSpawnMover(NativeVector start, NativeVector offset)
        {
            var origin = transform.TransformPoint(ToUnity(start));
            var delta = transform.TransformVector(ToUnity(offset));
            float length = delta.magnitude;
            float time = 1f;
            NativeVector normal = default;
            foreach (var hit in Physics.RaycastAll(origin, delta / length, length,
                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (!IsProjectileWorld(hit.collider) || !hit.collider.TryGetComponent<MoverBrush>(out var mover) ||
                    mover.ProjectileBlocker != hit.collider) continue;
                float fraction = hit.distance / length;
                if (fraction >= time) continue;
                time = fraction;
                normal = NativeVector.Normalize(ToNative(transform.InverseTransformDirection(hit.normal)));
            }
            return (time, normal);
        }

        private static NativeVector ToNative(Vector3 point) => new NativeVector(point.z, point.x, point.y) / .0254f;
        private static Vector3 ToUnity(NativeVector point) => new Vector3(point.Y, point.Z, point.X) * .0254f;

        private void Launch(Ray ray, Target target, double now) =>
            NewProjectile(ray, target, now, target.VulnerableSpell, false, false);

        private Projectile NewProjectile(Ray ray, Target target, double now, byte type, bool nativeWand, bool quarterSeek,
            Pose? cutsceneSpawn = null)
        {
            // Values from the local HGame spell subclasses override the base flight defaults.
            float speed = 500f, seek = 7f;
            switch (type)
            {
                case 1: seek = 5f; break;                     // Alohomora
                case 4: speed = 400f; seek = 5f; break;       // Lumos
                case 13: seek = 8f; break;                    // Flipendo
                case 19: seek = 6f; break;                    // Diffindo
                case 20: speed = 400f; seek = 4f; break;      // Skurge
                case 21: speed = 800f; seek = 8f; break;     // Spongify
                case 22: seek = 5f; break;                    // Rictusempra
            }
            Vector3 start = ray.direction;
            if (type == 21 || type == 20 && (nativeWand || cutsceneSpawn.HasValue))
                start = (start + .25f * Vector3.up).normalized;
            else if (nativeWand && type == 1)
                start = (start + .30f * Vector3.up).normalized;
            var shot = new Projectile
            {
                Type = type, Aim = target,
                TargetOffset = nativeWand ? target.CursorOffset : target.CursorOffsetAtTarget,
                WorldSpaceTargetOffset = nativeWand, PlayerInstigated = nativeWand,
                Position = ray.origin, Direction = start,
                Speed = speed * .0254f, Seek = quarterSeek ? seek * .25f : seek, LastTime = now,
                Expires = now + SpellLifetime
            };
            if (nativeWand && type == 22) SeedRictusempra(shot);
            Vector3 launchAxis = nativeWand && type == 22 ? shot.Direction.normalized : ray.direction;
            shot.Velocity = launchAxis * shot.Speed;
            if (nativeWand)
            {
                if (type == 4 || type == 19 || type == 21) shot.Acceleration = shot.Velocity;
                if (type == 22) shot.Acceleration = launchAxis * (10f * .0254f);
            }
            if (cutsceneSpawn is Pose actorSpawn)
            {
                // HPawn.SpawnSpell initializes at the caster pose without asking the wand to speak.
                shot.TargetOffset = Vector3.zero;
                shot.Visual = visuals.CreateProjectile(type, actorSpawn.position, prime: false,
                    flightRotation: actorSpawn.rotation, playIncantation: false);
            }
            else
            {
                Quaternion? flightRotation = ray.direction.sqrMagnitude > 0f ? Quaternion.LookRotation(ray.direction) : null;
                shot.Visual = visuals.CreateProjectile(type, ray.origin, prime: !nativeWand, flightRotation: flightRotation,
                    playIncantation: !nativeWand);
            }
            flying.Add(shot);
            return shot;
        }

        private static void SeedRictusempra(Projectile shot)
        {
            float distanceScale = Mathf.Min(1f, Vector3.Distance(shot.Aim.Position, shot.Position) / (800f * .0254f));
            shot.Seek += 1f - distanceScale;
            float unrealX = UnityEngine.Random.value - .4f;
            float unrealY = UnityEngine.Random.value - .4f;
            float unrealZ = .5f * UnityEngine.Random.value;
            shot.Direction = shot.Direction.normalized + new Vector3(unrealY, unrealZ, unrealX) * distanceScale;
        }

        public void Advance(double now)
        {
            for (int i = 0; i < flying.Count;)
            {
                var shot = flying[i];
                double delta = now - shot.LastTime;
                if (delta <= 0)
                {
                    i++;
                    continue;
                }
                // AActor::Tick runs the lifetime script before the native physics
                // sweep. Exactly zero lifetime is still a live frame.
                if (now > shot.Expires || Fly(shot, (float)delta))
                    RetireProjectile(shot);
                else
                {
                    shot.LastTime = now;
                    i++;
                }
            }
        }

        internal void ClearDestroyedPadlockAimsForSave()
        {
            // The original forces pending actor cleanup when writing a level save.
            // A removed padlock remains the seeking target until that cleanup.
            foreach (var shot in flying)
                if (shot.Aim != null && shot.Aim.DestroyedOnOpen && shot.Aim.Data.Opened)
                    shot.Aim = null;
        }

        private void RetireProjectile(Projectile shot)
        {
            visuals.FinishProjectileTrail(shot.Visual, shot.Type);
            if (lastWandProjectile == shot) lastWandProjectile = null;
            flying.Remove(shot);
        }

        private enum Impact { None, Consumed, Actor, Wall }

        private readonly struct ProjectileContact
        {
            public readonly Target Target;
            public readonly float Distance;

            public ProjectileContact(Target target, float distance)
            {
                Target = target;
                Distance = distance;
            }
        }

        private readonly List<ProjectileContact> projectileContacts = new List<ProjectileContact>();

        private bool Fly(Projectile shot, float delta)
        {
            if (shot.Aim != null && targets.Contains(shot.Aim))
            {
                Vector3 offset = shot.WorldSpaceTargetOffset ? shot.TargetOffset : shot.Aim.ToWorldOffset(shot.TargetOffset);
                Vector3 toward = (shot.Aim.Position + offset - shot.Position).normalized;
                shot.Direction = Vector3.Lerp(shot.Direction, toward, Mathf.Min(1f, shot.Seek * delta)).normalized;
                shot.Velocity = shot.Direction * shot.Speed;
            }
            if (shot.Visual) shot.Visual.position = shot.Position;
            if (shot.TraceFirstCutsceneStep)
            {
                shot.TraceFirstCutsceneStep = false;
                string emitter = shot.Visual ? shot.Visual.position.ToString("F4") : "-";
                Debug.Log($"Cutscene Skurge first tick target={shot.Aim?.Name} frame={Time.frameCount} " +
                    $"delta={delta:F5} position={shot.Position:F4} emitter={emitter} velocity={shot.Velocity:F4}");
            }

            shot.Velocity = Vector3.ClampMagnitude(shot.Velocity + shot.Acceleration * delta, ProjectileMaxSpeed);
            float speed = shot.Velocity.magnitude;
            if (speed <= 0f) return false;
            var ray = new Ray(shot.Position, shot.Velocity / speed);
            float limit = speed * delta;
            bool blocked = LimitAtWall(ray, SpellRadius, ref limit, out var wall, shot.Type, shot.OwnerBody);
            projectileContacts.Clear();
            Target wallTarget = null;
            foreach (var target in targets)
            {
                var p = target.Data;
                if (!target.Available || !p.CollideActors || target.PassesThrough(shot.Type)) continue;
                if (target.Brush)
                {
                    if (target.Brush == wall && wallTarget == null) wallTarget = target;
                    continue;
                }
                if (ActorCollision.IntersectsSpellTarget(ray, target.Pose, p, SpellRadius, limit, out float distance))
                    projectileContacts.Add(new ProjectileContact(target, distance));
            }
            projectileContacts.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            foreach (var touch in projectileContacts)
            {
                if (!touch.Target.Available || !targets.Contains(touch.Target)) continue;
                Vector3 point = ray.GetPoint(touch.Distance);
                var outcome = ResolveProjectileContact(shot, touch.Target, ray, point, point, shot.LastTime + touch.Distance / speed);
                if (outcome == Impact.None) continue;
                shot.Position = point;
                return true;
            }

            shot.Position = ray.GetPoint(limit);
            if (!blocked) return false;
            if (wallTarget == null)
            {
                EmitProjectileImpact(shot, null, Impact.Wall, shot.Position, shot.Position);
                return true;
            }
            return ResolveProjectileContact(shot, wallTarget, ray, shot.Position, shot.Position, shot.LastTime + limit / speed) != Impact.None;
        }

        private Impact ResolveProjectileContact(Projectile shot, Target target, Ray travel, Vector3 point, Vector3 soundPosition, double hitTime)
        {
            bool matched = shot.Type == target.Data.VulnerableToSpell;
            Impact impact;
            switch (target.Contact)
            {
                case NativeContact.Pawn:
                    if (target.Spawner)
                    {
                        if (!target.Spawner.ReceiveSpell(shot.Type)) return Impact.None;
                    }
                    else if (target.PassesThrough(shot.Type)) return Impact.None;
                    else if (!matched)
                    {
                        if (!Hit(target, hitTime, shot.Type)) return Impact.None;
                    }
                    else if (target.Bump != null) target.Bump(travel);
                    else if (!Hit(target, hitTime)) return Impact.None;
                    impact = Impact.Actor;
                    break;
                case NativeContact.SpellTrigger:
                    if (matched)
                    {
                        if (Hit(target, hitTime) && shot.PlayerInstigated && !string.IsNullOrEmpty(target.Data.TriggerMessage))
                            Debug.Log($"ClientMessage {target.Name}: {target.Data.TriggerMessage}");
                    }
                    else if (!target.Data.InitiallyActive) target.Data.InitiallyActive = true;
                    impact = Impact.Actor;
                    break;
                case NativeContact.GridMover:
                    target.Bump?.Invoke(new Ray(point, travel.direction));
                    impact = Impact.Actor;
                    break;
                default:
                    if (matched && target.Bump != null) target.Bump(travel);
                    else if (matched && target.OnHit != null) Hit(target, hitTime);
                    impact = target.Brush ? Impact.Wall : Impact.Consumed;
                    break;
            }
            EmitProjectileImpact(shot, target, impact, point, soundPosition);
            return impact;
        }

        private void EmitProjectileImpact(Projectile shot, Target target, Impact impact, Vector3 point, Vector3 soundPosition)
        {
            if (impact==Impact.Actor || impact==Impact.Wall) Hp2.Rendering.WaterView.Impact(point);
            if (impact == Impact.Wall)
            {
                if (spellParticles && spellParticles.CreateEmitter("DustCloud02_small", transform,
                        transform.InverseTransformPoint(point), true)) return;
                visuals.SpawnWallImpact(shot.Type, point);
                return;
            }
            if (impact != Impact.Actor) return;
            // Native CheckHearSound compares the listener's distance squared with Radius² / 1.3.
            if (!eyes || (eyes.transform.position - soundPosition).sqrMagnitude <
                ProjectileImpactSoundRadius * ProjectileImpactSoundRadius / 1.3f)
                impactSounds?.PlayActorOneShotAt(soundPosition,
                    shot.Type == 1 ? "Magic_sfx.ALO_hit" : "Magic_sfx.spell_hit", ProjectileImpactSoundRadius);
            if (target?.SuppressProjectileHitFx != true && target?.Data.Diffindo?.impactFx != false)
                visuals.Finish(null, shot.Type, point, true);
        }

        private bool IsProjectileWorld(Collider collider) =>
            collider && !(collider is CharacterController) && collider.transform.IsChildOf(transform);

        private bool LimitAtWall(Ray ray, float radius, ref float distance, out Collider wall, byte? spell = null,
            Collider ownerBody = null)
        {
            wall = null;
            bool blocked = false;
            var contacts = radius > 0f
                ? Physics.SphereCastAll(ray, radius, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                : Physics.RaycastAll(ray, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (var contact in contacts)
            {
                // Travel may temporarily leave both maps in the same physics scene.
                // Ignore the owning pawn's body and colliders outside this map.
                if (contact.distance > distance || contact.collider == ownerBody || !IsProjectileWorld(contact.collider)) continue;
                if (spell.HasValue && (contact.collider.GetComponent<PlayerOnlyBlocker>() ||
                    targets.Exists(target => target.Brush == contact.collider && target.Available &&
                        (target.PassesThrough(spell.Value) ||
                            target.Contact == NativeContact.Pawn && target.Data.VulnerableToSpell != spell.Value)))) continue;
                distance = contact.distance;
                blocked = true;
                wall = contact.collider;
            }
            return blocked;
        }

        private Target PickFromCamera(out Vector3 contact, out bool directContact,
            out Vector3 seekingOrigin, out bool seekingContact)
        {
            var cameraRay = new Ray(eyes.transform.position, eyes.transform.forward);
            // SpellCursor traces the view from the camera, then selects actors from CamTarget.
            float reach = follow ? follow.StandardDistance + Reach : Reach;
            Vector3 start = follow ? follow.LookAt : cameraRay.origin;
            Vector3 direction = (cameraRay.GetPoint(reach) - start).normalized;
            bool blocked = LimitAtWall(cameraRay, 0f, ref reach, out _);
            Vector3 end = cameraRay.GetPoint(reach);
            Vector3 sparkleEnd = blocked ? end + direction * WallTolerance : end;
            var segment = sparkleEnd - start;
            seekingContact = blocked;
            if (follow && segment.sqrMagnitude < .000001f)
            {
                contact = end;
                directContact = false;
                seekingOrigin = sparkleEnd - direction * (8f * ParticleMotion.Unit);
                return null;
            }

            var targetRay = follow ? new Ray(start, segment.normalized) : cameraRay;
            var target = Pick(targetRay, segment.magnitude, out contact, out directContact,
                out float actorTraceDistance, cameraRay.direction);
            if (locked == null || target == null)
            {
                // TraceActors can reach a selected eligible actor even when its own mesh is hidden.
                if (directContact && target.Contact != NativeContact.Other)
                {
                    sparkleEnd = contact;
                    seekingContact |= !target.Gesture.Hidden;
                }
                else
                {
                    // With no eligible ray contact, the first visible Pawn, GridMover or spellTrigger sets the end.
                    float sparkleDistance = actorTraceDistance;
                    foreach (var actor in targets)
                    {
                        if (actor.Contact == NativeContact.Other || actor.Brush || !actor.Available ||
                            actor.Gesture.Hidden || !actor.Gesture.CollideActors) continue;
                        if (!ActorCollision.IntersectsSpellTarget(targetRay, actor.Pose, actor.Gesture, 0,
                            sparkleDistance, out float enter)) continue;
                        seekingContact = true;
                        sparkleDistance = enter;
                        sparkleEnd = targetRay.GetPoint(enter);
                    }
                }
            }
            seekingOrigin = sparkleEnd - direction * (8f * ParticleMotion.Unit);
            return target;
        }

        private Target Pick(Ray ray)
        {
            var target = Pick(ray, Reach, out var contact, out _, out _, allowProbeAimAssist: true);
            // Explicit scripted rays retain their authored anchor rules.
            if (target != null)
                target.CursorOffset = target.PaintedMark != null ? target.PaintedMark() - target.Position :
                    target.Gesture.HorizontalGesture ? Vector3.zero : contact - target.Position;
            return target;
        }

        private Target Pick(Ray ray, float distance, out Vector3 contact, out bool directContact,
            out float actorTraceDistance, Vector3? cameraForward = null, bool allowProbeAimAssist = false)
        {
            Vector3 facing = cameraForward ?? ray.direction;
            float segmentLength = distance;
            bool blocked = LimitAtWall(ray, 0f, ref distance, out var wall);
            float wallDistance = distance;
            if (blocked)
            {
                distance += WallTolerance;
                // ULevel::MultiLineCheck clips TraceActors at the wall without extending its input segment.
                if (!allowProbeAimAssist) distance = Mathf.Min(distance, segmentLength);
            }
            actorTraceDistance = distance;
            Target closest = null;
            foreach (var target in targets)
            {
                var p = target.Data;
                if (!p.ProjTarget || !p.CollideActors) continue;
                byte spell = target.VulnerableSpell;
                bool canCast = state.CanCastWandSpell(spell);
                bool canAcquire = canCast && target.CanAcquire;
                // The ordinary trace stops at an unlearned native vulnerability
                // before testing a spellTrigger's activation and facing.
                bool stopsCursor = !allowProbeAimAssist && !canCast && spell != 0 &&
                    target.Contact != NativeContact.Other && target.Available;
                if (!canAcquire && !stopsCursor) continue;
                if (target.Brush)
                {
                    if (target.Brush == wall && wallDistance <= distance)
                    {
                        distance = wallDistance;
                        closest = canAcquire ? target : null;
                    }
                    continue;
                }
                var pose = target.Pose;
                if (canAcquire && p.HitJustFromFront && Vector3.Dot(facing, pose.rotation * Vector3.forward) >= 0f)
                    continue;
                if (!ActorCollision.IntersectsSpellTarget(ray, pose, p, 0, distance, out float enter)) continue;
                distance = enter;
                closest = canAcquire ? target : null;
            }
            directContact = closest != null;
            // Only explicit cast probes use the port's cone. The ordinary cursor
            // acquires along the ray and handles off-ray retention separately.
            if (allowProbeAimAssist && closest == null && Hp2.Player.PlayerSettings.AutoAim)
            {
                const float coneDegrees = 6f;
                float bestAngle = coneDegrees;
                foreach (var target in targets)
                {
                    var p = target.Data;
                    if (target.Brush || !target.CanAcquire || !p.ProjTarget || !p.CollideActors ||
                        !state.CanCastWandSpell(target.VulnerableSpell)) continue;
                    var pose = target.Pose;
                    if (p.HitJustFromFront && Vector3.Dot(facing, pose.rotation * Vector3.forward) >= 0f) continue;
                    var toTarget = pose.position - ray.origin;
                    float reach = toTarget.magnitude;
                    if (reach > distance || reach < .0001f) continue;
                    float angle = Vector3.Angle(ray.direction, toTarget);
                    if (angle >= bestAngle) continue;
                    bestAngle = angle;
                    closest = target;
                    distance = reach;
                }
            }
            contact = ray.GetPoint(distance);
            return closest;
        }

        private bool Hit(Target target, double now, byte? unmatchedPawnSpell = null)
        {
            var p = target.Data;
            if (!p.InitiallyActive || (target.LastHit.HasValue && now - target.LastHit.Value < p.ReTriggerDelay))
                return false;
            if (unmatchedPawnSpell.HasValue)
                return target.OnUnmatchedPawnHit?.Invoke(unmatchedPawnSpell.Value) == true;
            if (target.OnHit != null) return target.OnHit(now);
            target.LastHit = now;
            if (p.OnceOnly) target.Spent = true;
            if (!string.IsNullOrEmpty(p.Event) && !p.Event.Equals("None", StringComparison.OrdinalIgnoreCase))
                send(p.Event);
            return true;
        }


    }
}



