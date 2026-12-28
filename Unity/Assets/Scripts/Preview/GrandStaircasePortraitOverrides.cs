using System.Collections.Generic;
using Hp2.Geometry;
using Hp2.Packages;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hp2.Preview
{
    /// <summary>
    /// Replaces the decorative Grand Staircase paintings with one generated
    /// multi-portrait panel per BSP surface. Each visible portrait in the hall
    /// comes from the generated 196-artwork pool exactly once. Interactive
    /// portraits, collision and the original map data are not modified.
    /// </summary>
    internal sealed class GrandStaircasePortraitOverrides : MonoBehaviour
    {
        private const string RootName = "GrandStaircase portrait overrides";
        private const float SurfaceOffset = 0.02f;
        private readonly List<Material> materials = new List<Material>();
        private BspWorld bsp;
        private BspLighting lighting;
        private bool useLit;

        /// <summary>
        /// Turns the original portrait-bearing BSP surfaces into ordinary
        /// HWStone wall before the world mesh and its baked lighting are built.
        /// The overlay panels then contain only transparent frames/portraits,
        /// so the real hall wall is visible between them.
        /// </summary>
        internal static void PrepareWalls(BspWorld bsp, UnrealPackage package)
        {
            int wallTexture = 0;
            uint wallFlags = 0;
            for (int i = 0; i < bsp.Surfaces.Length; i++)
            {
                var candidate = bsp.Surfaces[i];
                if (candidate.Texture == 0 || package.ObjectName(candidate.Texture) != "HWStone") continue;
                if (wallTexture == 0 || candidate.Flags == 0x00080000u)
                {
                    wallTexture = candidate.Texture;
                    wallFlags = candidate.Flags;
                }
                if (candidate.Flags == 0x00080000u) break;
            }
            if (wallTexture == 0)
            {
                Debug.LogError("PORTRAIT_WALL missing HWStone wall texture in Grandstaircase_hub");
                return;
            }

            int replaced = 0;
            foreach (var entry in GrandStaircasePortraitData.Entries)
            {
                if ((uint)entry.Surface >= (uint)bsp.Surfaces.Length) continue;
                ref var surface = ref bsp.Surfaces[entry.Surface];
                surface.Texture = wallTexture;
                surface.Flags = wallFlags;
                replaced++;
            }
            Debug.Log($"PORTRAIT_WALL map=Grandstaircase_hub wall=HWStone surfaces={replaced}");
        }

        internal static void Install(Transform mapRoot, BspWorld bsp, BspLighting lighting)
        {
            if (mapRoot.Find(RootName)) return;

            var root = new GameObject(RootName);
            root.transform.SetParent(mapRoot, false);
            var owner = root.AddComponent<GrandStaircasePortraitOverrides>();
            var litShader = Resources.Load<Shader>("BspLighting");
            var unlitShader = Resources.Load<Shader>("Hp2UnlitSurface");
            var useLit = litShader && bsp != null && lighting != null;
            var shader = useLit ? litShader : unlitShader;
            if (!shader)
            {
                Debug.LogError("PORTRAIT_OVERRIDE missing shader Hp2UnlitSurface/BspLighting");
                return;
            }
            owner.bsp = bsp;
            owner.lighting = lighting;
            owner.useLit = useLit;

            int installed = 0;
            foreach (var entry in GrandStaircasePortraitData.Entries)
            {
                var texture = Resources.Load<Texture2D>("Portraits/GrandStaircase/" + entry.Resource);
                if (!texture)
                {
                    Debug.LogError("PORTRAIT_OVERRIDE missing texture " + entry.Resource);
                    continue;
                }
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Trilinear;
                texture.anisoLevel = 4;

                var material = new Material(shader) { name = entry.Resource };
                material.mainTexture = texture;
                material.SetFloat("_Cull", (float)CullMode.Off);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.SetFloat("_Cutoff", 0f);
                material.SetFloat("_LumosAlpha", 1f);
                material.renderQueue = (int)RenderQueue.Transparent;
                owner.materials.Add(material);
                owner.CreateQuad(root.transform, entry, material);
                installed++;
            }
            if (useLit) lighting.Apply(owner.materials.ToArray());
            Debug.Log($"PORTRAIT_OVERRIDE map=Grandstaircase_hub panels={installed} portraits=196 lit={(useLit ? 1 : 0)}");
        }

        private void CreateQuad(Transform parent, GrandStaircasePortraitData.Entry entry, Material material)
        {
            var normal = entry.Normal.normalized;
            Vector3 right;
            if (Mathf.Abs(normal.y) > 0.99f)
                right = Vector3.Cross(normal, Vector3.forward).normalized;
            else
                right = Vector3.Cross(normal, Vector3.up).normalized;

            var up = Vector3.Cross(right, normal).normalized;
            var center = entry.Center + normal * SurfaceOffset;
            var halfWidth = entry.Width * 0.5f;
            var halfHeight = entry.Height * 0.5f;
            var mesh = new Mesh { name = entry.Resource };
            var positions = new[]
            {
                center - right * halfWidth - up * halfHeight,
                center + right * halfWidth - up * halfHeight,
                center + right * halfWidth + up * halfHeight,
                center - right * halfWidth + up * halfHeight,
            };
            mesh.SetVertices(positions);
            mesh.SetUVs(0, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            });
            if (useLit)
            {
                var surface = bsp.Surfaces[entry.Surface];
                var frame = bsp.TextureProjection(surface);
                var origin = Axis(frame.Origin);
                var textureU = Axis(frame.U);
                var textureV = Axis(frame.V);
                int zone = -1;
                for (int i = 0; i < bsp.Nodes.Length; i++)
                {
                    if (bsp.Nodes[i].Surface != entry.Surface) continue;
                    zone = bsp.Nodes[i].FrontZone;
                    break;
                }
                var ambient = zone >= 0 ? lighting.Ambient(zone) : Color.black;
                var lightUvs = new List<Vector2>(4);
                var frontAmbient = new List<Vector4>(4);
                var backAmbient = new List<Vector3>(4);
                for (int i = 0; i < 4; i++)
                {
                    // The shadow-casting wall is at the un-offset surface position.
                    var p = (positions[i] - normal * SurfaceOffset) / 0.0254f;
                    var relative = p - origin;
                    float rawU = Vector3.Dot(relative, textureU);
                    float rawV = Vector3.Dot(relative, textureV);
                    lightUvs.Add(lighting.Uv(surface.LightMap, rawU, rawV));
                    frontAmbient.Add(new Vector4(ambient.r, ambient.g, ambient.b, 1f));
                    backAmbient.Add(new Vector3(ambient.r, ambient.g, ambient.b));
                }
                mesh.SetUVs(1, lightUvs);
                mesh.SetUVs(2, new List<Vector4> { Vector4.zero, Vector4.zero, Vector4.zero, Vector4.zero });
                mesh.SetUVs(3, new List<Vector4> { Vector4.zero, Vector4.zero, Vector4.zero, Vector4.zero });
                mesh.SetUVs(4, new List<Vector4> { Vector4.zero, Vector4.zero, Vector4.zero, Vector4.zero });
                mesh.SetUVs(5, frontAmbient);
                mesh.SetUVs(6, backAmbient);
                if (!lighting.HasMappedTile(surface.LightMap))
                    Debug.LogWarning("PORTRAIT_OVERRIDE missing BSP light tile for " + entry.Resource);
            }
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateNormals();

            var quad = new GameObject(entry.Resource + " painting");
            quad.transform.SetParent(parent, false);
            quad.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = quad.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private static Vector3 Axis(BspVector v)
        {
            return new Vector3(v.Y, v.Z, v.X);
        }

        private void OnDestroy()
        {
            foreach (var material in materials)
                if (material) Destroy(material);
            materials.Clear();
        }
    }
}
