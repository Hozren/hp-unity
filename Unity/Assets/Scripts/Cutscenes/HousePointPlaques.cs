using System;
using Hp2.Geometry;
using Hp2.Packages;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hp2.Cutscenes
{
    // The original ceremony draws the four scores onto HP_Scripted.Ceremony.Grifpnt,
    // SlythPnt, HuffPnt and RavePnt (128x64 ScorePlaque sources scaled 8x by the
    // ScriptedTexture). The four BSP surfaces are present in Entryhall_hub and are
    // found by their imported material names, not by a screen-space approximation.
    // Unity has no native UE1 ScriptedTexture, so the same world surfaces receive a
    // world-space TextMesh using the original IntMedFont face (Times New Roman 144,
    // HPConsole.SetupLanguage / IntMedFont = Font'BigInkFont').
    public sealed class HousePointPlaques : MonoBehaviour
    {
        private sealed class Label
        {
            public TextMesh Mesh;
            public Renderer Renderer;
            public float TargetHeight;
            public int House;
            public bool Scaled;
        }

        private static readonly string[] TextureNames = { "Grifpnt", "SlythPnt", "HuffPnt", "RavePnt" };
        private static readonly int[] Houses = { 0, 3, 2, 1 };
        private static Font scoreFont;
        private Material plaqueMaterial;
        private CampaignState state;
        private Label[] labels;
        private int[] lastPoints;

        public static void Install(UnrealPackage map, BspWorld bsp, Transform root, CampaignState campaignState)
        {
            if (map == null || bsp == null || root == null || campaignState == null) return;
            var host = new GameObject("House point plaques");
            host.transform.SetParent(root, false);
            var plaques = host.AddComponent<HousePointPlaques>();
            plaques.state = campaignState;
            plaques.labels = new Label[4];
            plaques.lastPoints = new int[4];

            var font = ScoreFont();
            var shader = Resources.Load<Shader>("Hp2PlaqueText");
            if (shader)
            {
                // TextMesh's default GUI/Text Shader has ZTest Always. ScriptedTexture
                // scores in the original are ordinary wall surfaces, so a depth-tested
                // material is required to keep them hidden outside the chamber.
                plaques.plaqueMaterial = new Material(shader) { mainTexture = font.material.mainTexture };
            }
            else Debug.LogWarning("House point plaque shader Hp2PlaqueText is missing");
            for (int i = 0; i < TextureNames.Length; i++)
            {
                if (!FindSurface(map, bsp, TextureNames[i], out var center, out var normal, out var height)) continue;
                var go = new GameObject(TextureNames[i]);
                go.transform.SetParent(host.transform, false);
                // Plaque faces point into the chamber; the text must face the same way.
                // TextMesh's readable side is along local -Z, so look opposite the normal.
                go.transform.localPosition = center + normal * .02f;
                go.transform.localRotation = Quaternion.LookRotation(-normal, Vector3.up);
                var mesh = go.AddComponent<TextMesh>();
                mesh.font = font;
                mesh.fontSize = 144;
                mesh.characterSize = .01f;
                mesh.anchor = TextAnchor.MiddleCenter;
                mesh.alignment = TextAlignment.Center;
                mesh.color = Color.black;
                mesh.text = campaignState.HousePoints[Houses[i]].ToString();
                var renderer = go.GetComponent<Renderer>();
                if (renderer)
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    if (plaques.plaqueMaterial) renderer.sharedMaterial = plaques.plaqueMaterial;
                }
                plaques.labels[i] = new Label
                {
                    Mesh = mesh,
                    Renderer = renderer,
                    // The original 144-pixel glyphs occupy 18 of the 512 texture rows:
                    // 18 / 64 = 0.28125 of the plaque's world height.
                    TargetHeight = height * .28125f,
                    House = Houses[i]
                };
                plaques.lastPoints[i] = campaignState.HousePoints[Houses[i]];
                Debug.Log($"HOUSEPNTS {TextureNames[i]} house={Houses[i]} " +
                          $"center={center.ToString("F3")} normal={normal.ToString("F3")} height={height:F3}");
            }
        }

        private static Font ScoreFont()
        {
            if (scoreFont) return scoreFont;
            scoreFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Times New Roman", "Liberation Serif", "DejaVu Serif", "Arial" }, 144);
            if (!scoreFont) scoreFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return scoreFont;
        }

        private static bool FindSurface(UnrealPackage map, BspWorld bsp, string name,
            out Vector3 center, out Vector3 normal, out float height)
        {
            center = Vector3.zero;
            normal = Vector3.forward;
            height = 0f;
            for (int s = 0; s < bsp.Surfaces.Length; s++)
            {
                int reference = bsp.Surfaces[s].Texture;
                if (reference >= 0 || !name.Equals(map.ObjectName(reference), StringComparison.OrdinalIgnoreCase))
                    continue;
                Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                bool any = false;
                for (int n = 0; n < bsp.Nodes.Length; n++)
                {
                    var node = bsp.Nodes[n];
                    if (node.Surface != s) continue;
                    for (int i = 0; i < node.VertexCount; i++)
                    {
                        var point = bsp.Points[bsp.VertexPool[node.FirstVertex + i]];
                        var world = new Vector3(point.Y, point.Z, point.X) * .0254f;
                        min = Vector3.Min(min, world);
                        max = Vector3.Max(max, world);
                        any = true;
                    }
                }
                if (!any) continue;
                center = (min + max) * .5f;
                var axis = bsp.Vectors[bsp.Surfaces[s].Normal];
                normal = new Vector3(axis.Y, axis.Z, axis.X).normalized;
                height = max.y - min.y;
                return true;
            }
            return false;
        }

        private void LateUpdate()
        {
            if (state == null || labels == null) return;
            if (plaqueMaterial && scoreFont && scoreFont.material)
                plaqueMaterial.mainTexture = scoreFont.material.mainTexture;
            var points = state.HousePoints;
            for (int i = 0; i < labels.Length; i++)
            {
                var label = labels[i];
                if (label == null) continue;
                if (points[label.House] != lastPoints[i])
                {
                    lastPoints[i] = points[label.House];
                    label.Mesh.text = lastPoints[i].ToString();
                    label.Scaled = false;
                }
                if (label.Scaled || !label.Renderer) continue;
                float current = label.Renderer.bounds.size.y;
                if (current <= .0001f) continue;
                float scale = label.TargetHeight / current;
                label.Mesh.transform.localScale = Vector3.one * scale;
                label.Scaled = true;
            }
        }

        private void OnDestroy()
        {
            if (plaqueMaterial) Destroy(plaqueMaterial);
        }
    }
}
