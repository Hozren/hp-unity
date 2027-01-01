using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class GnomeHabitat
    {
        internal const float Unit = .0254f;
        private readonly List<ActorProperties> holes = new List<ActorProperties>();
        private readonly List<Vector3> targets = new List<Vector3>();
        private readonly List<Vector3> patrol = new List<Vector3>();
        private readonly RaycastHit[] contacts = new RaycastHit[24];
        private readonly Transform root;
        private readonly Func<string, bool> dispatch;
        internal readonly Camera View;
        private HorklumpsPoison[] mushrooms;

        internal HorklumpsPoison FindFood(Vector3 from, float sight, string resume = null)
        {
            mushrooms ??= root.GetComponentsInChildren<HorklumpsPoison>(true);
            float best = sight * sight;
            HorklumpsPoison nearest = null;
            foreach (var mushroom in mushrooms)
            {
                if (!mushroom || !mushroom.AvailableToGnome) continue;
                if (resume != null)
                {
                    if (mushroom.name == resume) return mushroom;
                    continue;
                }
                Vector3 point = mushroom.transform.position;
                float distance = (point - from).sqrMagnitude;
                if (distance >= best || !CanSee(from, point)) continue;
                best = distance;
                nearest = mushroom;
            }
            return nearest;
        }

        internal GnomeHabitat(UnrealPackage map, Transform root, MapLightSettings settings,
            string state, Func<string, bool> dispatch)
        {
            this.root = root;
            this.dispatch = dispatch;
            View = root.GetComponentInChildren<Camera>(true);
            foreach (var actor in LevelActors.InLevel(map))
            {
                string type = map.ClassName(actor);
                if (type != "Despawner" && type != "TargetPoint" && type != "PatrolPoint") continue;
                var data = settings.Read(actor);
                if (!data.PresentIn(state)) continue;
                if (type == "Despawner") holes.Add(data);
                else if (type == "PatrolPoint") patrol.Add(data.Position);
                else targets.Add(data.Position);
            }
        }

        internal Vector3 PatrolPoint(Vector3 from)
        {
            Vector3 point = from;
            float best = float.PositiveInfinity;
            foreach (var next in patrol)
            {
                float distance = (from - next).sqrMagnitude;
                if (distance >= best || !CanSee(from, next)) continue;
                best = distance;
                point = next;
            }
            return point;
        }

        internal Vector3 ZoneGravityAt(Vector3 position) =>
            root.GetComponent<MapParticleEffects>()?.MotionWorld?.GravityAt(position) ?? Vector3.down * (512f * Unit);

        internal bool CastWorld(Vector3 from, Vector3 direction, float distance, float radius, out RaycastHit hit)
        {
            int count = radius > 0f
                ? Physics.SphereCastNonAlloc(from, radius, direction, contacts, distance, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore)
                : Physics.RaycastNonAlloc(from, direction, contacts, distance, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore);
            return ClosestWorldContact(count, out hit);
        }

        internal bool CastBody(Vector3 from, Vector3 direction, float distance, float radius, float halfHeight,
            out RaycastHit hit)
        {
            radius = Mathf.Min(radius, halfHeight);
            var axis = Vector3.up * (halfHeight - radius);
            int count = Physics.CapsuleCastNonAlloc(from - axis, from + axis, radius, direction, contacts,
                distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            return ClosestWorldContact(count, out hit);
        }

        private bool ClosestWorldContact(int count, out RaycastHit hit)
        {
            hit = default;
            for (int i = 0; i < count; i++)
            {
                var contact = contacts[i];
                if (!(contact.collider is MeshCollider) || !contact.collider.transform.IsChildOf(root) ||
                    (hit.collider && hit.distance <= contact.distance)) continue;
                hit = contact;
            }
            return hit.collider;
        }

        internal bool CanSee(Vector3 from, Vector3 target)
        {
            var offset = target - from;
            return offset.sqrMagnitude < .0001f || !CastWorld(from, offset.normalized, offset.magnitude, 0f, out _);
        }

        internal Vector3 ThrowVelocity(Vector3 from, Vector3 harry, Vector3 facing)
        {
            Vector3 forward = Vector3.ProjectOnPlane(facing, Vector3.up).normalized;
            float best = 512f * Unit;
            Vector3 velocity = (facing + Vector3.up * .5f).normalized * (400f * Unit);
            foreach (var target in targets)
            {
                var offset = target - harry;
                float distance = offset.magnitude;
                var flat = Vector3.ProjectOnPlane(offset, Vector3.up).normalized;
                if (distance >= best || Mathf.Abs(offset.y) > 128f * Unit || Vector3.Dot(forward, flat) <= .5f) continue;
                best = distance;
                velocity = (target - from) * 2f - ZoneGravityAt(harry) * .25f;
            }
            return velocity;
        }

        internal ActorProperties FindHole(Vector3 from, Vector3 to, float radius, float height, out Vector3 touch)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / (5f * Unit)));
            for (int i = 0; i <= steps; i++)
            {
                touch = Vector3.Lerp(from, to, (float)i / steps);
                foreach (var hole in holes)
                    if (TriggerVolume.Overlaps(hole, touch, radius, height)) return hole;
            }
            touch = default;
            return null;
        }

        internal void SignalBurrow(ActorProperties hole)
        {
            if (!string.IsNullOrEmpty(hole.DespawnEvent) && !string.Equals(hole.DespawnEvent, "None", StringComparison.OrdinalIgnoreCase))
                dispatch(hole.DespawnEvent);
        }

        internal void Reward(Vector3 position, Vector3 harry, Vector3 velocity, MapBeanPickups pickups)
        {
            string dust = UnityEngine.Random.Range(0, 2) == 0 ? "DustCloud01_tiny" : "DustCloud02_small";
            root.GetComponent<MapParticleEffects>()?.SpawnAt(dust, position);
            int beans = UnityEngine.Random.Range(1, 4);
            var towardHarry = (harry - position).normalized * (40f * Unit);
            var backwards = Vector3.ProjectOnPlane(-velocity, Vector3.up);
            pickups?.Drop(position + towardHarry + Vector3.up * (30f * Unit), beans, backwards);
            Debug.Log($"Gnome burrow at {position:F3} released {beans} beans");
        }
    }
}
