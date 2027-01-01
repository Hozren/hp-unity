using UnityEngine;

namespace Hp2.Geometry
{
    internal sealed class BspMirror : MonoBehaviour
    {
        private static bool rendering;
        private Mesh mesh;
        private Material material;
        private MeshRenderer surface;
        private Vector3 localPoint, localNormal;
        private Camera reflection;
        private Skybox skybox;
        private RenderTexture image;

        internal static void Create(BspWorld world, Transform parent)
        {
            for (int i = 0; i < world.Surfaces.Length; i++)
            {
                var face = world.Surfaces[i];
                if (!face.IsVisible || !face.IsMirror) continue;
                var mirror = new GameObject("Mirror surface " + i).AddComponent<BspMirror>();
                mirror.transform.SetParent(parent, false);
                var normal = world.Vectors[face.Normal];
                var origin = world.Points[face.BasePoint];
                mirror.localNormal = new Vector3(normal.Y, normal.Z, normal.X).normalized;
                mirror.localPoint = new Vector3(origin.Y, origin.Z, origin.X) * .0254f;
                mirror.mesh = WorldGeometry.LoadMirror(world, i);
                mirror.gameObject.AddComponent<MeshFilter>().sharedMesh = mirror.mesh;
                mirror.surface = mirror.gameObject.AddComponent<MeshRenderer>();
                mirror.surface.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mirror.material = new Material(Resources.Load<Shader>("Hp2BspMirror"));
                mirror.surface.sharedMaterial = mirror.material;
            }
        }

        private void OnWillRenderObject()
        {
            var viewer = Camera.current;
            if (!viewer || rendering || !enabled || viewer.cameraType == CameraType.Reflection) return;
            Vector3 point = transform.TransformPoint(localPoint);
            Vector3 normal = transform.TransformDirection(localNormal).normalized;
            if (Vector3.Dot(viewer.transform.position - point, normal) <= 0) return;
            if (!reflection)
            {
                var host = new GameObject("BSP mirror camera") { hideFlags = HideFlags.HideAndDontSave };
                reflection = host.AddComponent<Camera>();
                reflection.enabled = false;
                skybox = host.AddComponent<Skybox>();
            }
            int width = Mathf.Max(1, viewer.pixelWidth), height = Mathf.Max(1, viewer.pixelHeight);
            if (!image || image.width != width || image.height != height)
            {
                ReleaseImage();
                image = new RenderTexture(width, height, 24, RenderTextureFormat.Default)
                    { name = "BSP mirror", hideFlags = HideFlags.HideAndDontSave };
                material.mainTexture = image;
            }

            reflection.CopyFrom(viewer);
            reflection.enabled = false;
            reflection.targetTexture = image;
            reflection.rect = new Rect(0, 0, 1, 1);
            reflection.useOcclusionCulling = false;
            var sourceSky = viewer.GetComponent<Skybox>();
            skybox.enabled = sourceSky && sourceSky.enabled;
            if (skybox.enabled) skybox.material = sourceSky.material;

            // Reflect every point in the plane n.x + d = 0.
            var flip = Matrix4x4.identity;
            float d = -Vector3.Dot(normal, point);
            for (int row = 0; row < 3; row++)
            {
                for (int col = 0; col < 3; col++)
                    flip[row,col] -= 2f * normal[row] * normal[col];
                flip[row,3] = -2f * d * normal[row];
            }
            reflection.transform.SetPositionAndRotation(flip.MultiplyPoint(viewer.transform.position),
                Quaternion.LookRotation(flip.MultiplyVector(viewer.transform.forward), flip.MultiplyVector(viewer.transform.up)));
            var view = viewer.worldToCameraMatrix * flip;
            reflection.worldToCameraMatrix = view;
            var n = view.MultiplyVector(normal).normalized;
            var p = view.MultiplyPoint(point + normal * .005f);
            reflection.projectionMatrix = viewer.CalculateObliqueMatrix(new Vector4(n.x,n.y,n.z,-Vector3.Dot(n,p)));
            bool previous = GL.invertCulling;
            rendering = true;
            try
            {
                surface.forceRenderingOff = true;
                GL.invertCulling = !previous;
                reflection.Render();
            }
            finally
            {
                GL.invertCulling = previous;
                surface.forceRenderingOff = false;
                rendering = false;
            }
        }

        private void ReleaseImage()
        {
            if (!image) return;
            if (reflection) reflection.targetTexture = null;
            image.Release();
            Destroy(image);
        }

        private void OnDestroy()
        {
            ReleaseImage();
            if (reflection) Destroy(reflection.gameObject);
            if (material) Destroy(material);
            if (mesh) Destroy(mesh);
        }
    }
}
