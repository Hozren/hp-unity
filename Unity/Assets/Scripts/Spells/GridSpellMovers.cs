using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class GridSpellMovers : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private ActorProperties data;
        private Collider brush;
        private CharacterController player;
        private Vector3 start, destination;
        private const float Unit = .0254f;
        private float progress, nextBump, delayUntil;
        private bool moving, used, opened, waitingToRearm, returnRequested;
        private List<GridSpellMovers> returnGroup;
        private AudioSource sound, movementLoop;
        private MapPreview map;
        private MapSoundEffects sounds;
        private MapMoverAttachments attachments;

        private Pose NativePose => attachments ? attachments.NativePose(transform)
            : new Pose(transform.localPosition, transform.localRotation);

        internal static void Install(UnrealPackage map, Transform root, SpellInteraction spells, string stateAtLoad)
        {
            var groups = new Dictionary<string, List<GridSpellMovers>>(StringComparer.OrdinalIgnoreCase);
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (map.ClassName(actor) != "GridMover") continue;
                var data = ActorProperties.Read(map, actor);
                if (data.Brush <= 0 || !data.PresentIn(stateAtLoad)) continue;
                var mover = new GameObject(actor.Name).AddComponent<GridSpellMovers>();
                mover.transform.SetParent(root, false);
                mover.transform.localPosition = data.Position;
                mover.transform.localRotation = data.Rotation;
                mover.data = data;
                string group = data.MoverReturnGroup;
                if (string.IsNullOrEmpty(group) || string.Equals(group, "None", StringComparison.OrdinalIgnoreCase))
                    group = data.Tag ?? "GridMover";
                if (!groups.TryGetValue(group, out var members))
                    groups.Add(group, members = new List<GridSpellMovers>());
                members.Add(mover);
                mover.returnGroup = members;
                mover.attachments = root.GetComponent<MapMoverAttachments>();
                mover.player = root.GetComponentInChildren<CharacterController>(true);
                mover.brush = MoverBrush.Create(map, actor, data, mover.transform);
                mover.sounds = root.GetComponent<MapSoundEffects>();
                mover.map = root.GetComponentInParent<MapPreview>();
                mover.sound = mover.CreateSoundSource();
                if (data.Elevator.AmbientMove < 0) mover.movementLoop = mover.CreateSoundSource();
                if (mover.brush)
                {
                    data.ProjTarget = true;
                    data.VulnerableToSpell = 13; // Flipendo
                    spells.RegisterBrush(actor, data, mover.brush, mover.Bump);
                }
            }
        }

        [System.Serializable]
        private sealed class Snapshot
        {
            public Vector3 position, start, destination;
            public float progress, delay, cooldown;
            public bool used, moving, opened, waitingToRearm, returnRequested;
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot {
            position = NativePose.position, start = start, destination = destination, progress = progress,
            delay = Mathf.Max(0, delayUntil - Time.time), cooldown = Mathf.Max(0, nextBump - Time.time),
            used = used, moving = moving, opened = opened, waitingToRearm = waitingToRearm,
            returnRequested = returnRequested
        });

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            Move(saved.position);
            start = saved.start;
            destination = saved.destination;
            progress = saved.progress;
            used = saved.used;
            moving = saved.moving;
            opened = moving && (saved.opened || saved.progress > 0f);
            waitingToRearm = saved.waitingToRearm;
            returnRequested = saved.moving && saved.returnRequested;
            delayUntil = Time.time + saved.delay;
            nextBump = Time.time + saved.cooldown;
            if (movementLoop) movementLoop.Stop();
            if (opened && !returnRequested) StartMovementLoop();
        }

        private AudioSource CreateSoundSource()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.maxDistance = data.Elevator.MoverRadius * Unit;
            source.pitch = data.Elevator.MoverPitch / 64f;
            return source;
        }

        private void StartMovementLoop()
        {
            if (!sounds || !movementLoop) return;
            movementLoop.volume = data.Elevator.MoverVolume / 128f;
            sounds.PlayLoop(movementLoop, data.Elevator.AmbientMove);
        }

        private void PlaySound(int reference)
        {
            if (sounds) sounds.PlayAt(sound, reference, data.Elevator.MoverVolume / 128f);
        }

        private Vector3 ToNative(Vector3 world)
        {
            var mapPoint = new Pose(transform.parent.InverseTransformPoint(world), transform.localRotation);
            return attachments ? attachments.NativePose(transform, mapPoint).position : mapPoint.position;
        }

        private Vector3 ToWorld(Vector3 native)
        {
            var pose = new Pose(native, NativePose.rotation);
            if (attachments) pose = attachments.ProjectPose(transform, pose);
            return transform.parent.TransformPoint(pose.position);
        }

        private void Move(Vector3 native)
        {
            if (attachments) attachments.Move(transform, native, NativePose.rotation);
            else transform.localPosition = native;
        }

        // GridMovers are rideable like every other mover: carry a standing rider
        // across the pose change and sync the brush into PhysX before his Move.
        private bool TryBeginCarry(out Vector3 riderPoint)
        {
            riderPoint = default;
            if (!player) return false;
            var surface = brush as MeshCollider;
            bool carry = attachments
                ? attachments.TryGetCarriedRider(transform, player, surface, out var position)
                : PreviewMovement.TryGetPlatformContact(player, surface, out position);
            riderPoint = carry ? transform.InverseTransformPoint(position) : Vector3.zero;
            return carry;
        }

        private void FinishCarry(bool carry, Vector3 riderPoint)
        {
            Physics.SyncTransforms();
            if (carry) PreviewMovement.CarryOnPlatform(player, transform.TransformPoint(riderPoint) - player.transform.position);
        }

        internal void Bump(Ray projectile)
        {
            if ((attachments && attachments.IsPassive(transform)) || moving || waitingToRearm ||
                (used && data.OnceOnly) || Time.time < nextBump) return;
            start = NativePose.position;
            Vector3 push = Vector3.ProjectOnPlane(start - ToNative(projectile.origin), Vector3.up);
            if (push.sqrMagnitude <= Unit * Unit) destination = start;
            else if (data.OmniGridMover)
            {
                destination = start + push.normalized * data.MoveIncrement;
                if (data.OmniGridSize > 0)
                {
                    Vector3 offset = destination - data.Position;
                    destination.x = data.Position.x + (int)(offset.x / data.OmniGridSize) * data.OmniGridSize;
                    destination.z = data.Position.z + (int)(offset.z / data.OmniGridSize) * data.OmniGridSize;
                }
            }
            else
            {
                Vector3 axis = Mathf.Abs(push.z) > Mathf.Abs(push.x) ?
                    Vector3.forward * Mathf.Sign(push.z) : Vector3.right * Mathf.Sign(push.x);
                destination = start + axis * data.MoveIncrement;
            }
            moving = used = true;
            progress = 0;
            delayUntil = Time.time + data.DelayTime;
            opened = false;
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f || (attachments && attachments.IsPassive(transform))) return;
            if (waitingToRearm && Time.time >= nextBump) waitingToRearm = false;
            if (!moving) return;
            if (returnRequested)
            {
                Finish();
                return;
            }
            if (Time.time < delayUntil) return;

            if (!opened)
            {
                opened = true;
                PlaySound(data.OpeningSound);
                StartMovementLoop();
            }
            float duration = data.Elevator.MoveTimes[0] > 0f ? data.Elevator.MoveTimes[0] : data.MoveTime;
            progress = duration > 0f ? Mathf.Clamp01(progress + Time.deltaTime / duration) : 1f;
            float alpha = data.Elevator.Glide.GetValueOrDefault(1) == 1
                ? progress * progress * (3f - 2f * progress) : progress;
            var displacement = ToWorld(Vector3.Lerp(start, destination, alpha)) - transform.position;
            float distance = displacement.magnitude;
            if (distance > 0f && !Advance(displacement / distance, distance))
                progress = 1f;
            if (progress >= 1f) Finish();
        }

        private bool Advance(Vector3 direction, float distance)
        {
            var bounds = brush.bounds;
            const float inset = .008f;
            Vector3 half = Vector3.Max(bounds.extents - Vector3.one * inset, Vector3.one * inset);
            bool carry = TryBeginCarry(out var riderPoint);
            float staticDistance = distance;
            float actorDistance = float.PositiveInfinity;
            bool ignoreActors = data.Elevator.Encroachment == 3 || data.Elevator.Encroachment == 7;
            foreach (var hit in Physics.BoxCastAll(bounds.center, half, direction, Quaternion.identity,
                distance + inset, ~0, QueryTriggerInteraction.Ignore))
            {
                Collider collider = hit.collider;
                if (collider == brush || collider.transform.IsChildOf(transform) || (carry && collider == player)) continue;
                float limit = Mathf.Max(0f, hit.distance - inset);
                if (collider is CharacterController || collider.GetComponentInParent<CharacterModel>())
                {
                    if (!ignoreActors) actorDistance = Mathf.Min(actorDistance, limit);
                }
                else
                    staticDistance = Mathf.Min(staticDistance, limit);
            }

            if (actorDistance <= staticDistance)
            {
                if (data.Elevator.Encroachment == 1 || data.Elevator.Encroachment == 5)
                    RequestGroupReturn();
                return false;
            }
            Move(ToNative(transform.position + direction * staticDistance));
            FinishCarry(carry, riderPoint);
            return staticDistance >= distance;
        }

        private void RequestGroupReturn()
        {
            // Mover.MakeGroupReturn aborts every active group member. GridMover has no Close
            // label in BumpMove, so its next tick finishes at the last accepted position.
            foreach (var mover in returnGroup)
            {
                if (mover == this || !mover.moving) continue;
                mover.returnRequested = true;
                if (mover.movementLoop) mover.movementLoop.Stop();
            }
        }

        private void Finish()
        {
            moving = opened = returnRequested = false;
            if (movementLoop) movementLoop.Stop();
            waitingToRearm = true;
            nextBump = Time.time + data.StayOpenTime;
            PlaySound(NativePose.position == start ? data.Elevator.FailSound : data.Elevator.OpenedSound);
            if (map) map.SendTrigger(data.Event);
            Debug.Log($"GridMover {name} reached {transform.position}");
        }
    }
}
