using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hp2.Models
{
    internal sealed class WillowBark : MonoBehaviour
    {
        internal MeshCollider Surface { get; private set; }
        private Mesh bark;
        private Vector3[] vertices;
        private int[] faces;

        internal static WillowBark Create(SkinnedMeshRenderer renderer)
        {
            int root = Array.FindIndex(renderer.bones, bone => bone.name == "BigDaddyRoot");
            if (root < 0) return null;
            var source = renderer.sharedMesh;
            var weights = source.boneWeights;
            var indices = source.triangles;
            var rigid = new List<int>();
            for (int i = 0; i < indices.Length; i += 3)
            {
                if (!OnRoot(indices[i]) || !OnRoot(indices[i + 1]) || !OnRoot(indices[i + 2])) continue;
                rigid.Add(indices[i]); rigid.Add(indices[i + 1]); rigid.Add(indices[i + 2]);
            }
            bool OnRoot(int i) => weights[i].boneIndex0 == root && weights[i].weight0 > .999f;
            if (rigid.Count == 0) return null;
            var node = new GameObject("Willow trunk bark");
            node.layer = LayerMask.NameToLayer("Ignore Raycast");
            node.transform.SetParent(renderer.bones[root], false);
            var result = node.AddComponent<WillowBark>();
            var bind = source.bindposes[root];
            result.vertices = Array.ConvertAll(source.vertices, v => bind.MultiplyPoint3x4(v));
            result.faces = rigid.ToArray();
            result.bark = new Mesh {name = node.name, vertices = result.vertices, triangles = result.faces};
            result.Surface = node.AddComponent<MeshCollider>();
            result.Surface.sharedMesh = result.bark;
            return result;
        }

        internal Vector3 KeepEyeOutside(Vector3 eye, Vector3 back, float clearance)
        {
            var point = transform.InverseTransformPoint(eye);
            if (!bark.bounds.Contains(point)) return eye;
            var direction = transform.worldToLocalMatrix.MultiplyVector(back);
            float nearest = float.PositiveInfinity;
            bool exiting = false;
            for (int i = 0; i < faces.Length; i += 3)
            {
                var a = vertices[faces[i]];
                var edge1 = vertices[faces[i + 1]] - a;
                var edge2 = vertices[faces[i + 2]] - a;
                var cross = Vector3.Cross(direction, edge2);
                float determinant = Vector3.Dot(edge1, cross);
                if (Mathf.Abs(determinant) < 1e-9f) continue;
                var offset = point - a;
                float u = Vector3.Dot(offset, cross) / determinant;
                if (u < 0 || u > 1) continue;
                var second = Vector3.Cross(offset, edge1);
                float v = Vector3.Dot(direction, second) / determinant;
                if (v < 0 || u + v > 1) continue;
                float distance = Vector3.Dot(edge2, second) / determinant;
                if (distance < 0 || distance >= nearest) continue;
                nearest = distance;
                exiting = determinant < 0;
            }
            return exiting ? eye + back * (nearest + clearance) : eye;
        }

        private void OnDestroy() { if (bark) Destroy(bark); }
    }
}

