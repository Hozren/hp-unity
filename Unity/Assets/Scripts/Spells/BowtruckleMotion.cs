using System;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Spells
{
    internal sealed class BowtruckleMotion : MonoBehaviour, IMapCheckpoint
    {
        private enum Pose { Idle, Walk, Chase, Throw, Taunt, React, Gone, CutReaction }

        [Serializable] private sealed class Snapshot
        {
            public Pose pose;
            public Vector3 destination, twigVelocity;
            public float wait, releaseWait, twigWait;
            public bool held;
            public string twig;
        }

        private const float TwigGravity = 256f * .0254f;
        private CharacterModel model, twig;
        private CharacterController player;
        private CutsceneDirector director;
        private Collider world;
        private Transform mapRoot, hand;
        private ContainerDrops drops;
        private MapParticleEffects particles;
        private MapSoundEffects sounds;
        private ActorProperties data;
        private UnrealPackage props;
        private PackageExport twigMesh;
        private Vector3 home, destination, twigVelocity;
        private string cutName;
        private Pose pose;
        private bool held;
        private float due, releaseAt, twigUntil;

        internal static void Install(UnrealPackage map, Transform root, SpellInteraction spells,
            MapLightSettings settings, string stateAtLoad, ContainerDrops drops)
        {
            UnrealPackage props = null;
            PackageExport twigMesh = null;
            var player = root.GetComponentInChildren<CharacterController>(true);
            var world = root.Find("Map geometry")?.GetComponent<Collider>();
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (!string.Equals(map.ClassName(actor), "Bowtruckle", StringComparison.OrdinalIgnoreCase)) continue;
                var data = settings.Read(actor).CloneLighting();
                if (!data.PresentIn(stateAtLoad)) continue;
                var host = root.Find(actor.Name);
                var model = host ? host.GetComponentInChildren<CharacterModel>(true) : null;
                if (!model) continue;
                if (props == null)
                {
                    props = UnrealPackage.Open(Path.Combine(Path.GetDirectoryName(map.Path), "..", "System", "HProps.u"));
                    twigMesh = Array.Find(props.Exports, item => item.Name == "skWiggentreeBarkMesh");
                }
                var motion = host.gameObject.AddComponent<BowtruckleMotion>();
                motion.model = model;
                motion.props = props;
                motion.twigMesh = twigMesh;
                motion.player = player;
                motion.world = world;
                motion.mapRoot = root;
                motion.drops = drops;
                motion.particles = root.GetComponent<MapParticleEffects>();
                motion.sounds = root.GetComponent<MapSoundEffects>();
                motion.data = data;
                motion.cutName = string.IsNullOrEmpty(data.CutName) ? actor.Name : data.CutName;
                motion.home = host.position;
                motion.hand = Array.Find(model.Bones, bone => string.Equals(bone.name, "bip01 R Hand", StringComparison.OrdinalIgnoreCase));
                motion.Enter(Pose.Idle);
                if (data.VulnerableToSpell == 0) continue;
                data.ProjTarget = data.CollideActors = true;
                spells.Register(actor, data, _ => motion.Cut(), () => host.position,
                    () => motion.isActiveAndEnabled && motion.pose != Pose.Gone && motion.pose != Pose.CutReaction);
            }
        }

        private void Start() => director = GetComponentInParent<CutsceneDirector>();

        private void Update()
        {
            if (twig && !held) AdvanceTwig();
            if (pose == Pose.CutReaction)
            {
                if (Time.time >= due)
                {
                    particles?.SpawnAt("Sticks3", mapRoot.InverseTransformPoint(transform.position));
                    pose = Pose.Gone;
                }
                return;
            }
            if (!player || pose == Pose.Gone || (director && (director.HoldsActor(cutName) || director.PlayerCaptured))) return;
            Vector3 target = player.transform.position;
            Vector3 offset = target - transform.position;
            float distance = offset.magnitude;
            if (pose == Pose.Throw && held && Time.time >= releaseAt) LaunchTwig(target);
            if (pose == Pose.Throw || pose == Pose.Taunt || pose == Pose.React)
            {
                if (Time.time < due) return;
                if (held) RemoveTwig();
                Enter(Pose.Idle);
                return;
            }
            if (distance <= data.CollisionRadius + player.radius &&
                Mathf.Abs(offset.y) <= data.CollisionHeight + player.height * .5f)
            {
                Face(target);
                if (data.BowtruckleContactDamage > 0) MapSavePoints.Current?.Hurt(data.BowtruckleContactDamage);
                Enter(Pose.React);
                return;
            }
            float tauntRange = data.BowtruckleTauntRange;
            bool nearHome = Vector3.Distance(home, transform.position) <= tauntRange;
            if (nearHome && distance <= data.SpiderSightRadius * .0254f &&
                (!world || !world.Raycast(new Ray(transform.position, offset.normalized), out _, distance)))
            {
                if (distance <= data.BowtruckleAttackRange)
                {
                    Enter(Pose.Chase);
                    MoveTowards(target);
                }
                else
                {
                    Face(target);
                    bool taunt = distance > tauntRange && Random.value < data.BowtruckleTauntChance;
                    Enter(taunt ? Pose.Taunt : Pose.Throw);
                }
                return;
            }
            if (pose == Pose.Chase || (pose == Pose.Idle && Time.time >= due))
            {
                Vector2 point = Random.insideUnitCircle * data.BowtruckleWander;
                destination = nearHome ? home + new Vector3(point.x, 0f, point.y) : home;
                Enter(Pose.Walk);
            }
            if (pose == Pose.Walk && !MoveTowards(destination)) Enter(Pose.Idle);
        }

        private bool MoveTowards(Vector3 target)
        {
            Vector3 direction = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
            float step = data.GroundSpeed.GetValueOrDefault() * .0254f * Time.deltaTime;
            if (step <= 0f || direction.sqrMagnitude <= step * step) return false;
            Vector3 origin = transform.position;
            Vector3 next = origin + direction.normalized * step;
            if (world)
            {
                if (world.Raycast(new Ray(origin, direction.normalized), out _, step + data.CollisionRadius) ||
                    !world.Raycast(new Ray(next + Vector3.up * .65f, Vector3.down), out var floor, 1.6f) ||
                    floor.normal.y < .7f) return false;
                if (world.Raycast(new Ray(origin + Vector3.up * .65f, Vector3.down), out var current, 1.6f))
                    next.y += floor.point.y - current.point.y;
            }
            transform.SetPositionAndRotation(next, Quaternion.LookRotation(direction));
            return true;
        }

        private void Face(Vector3 target)
        {
            Vector3 direction = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
            if (direction.sqrMagnitude > .0001f) transform.rotation = Quaternion.LookRotation(direction);
        }

        private void Enter(Pose next)
        {
            if (pose == next && next != Pose.Idle) return;
            pose = next;
            switch (pose)
            {
                case Pose.Idle:
                    model.SetIdle("Idle");
                    due = Time.time + Random.Range(2f, 3f);
                    break;
                case Pose.Walk: model.SetIdle("Walk"); break;
                case Pose.Chase: model.SetIdle("walkexcited"); break;
                case Pose.Taunt: Play("Taunt"); break;
                case Pose.React: Play("React"); break;
                case Pose.Throw:
                    Play("Attack");
                    releaseAt = Time.time + .5f;
                    if (data.BowtruckleThrowDelay <= 1.5f)
                        due = releaseAt + Mathf.Max(.01f, data.BowtruckleThrowDelay);
                    if (!twig && hand && twigMesh != null) CreateTwig(true);
                    break;
            }
        }

        private void Play(string clip)
        {
            model.PlaySequence(clip, holdAtEnd: true);
            due = Time.time + model.SequenceDuration(clip);
        }

        private bool Cut()
        {
            if (pose == Pose.Gone || pose == Pose.CutReaction) return false;
            pose = Pose.CutReaction;
            var sound = $"Critters_sfx.BOW_ouch_{Random.Range(1, 8):00}";
            due = Time.time + (sounds ? sounds.PlaySpatial(transform.position, sound, 1600f * .0254f, 2f) : 0f);
            particles?.SpawnAt("Sticks2", mapRoot.InverseTransformPoint(transform.position));
            if (held) RemoveTwig();
            model.Renderer.enabled = false;
            var rotation = Quaternion.Euler(Random.Range(0f, 360f), Random.Range(0f, 360f), 0f);
            var bark = drops.Spawn("WiggentreeBark", name + "/bark",
                transform.position + Vector3.up * (data.CollisionHeight + .762f), rotation, false, out _,
                sourcePosition: transform.position, drawScale: data.BowtruckleTwigScale > 0f ? data.BowtruckleTwigScale : null);
            if (bark)
            {
                var horizontal = Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up) * Vector3.forward;
                float speed = Random.Range(data.BowtruckleBarkMin, data.BowtruckleBarkMax);
                bark.linearVelocity = horizontal * speed + Vector3.up * Random.Range(2.54f, 5.08f);
            }
            return true;
        }

        private void CreateTwig(bool attach)
        {
            var body = new GameObject(name + " twig").transform;
            PlaceTwig(body, attach);
            twig = CharacterModel.Create(props, twigMesh, body);
            twig.ApplyPlacedAnimation("All", false, 0f, 0f);
            held = attach;
        }

        private void PlaceTwig(Transform body, bool attach)
        {
            Transform parent = attach ? hand : mapRoot;
            body.SetParent(parent, !attach);
            if (attach) body.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            float scale = data.BowtruckleTwigScale > 0f ? data.BowtruckleTwigScale : 1f;
            body.localScale = Vector3.one * (scale / Mathf.Max(.001f, Mathf.Abs(parent.lossyScale.y)));
        }

        private void LaunchTwig(Vector3 target)
        {
            var body = twig.transform.parent;
            held = false;
            PlaceTwig(body, false);
            float flightTime = Mathf.Max(.1f, data.BowtruckleThrowTime);
            twigVelocity = (target - body.position) / flightTime + Vector3.up * (TwigGravity * flightTime * .5f);
            twigUntil = Time.time + flightTime + .75f;
        }

        private void AdvanceTwig()
        {
            var body = twig.transform.parent;
            float step = Time.deltaTime;
            Vector3 movement = (twigVelocity + Vector3.down * (TwigGravity * step * .5f)) * step;
            if (Time.time >= twigUntil ||
                (world && movement != Vector3.zero && world.Raycast(new Ray(body.position, movement.normalized), out _, movement.magnitude)))
            {
                RemoveTwig();
                return;
            }
            Vector3 next = body.position + movement;
            if (player && TouchesPlayer(body.position, next))
            {
                if (data.BowtruckleTwigDamage > 0)
                {
                    var applied = MapSavePoints.Current?.Hurt(data.BowtruckleTwigDamage);
                    Debug.Log($"Bowtruckle {name} twig hit damage={applied}");
                }
                RemoveTwig();
                return;
            }
            body.position = next;
            twigVelocity += Vector3.down * (TwigGravity * step);
        }

        private bool TouchesPlayer(Vector3 from, Vector3 to)
        {
            Vector3 center = player.transform.TransformPoint(player.center);
            Vector3 movement = to - from;
            float along = movement.sqrMagnitude > .000001f
                ? Mathf.Clamp01(Vector3.Dot(center - from, movement) / movement.sqrMagnitude) : 0f;
            Vector3 offset = from + movement * along - center;
            float axisHalf = Mathf.Max(0f, player.height * .5f - player.radius);
            offset.y -= Mathf.Clamp(offset.y, -axisHalf, axisHalf);
            float radius = player.radius + .1f;
            return offset.sqrMagnitude <= radius * radius;
        }

        private void RemoveTwig()
        {
            if (twig) Destroy(twig.transform.parent.gameObject);
            twig = null;
            held = false;
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot
        {
            pose = pose, destination = destination, wait = Mathf.Max(0f, due - Time.time),
            releaseWait = Mathf.Max(0f, releaseAt - Time.time), twigWait = Mathf.Max(0f, twigUntil - Time.time),
            held = held, twig = twig ? twig.CaptureVisualState() : null, twigVelocity = twigVelocity
        });

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            pose = saved.pose;
            destination = saved.destination;
            due = Time.time + saved.wait;
            releaseAt = Time.time + saved.releaseWait;
            twigUntil = Time.time + saved.twigWait;
            twigVelocity = saved.twigVelocity;
            model.Renderer.enabled = pose != Pose.Gone && pose != Pose.CutReaction;
            if (string.IsNullOrEmpty(saved.twig) || twigMesh == null || (saved.held && !hand))
            {
                RemoveTwig();
                return;
            }
            if (!twig) CreateTwig(saved.held);
            else PlaceTwig(twig.transform.parent, saved.held);
            held = saved.held;
            twig.RestoreCheckpoint(saved.twig);
        }

        private void OnDestroy() => RemoveTwig();
    }
}
