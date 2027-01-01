using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hp2.Models
{
    /// <summary>
    /// Profile overlay for the new film Snape: keeps the original head, face UVs and
    /// animation bones, drops only the long hanging straight-hair triangles and adds
    /// shoulder-length locs (procedural tapered tubes) skinned to the head bone.
    /// The locs sample the repainted hair-island of Skins.skProfSnapeTex0.
    /// </summary>
    internal static class SnapeHair
    {
        private const string MeshName = "skProfSnapeMesh";
        internal static bool Applies(string meshName) =>
            string.Equals(meshName, MeshName, StringComparison.OrdinalIgnoreCase);

        internal static List<BoneWeight1> Append(string meshName, SkeletalModel model,
            ref Vector3[] vertices, ref Vector2[] uv, List<int>[] faces)
        {
            if (!Applies(meshName) || faces == null || faces.Length == 0) return null;
            int head = HeadBone(model);
            if (head < 0) return null;

            // The old straight hair lives in the same connected head mesh and is
            // only distinguished by its UV islands (Tex0 TL hair cap + the dark
            // strips around the face island). Nothing is removed: the atlas now
            // paints those pixels as locs, and these tubes sit on the outer shell.
            Vector3 center = new Vector3(0f, 2.29f, 0.02f);
            float rx = 0.17f, ry = 0.195f, rz = 0.21f;
            int oldCount = vertices.Length;
            var newVerts = new List<Vector3>(oldCount + 4096);
            var newUvs = new List<Vector2>(oldCount + 4096);
            newVerts.AddRange(vertices);
            newUvs.AddRange(uv);
            var tris = faces[0];
            var weights = new List<BoneWeight1>();
            int locIndex = 0;

            void AddLoc(float azimuthDeg, float rootY, float endY, float flare, float seed)
            {
                float a = azimuthDeg * Mathf.Deg2Rad;
                float h = Mathf.Clamp((rootY - center.y) / ry, -0.98f, 0.98f);
                float ring = Mathf.Sqrt(Mathf.Max(0f, 1f - h * h));
                // root sits slightly inside the scalp ellipsoid so no gap opens while the head turns
                float x0 = rx * ring * Mathf.Sin(a) * 0.94f;
                float z0 = rz * ring * Mathf.Cos(a) * 0.94f;
                float ox = Mathf.Sin(a), oz = Mathf.Cos(a);
                float len = Mathf.Max(0.25f, rootY - endY);
                var rng = new System.Random(unchecked((int)(seed * 7919f) + 1337));
                float phase = (float)(rng.NextDouble() * 6.2831853);
                float phase2 = (float)(rng.NextDouble() * 6.2831853);
                float sway = Mathf.Lerp(0.012f, 0.026f, (float)rng.NextDouble());
                float twist = Mathf.Lerp(-0.10f, 0.10f, (float)rng.NextDouble());
                float thick = Mathf.Lerp(0.88f, 1.14f, (float)rng.NextDouble());
                float rootOut = Mathf.Lerp(0.0052f, 0.0074f, (float)rng.NextDouble());
                float midOut = Mathf.Lerp(0.0080f, 0.0108f, (float)rng.NextDouble());
                float tipOut = Mathf.Lerp(0.0012f, 0.0031f, (float)rng.NextDouble());

                int segments = 13, sides = 7;
                int startVertex = newVerts.Count;
                // dedicated dark-brown loc strip on the unused right edge of TL
                // (Tex0 x 500..588); the old hair cap uses the warmer TL oval.
                int stripe = 500 + ((locIndex * 13) % 78);
                const float stripeWidth = 10f;

                Vector3 prevCenter = Vector3.zero;
                Vector3 prevTangent = Vector3.down;
                Vector3 prevE1 = Vector3.right;
                for (int s = 0; s <= segments; s++)
                {
                    float t = s / (float)segments;
                    float fall = Mathf.Pow(t, 1.06f);
                    float outT = Mathf.Pow(t, 0.82f);
                    float ang = a + twist * t * t;
                    float wiggle = Mathf.Sin(t * Mathf.PI * 2.1f + phase) * sway * Mathf.Pow(t, 0.7f);
                    float wiggle2 = Mathf.Sin(t * Mathf.PI * 3.4f + phase2) * sway * 0.55f * Mathf.Pow(t, 0.8f);
                    Vector3 c = new Vector3(
                        x0 + ox * flare * outT + Mathf.Cos(ang) * wiggle - Mathf.Sin(a) * wiggle2,
                        rootY - len * fall + Mathf.Sin(t * Mathf.PI) * 0.012f,
                        z0 + oz * flare * outT + oz * wiggle * 0.4f + Mathf.Cos(ang) * wiggle2);
                    Vector3 radial = new Vector3(ox, 0.12f * t, oz).normalized;
                    Vector3 tangent = s == 0 ? (NextCenter(a, rootY, endY, flare, twist, sway, phase, phase2, x0, z0, ox, oz, len, 1, segments, ang) - c).normalized
                        : s == segments ? (c - prevCenter).normalized
                        : (NextCenter(a, rootY, endY, flare, twist, sway, phase, phase2, x0, z0, ox, oz, len, s + 1, segments, ang) - prevCenter).normalized;
                    if (tangent.sqrMagnitude < 1e-8f) tangent = Vector3.down;
                    Vector3 e1 = Vector3.Cross(tangent, radial);
                    if (e1.sqrMagnitude < 1e-6f) e1 = Vector3.Cross(tangent, Vector3.forward);
                    e1.Normalize();
                    Vector3 e2 = Vector3.Cross(tangent, e1).normalized;
                    float radius;
                    if (t < 0.32f) radius = Mathf.Lerp(rootOut, midOut, t / 0.32f);
                    else if (t < 0.62f) radius = midOut * (0.95f + 0.07f * Mathf.Sin(t * 18f + phase));
                    else radius = Mathf.Lerp(midOut, tipOut, (t - 0.62f) / 0.38f);
                    radius *= thick*(.94f+.065f*Mathf.Sin(29*t+phase2));
                    for (int j = 0; j <= sides; j++)
                    {
                        float b = j / (float)sides * Mathf.PI * 2f;
                        float turn=b+.78f*t+.19f*Mathf.Sin(7*t+phase2);
                        newVerts.Add(c + radius * (Mathf.Cos(turn) * e1 + .76f*Mathf.Sin(turn) * e2));
                        float u = 1f - (stripe + (j / (float)sides) * stripeWidth) / 1024f;
                        float v = (40f + t * 200f) / 1024f;
                        newUvs.Add(new Vector2(u, v));
                        weights.Add(new BoneWeight1 { boneIndex = head, weight = 1f });
                    }
                    prevCenter = c;
                    prevTangent = tangent;
                    prevE1 = e1;
                }
                int stride = sides + 1;
                for (int s = 0; s < segments; s++)
                {
                    for (int j = 0; j < sides; j++)
                    {
                        int v00 = startVertex + s * stride + j;
                        int v01 = v00 + 1;
                        int v10 = v00 + stride;
                        int v11 = v10 + 1;
                        tris.Add(v00); tris.Add(v01); tris.Add(v10);
                        tris.Add(v01); tris.Add(v11); tris.Add(v10);
                    }
                }
                locIndex++;
            }

            // No roots on the front hairline/temples: every loc starts on the sides,
            // the back or the crown, so none can hang in front of the eyes.
            for (int i = 0; i < 4; i++)
            {
                float a = 77f + i * 11f;
                AddLoc(a, 2.378f - i * 0.006f, 2.000f + (i % 2) * 0.015f, 0.095f + (i % 2) * 0.012f, 11 + i);
                AddLoc(-a, 2.374f - i * 0.006f, 2.008f + (i % 2) * 0.015f, 0.098f + (i % 2) * 0.012f, 31 + i);
            }
            for (int i = 0; i < 8; i++)
            {
                float a = 128f + i * 15f;
                AddLoc(a, 2.390f, 2.005f + (i % 2) * 0.015f, 0.085f + (i % 3) * 0.010f, 41 + i);
            }
            for (int i = 0; i < 4; i++)
            {
                float a = (i < 2 ? -1f : 1f) * (52f + (i % 2) * 18f);
                AddLoc(a, 2.448f, 2.060f + (i % 2) * 0.015f, 0.090f, 51 + i);
            }
            for (int i = 0; i < 8; i++)
                AddLoc(91f + i * 22f, 2.448f, 2.015f + (i % 2) * 0.015f, 0.090f, 61 + i);
            vertices = newVerts.ToArray();
            uv = newUvs.ToArray();
            return weights;
        }

        private static Vector3 NextCenter(float a, float rootY, float endY, float flare, float twist,
            float sway, float phase, float phase2, float x0, float z0, float ox, float oz, float len,
            int s, int segments, float angNow)
        {
            float t = Mathf.Clamp01(s / (float)segments);
            float ang = a + twist * t * t;
            float wiggle = Mathf.Sin(t * Mathf.PI * 2.1f + phase) * sway * Mathf.Pow(t, 0.7f);
            float wiggle2 = Mathf.Sin(t * Mathf.PI * 3.4f + phase2) * sway * 0.55f * Mathf.Pow(t, 0.8f);
            float outT = Mathf.Pow(t, 0.82f);
            return new Vector3(
                x0 + ox * flare * outT + Mathf.Cos(ang) * wiggle - Mathf.Sin(a) * wiggle2,
                rootY - len * Mathf.Pow(t, 1.06f) + Mathf.Sin(t * Mathf.PI) * 0.012f,
                z0 + oz * flare * outT + oz * wiggle * 0.4f + Mathf.Cos(ang) * wiggle2);
        }

        private static int HeadBone(SkeletalModel model)
        {
            int head = -1;
            for (int i = 0; i < model.Bones.Length; i++)
            {
                string name = model.Bones[i].Name;
                if (name == null || !name.ToLowerInvariant().Contains("head")) continue;
                head = i;
                int parent = model.Bones[i].Parent;
                if (parent > 0 && parent < model.Bones.Length &&
                    (model.Bones[parent].Name ?? string.Empty).ToLowerInvariant().Contains("head"))
                    return i;
            }
            return head;
        }

    }
}
