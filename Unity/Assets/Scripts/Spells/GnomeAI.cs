using System;
using System.Collections;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Music;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Spells
{
    internal sealed class GnomeAI : MonoBehaviour, IMapCheckpoint
    {
        private CharacterModel model;
        private Transform player;
        private CampaignState state;
        private MapBeanPickups pickups;
        private MapSoundEffects sounds;
        private CutsceneDirector director;
        private float voiceUntil;
        private Vector3 retreatTarget;
        private bool retreating;
        private Vector3 home;
        private float speed = 3.81f;
        private float nextWander, nextSteal;
        private Vector3 wander;
        private Transform beanTarget;
        private HorklumpsPoison meal;
        private string resumeMeal;
        private float eatenSeconds;
        private bool startedPatrol;
        private Vector3? patrolGoal;
        private int held;
        private bool running, runningWithCargo;
        private GameObject carry;
        private Action unregisterSpell;
        private bool knocked;
        private enum KnockStage { Falling, FirstRest, FirstDizzy, SecondRest, SecondDizzy, Rising }
        private KnockStage knockStage;
        private float knockAt;
        private int lives = 2;
        private float dropHalfHeight;
        private ActorProperties data;
        private SpellInteraction spells;
        private GnomeHabitat habitat;
        private CharacterController playerBody;
        private PlayableHarryVisual visual;
        private Transform hand;
        private const string CarryBone = "bip01 Spine1";
        private string carrySequence;
        private CutsceneBoneAnimation.SavedChannel savedCarryAnimation;
        private enum Motion { Grounded, Flipendo, Pickup, Held, Release, Thrown, Gone, Settle }
        private Motion motion;
        private Vector3 velocity;
        private float motionAt, canDespawnUntil;
        private bool checkSupport = true;
        private const float Unit = GnomeHabitat.Unit;

        internal static void Install(Transform host, CharacterModel skin, Transform harry, ActorProperties data)
        {
            var gnome = host.gameObject.AddComponent<GnomeAI>();
            gnome.model = skin;
            gnome.player = harry;
            gnome.home = host.position;
            gnome.wander = host.position;
            gnome.data = data;
            gnome.speed = (data.GroundSpeed ?? 150f) * Unit;
            gnome.dropHalfHeight = data.CollisionHeight > 0f ? data.CollisionHeight : 20f * Unit;
            skin?.SetIdle(MovementClip(false, false));
            if (skin && skin.Renderer)
            {
                // The bounds include the thrown poses. Use the standing mesh once,
                // then let TryFloor move the cylinder and its visual together.
                skin.CancelSettle();
                skin.SetSurfaceContact(false);
                skin.transform.position += Vector3.up * (host.position.y - gnome.dropHalfHeight - gnome.Sole());
            }
        }

        private float Sole()
        {
            var mesh = new Mesh();
            model.Renderer.BakeMesh(mesh, false);
            var matrix = model.Renderer.localToWorldMatrix;
            float bottom = float.PositiveInfinity;
            foreach (var point in mesh.vertices)
                bottom = Mathf.Min(bottom, matrix.MultiplyPoint3x4(point).y);
            Destroy(mesh);
            return float.IsFinite(bottom) ? bottom : transform.position.y - dropHalfHeight;
        }

        private void Update()
        {
            if (player == null && MapSavePoints.Current != null) player = MapSavePoints.Current.Player;
            if (player == null) return;
            if (state == null) state = MapSavePoints.Current != null ? MapSavePoints.Current.State : null;
            if (pickups == null) pickups = GetComponentInParent<MapBeanPickups>();
            if (!sounds) sounds = GetComponentInParent<MapSoundEffects>();
            if (!director) director = GetComponentInParent<CutsceneDirector>();

            if (!spells)
            {
                spells = GetComponentInParent<SpellInteraction>();
                if (!spells) return;
                habitat = spells.Gnomes;
                playerBody = player.GetComponent<CharacterController>();
                visual = player.GetComponent<PlayableHarryVisual>();
                hand = visual ? PlayableHarryVisual.FindWeaponSocket(visual.Model) : null;
                var target = new ActorProperties { CollideActors = true, ProjTarget = true, VulnerableToSpell = 13,
                    CollisionRadius = Radius, CollisionHeight = dropHalfHeight };
                unregisterSpell = spells.RegisterSpawned(name, target, KnockDown, () => transform.position,
                    () => isActiveAndEnabled && (motion == Motion.Grounded || motion == Motion.Flipendo));
            }
            if (habitat == null || motion == Motion.Gone) return;
            if (motion != Motion.Grounded) { UpdateMotion(); return; }
            if (checkSupport)
            {
                checkSupport = false;
                if (TryFloor(transform.position, out var supported)) transform.position = supported;
                else if (TryFloor(home, out supported)) transform.position = supported;
                else { motion = Motion.Settle; return; }
            }
            if (Time.time < canDespawnUntil && TryTouchBurrow(transform.position, transform.position, Radius, dropHalfHeight)) return;
            if (knocked)
            {
                UpdateKnocked();
                if (knocked && knockStage != KnockStage.Falling) TryPickup();
                return;
            }
            if (retreating)
            {
                Vector3 before = transform.position;
                Move(retreatTarget, "runscared");
                if (transform.position == before || (transform.position - retreatTarget).sqrMagnitude < .0144f)
                {
                    retreating = false;
                    Idle();
                }
                return;
            }
            if (state == null) return;
            UpdateCarry();

            Vector3 position = transform.position;
            if (held >= data.GnomeMaxGoodies)
            {
                Move(home);
                if (Vector3.Distance(position, home) < .6f) { held = 0; Idle(); }
                return;
            }

            if (UpdateForaging(position)) return;
            float verticalReach = Mathf.Max(.4f, dropHalfHeight + .35f);
            if (beanTarget && (!beanTarget.gameObject.activeInHierarchy ||
                Mathf.Abs(beanTarget.position.y - position.y) > verticalReach ||
                (beanTarget.position - position).sqrMagnitude > 6.1f * 6.1f))
                beanTarget = null;
            if (!beanTarget && pickups != null)
                pickups.TryFindNearest(position, 6.1f, out beanTarget, verticalReach: verticalReach);
            if (beanTarget && !habitat.CanSee(position, beanTarget.position)) beanTarget = null;
            if (beanTarget)
            {
                Vector3 at = beanTarget.position;
                Vector3 offset = at - position;
                if (offset.x * offset.x + offset.z * offset.z < .8f * .8f)
                {
                    if (pickups.TryClaim(beanTarget))
                    {
                        held++;
                        Debug.Log($"Gnome collected bean, held={held}");
                        UpdateCarry();
                        model?.PlaySequence("Pickup", false, 1, .1f, Idle);
                    }
                    beanTarget = null;
                }
                else Move(at);
                return;
            }

            Vector3 playerCenter = PlayerCenter;
            float distance = Vector3.Distance(position, playerCenter);
            if (state.BeanCount > 0 && distance < 12f &&
                Mathf.Abs(position.y - playerCenter.y) <= (playerBody ? playerBody.height * .5f : .7f) + dropHalfHeight &&
                habitat.CanSee(position, playerCenter))
            {
                Move(playerCenter);
                if (distance < 1.1f && Time.time >= nextSteal)
                {
                    nextSteal = Time.time + 2f;
                    int count = Mathf.Min(Random.Range(1, 6), state.BeanCount);
                    int removed = state.RemoveBeans(count);
                    var controller = player.GetComponent<CharacterController>();
                    var origin = controller ? controller.transform.TransformPoint(controller.center) +
                        Vector3.up * (controller.height * .5f + .762f) : player.position + Vector3.up * .762f;
                    pickups?.Drop(origin, removed);
                    model?.PlaySequence("runattack", false, 1, .1f, Idle);
                    Debug.Log($"Gnome stole {removed} beans, left={state.BeanCount}");
                }
                return;
            }

            if (Time.time >= nextWander || Vector3.Distance(position, wander) < .7f)
            {
                nextWander = Time.time + Random.Range(2f, 4f);
                wander = home + new Vector3(Random.Range(-5f, 5f), 0f, Random.Range(-5f, 5f));
            }
            Move(wander);
        }

        private bool UpdateForaging(Vector3 position)
        {
            if (!pickups || !model || !GnomeFood.CanSeek(held, data.GnomeMaxGoodies, carry && carry.activeSelf)) return false;
            if (!meal)
            {
                bool restoring = !string.IsNullOrEmpty(resumeMeal);
                var food = habitat.FindFood(position, data.SpiderSightRadius * Unit, restoring ? resumeMeal : null);
                resumeMeal = null;
                if (!food) return false;
                beanTarget = null;
                if (!startedPatrol && !restoring)
                {
                    startedPatrol = true;
                    patrolGoal = habitat.PatrolPoint(home);
                }
                if (patrolGoal.HasValue)
                {
                    var point = patrolGoal.Value;
                    if (Vector3.ProjectOnPlane(point - position, Vector3.up).magnitude > 10 * Unit)
                    {
                        Move(point);
                        if (transform.position != position) return true;
                    }
                    patrolGoal = null;
                }
                if (!food.BeginMeal(this, Radius, dropHalfHeight))
                {
                    Move(food.transform.position, "runattack");
                    if (transform.position == position)
                    {
                        // GNOME.stateHitWall steps away before retrying the target.
                        var side = Vector3.Cross(Vector3.up, food.transform.position - position).normalized;
                        Move(position + side * (20 * Unit), "runattack");
                        if (transform.position == position) Move(position - side * (20 * Unit), "runattack");
                    }
                    return true;
                }
                meal = food;
                running = false;
                if (!restoring || !model.IsPlayingSequence("eatloop"))
                {
                    if (!model.PlaySequence("eatloop", holdAtEnd: true))
                    {
                        EndMeal();
                        return false;
                    }
                }
                if (!restoring)
                {
                    eatenSeconds = 0;
                    Vocalize($"gnome_eat{Random.Range(1,5):00}");
                    Debug.Log($"Gnome eating {name} {meal.name} clip={model.PlayingSequence} pos={position:F3}");
                }
            }
            bool finished = eatenSeconds >= model.SequenceDuration("eatloop");
            eatenSeconds += Time.deltaTime;
            if (meal.UpdateMeal(this, GnomeFood.Scale(data.GnomeHunger, eatenSeconds), finished))
            {
                if (!finished) return true;
                int count = Random.Range(1, 3);
                pickups.Drop(position + Vector3.up * (dropHalfHeight + 30f * Unit), count);
                Debug.Log($"Gnome ate {name} {meal.name} beans={count} pos={position:F3}");
            }
            EndMeal();
            model.PlaySequence(MovementClip(false, false), true);
            return true;
        }

        private void EndMeal()
        {
            if (meal) meal.CancelMeal(this);
            meal = null;
            resumeMeal = null;
        }

        private void Move(Vector3 target, string movementClip = null)
        {
            Vector3 delta = target - transform.position;
            delta.y = 0f;
            if (delta.sqrMagnitude < .01f) { Idle(); return; }
            var direction = delta.normalized;
            float step = Mathf.Min(delta.magnitude, speed * Time.deltaTime);
            if (habitat.CastWorld(transform.position, direction, step, Radius * .85f, out _) ||
                !TryFloor(transform.position + direction * step, out var destination))
            {
                nextWander = 0f;
                Idle();
                return;
            }
            transform.position = destination;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(delta), 8f * Time.deltaTime);
            bool carrying = held > 0;
            string clip = movementClip ?? MovementClip(true, carrying);
            if (model && (!running || runningWithCargo != carrying || !model.IsPlayingSequence(clip)) && model.ActiveOneShot == null)
            {
                running = true;
                runningWithCargo = carrying;
                model?.PlaySequence(clip, true);
            }
        }

        internal static string MovementClip(bool moving, bool carrying) =>
            moving ? (carrying ? "runcarryobject" : "runnormal") : (carrying ? "idlecarryobject" : "Breath");

        private void Idle()
        {
            if (!running || model?.ActiveOneShot != null) return;
            running = false;
            model?.PlaySequence(MovementClip(false, held > 0), true);
        }

        private float Radius => data.CollisionRadius > 0f ? data.CollisionRadius : 12f * Unit;
        private Vector3 PlayerCenter => playerBody ? playerBody.transform.TransformPoint(playerBody.center) : player.position;

        private bool TryFloor(Vector3 at, out Vector3 destination)
        {
            const float stepHeight = 25f * Unit;
            destination = at;
            var feet = at - Vector3.up * dropHalfHeight;
            if (!habitat.CastWorld(feet + Vector3.up * stepHeight, Vector3.down, stepHeight * 2f, 0f, out var floor) ||
                floor.normal.y < .65f) return false;
            destination.y = floor.point.y + dropHalfHeight;
            return true;
        }

        private bool KnockDown(double time)
        {
            var away = (transform.position - PlayerCenter).normalized;
            velocity = away * (data.FlipPushXY * Unit);
            velocity.y = data.FlipPushZ * Unit;
            if (motion == Motion.Flipendo) return true;

            EndMeal();
            beanTarget = null;
            DropHeld();
            running = retreating = false;
            if (lives > 0) lives--;
            knocked = true;
            knockStage = KnockStage.Falling;
            motion = Motion.Flipendo;
            canDespawnUntil = Time.time + 2f;
            var face = Vector3.ProjectOnPlane(-away, Vector3.up);
            if (face.sqrMagnitude > .001f) transform.rotation = Quaternion.LookRotation(face);
            model?.SetSurfaceContact(false);
            Vocalize($"gnome_ouch{Random.Range(1, 9):00}");
            model?.PlaySequence("KnockBack", tween: .1f, holdAtEnd: true);
            Debug.Log($"Gnome Flipendo knockdown {name}, lives={lives}");
            return true;
        }

        private void Vocalize(string cue)
        {
            float hearing = (data.SpiderSightRadius > 0f ? data.SpiderSightRadius : 400f) * Unit;
            if (!sounds || Time.time < voiceUntil || (director && director.ActiveScripts > 0) ||
                (PlayerCenter - transform.position).sqrMagnitude > hearing * hearing) return;
            float duration = sounds.PlaySpatial(transform.position, "Critters_sfx." + cue, hearing);
            voiceUntil = Time.time + duration;
        }

        private void TryPickup()
        {
            if (state == null || !playerBody || !playerBody.enabled || !playerBody.isGrounded) return;
            var offset = PlayerCenter - transform.position;
            float reach = playerBody.radius + Radius;
            if (Vector3.ProjectOnPlane(offset, Vector3.up).sqrMagnitude > reach * reach ||
                Mathf.Abs(offset.y) > playerBody.height * .5f + dropHalfHeight ||
                !habitat.CanSee(transform.position, PlayerCenter) || !spells.TryCarryGnome(this)) return;
            motion = Motion.Pickup;
            motionAt = Time.time + .2f;
            PlayCarryAnimation("Pickup", false, 1f, .15f);
        }

        internal bool CarryInput(bool press)
        {
            if (press && motion == Motion.Held)
            {
                motion = Motion.Release;
                motionAt = Time.time + .225f;
                PlayCarryAnimation("throw", false, 1.5f, 0f);
            }
            return true;
        }

        private void PlayCarryAnimation(string clip, bool loop, float rate, float tween)
        {
            if (visual && visual.Model && visual.Model.PlayBoneSequence(CarryBone, clip, loop, rate, tween, null))
                carrySequence = clip;
        }

        internal bool DropFromHarryDamage()
        {
            if (motion != Motion.Held && motion != Motion.Release) return false;
            ReleaseCarry();
            // Harry detaches the actor and lets it fall with 125 UU/s upward velocity.
            motion = Motion.Flipendo;
            canDespawnUntil = 0f;
            velocity = Vector3.up * (125f * Unit);
            model?.SetSurfaceContact(false);
            return true;
        }

        internal void CancelPickupForProjectileImpact()
        {
            if (motion != Motion.Pickup) return;
            ReleaseCarry();
            motion = Motion.Grounded;
        }

        private void ReleaseCarry()
        {
            if (!spells || !spells.ReleaseGnome(this)) return;
            visual?.SetWeaponVisible(true);
            if (carrySequence != null && visual && visual.Model)
                visual.Model.GetComponent<CutsceneBoneAnimation>()?.StopOwnedChannel(CarryBone, carrySequence);
            carrySequence = null;
        }

        private void UpdateMotion()
        {
            if (motion == Motion.Pickup || motion == Motion.Held || motion == Motion.Release)
            {
                if (!spells.TryCarryGnome(this))
                {
                    Land();
                    return;
                }
                if (savedCarryAnimation != null)
                {
                    if (visual && visual.Model && visual.Model.RestoreOwnedBoneSequence(savedCarryAnimation, null))
                        carrySequence = savedCarryAnimation.sequence;
                    savedCarryAnimation = null;
                }
                if (motion == Motion.Pickup)
                {
                    if (Time.time < motionAt) return;
                    motion = Motion.Held;
                    model?.SetSurfaceContact(false);
                    model?.PlaySequence("Pickup", true, 1.5f);
                    PlayCarryAnimation("throwhold", true, 1f, .1f);
                    Debug.Log("Harry picked up gnome " + name);
                }
                visual?.SetWeaponVisible(false);
                transform.SetPositionAndRotation(hand ? hand.position : PlayerCenter + player.forward * .4f,
                    player.rotation);
                if (motion != Motion.Release || Time.time < motionAt) return;
                Vector3 facing = habitat.View ? habitat.View.transform.forward : player.forward;
                velocity = habitat.ThrowVelocity(transform.position, PlayerCenter, facing);
                motion = Motion.Thrown;
                lives = 2;
                Vocalize($"gnome_gets_thrown{Random.Range(1, 11):00}");
                voiceUntil = Time.time;
                ReleaseCarry();
                model?.PlaySequence("KnockBack", playbackRate: 1.5f, holdAtEnd: true);
                Debug.Log($"Harry threw gnome {name} from {transform.position:F3} velocity={velocity:F3}");
                return;
            }
            AdvanceFlight(Time.deltaTime);
        }

        private void AdvanceFlight(float dt)
        {
            var from = transform.position;
            Vector3 gravity = habitat.ZoneGravityAt(from);
            var delta = velocity * dt + gravity * (.5f * dt * dt);
            velocity += gravity * dt;
            float distance = delta.magnitude;
            if (distance <= 0f) return;
            var direction = delta / distance;
            float radius = motion == Motion.Thrown ? 10f * Unit : Radius;
            float height = motion == Motion.Thrown ? 13f * Unit : dropHalfHeight;
            bool hit = habitat.CastBody(from, direction, distance, radius, height, out var contact);
            float travel = hit ? Mathf.Max(0f, contact.distance - .006f) : distance;
            var destination = from + direction * travel;
            // The shorter thrown cylinder can touch the burrow volume before the wall or floor.
            if ((motion == Motion.Thrown || (motion == Motion.Flipendo && Time.time < canDespawnUntil)) &&
                TryTouchBurrow(from, destination, radius, height)) return;
            if (hit && direction.y < 0f && contact.normal.y >= .65f)
            {
                transform.position = destination;
                if (TryFloor(destination, out var supported)) transform.position = supported;
                Land();
                return;
            }
            transform.position = destination;
            if (hit && Vector3.Dot(velocity, contact.normal) < 0f)
                velocity = Vector3.ProjectOnPlane(velocity, contact.normal);
            if (transform.position.y < home.y - 25f)
            {
                transform.position = home;
                Land();
                checkSupport = true;
            }
        }

        private bool TryTouchBurrow(Vector3 from, Vector3 destination, float radius, float height)
        {
            var hole = habitat.FindHole(from, destination, radius, height, out var touch);
            if (hole == null) return false;
            transform.position = touch;
            motion = Motion.Gone;
            habitat.SignalBurrow(hole);
            Vocalize($"GNO_crash{Random.Range(1, 6)}");
            habitat.Reward(touch, PlayerCenter, velocity, pickups);
            gameObject.SetActive(false);
            return true;
        }

        private void Land()
        {
            bool settle = motion == Motion.Settle;
            motion = Motion.Grounded;
            velocity = Vector3.zero;
            if (settle) return;
            knocked = true;
            BeginRecovery();
            Debug.Log("Gnome downbreath " + name);
        }

        // HGame GNOME stateGettingUp: downbreath 3 s, downdizzy, downbreath 2 s,
        // downdizzy; then get up unless Lives is exhausted.
        private void UpdateKnocked()
        {
            if (Time.time < knockAt) return;
            switch (knockStage)
            {
                case KnockStage.Falling:
                    BeginKnockStage(KnockStage.FirstRest, "downbreath", 3f, true);
                    Debug.Log("Gnome downbreath " + name);
                    break;
                case KnockStage.FirstRest:
                    BeginKnockStage(KnockStage.FirstDizzy, "downdizzy");
                    Debug.Log("Gnome downdizzy " + name);
                    break;
                case KnockStage.FirstDizzy:
                    BeginKnockStage(KnockStage.SecondRest, "downbreath", 2f, true);
                    break;
                case KnockStage.SecondRest:
                    BeginKnockStage(KnockStage.SecondDizzy, "downdizzy");
                    break;
                case KnockStage.SecondDizzy:
                    if (lives > 0) BeginKnockStage(KnockStage.Rising, "GetUp");
                    else BeginRecovery();
                    break;
                case KnockStage.Rising:
                    knocked = false;
                    retreating = true;
                    running = false;
                    retreatTarget = transform.position + Vector3.ProjectOnPlane(Random.onUnitSphere, Vector3.up) * (100f * Unit);
                    Debug.Log("Gnome got up " + name);
                    break;
            }
        }

        private void BeginRecovery()
        {
            Vocalize($"gnome_die{Random.Range(1, 7):00}");
            BeginKnockStage(KnockStage.FirstRest, "downbreath", 3f, true);
        }

        private void BeginKnockStage(KnockStage stage, string sequence, float rest = 0f, bool loop = false)
        {
            knockStage = stage;
            knockAt = Time.time + (loop ? rest : model ? model.SequenceDuration(sequence) : 0f);
            model?.PlaySequence(sequence, loop, holdAtEnd: !loop);
        }

        internal void DropHeld()
        {
            if (held <= 0) return;
            pickups?.Drop(transform.position + Vector3.up * (dropHalfHeight + .762f), held);
            held = 0;
            UpdateCarry();
            Debug.Log("Gnome dropped held beans");
        }

        private void OnDestroy()
        {
            EndMeal();
            ReleaseCarry();
            unregisterSpell?.Invoke();
        }

        private void UpdateCarry()
        {
            if (held <= 0)
            {
                if (carry) carry.SetActive(false);
                return;
            }
            if (carry == null)
            {
                carry = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                carry.name = "Gnome carried bean";
                carry.transform.SetParent(transform, false);
                carry.transform.localScale = Vector3.one * .12f;
                var collider = carry.GetComponent<Collider>(); if (collider) Destroy(collider);
                var renderer = carry.GetComponent<Renderer>();
                if (renderer) renderer.material.color = new Color(.95f, .65f, .1f);
            }
            carry.SetActive(true);
            carry.transform.position = transform.position + Vector3.up * 1.05f + transform.forward * .15f;
        }

        [System.Serializable] private sealed class Snapshot
        {
            public Vector3 wander, retreatTarget;
            public int lives, held;
            public string meal;
            public float eatenSeconds;
            public bool running, runningWithCargo, knocked, retreating, startedPatrol;
            public float voiceWait;
            public KnockStage stage;
            public float knockWait, wanderWait, stealWait, motionWait, despawnWait;
            public Motion motion;
            public Vector3 velocity;
            public CutsceneBoneAnimation.SavedChannel carryAnimation;
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot {
            wander = wander, retreatTarget = retreatTarget, retreating = retreating, voiceWait = Mathf.Max(0f, voiceUntil - Time.time),
            lives = lives, held = held, running = running, runningWithCargo = runningWithCargo,
            meal = meal ? meal.name : resumeMeal, eatenSeconds = eatenSeconds,
            startedPatrol = startedPatrol,
            knocked = knocked, stage = knockStage, knockWait = Mathf.Max(0f, knockAt - Time.time),
            wanderWait = Mathf.Max(0f, nextWander - Time.time), stealWait = Mathf.Max(0f, nextSteal - Time.time),
            motion = motion, velocity = velocity, motionWait = Mathf.Max(0f, motionAt - Time.time),
            despawnWait = Mathf.Max(0f, canDespawnUntil - Time.time),
            carryAnimation = carrySequence != null && visual && visual.Model
                ? visual.Model.GetComponent<CutsceneBoneAnimation>()?.CaptureOwnedChannel(CarryBone, carrySequence)
                : savedCarryAnimation
        });

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            EndMeal();
            resumeMeal = saved.meal;
            startedPatrol = saved.startedPatrol;
            patrolGoal = null;
            eatenSeconds = saved.eatenSeconds;
            ReleaseCarry();
            StopAllCoroutines();
            wander = saved.wander;
            retreatTarget = saved.retreatTarget;
            retreating = saved.retreating;
            voiceUntil = Time.time + saved.voiceWait;
            beanTarget = null;
            lives = saved.lives;
            held = saved.held;
            running = saved.running;
            runningWithCargo = saved.runningWithCargo;
            knocked = saved.knocked;
            motion = saved.motion;
            velocity = saved.velocity;
            motionAt = Time.time + saved.motionWait;
            canDespawnUntil = Time.time + saved.despawnWait;
            savedCarryAnimation = saved.carryAnimation;
            checkSupport = motion == Motion.Grounded;
            knockStage = saved.stage;
            knockAt = Time.time + saved.knockWait;
            nextWander = Time.time + saved.wanderWait;
            nextSteal = Time.time + saved.stealWait;
            UpdateCarry();
            if (!knocked && isActiveAndEnabled) StartCoroutine(ResumeVisualTransition());
        }

        private IEnumerator ResumeVisualTransition()
        {
            yield return null;
            if (!knocked && model && !model.OnSequenceFinished("Pickup", Idle, completeIfHeld: true))
                model.OnSequenceFinished("runattack", Idle, completeIfHeld: true);
        }

        internal void ReportForVerification() =>
            Debug.Log($"MECH GNOME {name} pos={transform.position:F3} motion={motion} knocked={knocked} " +
                $"stage={knockStage} velocity={velocity:F3} active={gameObject.activeInHierarchy} " +
                $"clip={model?.PlayingSequence} food={meal?.name} scale={meal?.transform.localScale.x:F3} held={held} sight={data.SpiderSightRadius} " +
                $"soleGap={(model ? Sole() - transform.position.y + dropHalfHeight : 0):F3}");
    }
}
