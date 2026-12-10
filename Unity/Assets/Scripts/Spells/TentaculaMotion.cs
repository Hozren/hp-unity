using System;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed partial class TentaculaMotion : MonoBehaviour, IMapCheckpoint
    {
        private enum Pose { Idle, Walking, Stunned }

        [Serializable] private sealed class Snapshot
        {
            public Pose pose;
            public float stunWait, bulbContactWait;
            public bool bulbTouching;
            public LimbSnapshot[] limbs;
        }

        private CharacterModel model;
        private Transform player;
        private CharacterController controller;
        private MapSoundEffects sounds;
        private Collider world;
        private float speed, sight, attachDistance, stopDistance;
        private float stunUntil, bulbContactAt, bulbRadius, bulbHalfHeight;
        private int bulbDamage;
        private bool bulbTouching;
        private Pose pose;

        internal static void Install(UnrealPackage map, Transform root, SpellInteraction spells,
            MapLightSettings settings, string stateAtLoad)
        {
            var player = root.GetComponentInChildren<CharacterController>(true);
            var world = root.Find("Map geometry")?.GetComponent<Collider>();
            LimbAssets limbAssets = null;
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (!string.Equals(map.ClassName(actor), "Tentacula", StringComparison.OrdinalIgnoreCase)) continue;
                var data = settings.Read(actor).CloneLighting();
                if (!data.PresentIn(stateAtLoad)) continue;
                var host = root.Find(actor.Name);
                var model = host ? host.GetComponentInChildren<CharacterModel>(true) : null;
                if (!model) continue;
                var plant = host.gameObject.AddComponent<TentaculaMotion>();
                plant.model = model;
                plant.world = world;
                plant.player = player ? player.transform : null;
                plant.controller = player;
                plant.sounds = root.GetComponent<MapSoundEffects>();
                float scale = data.TentaculaScale > 0f ? data.TentaculaScale : 1f;
                host.localScale *= scale;
                plant.speed = data.TentaculaMobile && data.TentaculaLimbs != 0
                    ? Mathf.Max(0f, data.GroundSpeed.GetValueOrDefault()) * .0254f * scale : 0f;
                plant.sight = data.SpiderSightRadius * .0254f * scale;
                plant.attachDistance = data.TentaculaAttachDistance;
                plant.stopDistance = data.TentaculaStopDistance * scale;
                plant.bulbDamage = data.TentaculaBulbDamage;
                plant.bulbRadius = data.CollisionRadius * scale;
                plant.bulbHalfHeight = data.CollisionHeight * scale;
                plant.bulbContactAt = Time.time + .2f;
                model.SetIdle("idlemad");
                if (data.TentaculaLimbs != 0)
                {
                    limbAssets ??= new LimbAssets(map, settings);
                    plant.InstallLimbs(limbAssets, root, spells, data, scale);
                }
                if (data.VulnerableToSpell == 0) continue;
                data.ProjTarget = data.CollideActors = true;
                data.CollisionHeight *= scale;
                data.CollisionRadius *= scale;
                spells.Register(actor, data, _ => plant.Stun(), () => host.position, () => plant.isActiveAndEnabled);
            }
        }

        private bool Stun()
        {
            PlayOuch(transform.position);
            stunUntil = Time.time + TimeToLoopEnd(model, "Idle", 2f);
            pose = Pose.Stunned;
            model.PlaySequence("Idle", true);
            StunLimbs();
            return true;
        }

        private void Update()
        {
            if (pose == Pose.Stunned && Time.time >= stunUntil) SetPose(Pose.Idle);
            UpdateLimbs();
            bool touching = bulbDamage > 0 && TouchesHarry(transform.position, bulbRadius, bulbHalfHeight);
            bool entered = touching && !bulbTouching;
            bulbTouching = touching;
            if (pose == Pose.Stunned) return;
            if (entered && Time.time > bulbContactAt)
            {
                bulbContactAt = Time.time + .2f;
                MapSavePoints.Current?.Hurt(bulbDamage);
            }
            SetPose(TryWalk() ? Pose.Walking : Pose.Idle);
        }

        private bool TouchesHarry(Vector3 point, float radius, float halfHeight)
        {
            if (!controller || !controller.enabled) return false;
            Vector3 delta = controller.transform.TransformPoint(controller.center) - point;
            float combinedRadius = radius + controller.radius;
            return Mathf.Abs(delta.y) <= halfHeight + controller.height * .5f &&
                delta.x * delta.x + delta.z * delta.z <= combinedRadius * combinedRadius;
        }

        private static float TimeToLoopEnd(CharacterModel model, string clip, float delay)
        {
            float cycle = model.SequenceDuration(clip, true);
            return cycle > 0f ? Mathf.Ceil(delay / cycle) * cycle : delay;
        }

        private void PlayOuch(Vector3 position) =>
            sounds?.PlaySpatial(position, $"Critters_sfx.VT_big_ouch{UnityEngine.Random.Range(1, 4)}", 1600f * .0254f, 2f);

        private bool TryWalk()
        {
            if (!player || !world || speed <= 0f || !Array.Exists(limbs, limb => limb.Attached)) return false;
            Vector3 origin = transform.position;
            Vector3 offset = player.position - origin;
            float range = offset.magnitude;
            if (range >= sight || range > attachDistance || range <= stopDistance ||
                world.Raycast(new Ray(origin, offset.normalized), out _, range)) return false;
            Vector3 direction = Vector3.ProjectOnPlane(offset, Vector3.up).normalized;
            if (direction == Vector3.zero) return false;
            Vector3 next = origin + direction * Mathf.Min(speed * Time.deltaTime, range - stopDistance);
            if (!world.Raycast(new Ray(next + Vector3.up * .6f, Vector3.down), out var floor, 1.5f) ||
                floor.normal.y < .7f) return false;
            if (world.Raycast(new Ray(origin + Vector3.up * .6f, Vector3.down), out var currentFloor, 1.5f))
                next.y += floor.point.y - currentFloor.point.y;
            transform.SetPositionAndRotation(next, Quaternion.LookRotation(direction));
            return true;
        }

        private void SetPose(Pose next)
        {
            if (pose == next) return;
            pose = next;
            string sequence = pose == Pose.Stunned ? "Idle" : pose == Pose.Walking ? "Walk" : "idlemad";
            model.PlaySequence(sequence, true);
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot {
            pose = pose, stunWait = Mathf.Max(0f, stunUntil - Time.time),
            bulbContactWait = Mathf.Max(0f, bulbContactAt - Time.time), bulbTouching = bulbTouching, limbs = CaptureLimbs()
        });

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            pose = saved.pose;
            stunUntil = Time.time + saved.stunWait;
            bulbContactAt = Time.time + saved.bulbContactWait;
            bulbTouching = saved.bulbTouching;
            RestoreLimbs(saved.limbs);
        }
    }
}
