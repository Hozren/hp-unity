using UnityEngine;

namespace Hp2.Actors
{
    internal static class ActorCollision
    {
        internal static bool IntersectsSpellTarget(Ray ray, Pose pose, ActorProperties data,
            float padding, float limit, out float enter)
        {
            if (data.CollideType != 1 && data.CollideType != 2)
                return IntersectsCylinder(ray, pose.position, data.CollisionRadius + padding, data.CollisionHeight + padding, limit, out enter);
            var inverse = Quaternion.Inverse(pose.rotation);
            var local = new Ray(inverse * (ray.origin - pose.position), inverse * ray.direction);
            if (data.CollideType == 1)
            {
                // The native cylinder tests along local height and uses width as its axial offset.
                float radialPadding = ProjectExtent(pose.rotation * Vector3.forward, padding);
                float axialPadding = ProjectExtent(pose.rotation * Vector3.up, padding);
                return IntersectsCylinder(local, Vector3.up * data.CollisionWidth,
                    data.CollisionRadius + radialPadding, data.CollisionHeight + axialPadding, limit, out enter);
            }
            float width = data.CollisionWidth == 0f ? data.CollisionRadius : data.CollisionWidth;
            var half = new Vector3(width, data.CollisionHeight, data.CollisionRadius) + Vector3.one * padding;
            var bounds = new Bounds(Vector3.zero, 2f * half);
            if (bounds.Contains(local.origin))
            {
                enter = 0f;
                return limit >= 0f;
            }
            return bounds.IntersectRay(local, out enter) && enter <= limit;
        }

        // The native trace projects the world-aligned spell extent into the actor's frame.
        private static float ProjectExtent(Vector3 axis, float extent) =>
            extent * (Mathf.Abs(axis.x) + Mathf.Abs(axis.y) + Mathf.Abs(axis.z));

        internal static bool IntersectsCylinder(Ray ray, Vector3 center, float radius,
            float halfHeight, float maximum, out float enter)
        {
            var p = ray.origin - center;
            var d = ray.direction;
            enter = 0f;
            float leave = maximum;
            float a = d.x * d.x + d.z * d.z;
            float c = p.x * p.x + p.z * p.z - radius * radius;
            if (a < 1e-8f)
            {
                if (c > 0) return false;
            }
            else
            {
                float b = p.x * d.x + p.z * d.z;
                float square = b * b - a * c;
                if (square < 0f) return false;
                float root = Mathf.Sqrt(square);
                enter = Mathf.Max(enter, (-b - root) / a);
                leave = Mathf.Min(leave, (-b + root) / a);
            }
            if (Mathf.Abs(d.y) < 1e-6f)
            {
                if (Mathf.Abs(p.y) > halfHeight) return false;
            }
            else
            {
                float t0 = (-halfHeight - p.y) / d.y;
                float t1 = (halfHeight - p.y) / d.y;
                enter = Mathf.Max(enter, Mathf.Min(t0, t1));
                leave = Mathf.Min(leave, Mathf.Max(t0, t1));
            }
            return enter <= leave;
        }
    }
}
