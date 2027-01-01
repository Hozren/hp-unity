using System;
using System.Collections.Generic;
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
    internal sealed class HorklumpsPoison : MonoBehaviour, IMapCheckpoint
    {
        private const float Unit = .0254f;
        private const float RotatorDegrees = 360f / 65536f;
        private const float HeadTurnRate = 50000f * RotatorDegrees;
        private const string CarryBone = "bip01 Spine1";
        private static readonly bool Verify = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
        private enum HeadMotion { Dropped, Falling, Held, PreparingThrow, Thrown, Burst, PickingUp }
        private static readonly string[] IdleClips = { "idle1", "Idle2", "idle3" };
        private CharacterModel model;
        private CutsceneDirector director;
        private string cutName;
        private Transform harry;
        private CharacterController controller;
        private MapParticleEffects particles;
        private MapSoundEffects sounds;
        private readonly List<Cloud> clouds = new List<Cloud>();
        private float damage, triggerDistance, nextDecision, nextCloud, cloudLife, cloudRadius, cloudInterval;
        private UnrealPackage models;
        private Collider world;
        private CharacterModel stem, head;
        private Vector3 headVelocity, headDrift, headFallDirection;
        private bool headFallOver;
        private float headTurnAt;
        private HeadMotion headMotion;
        private float wiltAt, throwAt, headRadius, headHalfHeight;
        private Transform hand;
        private SpellInteraction spells;
        private PlayableHarryVisual carrier;
        private string carryClip;
        private CutsceneBoneAnimation.SavedChannel restoredCarry;
        private HeadMotion beforePickup;
        private bool stemWilting;
        private GnomeAI eater;
        private bool eaten;
        private Vector3 wholeScale;
        private ActorProperties target;
        private float targetRadius, targetHeight;

        internal bool AvailableToGnome => isActiveAndEnabled && !stem && !eaten && !eater &&
            !(director && director.HoldsActor(cutName));

        internal bool BeginMeal(GnomeAI gnome, float radius, float height)
        {
            var delta = transform.position - gnome.transform.position;
            if (!AvailableToGnome || !GnomeFood.Touching(delta.x * delta.x + delta.z * delta.z,
                delta.y, radius + headRadius, height + headHalfHeight)) return false;
            eater = gnome;
            return true;
        }

        private void MealScale(float scale)
        {
            transform.localScale = wholeScale * scale;
            if (target == null) return;
            target.CollisionRadius = targetRadius * scale;
            target.CollisionHeight = targetHeight * scale;
        }

        internal bool UpdateMeal(GnomeAI gnome, float scale, bool finish)
        {
            if (eater != gnome || stem || eaten || !isActiveAndEnabled) return false;
            if (!finish) { MealScale(scale); return true; }
            eaten = true;
            eater = null;
            model.Renderer.enabled = false;
            MealScale(1);
            return true;
        }

        internal void CancelMeal(GnomeAI gnome)
        {
            if (eater != gnome) return;
            eater = null;
            MealScale(1);
        }

        internal static void Install(Transform host, CharacterModel model, Transform player, ActorProperties data,
            string cutName, UnrealPackage models, Collider world)
        {
            var mushroom = host.gameObject.AddComponent<HorklumpsPoison>();
            mushroom.model = model;
            mushroom.wholeScale = host.localScale;
            mushroom.cutName = cutName;
            mushroom.harry = player;
            mushroom.models = models;
            mushroom.world = world;
            mushroom.controller = player ? player.GetComponent<CharacterController>() : null;
            mushroom.damage = data.CloudDamage;
            mushroom.triggerDistance = data.CloudTriggerDistance ?? 5.08f;
            mushroom.cloudLife = data.CloudLifetime;
            mushroom.cloudRadius = data.CloudRadius;
            mushroom.cloudInterval = data.CloudDamageInterval;
            mushroom.headRadius = data.CollisionRadius * host.localScale.x;
            mushroom.headHalfHeight = data.CollisionHeight * host.localScale.y;
            mushroom.nextDecision = Time.time + UnityEngine.Random.Range(0, 2);
            mushroom.nextCloud = Time.time + 2f;
        }

        internal static void Register(PackageExport actor, Transform root, SpellInteraction spells,
            MapLightSettings settings, string stateAtLoad)
        {
            var data = settings.Read(actor).CloneLighting();
            if (!data.PresentIn(stateAtLoad) || data.VulnerableToSpell == 0) return;
            var host = root.Find(actor.Name);
            var mushroom = host ? host.GetComponent<HorklumpsPoison>() : null;
            if (!mushroom) return;
            data.ProjTarget = data.CollideActors = true;
            mushroom.target = data;
            mushroom.targetRadius = data.CollisionRadius;
            mushroom.targetHeight = data.CollisionHeight;
            spells.Register(actor, data, _ => mushroom.Cut(), () => host.position,
                () => mushroom.isActiveAndEnabled && !mushroom.stem && !mushroom.eaten);
        }

        private void Start()
        {
            director = GetComponentInParent<CutsceneDirector>();
            particles = GetComponentInParent<MapParticleEffects>();
            sounds = GetComponentInParent<MapSoundEffects>();
            spells = GetComponentInParent<SpellInteraction>();
        }

        private void Update()
        {
            if (!harry && MapSavePoints.Current != null)
            {
                harry = MapSavePoints.Current.Player;
                controller = harry ? harry.GetComponent<CharacterController>() : null;
            }
            UpdateClouds();
            if (eaten) return;
            if (stem)
            {
                if (!stemWilting && Time.time >= wiltAt)
                {
                    stemWilting = true;
                    stem.PlaySequence("Die", holdAtEnd: true);
                    if (Verify) Debug.Log($"HORK wilt actor={name} time={Time.time:F4}");
                }
                UpdateHead();
                return;
            }
            if (Time.time < nextDecision || (director && director.HoldsActor(cutName))) return;
            if (string.Equals(model.ActiveOneShot, "Attack", StringComparison.OrdinalIgnoreCase)) return;
            model.SetIdle(IdleClips[UnityEngine.Random.Range(0, IdleClips.Length)]);
            nextDecision = Time.time + UnityEngine.Random.Range(0, 2);
            if (!harry || (director && director.PlayerCaptured) ||
                Vector3.Distance(harry.position, transform.position) >= triggerDistance) return;
            if (Time.time > nextCloud)
            {
                nextCloud = Time.time + 2f;
                SpawnCloud(transform.position - Vector3.up * (10f * Unit), "Hork01", cloudInterval);
            }
            if (model.PlaySequence("Attack", holdAtEnd: true))
                nextDecision += model.SequenceDuration("Attack");
        }

        private bool Cut()
        {
            if (eaten || stem) return false;
            if (eater) CancelMeal(eater);
            if (!CreatePieces()) return false;
            wiltAt = Time.time + 2f;
            headMotion = world ? HeadMotion.Falling : HeadMotion.Dropped;
            headVelocity = Vector3.zero;
            // Original tempY and tempX map to Unity X and Z. Each is chosen
            // independently once and applied as a displacement per falling tick.
            headDrift = new Vector3(RandomHeadDrift(), 0f, RandomHeadDrift());
            headFallOver = world;
            headTurnAt = 0f;
            OrientFallingHead();
            if (Time.time > nextCloud)
            {
                nextCloud = Time.time + 2f;
                SpawnCloud(transform.position, "Hork02", .5f);
            }
            PlayHeadSound("General.horklump_mushroom_head_popoff", transform.position);
            if (Verify) Debug.Log($"HORK cut actor={name} time={Time.time:F4} head={head.transform.parent.position:F3}");
            return true;
        }

        private bool CreatePieces()
        {
            var stemMesh = Array.Find(models.Exports, item => item.Name == "skhorklumpsStemMesh");
            var headMesh = Array.Find(models.Exports, item => item.Name == "skhorklumpsHeadMesh");
            if (stemMesh == null || headMesh == null) return false;
            stem = CreatePiece("Stem", stemMesh, 0f);
            head = CreatePiece("Head", headMesh, 35f * .0254f);
            head.SetIdle("idlehead");
            model.Renderer.enabled = false;
            return true;
        }

        private CharacterModel CreatePiece(string name, PackageExport mesh, float height)
        {
            var body = new GameObject(name).transform;
            body.SetParent(transform, false);
            body.position = transform.position + Vector3.up * height;
            return CharacterModel.Create(models, mesh, body);
        }

        private static float RandomHeadDrift()
        {
            float magnitude = UnityEngine.Random.value * (4f * Unit);
            return UnityEngine.Random.Range(0, 2) == 0 ? -magnitude : magnitude;
        }

        private void OrientFallingHead()
        {
            var body = head.transform.parent;
            var seed = body.rotation.eulerAngles;
            float pitch = -RandomHeadAngle(8191);
            float yaw = RandomHeadAngle(16384);
            float roll = -RandomHeadAngle(16384);
            var rotation = Quaternion.Euler(seed.x + pitch, seed.y + yaw, seed.z + roll);
            // Rotator(Vec(1,1,1) >> seed) discards roll after rotating the vector.
            headFallDirection = rotation * Vector3.one.normalized;
            body.rotation = Quaternion.LookRotation(headFallDirection, Vector3.up);
            if (Verify)
                Debug.Log($"HORK fallover actor={name} time={Time.time:F4} seed={seed:F4} jitter={new Vector3(pitch, yaw, roll):F4} " +
                    $"forward={body.forward:F4} drift={headDrift:F4}");
        }

        private static float RandomHeadAngle(int nativeUnits) =>
            (int)(nativeUnits * .2f * (UnityEngine.Random.value * 2f - 1f)) * RotatorDegrees;

        private void UpdateHeadTurn()
        {
            if (headTurnAt <= 0f || Time.time < headTurnAt) return;
            var body = head.transform.parent;
            var angles = body.rotation.eulerAngles;
            // HitWall writes vMoveDirRot but TurnTo uses the previous vMoveDir.
            float desired = Mathf.Atan2(headFallDirection.x, headFallDirection.z) * Mathf.Rad2Deg;
            float yaw = ActorProperties.StepYaw(angles.y, desired, HeadTurnRate, Time.deltaTime);
            body.rotation = Quaternion.Euler(angles.x, yaw, angles.z);
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, desired)) > RotatorDegrees) return;
            headTurnAt = 0f;
            OrientFallingHead();
        }

        private void MoveHead()
        {
            var body = head.transform.parent;
            var habitat = spells?.Gnomes;
            if (habitat == null) return;
            float step = Time.deltaTime;
            Vector3 gravity = habitat.ZoneGravityAt(body.position);
            Vector3 delta = headVelocity * step + gravity * (.5f * step * step);
            if (headFallOver && headMotion == HeadMotion.Falling && headTurnAt <= 0f) delta += headDrift;
            headVelocity += gravity * step;
            float distance = delta.magnitude;
            if (distance <= 0f) return;
            Vector3 direction = delta / distance;
            if (!habitat.CastBody(body.position, direction, distance, headRadius, headHalfHeight, out var hit))
            {
                body.position += delta;
                return;
            }
            if (headVelocity.y <= 0f && hit.normal.y > .5f)
            {
                body.position += direction * Mathf.Max(0f, hit.distance - .002f);
                if (headMotion == HeadMotion.Thrown) BurstHead(body.position);
                else
                {
                    headMotion = HeadMotion.Dropped;
                    headVelocity = Vector3.zero;
                    if (Verify) Debug.Log($"HORK rest actor={name} time={Time.time:F4} position={body.position:F3}");
                }
                return;
            }
            headVelocity = Vector3.ProjectOnPlane(headVelocity, hit.normal);
            if (headFallOver && headTurnAt <= 0f)
            {
                // Leave the head at its pre-impact position during the native wall state.
                headTurnAt = Time.time + .5f;
                if (Verify) Debug.Log($"HORK wall-turn actor={name} time={Time.time:F4} position={body.position:F4} normal={hit.normal:F4}");
                return;
            }
            body.position += direction * Mathf.Max(0f, hit.distance - .002f);
        }

        private bool CanPickUpHead()
        {
            if (!controller || !controller.enabled || !controller.isGrounded ||
                (headMotion != HeadMotion.Dropped && headMotion != HeadMotion.Falling) ||
                (director && director.PlayerCaptured) || Hp2.Player.CampaignPauseMenu.BlocksGameplayInput) return false;
            Vector3 center = controller.transform.TransformPoint(controller.center);
            Vector3 delta = center - head.transform.parent.position;
            float reach = controller.radius + headRadius;
            return Mathf.Abs(delta.y) <= controller.height * .5f + headHalfHeight &&
                delta.x * delta.x + delta.z * delta.z <= reach * reach &&
                spells.Gnomes.CanSee(head.transform.parent.position, center);
        }

        internal bool CarryInput(bool press)
        {
            if (press && headMotion == HeadMotion.Held)
            {
                throwAt = Time.time + .225f;
                headMotion = HeadMotion.PreparingThrow;
                PlayCarry("throw", rate: 1.5f, tween: 0f);
                if (Verify) Debug.Log($"HORK throw-start actor={name} time={Time.time:F4}");
            }
            return true;
        }

        internal bool DropFromHarry(string reason)
        {
            if (headMotion != HeadMotion.Held && headMotion != HeadMotion.PreparingThrow) return false;
            headMotion = HeadMotion.Falling;
            headVelocity = Vector3.up * (125f * Unit);
            ReleaseCarry();
            if (Verify) Debug.Log($"HORK {reason}-drop actor={name} time={Time.time:F4} velocity={headVelocity:F3}");
            return true;
        }

        internal void CancelPickup()
        {
            if (headMotion != HeadMotion.PickingUp) return;
            headMotion = beforePickup;
            ReleaseCarry();
        }

        private void ReleaseCarry()
        {
            spells?.ReleaseHorklump(this);
            if (carrier && carrier.Model)
            {
                carrier.SetWeaponVisible(true);
                if (carryClip != null) carrier.Model.GetComponent<CutsceneBoneAnimation>()?.StopOwnedChannel(CarryBone, carryClip);
            }
            hand = null;
            carryClip = null;
        }

        private void PlayCarry(string clip, bool looping = false, float rate = 1f, float tween = .15f)
        {
            if (carrier && carrier.Model && carrier.Model.PlayBoneSequence(CarryBone, clip, looping, rate, tween, null))
                carryClip = clip;
        }

        private void UpdateHead()
        {
            if (!head || !spells) return;
            if (headMotion == HeadMotion.Held || headMotion == HeadMotion.PreparingThrow || headMotion == HeadMotion.PickingUp)
            {
                if (!harry || !spells.ClaimHorklump(this, restoring: true)) return;
                if (!carrier) carrier = harry.GetComponent<PlayableHarryVisual>();
                if (restoredCarry != null)
                {
                    if (carrier && carrier.Model && carrier.Model.RestoreOwnedBoneSequence(restoredCarry, null))
                        carryClip = restoredCarry.sequence;
                    restoredCarry = null;
                }
                if (headMotion == HeadMotion.PickingUp)
                {
                    if (Time.time < throwAt) return;
                    headMotion = HeadMotion.Held;
                    headVelocity = Vector3.zero;
                    headFallOver = false;
                    headTurnAt = 0f;
                    PlayCarry("throwhold", looping: true, tween: .1f);
                    if (Verify) Debug.Log($"HORK attach actor={name} time={Time.time:F4}");
                }
                if (!hand && carrier) hand = PlayableHarryVisual.FindWeaponSocket(carrier.Model);
                if (carrier) carrier.SetWeaponVisible(false);
                Vector3 point = hand ? hand.position : harry.position + harry.forward * .4f;
                head.transform.parent.SetPositionAndRotation(point, hand ? hand.rotation : harry.rotation);
                if (headMotion != HeadMotion.PreparingThrow || Time.time < throwAt) return;
                var camera = spells.Gnomes.View;
                Vector3 facing = camera ? camera.transform.forward : harry.forward;
                headVelocity = (facing + Vector3.up * .5f).normalized * (400f * Unit);
                headMotion = HeadMotion.Thrown;
                ReleaseCarry();
                if (Verify) Debug.Log($"HORK launch actor={name} time={Time.time:F4} from={point:F3} velocity={headVelocity:F3}");
                return;
            }

            UpdateHeadTurn();
            if (CanPickUpHead() && spells.ClaimHorklump(this))
            {
                if (!carrier) carrier = harry.GetComponent<PlayableHarryVisual>();
                beforePickup = headMotion;
                headMotion = HeadMotion.PickingUp;
                throwAt = Time.time + .2f;
                PlayCarry("Pickup");
                if (Verify) Debug.Log($"HORK pickup actor={name} time={Time.time:F4}");
                return;
            }
            if (headMotion == HeadMotion.Falling || headMotion == HeadMotion.Thrown) MoveHead();
        }

        private void BurstHead(Vector3 point)
        {
            headMotion = HeadMotion.Burst;
            head.transform.parent.gameObject.SetActive(false);
            PlayHeadSound("General.horklump_mushroom_head_explode", point);
            SpawnCloud(point, "Hork04", 0f);
            sounds?.PlaySpatial(point, "Magic_sfx.spell_hit", 2000f * Unit);
            if (Verify) Debug.Log($"HORK land actor={name} time={Time.time:F4} position={point:F3}");
            if (!director || !director.PlayerCaptured)
            {
                MapSavePoints.Current?.Hurt(1);
                spells.ApplyThrownPoison(point);
            }
        }

        private void PlayHeadSound(string key, Vector3 position) =>
            sounds?.PlaySpatial(position, key, 95000f * Unit, UnityEngine.Random.Range(.6f, 1f),
                pitch: UnityEngine.Random.Range(.8f, 1.2f));

        [Serializable] private sealed class Cloud
        {
            public string effect;
            public Vector3 position;
            public float life, timer, interval;
            public bool ready;
            [NonSerialized] public Transform emitter;
        }

        private void SpawnCloud(Vector3 position, string effect, float interval)
        {
            var cloud = new Cloud { effect = effect, position = position, life = effect == "Hork04" ? 1.5f : cloudLife,
                interval = interval, ready = interval > 0f };
            CreateCloudEmitter(cloud);
            clouds.Add(cloud);
            if (interval > 0f)
                sounds?.PlaySpatial(position, $"Adv11_COS.ss_COS_venomland_0{UnityEngine.Random.Range(1, 7)}E", 3000f * Unit,
                    UnityEngine.Random.Range(.6f, 1f), pitch: UnityEngine.Random.Range(.5f, 1.6f));
        }

        private void CreateCloudEmitter(Cloud cloud)
        {
            if (particles)
                cloud.emitter = particles.CreateEmitter(cloud.effect, particles.transform,
                    particles.transform.InverseTransformPoint(cloud.position), true);
        }

        private void UpdateClouds()
        {
            for (int i = clouds.Count - 1; i >= 0; i--)
            {
                var cloud = clouds[i];
                cloud.life -= Time.deltaTime;
                if (cloud.life <= 0f)
                {
                    StopCloud(cloud);
                    clouds.RemoveAt(i);
                    continue;
                }
                if (cloud.interval <= 0f) continue;
                cloud.timer += Time.deltaTime;
                if (cloud.timer > cloud.interval)
                {
                    cloud.timer = 0f;
                    cloud.ready = true;
                }
                if (!cloud.ready || !controller || !controller.enabled) continue;
                if (Vector3.Distance(harry.position, cloud.position) > controller.radius + cloudRadius) continue;
                cloud.ready = false;
                if ((!director || !director.PlayerCaptured) && damage > 0f)
                {
                    var applied = MapSavePoints.Current?.Hurt((int)damage);
                    if (Verify) Debug.Log($"HORK spores {name} damage={applied}");
                }
            }
        }

        private static void StopCloud(Cloud cloud)
        {
            if (cloud.emitter) cloud.emitter.GetComponent<OriginalParticleEmitter>().Shutdown();
        }

        [Serializable] private sealed class Snapshot
        {
            public float decision, cloud, wilt, throwWait, headTurnWait;
            public bool headFallOver, headTurning;
            public Vector3 headDrift, headFallDirection;
            public string stem, head;
            public Vector3 headVelocity;
            public bool headFalling, stemWilting, eaten;
            public HeadMotion headMotion, beforePickup;
            public CutsceneBoneAnimation.SavedChannel carry;
            public List<Cloud> activeClouds;
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot
        {
            decision = Mathf.Max(0f, nextDecision - Time.time), cloud = Mathf.Max(0f, nextCloud - Time.time),
            wilt = Mathf.Max(0f, wiltAt - Time.time), throwWait = Mathf.Max(0f, throwAt - Time.time),
            stem = stem ? stem.CaptureVisualState() : null, head = head ? head.CaptureVisualState() : null,
            headVelocity = headVelocity, headMotion = headMotion, beforePickup = beforePickup,
            headFallOver = headFallOver, headTurning = headTurnAt > 0f,
            headTurnWait = Mathf.Max(0f, headTurnAt - Time.time), headDrift = headDrift,
            headFallDirection = headFallDirection,
            stemWilting = stemWilting, activeClouds = clouds, eaten = eaten,
            carry = carryClip != null && carrier && carrier.Model
                ? carrier.Model.GetComponent<CutsceneBoneAnimation>()?.CaptureOwnedChannel(CarryBone, carryClip)
                : restoredCarry
        });

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            eater = null;
            eaten = saved.eaten;
            MealScale(1);
            nextDecision = Time.time + saved.decision;
            nextCloud = Time.time + saved.cloud;
            foreach (var cloud in clouds) StopCloud(cloud);
            clouds.Clear();
            if (saved.activeClouds != null)
                foreach (var cloud in saved.activeClouds)
                {
                    if (!particles) particles = GetComponentInParent<MapParticleEffects>();
                    CreateCloudEmitter(cloud);
                    clouds.Add(cloud);
                }
            if (string.IsNullOrEmpty(saved.stem) || string.IsNullOrEmpty(saved.head))
            {
                model.Renderer.enabled = !eaten;
                if (!stem) return;
                Destroy(stem.transform.parent.gameObject);
                Destroy(head.transform.parent.gameObject);
                stem = head = null;
                headMotion = HeadMotion.Dropped;
                headFallOver = false;
                headTurnAt = 0f;
                ReleaseCarry();
                return;
            }
            if (!stem && !CreatePieces()) return;
            stem.RestoreCheckpoint(saved.stem);
            head.RestoreCheckpoint(saved.head);
            stemWilting = saved.stemWilting || (saved.activeClouds == null && saved.wilt == 0f);
            wiltAt = Time.time + saved.wilt;
            throwAt = Time.time + saved.throwWait;
            headVelocity = saved.headVelocity;
            headDrift = saved.headDrift;
            headFallDirection = saved.headFallDirection;
            headFallOver = saved.headFallOver;
            headTurnAt = saved.headTurning ? Time.time + saved.headTurnWait : 0f;
            headMotion = saved.headFalling && world ? HeadMotion.Falling : saved.headMotion;
            beforePickup = saved.beforePickup;
            restoredCarry = saved.carry;
            if (headMotion == HeadMotion.Burst) head.transform.parent.gameObject.SetActive(false);
        }
    }
}
