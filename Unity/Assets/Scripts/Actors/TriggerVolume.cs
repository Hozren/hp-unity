using UnityEngine;

namespace Hp2.Actors
{
    internal static class TriggerVolume
    {
        // Scratch space for clipping one tilted box face to the upright player cylinder.
        private static readonly Vector3[] face = new Vector3[12], cut = new Vector3[12];

        internal static bool Overlaps(ActorProperties volume, Vector3 center, float radius, float halfHeight) =>
            Overlaps(volume, volume.Position, volume.Rotation, center, radius, halfHeight);

        internal static bool Overlaps(ActorProperties volume, Vector3 position, Quaternion rotation,
            Vector3 center, float radius, float halfHeight)
        {
            Vector3 delta = center - position;
            if (volume.CollideType != 2)
            {
                float combined = radius + volume.CollisionRadius;
                return Mathf.Abs(delta.y) <= halfHeight + volume.CollisionHeight &&
                    delta.x * delta.x + delta.z * delta.z <= combined * combined;
            }

            Vector3 half = new Vector3(volume.CollisionWidth, volume.CollisionHeight, volume.CollisionRadius);
            Vector3 local = Quaternion.Inverse(rotation) * delta;
            if (Mathf.Abs((rotation * Vector3.up).y) > .999999f)
            {
                float x = Mathf.Max(Mathf.Abs(local.x) - half.x, 0);
                float z = Mathf.Max(Mathf.Abs(local.z) - half.z, 0);
                return Mathf.Abs(local.y) <= halfHeight + half.y && x * x + z * z <= radius * radius;
            }
            if (Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z) return true;
            // The cylinder intersects a face iff its disc meets that face projected from within its vertical span.
            for (int axis = 0; axis < 3; axis++)
            {
                int u = (axis + 1) % 3, v = (axis + 2) % 3;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        Vector3 corner = Vector3.zero;
                        corner[axis] = sign * half[axis];
                        corner[u] = (i == 1 || i == 2) ? half[u] : -half[u];
                        corner[v] = i >= 2 ? half[v] : -half[v];
                        face[i] = rotation * corner - delta;
                    }
                    int count = Clip(face, 4, cut, -halfHeight, 1);
                    count = Clip(cut, count, face, halfHeight, -1);
                    if (MeetsDisc(count, radius)) return true;
                }
            }
            return false;
        }

        internal static bool Crosses(ActorProperties volume, Pose pose, Vector3 start, Vector3 end,
            float radius, float halfHeight)
        {
            Vector3 travel = end - start;
            float length = travel.magnitude;
            if (length <= 0f) return false;
            var ray = new Ray(start, travel / length);
            if (volume.CollideType != 2)
                return ActorCollision.IntersectsCylinder(ray, pose.position, radius + volume.CollisionRadius,
                    halfHeight + volume.CollisionHeight, length, out _);

            // The caller ruled out both endpoints. Test the center line and the
            // faces formed by the box edges over the reverse movement.
            Vector3 half = new Vector3(volume.CollisionWidth, volume.CollisionHeight, volume.CollisionRadius);
            Quaternion inverse = Quaternion.Inverse(pose.rotation);
            var local = new Ray(inverse * (start - pose.position), inverse * ray.direction);
            var bounds = new Bounds(Vector3.zero, 2f * half);
            if (bounds.IntersectRay(local, out float enter) && enter <= length) return true;

            Vector3 offset = pose.position - start;
            for (int axis = 0; axis < 3; axis++)
            {
                int u = (axis + 1) % 3, v = (axis + 2) % 3;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 corner = Vector3.zero;
                    corner[u] = (i & 1) != 0 ? half[u] : -half[u];
                    corner[v] = (i & 2) != 0 ? half[v] : -half[v];
                    corner[axis] = -half[axis];
                    face[0] = pose.rotation * corner + offset;
                    corner[axis] = half[axis];
                    face[1] = pose.rotation * corner + offset;
                    face[2] = face[1] - travel;
                    face[3] = face[0] - travel;
                    int count = Clip(face, 4, cut, -halfHeight, 1);
                    count = Clip(cut, count, face, halfHeight, -1);
                    if (MeetsDisc(count, radius)) return true;
                }
            }
            return false;
        }

        private static int Clip(Vector3[] input, int count, Vector3[] output, float plane, float sign, int axis = 1)
        {
            int written = 0;
            for (int i = 0; i < count; i++)
            {
                Vector3 a = input[(i + count - 1) % count], b = input[i];
                bool insideA = (a[axis] - plane) * sign >= 0, insideB = (b[axis] - plane) * sign >= 0;
                if (insideA != insideB) output[written++] = Vector3.Lerp(a, b, (plane - a[axis]) / (b[axis] - a[axis]));
                if (insideB) output[written++] = b;
            }
            return written;
        }

        internal static bool TriangleInBox(ActorProperties volume, Quaternion inverse, Vector3 a, Vector3 b, Vector3 c)
        {
            // Some Mover proximity triggers in Ch2Skurge are zero-width rectangles.
            // Clipping keeps a crossing edge even when two opposing planes coincide.
            face[0] = inverse * (a - volume.Position);
            face[1] = inverse * (b - volume.Position);
            face[2] = inverse * (c - volume.Position);
            var half = new Vector3(volume.CollisionWidth,volume.CollisionHeight,volume.CollisionRadius);
            int count = 3;
            for (int axis = 0; axis < 3 && count > 0; axis++)
            {
                count = Clip(face,count,cut,-half[axis],1,axis);
                count = Clip(cut,count,face,half[axis],-1,axis);
            }
            return count > 0;
        }

        internal static bool TriangleInCylinder(ActorProperties volume, Vector3 a, Vector3 b, Vector3 c)
        {
            face[0] = a - volume.Position;
            face[1] = b - volume.Position;
            face[2] = c - volume.Position;
            int count = Clip(face,3,cut,-volume.CollisionHeight,1);
            count = Clip(cut,count,face,volume.CollisionHeight,-1);
            return MeetsDisc(count,volume.CollisionRadius);
        }

        private static bool MeetsDisc(int count, float radius)
        {
            bool positive = false, negative = false;
            float area = 0;
            for (int i = 0; i < count; i++)
            {
                Vector3 a = face[i], b = face[(i + 1) % count];
                a.y = b.y = 0;
                Vector3 edge = b - a;
                float side = a.x * b.z - a.z * b.x;
                area += side;
                positive |= side > 0;
                negative |= side < 0;
                float t = edge.sqrMagnitude > 0 ? Mathf.Clamp01(-Vector3.Dot(a, edge) / edge.sqrMagnitude) : 0;
                if ((a + t * edge).sqrMagnitude <= radius * radius) return true;
            }
            return Mathf.Abs(area) > 1e-8f && !(positive && negative);
        }
    }
}
