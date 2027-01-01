using System.Collections.Generic;
using Hp2.Player;
using UnityEngine;

namespace Hp2.Models
{
    // One reduced index buffer per source. Preserve materials, UV seams, rig and
    // weights. The full mesh stays available for close views and cutscenes.
    internal sealed class ScreenDetail : MonoBehaviour
    {
        sealed class Level
        {
            internal Mesh full,small;
            internal float error;
            internal Level(Mesh mesh)
            {
                full=mesh;
                if(!mesh.isReadable || mesh.vertexCount<30 || mesh.blendShapeCount>0) return;
                var vertices=mesh.vertices;
                var uv=mesh.uv;
                var weights=mesh.boneWeights;
                if(weights.Length!=vertices.Length || uv.Length!=vertices.Length) return;
                float step=mesh.bounds.size.magnitude*.004f;
                if(step<=0) return;
                var reduced=new int[mesh.subMeshCount][];
                int saved=0;
                for(int m=0;m<mesh.subMeshCount;m++)
                {
                    if(mesh.GetTopology(m)!=MeshTopology.Triangles) return;
                    var triangles=mesh.GetTriangles(m);
                    var result=new List<int>();
                    var cells=new Dictionary<(Vector3Int,int),int>();
                    int Remap(int i)
                    {
                        var key=(Vector3Int.RoundToInt(vertices[i]/step),weights[i].boneIndex0);
                        if(!cells.TryGetValue(key,out int j)) {cells.Add(key,i);return i;}
                        if(!weights[i].Equals(weights[j]) || (uv[i]-uv[j]).sqrMagnitude>.0004f) return i;
                        error=Mathf.Max(error,(vertices[i]-vertices[j]).magnitude);
                        return j;
                    }
                    for(int i=0;i<triangles.Length;i+=3)
                    {
                        int a=Remap(triangles[i]),b=Remap(triangles[i+1]),c=Remap(triangles[i+2]);
                        if(a==b || b==c || a==c){ saved++;continue; }
                        result.Add(a); result.Add(b); result.Add(c);
                    }
                    reduced[m]=result.ToArray();
                }
                if(saved==0) return;
                small=Instantiate(mesh);
                small.name=mesh.name+" distant";
                for(int i=0;i<reduced.Length;i++) small.SetTriangles(reduced[i],i,false);
            }
        }
        readonly Dictionary<Mesh,Level> levels=new();
        readonly List<(SkinnedMeshRenderer skin,Level level)> items=new();
        void Start()
        {
            foreach(var skin in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh=skin.sharedMesh;
                if(!mesh || !skin.GetComponent<CharacterModel>()) continue;
                if(!levels.TryGetValue(mesh,out var level)) levels.Add(mesh,level=new Level(mesh));
                if(level.small) items.Add((skin,level));
            }
        }
        void OnEnable()=>Camera.onPreCull+=Select;
        void OnDisable()
        {
            Camera.onPreCull-=Select;
            foreach(var (skin,l) in items) if(skin && skin.sharedMesh==l.small) skin.sharedMesh=l.full;
        }
        void OnDestroy(){foreach(var l in levels.Values) if(l.small) Destroy(l.small);}
        void Select(Camera camera)
        {
            float projection=Mathf.Abs(camera.projectionMatrix.m11)*camera.pixelHeight*.5f;
            var view=camera.worldToCameraMatrix;
            var nearClip=camera.nearClipPlane;
            bool ortho=camera.orthographic;
            foreach(var (skin,l) in items)
            {
                if(!skin || !skin.enabled || !skin.gameObject.activeInHierarchy) continue;
                var active=skin.sharedMesh;
                if(active!=l.full && active!=l.small) continue;
                var b=skin.bounds;
                float near=-view.MultiplyPoint(b.center).z-b.extents.magnitude;
                float pixels=projection/(ortho?1:Mathf.Max(.001f,near));
                var scale=skin.transform.lossyScale;
                float stretch=Mathf.Max(Mathf.Abs(scale.x),Mathf.Max(Mathf.Abs(scale.y),Mathf.Abs(scale.z)));
                bool distant=near>nearClip && b.size.magnitude*pixels<180 && pixels*l.error*stretch<.25f;
                var target=distant?l.small:l.full;
                if(active!=target)
                {
                    var local=skin.localBounds;
                    skin.sharedMesh=target;
                    skin.localBounds=local;
                    if(distant) PerfStats.Hit(PlayerSettings.Feature.MeshLod);
                }
            }
        }
    }
}
