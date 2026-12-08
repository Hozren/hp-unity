using System;
using UnityEngine;

namespace Hp2.Spells
{
    internal static class WillowSpellMark
    {
        // The spiral center in the original willow's bark texture. Its triangle is
        // rigidly skinned to BigDaddyRoot, including during the HoldRon animation.
        internal static Func<Vector3> Find(Transform root)
        {
            var tree = root.Find("WhompingWillow1");
            var renderer = tree ? tree.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
            if (!renderer) return null;
            var mesh = renderer.sharedMesh;
            var indices = mesh.GetTriangles(0);
            var uv = mesh.uv;
            var weights = mesh.boneWeights;
            var bones = renderer.bones;
            var vertices = mesh.vertices;
            for (int i = 0; i < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i+1], c = indices[i+2];
                int bone = weights[a].boneIndex0;
                if (bones[bone].name != "BigDaddyRoot" || weights[b].boneIndex0 != bone || weights[c].boneIndex0 != bone) continue;
                var ab = uv[b] - uv[a];
                var ac = uv[c] - uv[a];
                float determinant = ab.x * ac.y - ab.y * ac.x;
                if (Mathf.Abs(determinant) < .0001f) continue;
                var center = new Vector2(.48f, .60f);
                var tile = (uv[a] + uv[b] + uv[c]) / 3f - center;
                var relative = center + new Vector2(Mathf.Round(tile.x), Mathf.Round(tile.y)) - uv[a];
                float u = (relative.x * ac.y - relative.y * ac.x) / determinant;
                float v = (ab.x * relative.y - ab.y * relative.x) / determinant;
                if (u < 0 || v < 0 || u + v > 1) continue;
                var local = mesh.bindposes[bone].MultiplyPoint3x4(vertices[a] * (1-u-v) + vertices[b] * u + vertices[c] * v);
                var anchor = bones[bone];
                return () => anchor.TransformPoint(local);
            }
            return null;
        }
    }
}
