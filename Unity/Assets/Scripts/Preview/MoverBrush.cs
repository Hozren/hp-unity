using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class MoverBrush : MonoBehaviour
    {
        private Mesh visible, solid;
        private WorldMaterials materials;
        private ActorProperties modelLighting;

        internal static MeshCollider Create(UnrealPackage map, PackageExport actor, ActorProperties props, Transform parent, bool moving = true)
        {
            var model = map.Exports[props.Brush - 1];
            var bsp = BspWorld.LoadModel(map, model);
            var brush = new GameObject(model.Name).AddComponent<MoverBrush>();
            brush.transform.SetParent(parent, false);
            brush.transform.localPosition = -props.PrePivot;
            brush.materials = new WorldMaterials(map);
            if (moving) brush.materials.MovingBrush = true;
            else brush.materials.EnableBspLighting();
            brush.modelLighting = new MapLightSettings(map).Read(actor);
            brush.visible = WorldGeometry.Load(bsp, actor.Name, brush.materials);
            brush.gameObject.AddComponent<MeshFilter>().sharedMesh = brush.visible;
            brush.gameObject.AddComponent<MeshRenderer>().sharedMaterials = brush.materials.Materials;
            if (!props.CollideActors) return null;
            brush.solid = WorldGeometry.LoadCollision(bsp, actor.Name);
            if (brush.solid.vertexCount == 0) return null;
            var collider = brush.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = brush.solid;
            return collider;
        }

        private void Start()
        {
            var lighting = GetComponentInParent<WorldLights>();
            if (lighting) lighting.RegisterRenderer(GetComponent<MeshRenderer>(), transform.parent, modelLighting);
        }

        private void OnDestroy()
        {
            if (visible) Destroy(visible);
            if (solid) Destroy(solid);
            materials?.Dispose();
        }
    }
}
