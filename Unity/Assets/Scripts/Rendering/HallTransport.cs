using System.Collections.Generic;
using Hp2.Spells;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hp2.Rendering
{
    internal sealed partial class HallField
    {
        // A link ends at the first visible BSP surface along a grid axis.
        // Store distance in the high byte, and zero for an empty ray.
        private struct Probe
        {
            public int cell;
            public uint px,nx,py,ny,pz,nz;
            public void Set(int d,uint link)
            {
                switch(d)
                {
                    case 0: px=link; break;
                    case 1: nx=link; break;
                    case 2: py=link; break;
                    case 3: ny=link; break;
                    case 4: pz=link; break;
                    case 5: nz=link; break;
                }
            }
        }
        private struct Patch
        {
            public Vector3 point, normal, reflectance;
            public int probe;
        }
        private const int Tile=32, Columns=32;
        private List<Patch> patches;
        private List<Probe> nodes;
        private Color32[] palette;
        private int[] indices;
        private ComputeShader solver;
        private ComputeBuffer faces, links, flux, secondary, lamps, diagonals;
        private RenderTexture bounce;
        private Texture3D barriers, daylight;
        private readonly Vector4[] local = new Vector4[16];
        private Vector4[] sources, previous;
        private int previousCount=-1, previousBoost;
        private ComputeBuffer fixedLight;
        private int bake, inject, reflect, gather, lastFrame=-1, lastMode;
        private bool initialized;

        private void AddSurface(int cell,int axis,Vector3 p,Vector3 normal,int tile,Vector2 uv)
        {
            int x=(tile%Columns)*Tile+(Mathf.FloorToInt(uv.x*Tile)&(Tile-1));
            int y=(tile/Columns)*Tile+(Mathf.FloorToInt(uv.y*Tile)&(Tile-1));
            Color c=palette[x+y*Tile*Columns];
            if (c.a<.5f) return;
            var albedo=new Vector3(c.r,c.g,c.b)*.83f;
            if (normal[axis]>0) normal=-normal;
            for(int side=0;side<2;side++)
            {
                int dir=axis*2+side;
                int start=side==0 ? cell : cell+offsets[axis*2];
                int index=patches.Count;
                for(int k=0,i=start;k<24;k++,i-=offsets[dir])
                {
                    if (i<0 || i>=size || (axis==0 && i/width!=start/width) ||
                        (axis==1 && i/plane!=start/plane)) break;
                    if (indices[i]==0)
                    {
                        indices[i]=nodes.Count;
                        nodes.Add(new Probe{cell=i});
                    }
                    if(k==0) patches.Add(new Patch{point=origin+step*p,normal=side==0?normal:-normal,
                        reflectance=albedo,probe=indices[i]});
                    var probe=nodes[indices[i]];
                    probe.Set(dir,(uint)(index | k<<24));
                    nodes[indices[i]]=probe;
                    if ((blocked[i] & (1<<(dir^1)))!=0) break;
                }
            }
        }

        // Read a small, filtered copy of the visible materials once, including
        // texture overrides. Full-size source textures remain GPU-only.
        private void BuildGraph()
        {
            var timer=System.Diagnostics.Stopwatch.StartNew();
            var mesh=walls.GetComponent<MeshFilter>().sharedMesh;
            var materials=walls.GetComponent<MeshRenderer>().sharedMaterials;
            int rows=(mesh.subMeshCount+Columns-1)/Columns;
            var atlas=RenderTexture.GetTemporary(Tile*Columns,Tile*rows,0,RenderTextureFormat.ARGB32);
            var tile=RenderTexture.GetTemporary(Tile,Tile,0,RenderTextureFormat.ARGB32);
            var read=new Texture2D(atlas.width,atlas.height,TextureFormat.RGBA32,false);
            var saved=RenderTexture.active;
            try
            {
                for(int i=0;i<mesh.subMeshCount;i++)
                {
                    var m=materials[i];
                    if (!m || !m.mainTexture) continue;
                    Graphics.Blit(m.mainTexture,tile);
                    Graphics.CopyTexture(tile,0,0,0,0,Tile,Tile,atlas,0,0,(i%Columns)*Tile,(i/Columns)*Tile);
                }
                RenderTexture.active=atlas;
                read.ReadPixels(new Rect(0,0,atlas.width,atlas.height),0,0,false);
                palette=read.GetPixels32();
            }
            finally
            {
                RenderTexture.active=saved;
                RenderTexture.ReleaseTemporary(tile);
                RenderTexture.ReleaseTemporary(atlas);
                Object.Destroy(read);
            }
            nodes=new List<Probe>{default};
            patches=new List<Patch>{default};
            indices=new int[size];
            var v=mesh.vertices;
            var uv=mesh.uv;
            var matrix=walls.transform.localToWorldMatrix;
            for(int i=0;i<v.Length;i++) v[i]=(matrix.MultiplyPoint3x4(v[i])-origin)/step;
            for(int i=0;i<mesh.subMeshCount;i++)
            {
                var m=materials[i];
                if(!m || !m.mainTexture || m.GetTag("HallSurface",false)!="Solid" ||
                   m.GetFloat("_ZWrite")<.5f || m.GetFloat("_HallWindow")>.5f) continue;
                var tris=mesh.GetTriangles(i);
                for(int j=0;j<tris.Length;j+=3)
                {
                    int a=tris[j], b=tris[j+1], c=tris[j+2];
                    for(int d=0;d<3;d++)
                        CutLinks(v[a],v[b],v[c],d,(d+1)%3,(d+2)%3,i,uv[a],uv[b]-uv[a],uv[c]-uv[a]);
                }
            }
            faces=new ComputeBuffer(patches.Count,40);
            faces.SetData(patches);
            links=new ComputeBuffer(nodes.Count,28);
            links.SetData(nodes);
            flux=new ComputeBuffer(faces.count,16);
            secondary=new ComputeBuffer(faces.count,16);
            patches=null; nodes=null; palette=null;
            barriers=new Texture3D(width,dimensions.y,dimensions.z,TextureFormat.R8,false);
            barriers.SetPixelData(blocked,0);
            barriers.Apply(false,true);
            daylight=new Texture3D(width,dimensions.y,dimensions.z,TextureFormat.RGBA32,false);
            daylight.SetPixels32(skyDirection);
            daylight.Apply(false,true);
            bounce=new RenderTexture(width,dimensions.y,0,RenderTextureFormat.ARGBHalf){
                dimension=TextureDimension.Tex3D,volumeDepth=dimensions.z,enableRandomWrite=true,
                wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            bounce.Create();
            inject=solver.FindKernel("Inject");
            reflect=solver.FindKernel("Reflect");
            gather=solver.FindKernel("Gather");
            int clear=solver.FindKernel("Clear");
            solver.SetInts("_Dims",width,dimensions.y,dimensions.z);
            solver.SetTexture(clear,"_Output",bounce);
            solver.Dispatch(clear,(width+7)/8,(dimensions.y+7)/8,(dimensions.z+7)/8);
            int trace=solver.FindKernel("Trace");
            diagonals=new ComputeBuffer(links.count*8,4);
            using(var lookup=new ComputeBuffer(size,4))
            {
                lookup.SetData(indices);
                indices=null;
                solver.SetInt("_Probes",links.count);
                solver.SetBuffer(trace,"_Lookup",lookup);
                solver.SetBuffer(trace,"_Links",links);
                solver.SetBuffer(trace,"_Rays",diagonals);
                solver.SetTexture(trace,"_Walls",barriers);
                solver.Dispatch(trace,(links.count+63)/64,1,1);
            }
            Debug.Log($"HALL transport surfaces={faces.count-1} probes={links.count-1} graphMs={timer.ElapsedMilliseconds}");
        }

        internal void Transport(Material pass,HallSun sun,LumosLightFixtures fixtures,SceneLamps scene,Vector4 spell,Color power)
        {
            pass.SetFloat("_Transport",0);
            int quality=Hp2.Player.PlayerSettings.Quality(Hp2.Player.PlayerSettings.Effect.Bounce);
            if (quality==0)
            {
                pass.SetFloat("_Transport",-1);
                return;
            }
            if(!initialized)
            {
                initialized=true;
                if(!SystemInfo.supportsComputeShaders || !SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.ARGBHalf)) return;
                solver=Resources.Load<ComputeShader>("HallBounce");
                if(!solver) return;
                BuildGraph();
                sources=new Vector4[fixtures.Count+local.Length];
                lamps=new ComputeBuffer(sources.Length,16);
                previous=new Vector4[sources.Length];
                fixedLight=new ComputeBuffer(faces.count,16);
                bake=solver.FindKernel("Bake");
            }
            if(!solver || !sun.BindTransport(solver,inject)) return;
            pass.SetTexture("_Bounce",bounce);
            pass.SetFloat("_Transport",1);
            int mode=(int)Shader.GetGlobalFloat("_HallDiagnostic");
            if(mode!=10 && mode!=11) mode=0;
            if(lastFrame==Time.frameCount && lastMode==mode) return;
            lastFrame=Time.frameCount;
            lastMode=mode;
            int count=0, boost=0;
            int n=scene ? scene.Collect(local) : 0;
            for(int i=0;i<n;i++)
            {
                var p=local[i];
                // Preserve the existing hearth reach. Scale the diffuse spill
                // of the entrance lamps and pedestal fires with their direct light.
                if(p.w>=-1.5f) boost |= 1<<count;
                sources[count++]=new Vector4(p.x,p.y,p.z,p.w>0?23.625f*Mathf.Max(1,p.w):p.w==-2?16:25.5f);
            }
            for(int i=0;i<fixtures.Count;i++)
            {
                if(!fixtures.TryFlame(i,out var p,out float reach)) continue;
                bool duplicate=false;
                for(int j=0;j<n;j++) if(((Vector3)local[j]-p).sqrMagnitude<1) duplicate=true;
                if(!duplicate) sources[count++]=new Vector4(p.x,p.y,p.z,reach);
            }
            solver.SetInt("_LampCount",count);
            solver.SetInt("_SkipSun",mode==10?1:0);
            solver.SetInt("_Neutral",mode==11?1:0);
            solver.SetInts("_Dims",width,dimensions.y,dimensions.z);
            solver.SetVector("_Grid",new Vector4(origin.x,origin.y,origin.z,step));
            solver.SetVector("_Wand",Shader.GetGlobalVector("_Hp2WandLight"));
            solver.SetVector("_WandColor",Shader.GetGlobalVector("_Hp2WandColor"));
            solver.SetVector("_Spell",spell);
            solver.SetVector("_Power",power);
            solver.SetInt("_Faces",faces.count);
            solver.SetInt("_Probes",links.count);
            bool changed=count!=previousCount || boost!=previousBoost;
            for(int i=0;!changed && i<count;i++) changed=previous[i]!=sources[i];
            if(changed)
            {
                lamps.SetData(sources);
                solver.SetInt("_BoostMask",boost);
                solver.SetBuffer(bake,"_Lamps",lamps);
                solver.SetTexture(bake,"_Field",texture);
                solver.SetTexture(bake,"_Sky",daylight);
                solver.SetTexture(bake,"_Walls",barriers);
                solver.SetBuffer(bake,"_Patches",faces);
                solver.SetBuffer(bake,"_Links",links);
                solver.SetBuffer(bake,"_Cached",fixedLight);
                solver.Dispatch(bake,(faces.count+63)/64,1,1);
                System.Array.Copy(sources,previous,count);
                previousCount=count;
                previousBoost=boost;
            }
            solver.SetBuffer(inject,"_Base",fixedLight);
            solver.SetTexture(inject,"_Walls",barriers);
            solver.SetBuffer(inject,"_Patches",faces);
            solver.SetBuffer(inject,"_Links",links);
            solver.SetBuffer(inject,"_Flux",flux);
            solver.Dispatch(inject,(faces.count+63)/64,1,1);
            solver.SetBuffer(reflect,"_Diagonals",diagonals);
            solver.SetBuffer(gather,"_Diagonals",diagonals);
            solver.SetBuffer(reflect,"_Links",links);
            solver.SetBuffer(reflect,"_Patches",faces);
            solver.SetBuffer(reflect,"_First",flux);
            solver.SetBuffer(reflect,"_Second",secondary);
            solver.SetInt("_BounceQuality",quality);
            if (quality==3) solver.Dispatch(reflect,(faces.count+63)/64,1,1);
            solver.SetBuffer(gather,"_Links",links);
            solver.SetBuffer(gather,"_First",flux);
            solver.SetBuffer(gather,"_Next",secondary);
            solver.SetTexture(gather,"_Output",bounce);
            solver.Dispatch(gather,(links.count+63)/64,1,1);
        }

        private void ReleaseTransport()
        {
            fixedLight?.Release();
            diagonals?.Release(); faces?.Release(); links?.Release(); flux?.Release(); secondary?.Release(); lamps?.Release();
            if(bounce) Object.Destroy(bounce);
            if(barriers) Object.Destroy(barriers);
            if(daylight) Object.Destroy(daylight);
        }
    }
}
