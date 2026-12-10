using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Packages;
using UnityEngine;
using System;
using System.IO;

namespace Hp2.Preview
{
    internal sealed class MoverBrush : MonoBehaviour
    {
        private Mesh visible, solid;
        private MeshCollider collision;
        private WorldMaterials materials;
        private ActorProperties modelLighting;
        private MapSceneContents scene;
        private MeshRenderer meshRenderer;
        private MaterialPropertyBlock seamProperties;
        private Vector3 referenceCenter;
        private Quaternion referenceRotation;
        private float radius;
        private float seamWeight = -1f;
        private string seamTrace;
        private static readonly int SeamWeight = Shader.PropertyToID("_BrushSeamWeight");

        internal MeshCollider ProjectileBlocker =>
            modelLighting is { MoverClass: true, CollideActors: true, BlocksActors: true } ? collision : null;

        internal static MeshCollider Create(UnrealPackage map, PackageExport actor, ActorProperties props, Transform parent,
            Pose? closedPose = null, bool moving = true)
        {
            var model = map.Exports[props.Brush - 1];
            var bsp = BspWorld.LoadModel(map, model);
            var brush = new GameObject(model.Name).AddComponent<MoverBrush>();
            brush.transform.SetParent(parent, false);
            brush.transform.localPosition = -props.PrePivot;
            brush.materials = new WorldMaterials(map);
            if (!moving) brush.materials.EnableBspLighting();
            brush.modelLighting = new MapLightSettings(map).Read(actor);
            var scene = parent.GetComponentInParent<MapSceneContents>(true);
            var reference = Matrix4x4.identity;
            BspBrushSeams.Projection projection = null;
            string trace = null;
            if (scene)
            {
                var pose = closedPose ?? new Pose(parent.localPosition, parent.localRotation);
                var parentToMap = scene.transform.worldToLocalMatrix * parent.parent.localToWorldMatrix;
                reference = parentToMap * Matrix4x4.TRS(pose.position, pose.rotation, parent.localScale) *
                    Matrix4x4.Translate(-props.PrePivot);
                trace = Environment.GetEnvironmentVariable("HP2_MOVER_SEAMS");
                string mapName = Path.GetFileNameWithoutExtension(map.Path);
                trace = trace == "1" || string.Equals(trace, mapName, StringComparison.OrdinalIgnoreCase)
                    ? $"{mapName} {actor.Name} ref={Array.IndexOf(map.Exports, actor) + 1} key=0" : null;
                // Moving brushes render with dynamic lighting in all poses, like the original
                // engine (their FBspSurf surfaces carry no lightmaps). Borrowing the matched
                // wall's lightmap only matches its own tile and smears beyond it, which showed
                // as rotated/stretched bands on the grand-staircase handrails; the matcher is
                // kept for seam diagnostics and for static brush architecture.
                var found = scene.BrushSeams.Find(bsp, brush.materials, reference, trace);
                if (!moving) projection = found;
            }
            brush.visible = WorldGeometry.LoadBrush(bsp, actor.Name, brush.materials, projection, moving);
            brush.gameObject.AddComponent<MeshFilter>().sharedMesh = brush.visible;
            brush.meshRenderer = brush.gameObject.AddComponent<MeshRenderer>();
            if (projection != null)
            {
                brush.scene = scene;
                brush.seamProperties = new MaterialPropertyBlock();
                brush.seamTrace = trace;
                brush.UseBspAtlas(scene.BrushSeams.Atlas);
                brush.referenceCenter = reference.MultiplyPoint3x4(brush.visible.bounds.center);
                brush.referenceRotation = reference.rotation;
                brush.radius = brush.visible.bounds.extents.magnitude;
            }
            brush.meshRenderer.sharedMaterials = brush.materials.Materials;
            brush.UpdateSeamWeight();
            if (!props.CollideActors) return null;
            brush.solid = WorldGeometry.LoadCollision(bsp, actor.Name);
            if (brush.solid.vertexCount == 0) return null;
            brush.collision = brush.gameObject.AddComponent<MeshCollider>();
            brush.collision.sharedMesh = brush.solid;
            return brush.collision;
        }

        private void Start()
        {
            var lighting = GetComponentInParent<WorldLights>();
            if (lighting) lighting.RegisterRenderer(meshRenderer, transform.parent, modelLighting);
        }

        private void LateUpdate() => UpdateSeamWeight();

        internal void UseBspAtlas(Texture2D atlas)
        {
            if (seamProperties != null) materials.ApplyBrushAtlas(atlas);
        }

        private void UpdateSeamWeight()
        {
            if (!scene) return;
            // Follow the full map-relative pose so a mover carried by another mover releases its seam.
            var toMap = scene.transform.worldToLocalMatrix * transform.localToWorldMatrix;
            float translation = Vector3.Distance(referenceCenter, toMap.MultiplyPoint3x4(visible.bounds.center));
            float angle = Quaternion.Angle(referenceRotation, toMap.rotation) * Mathf.Deg2Rad;
            float distance = translation + 2f * radius * Mathf.Sin(.5f * angle);
            float blend = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.00254f, .1016f, distance));
            if (blend == seamWeight) return;
            seamWeight = blend;
            if (seamTrace != null && (blend == 0f || blend == 1f))
                Debug.Log($"MOVERSEAM {seamTrace} lighting={(blend == 1f ? "closed_bsp" : "dynamic")}");
            meshRenderer.GetPropertyBlock(seamProperties);
            seamProperties.SetFloat(SeamWeight, blend);
            meshRenderer.SetPropertyBlock(seamProperties);
        }

        private void OnDestroy()
        {
            if (visible) Destroy(visible);
            if (solid) Destroy(solid);
            materials?.Dispose();
        }
    }
}
