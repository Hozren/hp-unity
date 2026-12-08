using System;
using Hp2.Geometry;
using Hp2.Packages;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Hp2.Models
{
    internal sealed class CandleFlameSprites : IDisposable
    {
        private readonly Mesh mesh;
        private readonly Material material;
        private readonly Texture2D texture;

        internal CandleFlameSprites(UnrealPackage engine)
        {
            int index = Array.FindIndex(engine.Exports, item => item.Name == "Can_F" && engine.ClassName(item) == "Texture");
            var shader = Resources.Load<Shader>("Hp2WorldSprite");
            if (index < 0 || !shader) throw new InvalidOperationException("Missing candle flame sprite resources");
            var sprite = new SurfaceTextures(engine).Read(index + 1, true);
            texture = new Texture2D(sprite.Width, sprite.Height, TextureFormat.RGBA32, true) { name = sprite.Name,
                wrapMode = TextureWrapMode.Clamp };
            texture.SetPixelData(sprite.Rgba, 0);
            texture.Apply(true, true);
            material = new Material(shader) { name = sprite.Name, mainTexture = texture };
            float width = sprite.Width * .0254f;
            float height = sprite.Height * .0254f;
            mesh = new Mesh { name = sprite.Name };
            mesh.vertices = new[] { new Vector3(-width / 2f, -height / 2f), new Vector3(width / 2f, -height / 2f),
                new Vector3(-width / 2f, height / 2f), new Vector3(width / 2f, height / 2f) };
            mesh.uv = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 0), new Vector2(1, 0) };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * Mathf.Sqrt(width * width + height * height));
        }

        internal void Place(Transform parent, string name, Vector3 position, Quaternion rotation, float scale)
        {
            var flame = new GameObject(name);
            flame.transform.SetParent(parent, false);
            flame.transform.SetLocalPositionAndRotation(position, rotation);
            flame.transform.localScale = Vector3.one * scale;
            flame.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = flame.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        public void Dispose()
        {
            Object.Destroy(mesh);
            Object.Destroy(material);
            Object.Destroy(texture);
        }
    }
}
