using System;
using System.Collections.Generic;
using Hp2.Packages;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hp2.Geometry
{
    public sealed class WorldMaterials : IDisposable
    {
        private readonly SurfaceTextures source;
        private readonly UnrealPackage map;
        private readonly Dictionary<long,int> slots = new Dictionary<long,int>();
        private readonly List<Material> materials = new List<Material>();
        private readonly List<Texture2D> textures = new List<Texture2D>();
        private readonly Shader shader;
        private Shader bakedShader;
        private Shader meshShader;
        private readonly Dictionary<long, int> meshSlots = new Dictionary<long, int>();
        private readonly Dictionary<long, int> seamSlots = new Dictionary<long, int>();
        private readonly Dictionary<int, Vector2> sourceSizes = new Dictionary<int, Vector2>();
        private Material skyPortal;

        // Stream only opaque, stationary world surfaces. Masked geometry must
        // have its final alpha before the first shadow or collision query.
        internal bool DeferHD;
        sealed class Page
        {
            internal string package,path;
            internal int slot;
            internal Bounds box;
            internal Texture2D original,hd;
            internal float seen;
            internal bool missing;
        }
        readonly List<Page> pages=new();
        readonly Plane[] planes=new Plane[6];
        MeshRenderer level;

        internal void StartStreaming(MeshRenderer renderer,Mesh mesh)
        {
            for(int i=0;i<materials.Count && i<mesh.subMeshCount;i++)
            {
                var m=materials[i];
                if(m && m.IsKeywordEnabled("HP2_WATER"))
                    Hp2.Rendering.WaterView.Register(mesh.GetSubMesh(i).bounds,m.renderQueue >= 3000);
            }
            DeferHD=false;
            if(pages.Count==0) return;
            level=renderer;
            foreach(var page in pages)
            {
                page.box=mesh.GetSubMesh(page.slot).bounds;
                page.box.Expand(1f);
            }
            Camera.onPreCull+=Stream;
        }
        void Stream(Camera view)
        {
            if(!level || !level.gameObject.activeInHierarchy || (view.cullingMask&(1<<level.gameObject.layer))==0) return;
            GeometryUtility.CalculateFrustumPlanes(view,planes);
            foreach(var page in pages)
            {
                if(page.missing) continue;
                var m=materials[page.slot];
                if(!m) continue;
                // The BSP mesh is authored in world coordinates. Fall back to
                // full residency if it has been placed in another coordinate frame.
                if(level.localToWorldMatrix!=Matrix4x4.identity || GeometryUtility.TestPlanesAABB(planes,page.box))
                {
                    page.seen=Time.unscaledTime;
                    if(page.hd || m.mainTexture!=page.original) continue;
                    if(!TextureOverrides.TryLoad(page.package,page.path,false,out page.hd))
                    { page.missing=true; continue; }
                    m.mainTexture=page.hd;
                    Hp2.Player.PerfStats.Hit(Hp2.Player.PlayerSettings.Feature.TextureStream);
                }
                else if(page.hd && Time.unscaledTime-page.seen>12 && m.mainTexture==page.hd)
                {
                    m.mainTexture=page.original;
                    UnityEngine.Object.Destroy(page.hd);
                    page.hd=null;
                }
            }
        }

        internal void EnableBspLighting()
        {
            if (!bakedShader) bakedShader = Resources.Load<Shader>("BspLighting");
        }
        private int skySlot = -1;
        private readonly Dictionary<long, int> surfaceSlots = new Dictionary<long, int>();
        private readonly Dictionary<long, int> lumosSlots = new Dictionary<long, int>();

        public void EnableSky()
        {
            var skyShader = Resources.Load<Shader>("Hp2SkyZone");
            if (skyShader) skyPortal = new Material(skyShader) { name = "HP2 SkyZone" };
        }

        public bool UsesSky => skySlot >= 0;
        internal Material SkyPortal => skyPortal;
        public void SetSky(Texture sky, Quaternion rotation)
        {
            skyPortal.SetTexture("_Sky", sky);
            skyPortal.SetMatrix("_SkyRotation", Matrix4x4.Rotate(rotation));
        }

        public WorldMaterials(UnrealPackage p)
        {
            map = p;
            source = new SurfaceTextures(p);
            shader = Shader.Find("Standard");
        }

        public Material[] Materials { get { return materials.ToArray(); } }
        internal Material At(int slot) => materials[slot];
        internal uint SurfaceFlags(BspSurface surface) => surface.Flags | source.Flags(surface.Texture);

        internal (int depth, int blend) LumosSlots(BspSurface surface)
        {
            uint flags = SurfaceFlags(surface) & (0x400000u | 0x100u | 4u | 2u);
            long key = ((long)surface.Texture << 32) | flags;
            if (lumosSlots.TryGetValue(key, out int depth)) return (depth, depth + 1);

            bool masked = (flags & 2u) != 0;
            bool translucent = (flags & 4u) != 0;
            var selected = (flags & 0x400000u) == 0 && bakedShader
                ? bakedShader : Resources.Load<Shader>("Hp2UnlitSurface");
            depth = CreateSlot(surface.Texture, masked, key, lumosSlots, selected);
            var solid = materials[depth];
            solid.SetFloat("_LumosAlpha", 1f);
            solid.SetFloat("_SrcBlend", (int)(translucent ? BlendMode.One : BlendMode.SrcAlpha));
            solid.SetFloat("_DstBlend", (int)(translucent ? BlendMode.OneMinusSrcColor : BlendMode.OneMinusSrcAlpha));
            solid.SetFloat("_Cutoff", .01f);
            if ((flags & 0x100u) != 0) solid.SetFloat("_Cull", (int)CullMode.Off);
            if (translucent)
            {
                solid.SetOverrideTag("RenderType", "Transparent");
                solid.renderQueue = (int)RenderQueue.Transparent;
            }
            var blend = new Material(solid) { name = solid.name + " Lumos blend" };
            blend.SetFloat("_ZWrite", 0f);
            blend.SetOverrideTag("RenderType", "Transparent");
            blend.renderQueue = (int)RenderQueue.Transparent;
            materials.Add(blend);
            return (depth, depth + 1);
        }

        internal int Slot(BspSurface surface, bool allowOverride = true)
        {
            surface.Flags = SurfaceFlags(surface);
            if ((surface.Flags & 0x80u) != 0 && skyPortal)
            {
                if (skySlot < 0) { skySlot = materials.Count; materials.Add(skyPortal); }
                return skySlot;
            }
            bool unlit = (surface.Flags & 0x400000u) != 0;
            bool blended = (surface.Flags & (4u | 0x40u | 0x20000000u)) != 0;
            if (!unlit && !bakedShader && !blended) return Slot(surface.Texture, surface.Flags, allowOverride);

            const uint materialFlags = 0xA0000000u | 0x400000u | 0x100u | 0x40u | 4u | 2u;
            long key = ((long)surface.Texture << 33) | (allowOverride ? 1L << 32 : 0L) | (surface.Flags & materialFlags);
            if (surfaceSlots.TryGetValue(key, out int found)) return found;

            bool translucent = (surface.Flags & 4u) != 0;
            bool modulated = !translucent && (surface.Flags & 0x40u) != 0;
            bool alpha = !translucent && !modulated && (surface.Flags & 0x20000000u) != 0;
            bool masked = (surface.Flags & 2u) != 0;
            var selected = unlit || !bakedShader ? Resources.Load<Shader>("Hp2UnlitSurface") : bakedShader;
            int slot = CreateSlot(surface.Texture, masked, key, surfaceSlots, selected, allowOverride);
            var material = materials[slot];
            if (material.HasProperty("_Cutoff")) material.SetFloat("_Cutoff", masked ? .5f : 0);
            ApplyRenderState(material, surface.Flags, translucent, modulated, alpha);
            TrackPuddle(material);
            return slot;
        }

        private static void ApplyRenderState(Material material, uint flags, bool translucent, bool modulated, bool alpha)
        {
            if ((flags & 0x100u) != 0) material.SetFloat("_Cull", (int)CullMode.Off);
            if (translucent || modulated || alpha)
            {
                material.SetFloat("_SrcBlend", (int)(modulated ? BlendMode.DstColor : alpha ? BlendMode.SrcAlpha : BlendMode.One));
                material.SetFloat("_DstBlend", (int)(modulated ? BlendMode.SrcColor : alpha ? BlendMode.OneMinusSrcAlpha : BlendMode.OneMinusSrcColor));
                material.SetFloat("_ZWrite", (flags & 0x80000000u) != 0 ? 1 : 0);
                material.SetOverrideTag("RenderType", "Transparent");
                material.renderQueue = (int)RenderQueue.Transparent;
            }

        }
        internal int Slot(int textureRef, uint polyFlags, bool allowOverride = true)
        {
            bool masked = (polyFlags & 2u) != 0;
            long key = ((long)textureRef << 2) | (masked ? 1L : 0L) | (allowOverride ? 2L : 0L);
            if (slots.TryGetValue(key, out int slot)) return slot;
            return CreateSlot(textureRef, masked, key, slots, shader, allowOverride);
        }

        internal int MeshSlot(int textureRef, uint flags, bool seam = false, bool allowOverride = true)
        {
            flags |= source.Flags(textureRef);
            const uint renderFlags = 0xA0400146u;
            long key = ((long)textureRef << 33) | (allowOverride ? 1L << 32 : 0L) | (flags & renderFlags);
            var cache = seam ? seamSlots : meshSlots;
            if (cache.TryGetValue(key, out int found)) return found;
            if (!meshShader) meshShader = Resources.Load<Shader>("Hp2MeshLighting");
            bool translucent = (flags & 4u) != 0;
            bool modulated = !translucent && (flags & 0x40u) != 0;
            bool alpha = !translucent && !modulated && (flags & 0x20000000u) != 0;
            bool masked = (flags & 2u) != 0;
            int slot = CreateSlot(textureRef, masked, key, cache, meshShader, allowOverride);
            var material = materials[slot];
            material.SetFloat("_Masked", masked ? 1 : 0);
            material.SetFloat("_SurfaceUnlit", (flags & 0x400000u) != 0 ? 1 : 0);
            if (seam) material.EnableKeyword("HP2_BRUSH_SEAM");
            ApplyRenderState(material, flags, translucent, modulated, alpha);
            TrackPuddle(material);
            return slot;
        }

        internal Material MaterialFor(int textureRef, uint polyFlags) => materials[MeshSlot(textureRef, polyFlags)];

        internal void ApplyBrushAtlas(Texture2D atlas)
        {
            foreach (int slot in seamSlots.Values) materials[slot].SetTexture("_BspLight", atlas);
        }

        private int CreateSlot(int textureRef, bool masked, long key, Dictionary<long,int> cache, Shader selected,
            bool allowOverride = true)
        {
            int slot = materials.Count;
            var material = new Material(selected);
            materials.Add(material);
            cache.Add(key, slot);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0f);
            try
            {
                var image = source.Read(textureRef, masked);
                if (image == null) return slot;
                sourceSizes[slot] = new Vector2(image.Width, image.Height);
                if (Environment.GetEnvironmentVariable("HP2_UV_PROBE") != null)
                    Debug.Log($"UVTEX {image.Name} {image.Width}x{image.Height} masked={masked} slot={slot}");
                Texture2D texture;
                string overridePath = string.IsNullOrEmpty(image.Path) ? image.Name : image.Path;
                // Portrait doors and puzzle brushes use dedicated painting exports.
                // Keep the general wall pack off movers, floors and rugs.
                if (!allowOverride && TextureOverrides.IsPainting(image.Package, overridePath))
                    allowOverride = true;
                bool stream=DeferHD && allowOverride && !masked && selected==bakedShader;
                if (stream || !allowOverride || !TextureOverrides.TryLoad(image.Package, overridePath, masked, out texture))
                {
                    texture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, true);
                    texture.SetPixelData(image.Rgba, 0);
                    texture.Apply(true, true);
                }
                if(stream) pages.Add(new Page{package=image.Package,path=overridePath,slot=slot,original=texture});
                textures.Add(texture);
                texture.name = image.Name;
                // Ultra's Forced On already raised AF to 9x; High/WebGL use the per-texture level.
                // The slight negative bias keeps the low-resolution source art from washing out at distance.
                texture.filterMode = FilterMode.Trilinear;
                texture.anisoLevel = 16;
                texture.mipMapBias = -0.5f;
                material.name = image.Name;
                if (material.HasProperty("_HallWindow") && Hp2.Rendering.HallSources.IsWindow(image.Name))
                    material.SetFloat("_HallWindow", 1);
                if (material.GetTag("HallSurface", false) == "Solid")
                {
                    string keyName = overridePath.ToLowerInvariant();
                    float gloss = keyName.Contains("metal") || keyName.Contains("gold") ||
                        keyName.Contains("brass") ? 1.4f :
                        keyName.Contains("carpet") || keyName.Contains("rug") ||
                        keyName.Contains("banner") || keyName.Contains("portrait") ? .08f :
                        keyName.Contains("floor") || keyName.Contains("marble") ? .54f :
                        keyName.Contains("wood") || keyName.Contains("door") ? .32f : .2f;
                    material.SetFloat("_HallGloss", gloss);
                }
                material.mainTexture = texture;
                if (material.HasProperty("_WaterKind"))
                {
                    string name = map.ObjectName(textureRef);
                    int kind = name switch
                    {
                        "FF_Waterfall" => 2,
                        "Fountain_SL" => 3,
                        "liquid4" => 4,
                        "Neutral1" or "Neutral2" or "liquid6" or "liquid10" => 5,
                        "liquid3" or "watercos1" when map.Path.EndsWith("Grandstaircase_hub.unr",StringComparison.OrdinalIgnoreCase) => 6,
                        "liquid7" or "liquid11" when map.Path.EndsWith("Adv1Willow.unr",StringComparison.OrdinalIgnoreCase) => 7,
                        "liquid3" or "liquid7" when map.Path.EndsWith("Adv6Goyle.unr",StringComparison.OrdinalIgnoreCase) => 8,
                        "liquid3" or "liquid7" or "liquid8" or "liquid11" or "watercos1" => 1,
                        _ => 0
                    };
                    if (kind != 0)
                    {
                        material.SetFloat("_WaterKind",kind);
                        material.EnableKeyword("HP2_WATER");
                    }
                    else if(selected==bakedShader && !masked && !allowOverride &&
                            map.Path.EndsWith("Adv1Willow.unr",StringComparison.OrdinalIgnoreCase))
                        material.EnableKeyword("HP2_WET_STONE");
                }
                if (masked)
                {
                    material.SetOverrideTag("RenderType", "TransparentCutout");
                    material.EnableKeyword("_ALPHATEST_ON");
                    if (material.HasProperty("_Mode")) material.SetFloat("_Mode", 1);
                    material.renderQueue = 2450;
                }
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is System.IO.InvalidDataException || ex is NotSupportedException)
            {
                Debug.LogWarning("BSP texture unavailable: " + ex.Message);
            }
            return slot;
        }

        internal Vector2 Size(int slot)
        {
            if (slot == skySlot) return Vector2.one;
            if (sourceSizes.TryGetValue(slot, out var originalSize)) return originalSize;
            var texture = materials[slot].mainTexture;
            return texture == null ? Vector2.one : new Vector2(texture.width, texture.height);
        }

        readonly List<(Material mat,float src,float dst,float depth,int queue)> puddles = new();
        internal void SetWaterBounds(MeshRenderer renderer,Bounds box)
        {
            foreach(var m in materials)
                if(m && m.IsKeywordEnabled("HP2_WATER") && m.HasProperty("_WaterRect"))
                {
                    m.SetVector("_WaterRect",new Vector4(box.center.x,box.center.z,
                        Mathf.Max(.01f,box.extents.x),Mathf.Max(.01f,box.extents.z)));
                    Hp2.Rendering.WaterView.RegisterMover(renderer);
                    if(m.GetFloat("_WaterKind")==3 && box.size.y>Mathf.Max(box.size.x,box.size.z))
                        Hp2.Rendering.WaterView.RegisterJet(renderer);
                }
        }
        void TrackPuddle(Material m)
        {
            if (!m.IsKeywordEnabled("HP2_WATER")) return;
            Debug.Log($"WATER {m.name} kind={m.GetFloat("_WaterKind")} queue={m.renderQueue} shader={m.shader.name}");
            if (m.GetFloat("_WaterKind")!=6) return;
            if (puddles.Count==0) Hp2.Player.PlayerSettings.WaterChanged+=UpdatePuddles;
            puddles.Add((m,m.GetFloat("_SrcBlend"),m.GetFloat("_DstBlend"),m.GetFloat("_ZWrite"),m.renderQueue));
            UpdatePuddles();
        }
        void UpdatePuddles()
        {
            bool on=Hp2.Player.PlayerSettings.WaterEnabled(Hp2.Player.PlayerSettings.Water.Puddles);
            foreach(var p in puddles)
            {
                if(!p.mat) continue;
                p.mat.SetFloat("_SrcBlend",on?(float)BlendMode.SrcAlpha:p.src);
                p.mat.SetFloat("_DstBlend",on?(float)BlendMode.OneMinusSrcAlpha:p.dst);
                p.mat.SetFloat("_ZWrite",on?0:p.depth);
                p.mat.renderQueue=on?(int)RenderQueue.Transparent:p.queue;
            }
        }
        public void Dispose()
        {
            if(puddles.Count>0) Hp2.Player.PlayerSettings.WaterChanged-=UpdatePuddles;
            Camera.onPreCull-=Stream;
            foreach(var page in pages) if(page.hd) UnityEngine.Object.Destroy(page.hd);
            pages.Clear();
            if (skySlot < 0 && skyPortal) UnityEngine.Object.Destroy(skyPortal);
            foreach (var material in materials) UnityEngine.Object.Destroy(material);
            foreach (var texture in textures) UnityEngine.Object.Destroy(texture);
            textures.Clear();
            materials.Clear();
            slots.Clear();
        }
    }
}
