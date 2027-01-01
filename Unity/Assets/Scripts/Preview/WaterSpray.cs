using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Settings=Hp2.Player.PlayerSettings;

namespace Hp2.Preview
{
    // Pair the original mouth and impact emitters. One static mesh per basin,
    // with splash trajectories evaluated on the GPU.
    internal sealed class WaterSpray : MonoBehaviour
    {
        readonly List<Renderer> originals=new();
        readonly List<MeshRenderer> jets=new();
        readonly List<Mesh> meshes=new();
        Material material;
        bool waterfall;
        internal static void InstallMist(Transform parent)
        {
            var shader=Resources.Load<Shader>("FountainJet");
            if(!shader || !shader.isSupported) return;
            var system=parent.gameObject.AddComponent<WaterSpray>();
            system.material=new Material(shader);
            system.waterfall=true;
            var points=new List<Vector3>();
            var data=new List<Vector4>();
            var indices=new List<int>();
            // The two separate openings in FF_Waterfall. Offset towards the air.
            for(int i=0;i<96;i++)
            {
                float u=Mathf.Repeat(i*.618034f,1);
                float x=i<48 ? Mathf.Lerp(-5275,-5173,u) : Mathf.Lerp(-5011,-4869,u);
                float z=-1680-260*Mathf.Repeat(i*.437f,1);
                var pos=new Vector3(x,z,-1429-14*Mathf.Repeat(i*.235f,1))*.0254f;
                int first=points.Count;
                for(int j=0;j<4;j++)
                {
                    points.Add(pos);
                    data.Add(new Vector4((j&1)*2-1,(j&2)-1,3,i+1));
                }
                indices.AddRange(new[]{first,first+1,first+2,first+2,first+1,first+3});
            }
            system.CreateMesh("Waterfall mist",points,data,indices);
            Settings.WaterChanged+=system.Refresh;
            system.Refresh();
        }
        internal static void Install(Transform parent,Dictionary<string,OriginalParticleEmitter> actors)
        {
            var shader=Resources.Load<Shader>("FountainJet");
            if(!shader || !shader.isSupported) return;
            var system=parent.gameObject.AddComponent<WaterSpray>();
            system.material=new Material(shader);
            system.Basin(actors,-236,8,9);
            system.Basin(actors,-236,10,11);
            system.Basin(actors,-492,12,18,13,19,14,17,15,16);
            Settings.WaterChanged+=system.Refresh;
            system.Refresh();
            Debug.Log($"WATER fountains={system.jets.Count} emitters={system.originals.Count}");
        }
        void Basin(Dictionary<string,OriginalParticleEmitter> actors,float level,params int[] pairs)
        {
            var points=new List<Vector3>();
            var data=new List<Vector4>();
            var indices=new List<int>();
            const int sides=10,steps=22;
            void Quad(int a,int b,int c,int d)
            {
                indices.Add(a);indices.Add(b);indices.Add(c);
                indices.Add(c);indices.Add(b);indices.Add(d);
            }
            for(int k=0;k<pairs.Length;k+=2)
            {
                if(!actors.TryGetValue("ParticleFX"+pairs[k],out var source) ||
                   !actors.TryGetValue("ParticleFX"+pairs[k+1],out var impact)) continue;
                var a=source.transform.localPosition;
                var b=impact.transform.localPosition;
                b.y=level*.0254f+.018f;
                if(a.y<=b.y) continue;
                originals.Add(source.GetComponent<ParticleSystemRenderer>());
                originals.Add(impact.GetComponent<ParticleSystemRenderer>());
                // Initial downward speed and gravitational acceleration determine flight time.
                const float speed=1.4f;
                float duration=(Mathf.Sqrt(speed*speed+19.62f*(a.y-b.y))-speed)/9.81f;
                Vector3 horizontal=Vector3.ProjectOnPlane(b-a,Vector3.up)/duration;
                Vector3 side=Vector3.Cross(horizontal.normalized,Vector3.up);
                for(int i=0;i<=steps;i++)
                {
                    float t=duration*i/steps;
                    var center=a+horizontal*t-Vector3.up*(speed*t+4.905f*t*t);
                    var velocity=horizontal-Vector3.up*(speed+9.81f*t);
                    var axis=Vector3.Cross(side,velocity.normalized);
                    float radius=.092f*Mathf.Sqrt(speed/velocity.magnitude);
                    for(int j=0;j<=sides;j++)
                    {
                        float angle=2*Mathf.PI*j/sides;
                        int v=points.Count;
                        points.Add(center+radius*(side*Mathf.Cos(angle)+axis*Mathf.Sin(angle)));
                        data.Add(new Vector4(angle,t,0,k));
                        if(i>0 && j>0) Quad(v-sides-2,v-sides-1,v-1,v);
                    }
                }
                for(int i=0;i<42;i++)
                {
                    int v=points.Count;
                    for(int j=0;j<4;j++)
                    {
                        points.Add(b);
                        data.Add(new Vector4((j&1)*2-1,(j&2)-1,1,i+1));
                    }
                    Quad(v,v+1,v+2,v+3);
                }
                int ring=points.Count;
                for(int j=0;j<4;j++)
                {
                    var offset=new Vector3((j&1)*2-1,0,(j&2)-1);
                    points.Add(b+offset*.68f);
                    data.Add(new Vector4(offset.x,offset.z,2,k));
                }
                Quad(ring,ring+1,ring+2,ring+3);
            }
            if(points.Count==0) return;
            CreateMesh("Fountain flow",points,data,indices);
        }
        void CreateMesh(string label,List<Vector3> points,List<Vector4> data,List<int> indices)
        {
            var mesh=new Mesh {name=label};
            meshes.Add(mesh);
            mesh.SetVertices(points);
            mesh.SetUVs(0,data);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            var bounds=mesh.bounds;
            bounds.Expand(waterfall?4f:1f);
            mesh.bounds=bounds;
            mesh.UploadMeshData(true);
            var host=new GameObject(label);
            host.transform.SetParent(transform,false);
            host.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=host.AddComponent<MeshRenderer>();
            r.sharedMaterial=material;
            r.shadowCastingMode=ShadowCastingMode.Off;
            r.receiveShadows=false;
            jets.Add(r);
        }
        void Refresh()
        {
            bool on=Settings.WaterEnabled(waterfall ? Settings.Water.Mist : Settings.Water.Jets);
            foreach(var r in originals) if(r) r.forceRenderingOff=on;
            foreach(var r in jets) if(r) r.enabled=on;
        }
        void OnDestroy()
        {
            Settings.WaterChanged-=Refresh;
            foreach(var r in originals) if(r) r.forceRenderingOff=false;
            foreach(var mesh in meshes) Destroy(mesh);
            Destroy(material);
        }
    }
}
