using System.Collections.Generic;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Rendering
{
    // Shared by the BSP and model shaders. The map owns the source transforms.
    internal sealed class SceneLamps : MonoBehaviour
    {
        private readonly List<(Transform node,string name)> lamps = new List<(Transform,string)>();
        private readonly List<(OriginalParticleEmitter fire,bool hearth)> fires = new List<(OriginalParticleEmitter,bool)>();
        private Hp2.Spells.LumosLightFixtures fixtures;
        private readonly Vector4[] sources = new Vector4[16];
        private HallShadows shadows;
        internal bool SunDirty(Plane[] planes) => shadows==null || shadows.SunDirty(planes);

        internal static SceneLamps For(Transform root)
        {
            var scene = root.GetComponent<SceneLamps>();
            return scene ? scene : root.gameObject.AddComponent<SceneLamps>();
        }

        internal void AddLamp(Transform lamp)
        {
            lamps.Add((lamp,lamp.name));
            Debug.Log($"SCENE LAMP {lamp.name} position={lamp.position} scale={lamp.lossyScale.x}");
        }

        internal void AddFire(OriginalParticleEmitter fire, bool hearth)
        {
            if (fires.Exists(item=>item.fire==fire)) return;
            fires.Add((fire,hearth));
            WarmFlame(fire);
            Debug.Log($"SCENE {(hearth ? "HEARTH" : "FIRE")} {fire.name} position={fire.transform.position}");
        }

        // Particle colour only. Torches already light the probe grid.
        internal static void WarmFlame(OriginalParticleEmitter fire)
        {
            var particles = fire.GetComponent<ParticleSystemRenderer>();
            if (particles)
            {
                var block = new MaterialPropertyBlock();
                particles.GetPropertyBlock(block);
                block.SetFloat("_PedestalFlame",1);
                particles.SetPropertyBlock(block);
            }
        }

        readonly Plane[] planes=new Plane[6];
        readonly Stack<int> masks=new();
        void Mask(Camera view)
        {
            masks.Push(Shader.GetGlobalInt("_CulledLamps"));
            int excluded=0;
            if(Hp2.Player.PlayerSettings.Enabled(Hp2.Player.PlayerSettings.Feature.LightCull) &&
                Shader.GetGlobalFloat("_Hp2TrialProfile")==1)
            {
                GeometryUtility.CalculateFrustumPlanes(view,planes);
                int n=Mathf.Min(sources.Length,Shader.GetGlobalInt("_MapLampCount"));
                for(int i=0;i<n;i++)
                {
                    Vector4 source=sources[i];
                    float radius=source.w< -1.5f?8:source.w<0?12.75f:15.75f*Mathf.Max(1,source.w);
                    foreach(var plane in planes)
                        if(plane.GetDistanceToPoint(source)<-radius-.1f)
                        {
                            excluded|=1<<i;
                            break;
                        }
                }
                if(excluded!=0) Hp2.Player.PerfStats.Hit(Hp2.Player.PlayerSettings.Feature.LightCull);
            }
            Shader.SetGlobalInt("_CulledLamps",excluded);
        }
        void Restore(Camera view)=>Shader.SetGlobalInt("_CulledLamps",masks.Count==0 ? 0 : masks.Pop());

        private void OnEnable()
        {
            fixtures = GetComponent<Hp2.Spells.LumosLightFixtures>();
            Camera.onPreCull += Bind;
            Camera.onPreRender += Mask;
            Camera.onPostRender += Restore;
        }
        private void OnDisable()
        {
            Camera.onPreCull -= Bind;
            Camera.onPreRender -= Mask;
            Camera.onPostRender -= Restore;
            masks.Clear();
            Shader.SetGlobalInt("_CulledLamps",0);
            shadows?.Release();
            shadows = null;
            Shader.SetGlobalInt("_MapLampCount",0);
        }

        internal int Collect(Vector4[] sources)
        {
            int count = 0;
            foreach (var (lamp,actor) in lamps)
            {
                if (!lamp || !lamp.gameObject.activeInHierarchy || count>=sources.Length) continue;
                if (fixtures && !fixtures.IsLit(actor)) continue;
                // The entrance hall uses DrawScale 2. At that size the glass
                // centre is 94 cm above the actor pivot.
                float scale = lamp.lossyScale.x*.5f;
                var p = lamp.position + Vector3.up*(.94f*scale);
                sources[count++] = new Vector4(p.x,p.y,p.z,scale);
            }
            if (Shader.GetGlobalFloat("_Hp2TrialProfile")==1)
            {
                foreach (var (fire,hearth) in fires)
                {
                    if (!fire || !fire.Emitting || !fire.gameObject.activeInHierarchy || count>=sources.Length) continue;
                    var p = fire.transform.position + Vector3.up*(hearth ? .55f : .32f);
                    sources[count++] = new Vector4(p.x,p.y,p.z,hearth ? -2 : -1);
                }
            }
            return count;
        }

        private void Bind(Camera camera)
        {
            if (!fixtures) fixtures = GetComponent<Hp2.Spells.LumosLightFixtures>();
            int count = Collect(sources);
            if (Shader.GetGlobalFloat("_Hp2TrialProfile")==1 && Hp2.Player.PlayerSettings.LocalShadows &&
                SystemInfo.supports2DArrayTextures && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RHalf))
            {
                if (shadows!=null && shadows.Quality!=Hp2.Player.PlayerSettings.Quality(Hp2.Player.PlayerSettings.Effect.Shadow))
                {
                    shadows.Release();
                    shadows=null;
                }
                shadows ??= new HallShadows();
                var mode=ShadowBenchmark.Mode;
                if (mode!="frozen" || Shader.GetGlobalInt("_FieldShadows")==0)
                {
                    double start=mode==null ? 0 : Time.realtimeSinceStartupAsDouble;
                    shadows.Prepare(camera,transform,sources,count,fixtures,GetComponent<HallSources>()?.Field);
                    if (mode!=null) ShadowBenchmark.PrepareMs+=(Time.realtimeSinceStartupAsDouble-start)*1000;
                }
                if (mode=="maps" || mode=="noField") Shader.SetGlobalInt("_FieldShadows",0);
                if (mode=="maps") Shader.SetGlobalInt("_LampShadows",0);
            }
            else if (shadows != null)
            {
                shadows.Release();
                shadows = null;
            }
            Shader.SetGlobalVectorArray("_MapLamps",sources);
            Shader.SetGlobalInt("_MapLampCount",count);
        }
    }
}
