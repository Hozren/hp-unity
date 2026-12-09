using Hp2.Actors;
using Hp2.Cutscenes;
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
        private float progress, nextBump, delayUntil, fallSpeed;
        private bool moving, used;
        private AudioSource sound;
        private MapSoundEffects sounds;
        private MapMoverAttachments attachments;

        private Pose NativePose => attachments ? attachments.NativePose(transform)
            : new Pose(transform.localPosition, transform.localRotation);

        internal static void Install(UnrealPackage map, Transform root, SpellInteraction spells, string stateAtLoad)
        {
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
                mover.attachments = root.GetComponent<MapMoverAttachments>();
                mover.player = root.GetComponentInChildren<CharacterController>(true);
                mover.brush = MoverBrush.Create(map, actor, data, mover.transform);
                mover.sounds = root.GetComponent<MapSoundEffects>();
                mover.sound = mover.gameObject.AddComponent<AudioSource>();
                mover.sound.playOnAwake = false;
                mover.sound.spatialBlend = 1f;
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
            public float progress, delay, cooldown, fallSpeed;
            public bool used, moving;
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot {
            position = NativePose.position, start = start, destination = destination, progress = progress,
            delay = Mathf.Max(0, delayUntil - Time.time), cooldown = Mathf.Max(0, nextBump - Time.time),
            used = used, moving = moving, fallSpeed = fallSpeed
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
            fallSpeed = saved.fallSpeed;
            delayUntil = Time.time + saved.delay;
            nextBump = Time.time + saved.cooldown;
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

        private void Bump(Ray projectile)
        {
            if ((attachments && attachments.IsPassive(transform)) || moving || fallSpeed > 0f ||
                (used && data.OnceOnly) || Time.time < nextBump) return;
            start = NativePose.position;
            Vector3 push = Vector3.ProjectOnPlane(start - ToNative(projectile.origin), Vector3.up);
            if (push.sqrMagnitude < .0001f) return;
            if (data.OmniGridMover)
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
            if (sounds) sounds.PlayAt(sound, data.OpeningSound);
        }

        private readonly RaycastHit[] floorHits = new RaycastHit[24];

        private bool CanStandOn(RaycastHit hit) =>
            hit.collider != brush && !hit.collider.transform.IsChildOf(transform) && hit.normal.y >= .5f;

        private void SettleOnFloor()
        {
            var bounds = brush.bounds;
            const float inset = .012f;
            fallSpeed += Mathf.Abs(Physics.gravity.y) * Time.deltaTime;
            float drop = fallSpeed * Time.deltaTime;
            var foot = new Vector3(bounds.center.x, bounds.min.y + inset, bounds.center.z);
            var half = new Vector3(Mathf.Max(inset, bounds.extents.x - inset), inset, Mathf.Max(inset, bounds.extents.z - inset));
            int count = Physics.BoxCastNonAlloc(foot + Vector3.up * inset, half, Vector3.down, floorHits,
                Quaternion.identity, drop + inset, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = floorHits[i];
                if (!CanStandOn(hit)) continue;
                drop = Mathf.Min(drop, Mathf.Max(0f, hit.distance - inset));
                fallSpeed = 0f;
            }
            // A rising elevator can already overlap the bottom face between two physics updates.
            count = Physics.RaycastNonAlloc(bounds.center, Vector3.down, floorHits,
                bounds.extents.y + drop + inset, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = floorHits[i];
                if (!CanStandOn(hit)) continue;
                drop = Mathf.Min(drop, bounds.min.y - hit.point.y);
                fallSpeed = 0f;
            }
            if (Mathf.Abs(drop) > .0001f)
            {
                bool carry = TryBeginCarry(out var riderPoint);
                Move(ToNative(transform.position + Vector3.down * drop));
                FinishCarry(carry, riderPoint);
            }
        }

        private void Update()
        {
            if (attachments && attachments.IsPassive(transform)) return;
            if (!moving)
            {
                if (used && brush) SettleOnFloor();
                return;
            }
            if (Time.time < delayUntil) return;
            progress = data.MoveTime > 0 ? Mathf.Clamp01(progress + Time.deltaTime / data.MoveTime) : 1;
            Vector3 point = ToWorld(Vector3.Lerp(start, destination, progress));
            Vector3 displacement = point - transform.position;
            float distance = displacement.magnitude;
            if (distance > 0)
            {
                Vector3 direction = displacement / distance;
                var bounds = brush.bounds;
                const float inset = .008f;
                Vector3 half = Vector3.Max(bounds.extents - Vector3.one * inset, Vector3.one * inset);
                foreach (var hit in Physics.BoxCastAll(bounds.center, half, direction, Quaternion.identity,
                    distance + inset, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider == brush || hit.collider.transform.IsChildOf(transform)) continue;
                    distance = Mathf.Min(distance, Mathf.Max(0, hit.distance - inset));
                    if (distance < displacement.magnitude) progress = 1f;
                }
                bool carry = TryBeginCarry(out var riderPoint);
                Move(ToNative(transform.position + direction * distance));
                FinishCarry(carry, riderPoint);
            }
            if (progress < 1f) return;
            moving = false;
            nextBump = Time.time + data.StayOpenTime;
            Debug.Log($"GridMover {name} reached {transform.position}");
        }
    }
}
