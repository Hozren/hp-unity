using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    // Engine Mover bases transport separate actors. Keep their scene and checkpoint paths stable.
    internal sealed class MapMoverAttachments : MonoBehaviour, Player.IMapCheckpoint
    {
        private sealed class Entry
        {
            internal PackageExport Actor;
            internal ActorProperties Data;
            internal bool IsMover, Passive;
            internal Transform Node;
            internal Pose PlacedPose;
            internal MeshCollider Surface;
            internal Entry Parent;
            internal readonly List<Entry> Followers = new List<Entry>();
        }

        [Serializable] private sealed class Saved { public List<Row> actors = new List<Row>(); }
        [Serializable] private sealed class Row
        {
            public string actor, parent;
            public Vector3 offset;
            public Quaternion rotation;
        }

        private readonly Dictionary<PackageExport, Entry> entries = new Dictionary<PackageExport, Entry>();
        private readonly Dictionary<Transform, Entry> movers = new Dictionary<Transform, Entry>();
        private readonly HashSet<PackageExport> specialized = new HashSet<PackageExport>();
        private readonly List<Entry> ordered = new List<Entry>();
        private readonly List<Entry> followers = new List<Entry>();
        private bool restoring;
        private Saved savedFollowers;
        private UnrealPackage package;
        internal UnrealPackage MapPackage => package;

        internal static MapMoverAttachments Prepare(UnrealPackage package, Transform root)
        {
            var result = root.gameObject.AddComponent<MapMoverAttachments>();
            result.package = package;
            foreach (var actor in LevelActors.InLevel(package))
            {
                var entry = new Entry
                {
                    Actor = actor,
                    Data = ActorProperties.Read(package, actor),
                    IsMover = package.ClassName(actor).EndsWith("Mover", StringComparison.OrdinalIgnoreCase)
                };
                result.entries.Add(actor, entry);
                result.ordered.Add(entry);
            }
            result.RefreshPlatforms();
            return result;
        }

        internal void RefreshPlatforms()
        {
            var platforms = new List<Entry>();
            var actorsByTag = new Dictionary<string, List<Entry>>(StringComparer.OrdinalIgnoreCase);
            movers.Clear();
            foreach (var entry in ordered)
            {
                entry.Parent = null;
                entry.Passive = false;
                if (HasTag(entry.Data.Tag))
                {
                    if (!actorsByTag.TryGetValue(entry.Data.Tag, out var group))
                        actorsByTag.Add(entry.Data.Tag, group = new List<Entry>());
                    group.Add(entry);
                }
                if (!entry.IsMover) continue;
                entry.Node = transform.Find(entry.Actor.Name);
                var brush = entry.Node ? entry.Node.GetComponentInChildren<MoverBrush>(true) : null;
                if (!brush) { entry.Node = null; continue; }
                entry.PlacedPose = MapPose(entry.Node);
                entry.Surface = brush.GetComponent<MeshCollider>();
                platforms.Add(entry);
                movers[entry.Node] = entry;
            }

            foreach (var entry in ordered)
            {
                Entry parent = SerializedPlatform(entry);
                // The last matching mover's PostBeginPlay claim replaces the serialized base.
                foreach (var platform in platforms)
                {
                    if (platform == entry || !ClaimsActor(platform, entry)) continue;
                    if (entry.IsMover && entry.Data.MoverSlave) entry.Passive = true;
                    if (!WouldCycle(platform, entry)) parent = platform;
                }
                // UGameEngine::LoadMap resolves the child's explicit AttachTag after PostBeginPlay.
                if (HasTag(entry.Data.AttachTag) && actorsByTag.TryGetValue(entry.Data.AttachTag, out var actors))
                    parent = ResolveExplicitParent(entry, actors[0]) ?? parent;
                entry.Parent = parent;
            }
        }

        private Entry SerializedPlatform(Entry child)
        {
            int reference = child.Data.AttachmentBase;
            if (reference <= 0 || reference > package.Exports.Length ||
                !entries.TryGetValue(package.Exports[reference - 1], out var parent)) return null;
            return parent.IsMover && parent.Node && !WouldCycle(parent, child) ? parent : null;
        }

        private Entry ResolveExplicitParent(Entry child, Entry candidate)
        {
            if (WouldCycle(candidate, child)) return null;
            if (candidate.IsMover) return candidate.Node ? candidate : null;
            if (child.IsMover) return null;
            var root = transform.Find(candidate.Actor.Name);
            if (!root || !root.GetComponentInChildren<CharacterModel>(true)) return null;
            candidate.Node = root;
            candidate.PlacedPose = MapPose(root);
            return candidate;
        }

        private static bool ClaimsActor(Entry parent, Entry child)
        {
            if (HasTag(parent.Data.AttachTag))
                return SameTag(parent.Data.AttachTag, child.Data.Tag) && (!child.IsMover || child.Data.MoverSlave);
            return child.IsMover && child.Data.MoverSlave && !parent.Data.MoverSlave &&
                SameTag(parent.Data.Tag, child.Data.Tag);
        }

        private static bool WouldCycle(Entry candidate, Entry child)
        {
            for (var ancestor = candidate; ancestor != null; ancestor = ancestor.Parent)
                if (ancestor == child) return true;
            return false;
        }

        internal void Complete()
        {
            // Grid movers are created alongside spell targets, after the initial platform lookup.
            RefreshPlatforms();
            foreach (var entry in ordered)
            {
                if (entry.Parent == null) continue;
                if (!entry.Node) entry.Node = transform.Find(entry.Actor.Name);
                if (!entry.Node || !entry.Parent.IsMover || specialized.Contains(entry.Actor)) continue;
                entry.Parent.Followers.Add(entry);
                followers.Add(entry);
                if (Environment.GetEnvironmentVariable("HP2_MOVER_ATTACHMENT_PROBE") != null)
                    Debug.Log($"Mover attachment {entry.Actor.Name} -> {entry.Parent.Actor.Name}");
            }
        }

        internal void DisableTransformFollow(PackageExport actor) => specialized.Add(actor);

        internal Transform GetParent(PackageExport actor) =>
            entries.TryGetValue(actor, out var entry) ? entry.Parent?.Node : null;

        internal Transform FindAttachedTransform(PackageExport actor) =>
            entries.TryGetValue(actor, out var entry) && entry.Parent != null ? entry.Node : null;

        internal bool IsPassive(Transform mover) => movers.TryGetValue(mover, out var entry) && entry.Passive;

        internal bool TryGetPose(PackageExport actor, Vector3 authoredPosition, Quaternion authoredRotation,
            out Vector3 position, out Quaternion rotation)
        {
            position = authoredPosition;
            rotation = authoredRotation;
            if (!entries.TryGetValue(actor, out var entry) || entry.Parent == null) return false;
            var resolved = ApplyParent(entry.Parent, new Pose(position, rotation));
            position = resolved.position;
            rotation = resolved.rotation;
            return true;
        }

        private Pose MapPose(Transform actor) =>
            new Pose(transform.InverseTransformPoint(actor.position), Quaternion.Inverse(transform.rotation) * actor.rotation);

        private Pose ApplyParent(Entry parent, Pose authored)
        {
            var current = MapPose(parent.Node);
            Quaternion delta = current.rotation * Quaternion.Inverse(parent.PlacedPose.rotation);
            return new Pose(current.position + delta * (authored.position - parent.PlacedPose.position),
                delta * authored.rotation);
        }

        internal Pose NativePose(Transform mover) => NativePose(mover, new Pose(mover.localPosition, mover.localRotation));

        internal Pose NativePose(Transform mover, Pose placed) =>
            movers.TryGetValue(mover, out var entry) && entry.Parent != null ? RemoveParent(entry.Parent, placed) : placed;

        internal Pose ProjectPose(Transform mover, Pose native) =>
            movers.TryGetValue(mover, out var entry) && entry.Parent != null ? ApplyParent(entry.Parent, native) : native;

        private Pose RemoveParent(Entry parent, Pose pose)
        {
            var current = MapPose(parent.Node);
            Quaternion inverse = parent.PlacedPose.rotation * Quaternion.Inverse(current.rotation);
            return new Pose(parent.PlacedPose.position + inverse * (pose.position - current.position),
                inverse * pose.rotation);
        }

        internal void Move(Transform mover, Vector3 nativePosition, Quaternion nativeRotation)
        {
            if (!movers.TryGetValue(mover, out var entry))
            {
                mover.SetLocalPositionAndRotation(nativePosition, nativeRotation);
                return;
            }
            Move(entry, ProjectPose(mover, new Pose(nativePosition, nativeRotation)));
        }

        private void Move(Entry entry, Pose destination)
        {
            var node = entry.Node;
            var previous = new Pose(node.localPosition, node.localRotation);
            node.SetLocalPositionAndRotation(destination.position, destination.rotation);
            MoveFollowers(entry, previous, destination);
        }

        private void MoveFollowers(Entry entry, Pose previous, Pose destination)
        {
            if (entry.Followers.Count == 0 || (destination.position == previous.position &&
                destination.rotation == previous.rotation)) return;
            Quaternion delta = destination.rotation * Quaternion.Inverse(previous.rotation);
            foreach (var child in entry.Followers)
            {
                if (!IsInMap(child) || (restoring && !child.IsMover)) continue;
                var actor = child.Node;
                Move(child, new Pose(destination.position + delta * (actor.localPosition - previous.position),
                    delta * actor.localRotation));
            }
        }

        internal bool TryGetCarriedRider(Transform mover, CharacterController rider, MeshCollider brush, out Vector3 worldPoint)
        {
            if (PreviewMovement.TryGetPlatformContact(rider, brush, out worldPoint)) return true;
            return movers.TryGetValue(mover, out var entry) && TryGetFollowerContact(entry, rider, out worldPoint);
        }

        private static bool TryGetFollowerContact(Entry entry, CharacterController rider, out Vector3 worldPoint)
        {
            foreach (var child in entry.Followers)
                if (child.IsMover && child.Node && (PreviewMovement.TryGetPlatformContact(rider, child.Surface, out worldPoint) ||
                    TryGetFollowerContact(child, rider, out worldPoint))) return true;
            worldPoint = default;
            return false;
        }

        private bool IsInMap(Entry entry) => entry.Node && entry.Node.parent == transform;

        public string CaptureCheckpoint()
        {
            var saved = new Saved();
            foreach (var entry in followers)
            {
                if (entry.IsMover || !IsInMap(entry)) continue;
                var parent = entry.Parent.Node;
                saved.actors.Add(new Row { actor = entry.Actor.Name, parent = entry.Parent.Actor.Name,
                    offset = parent.InverseTransformPoint(entry.Node.position),
                    rotation = Quaternion.Inverse(parent.rotation) * entry.Node.rotation });
            }
            return saved.actors.Count == 0 ? null : JsonUtility.ToJson(saved);
        }

        internal void BeginRestore()
        {
            restoring = true;
            savedFollowers = null;
            foreach (var entry in followers)
            {
                if (entry.IsMover || !IsInMap(entry)) continue;
                var current = new Pose(entry.Node.localPosition, entry.Node.localRotation);
                var authored = RemoveParent(entry.Parent, current);
                entry.Node.SetLocalPositionAndRotation(authored.position, authored.rotation);
            }
        }

        public void RestoreCheckpoint(string data) => savedFollowers = JsonUtility.FromJson<Saved>(data);

        internal void FinishRestore()
        {
            restoring = false;
            var byName = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
            if (savedFollowers != null)
                foreach (var row in savedFollowers.actors) byName[row.actor] = row;
            foreach (var entry in followers)
            {
                if (entry.IsMover || !IsInMap(entry)) continue;
                if (byName.TryGetValue(entry.Actor.Name, out var row) && row.parent == entry.Parent.Actor.Name)
                {
                    var parent = entry.Parent.Node;
                    entry.Node.SetPositionAndRotation(parent.TransformPoint(row.offset), parent.rotation * row.rotation);
                }
                else
                {
                    // Older books saved these otherwise independent actors in map coordinates.
                    var resolved = ApplyParent(entry.Parent, new Pose(entry.Node.localPosition, entry.Node.localRotation));
                    entry.Node.SetLocalPositionAndRotation(resolved.position, resolved.rotation);
                }
            }
            savedFollowers = null;
        }

        private static bool HasTag(string tag) =>
            !string.IsNullOrEmpty(tag) && !string.Equals(tag, "None", StringComparison.OrdinalIgnoreCase);

        private static bool SameTag(string left, string right) =>
            HasTag(left) && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }
}
