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
        private BspLighting nativeLighting;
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
            var scene = parent.GetComponentInParent<MapSceneContents>(true);
            // Non-dynamic movers use their own authored brush lightmap in the
            // original renderer, whether they move or stay still. Static movers
            // previously fell through to the baked shader without any atlas,
            // which showed texture colours at roughly double brightness.
            bool useNativeLighting = scene && props.Elevator is { DynamicLight: false };
            var bsp = BspWorld.LoadModel(map, model, readLighting: useNativeLighting);
            var brush = new GameObject(model.Name).AddComponent<MoverBrush>();
            brush.transform.SetParent(parent, false);
            brush.transform.localPosition = -props.PrePivot;
            brush.materials = new WorldMaterials(map);
            brush.modelLighting = new MapLightSettings(map).Read(actor);
            var reference = Matrix4x4.identity;
            BspBrushSeams.Projection projection = null;
            string trace = null;
            if (scene && !moving)
            {
                // Static movers with a flush wall contact keep the wall lightmap
                // projection that was validated earlier. Only movers without such
                // a contact need their own native brush lightmap (or the dynamic
                // fallback when no native data exists).
                var pose = closedPose ?? new Pose(parent.localPosition, parent.localRotation);
                reference = ToMap(scene, parent, pose, props.PrePivot);
                trace = Environment.GetEnvironmentVariable("HP2_MOVER_SEAMS");
                string mapName = Path.GetFileNameWithoutExtension(map.Path);
                trace = trace == "1" || string.Equals(trace, mapName, StringComparison.OrdinalIgnoreCase)
                    ? $"{mapName} {actor.Name} ref={Array.IndexOf(map.Exports, actor) + 1} key=0" : null;
                projection = scene.BrushSeams.Find(bsp, brush.materials, reference, trace);
            }
            if (!moving && projection != null)
            {
                brush.visible = WorldGeometry.LoadBrush(bsp, actor.Name, brush.materials, projection, true);
            }
            else if (useNativeLighting && bsp.ReadLitMoverPolys(map, scene.Bsp) is { } litPolys)
            {
                var raytrace = RaytracePose(props, closedPose ?? new Pose(parent.localPosition, parent.localRotation));
                var toMap = ToMap(scene, parent, raytrace, props.PrePivot);
                SetPolyZones(litPolys, scene.Bsp, toMap);
                brush.nativeLighting = new BspLighting(map, litPolys, scene.GetComponent<MapTriggerLights>(), brushToMap: toMap);
                brush.visible = WorldGeometry.Load(litPolys, actor.Name, brush.materials, brush.nativeLighting,
                    allowHdOverrides: false);
            }
            else
            {
                // The fallback path (dynamic movable brushes, or brushes without
                // native lightmap data) must use HP2/MeshLighting for every face.
                // A partial seam match uses the seam blend only on matched faces.
                brush.visible = WorldGeometry.LoadBrush(bsp, actor.Name, brush.materials, projection, true);
            }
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
            brush.materials.SetWaterBounds(brush.meshRenderer,brush.visible.bounds);
            brush.nativeLighting?.Apply(brush.meshRenderer.sharedMaterials);
            brush.UpdateSeamWeight();
            if (!props.CollideActors) return null;
            brush.solid = WorldGeometry.LoadCollision(bsp, actor.Name);
            if (brush.solid.vertexCount == 0) return null;
            brush.collision = brush.gameObject.AddComponent<MeshCollider>();
            brush.collision.sharedMesh = brush.solid;
            return brush.collision;
        }

        private static Matrix4x4 ToMap(MapSceneContents scene, Transform parent, Pose pose, Vector3 prePivot) =>
            scene.transform.worldToLocalMatrix * parent.parent.localToWorldMatrix *
            Matrix4x4.TRS(pose.position, pose.rotation, parent.localScale) * Matrix4x4.Translate(-prePivot);

        private static Pose RaytracePose(ActorProperties props, Pose closed)
        {
            var keys = props.Elevator;
            int key = keys.BrushRaytraceKey;
            if (key == 0 || key >= props.NumKeys || key >= keys.Positions.Length) return closed;
            if (key == props.KeyNum) return new Pose(props.Position, props.Rotation);
            if ((uint)props.KeyNum >= keys.Positions.Length) return closed;
            Vector3 position = keys.BasePosition ?? props.Position - keys.Positions[props.KeyNum];
            Vector3 rotation = keys.BaseRotation ?? (keys.PlacedRotation ?? props.Rotation.eulerAngles) - keys.Rotations[props.KeyNum];
            return new Pose(position + keys.Positions[key], Quaternion.Euler(rotation + keys.Rotations[key]));
        }

        private static void SetPolyZones(BspWorld polys, BspWorld level, Matrix4x4 toMap)
        {
            for (int i = 0; i < polys.Nodes.Length; i++)
            {
                ref var node = ref polys.Nodes[i];
                Vector3 center = Vector3.zero;
                for (int v = 0; v < node.VertexCount; v++)
                    center += BspBrushSeams.Axis(polys.Points[polys.VertexPool[node.FirstVertex + v]]);
                center = toMap.MultiplyPoint3x4(center * (.0254f / node.VertexCount)) / .0254f;
                var normal = toMap.MultiplyVector(BspBrushSeams.Axis(node.PlaneNormal)).normalized;
                var front = center + 2f * normal;
                var back = center - 2f * normal;
                node.FrontZone = level.FindZone(front.z, front.x, front.y);
                node.BackZone = level.FindZone(back.z, back.x, back.y);
            }
        }

        private void Start()
        {
            var lighting = GetComponentInParent<WorldLights>();
            if (lighting && nativeLighting == null) lighting.RegisterRenderer(meshRenderer, transform.parent, modelLighting);
        }

        private void LateUpdate()
        {
            nativeLighting?.RefreshTriggerLights();
            UpdateSeamWeight();
        }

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
            nativeLighting?.Dispose();
        }
    }
}
