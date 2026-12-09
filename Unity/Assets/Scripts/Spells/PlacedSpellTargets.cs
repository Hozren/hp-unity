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
        private int nextDrop;
        private string[] contents;
        private float recoveryDue;
        private int recoveryStep;
        private Hp2.Preview.MapSavePoints health;
        private float nextContact;
        private FireCrabVolley volley;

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
            public float patrolWait, recoveryWait, pushHeight;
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
                dispensing = dispensing, nextDrop = nextDrop, hasContents = contents != null, contents = contents
            });
        }

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            StopAllCoroutines();
            recovery = null;
            transform.SetPositionAndRotation(saved.position, saved.rotation);
            data.Opened = saved.opened;
            data.VulnerableToSpell = saved.vulnerability;
            push = saved.push;
            moving = saved.moving;
            staysFlipped = saved.flipped;
            walking = saved.walking;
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
            openingContainer = saved.openingContainer;
            dispensing = saved.dispensing;
            nextDrop = saved.nextDrop;
            contents = saved.hasContents ? saved.contents : null;
            gameObject.SetActive(saved.active);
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
                else if (staysFlipped) model.SetIdle("onback");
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
            Func<string, bool> dispatch, string stateAtLoad, CampaignState state, MapMoverAttachments moverAttachments)
        {
            var settings = new MapLightSettings(map);
            var pickups = MapBeanPickups.Install(map, root, state, settings, stateAtLoad, dispatch);
            var cards = WizardCardPickups.Install(map, root, state, settings, stateAtLoad, dispatch);
            var drops = new ContainerDrops(map, root, pickups, cards, state, dispatch);
            TriggeredItemSpawns.Install(map, root, drops, settings, stateAtLoad);
            GenericSpellSpawner.Install(map, root, spells, drops, settings, stateAtLoad, dispatch);
            PeevesEncounter.Install(map, root, spells, settings, stateAtLoad, dispatch);
            EctoplasmTargets.Install(map, root, spells, settings, stateAtLoad, dispatch);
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
                    obj.volley = FireCrabVolley.Install(map, actor, fireCrabClasses, root, obj, model, data, obj.LargeCrab);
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
                    () => placed && placed.gameObject.activeInHierarchy && !data.Opened, hitRotation);
            }
        }

        private void CreateBody()
        {
            var body = new GameObject("Creature cylinder");
            body.layer = LayerMask.NameToLayer("Ignore Raycast");
            body.transform.SetParent(transform,false);
            body.transform.localScale = new Vector3(data.CollisionRadius*2,data.CollisionHeight,data.CollisionRadius*2) / transform.lossyScale.y;
            var collider = body.AddComponent<MeshCollider>();
            collider.sharedMesh = Hp2.Preview.MapBlockers.CylinderMesh;
            collider.convex = true;
        }

        private void Sound(string name)
        {
            if (!sounds) return;
            if (!audioSource)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 1;
            }
            sounds.PlayAt(audioSource, name);
        }

        private void Update()
        {
            if (player == null && Hp2.Preview.MapSavePoints.Current != null)
                player = Hp2.Preview.MapSavePoints.Current.Player;
            if (player == null) return;
            if (health == null) health = Hp2.Preview.MapSavePoints.Current;
            if (health == null) return;
            if (reaction != Reaction.Snail) return;
            if (staysFlipped || recoveryStep > 0 || Time.time < nextContact) return;
            var contact = Vector3.ProjectOnPlane(player.position - transform.position, Vector3.up);
            float reach = data.CollisionRadius + .45f;
            if (contact.sqrMagnitude > reach * reach) return;
            nextContact = Time.time + 1f;
            health?.Hurt(3);
        }

        private bool Hit(double now)
        {
            walking = false;
            byte spell = data.VulnerableToSpell;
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
                    openingContainer = true;
                    data.Opened = true;
                    Sound(chest ? "General.wood_chest_open" : "General.cauldron_flip");
                    if (!model.PlaySequence(chest ? "Open" : "tipover",
                        onFinished: () => FinishOpening(chest), holdAtEnd: true))
                        FinishOpening(chest);
                    if (data.SpellCausesTrigger && !string.IsNullOrEmpty(data.Event) &&
                        !data.Event.Equals("None", StringComparison.OrdinalIgnoreCase))
                        send(data.Event);
                    break;
                case Reaction.Snail:
                    Sound("Critters_sfx.snail_ouch1_" + (char)('A' + UnityEngine.Random.Range(0, 3)));
                    if (spell == 13)
                    {
                        Push();
                        model.PlaySequence("Idle");
                    }
                    else
                    {
                        data.VulnerableToSpell = 13;
                        if (!model.PlaySequence("spin", onFinished: SetStunnedLoop))
                            SetStunnedLoop();
                        recoveryStep = 1;
                        recoveryDue = Time.time + model.SequenceDuration("spin") + data.StunDuration;
                        Restart(Recover());
                    }
                    break;
                case Reaction.Crab:
                    Sound("Critters_sfx.firecrab_ouch_"+(char)('A'+UnityEngine.Random.Range(0,3)));
                    Sound("Critters_sfx.firecrab_hit");
                    if (spell == 13) Push();
                    if (staysFlipped) break;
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
                        if (volley) volley.Interrupt();
                        data.VulnerableToSpell = 13;
                        recoveryStep = 1;
                        recoveryDue = Time.time + 1f;
                        Restart(Recover());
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
            contents ??= drops.PlanContents(data, chest);
            yield return drops.Eject(transform, data, chest, Sound, contents, nextDrop, index => nextDrop = index);
            dispensing = false;
            contents = null;
            model.SetIdle(chest ? "End" : "tipped");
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
            if (reaction == Reaction.Snail &&
                !model.OnSequenceFinished("spin", SetStunnedLoop, completeIfHeld: true) &&
                !model.IsPlayingSequence("Stunned") && !(moving && model.IsPlayingSequence("Idle")))
                SetStunnedLoop();
            yield return Recover(recoveryStep);
        }

        private IEnumerator Recover(int restoredStep = 0)
        {
            if (reaction == Reaction.Snail)
            {
                while (Time.time < recoveryDue) yield return null;
            }
            else
            {
                if (recoveryStep <= 1)
                {
                    if (restoredStep != 1 || !model.IsPlayingSequence("flip2back"))
                        model.PlaySequence("flip2back", holdAtEnd: true);
                    while (Time.time < recoveryDue) yield return null;
                    if (!moving) Sound("Critters_sfx.SPI_large_LandOnBack");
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
                        recoveryStep = 0;
                        recovery = null;
                        model.SetIdle("onback");
                        yield break;
                    }
                    recoveryStep = 3;
                    recoveryDue = Time.time + data.TimeOnBack;
                }
                if (recoveryStep == 3)
                {
                    if (restoredStep != 3 || !model.IsPlayingSequence("onback")) model.SetIdle("onback");
                    while (Time.time < recoveryDue) yield return null;
                    recoveryStep = 4;
                    recoveryDue = Time.time + 1f;
                }
                if (restoredStep != 4 || !model.IsPlayingSequence("recover")) model.SetIdle("recover");
                while (Time.time < recoveryDue) yield return null;
                Sound("Critters_sfx.firecrab_ss_fcb_turn_01E");
                hitsLeft = Math.Max(1, data.HitsToFlip);
            }
            data.VulnerableToSpell = 22;
            model.SetIdle("Idle");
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

        internal bool CanFire => !moving && !staysFlipped && recoveryStep == 0;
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

        internal void MoveCrabOnBase(Vector3 direction, float step)
        {
            if (TryFindPatrolFloor(direction, step, out var destination, out var floor))
                MoveCrabAlongFloor(destination, floor.transform);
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
            float speed = reaction == Reaction.Snail ? data.SnailPatrolSpeed : data.GroundSpeed.GetValueOrDefault();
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
            if (!moving)
            {
                if (!director) director = GetComponentInParent<CutsceneDirector>();
                if (director && director.HoldsActor(data.CutName)) return;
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
                    if (patrolPoints != null && !string.IsNullOrEmpty(patrolTarget) && recovery == null && !staysFlipped) AdvancePatrol();
                    return;
                }
                support = null;
                push = Vector3.zero;
                pushStartHeight = transform.position.y;
                moving = true;
                model.SetSurfaceContact(false);
            }
            float dt = Time.fixedDeltaTime;
            push.y -= 950f * .0254f * dt;
            Vector3 delta = push * dt;
            float radius = Mathf.Min(data.CollisionRadius, data.CollisionHeight) * .95f;
            var vertical = Vector3.up * (data.CollisionHeight - radius);
            float travel = delta.magnitude;
            RaycastHit nearest = default;
            foreach (var hit in Physics.CapsuleCastAll(transform.position - vertical, transform.position + vertical,
                radius, delta.normalized, travel + .005f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider is CharacterController || hit.collider.TryGetComponent<Hp2.Preview.PlayerOnlyBlocker>(out _) ||
                    hit.transform.IsChildOf(transform) || !hit.transform.IsChildOf(transform.parent) || hit.distance > travel) continue;
                nearest = hit;
                travel = hit.distance;
            }
            transform.position += delta.normalized * Mathf.Max(0, travel - .001f);
            if (!nearest.collider) return;
            if (nearest.normal.y > .5f && push.y <= 0)
            {
                moving = false;
                support = nearest.transform;
                supportPoint = support.InverseTransformPoint(transform.position);
                model.SetSurfaceContact(true);
                if (reaction == Reaction.Snail && data.VulnerableToSpell == 13)
                {
                    Sound("Critters_sfx.snail_land");
                    model.SetIdle("Stunned");
                }
                if (reaction == Reaction.Crab && data.VulnerableToSpell == 13 && data.FallDistanceCheck && pushStartHeight-transform.position.y > 25f*.0254f)
                {
                    staysFlipped = true;
                    recoveryStep = 0;
                    if (recovery != null) StopCoroutine(recovery);
                    recovery = null;
                    data.VulnerableToSpell = 13;
                    model.SetIdle("onback");
                }
            }
            else push = Vector3.ProjectOnPlane(push, nearest.normal);
        }
    }
}
