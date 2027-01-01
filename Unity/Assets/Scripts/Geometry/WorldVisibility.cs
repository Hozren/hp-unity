using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hp2.Geometry
{
    // Only the synchronous geometry capture uses the reduced index ranges.
    // The collider, mirror views, shadow cameras and regular mesh stay intact.
    internal sealed class WorldVisibility
    {
        readonly BspWorld world;
        readonly List<ulong> slots = new();
        readonly List<(int a,int b,Bounds box)> links = new();
        readonly ulong[] edges;
        readonly Plane[] planes = new Plane[6];
        MeshFilter filter;
        Mesh full, reduced;
        SubMeshDescriptor[] parts;
        bool[] hidden;
        bool logged;
        readonly bool portals=System.Environment.GetEnvironmentVariable("HP2_TEST_PORTALS")=="1";

        internal WorldVisibility(BspWorld bsp)
        {
            world=bsp;
            edges=new ulong[bsp.ZoneActors.Length];
            if(!portals) return;
            foreach(var n in bsp.Nodes)
            {
                int a=n.FrontZone,b=n.BackZone;
                if(a<=0 || b<=0 || a==b || a>=edges.Length || b>=edges.Length || n.VertexCount<3) continue;
                var box=new Bounds();
                for(int i=0;i<n.VertexCount;i++)
                {
                    var v=bsp.Points[bsp.VertexPool[n.FirstVertex+i]];
                    var p=new Vector3(v.Y,v.Z,v.X)*.0254f;
                    if(i==0) box.center=p;
                    else box.Encapsulate(p);
                }
                box.Expand(.25f);
                links.Add((a,b,box));
            }
        }

        internal void Include(int slot,BspNode n)
        {
            if(!portals) return;
            while(slots.Count<=slot) slots.Add(0);
            int a=n.FrontZone,b=n.BackZone;
            if(a<=0 && b<=0 || a>=edges.Length || b>=edges.Length) slots[slot]=ulong.MaxValue;
            else slots[slot]|=(1UL<<Mathf.Max(0,a))|(1UL<<Mathf.Max(0,b));
        }

        ulong Visible(Vector3 eye)
        {
            int z=world.FindZone(eye.z/.0254f,eye.x/.0254f,eye.y/.0254f);
            if(z<=0 || z>=edges.Length || links.Count==0) return ulong.MaxValue;
            // An adjacency with no known polygon must remain open.
            System.Array.Copy(world.Connectivity,edges,edges.Length);
            foreach(var l in links)
            {
                edges[l.a]|=1UL<<l.b;
                edges[l.b]|=1UL<<l.a;
            }
            ulong connected=Flood(z);
            foreach(var l in links)
            {
                edges[l.a]&=~(1UL<<l.b);
                edges[l.b]&=~(1UL<<l.a);
            }
            foreach(var l in links)
                if(l.box.SqrDistance(eye)<=1f || GeometryUtility.TestPlanesAABB(planes,l.box))
                {
                    edges[l.a]|=1UL<<l.b;
                    edges[l.b]|=1UL<<l.a;
                }
            // Do not infer occlusion across disconnected / missing zone data.
            return ~connected | (Flood(z) & (world.Visibility[z]|(1UL<<z)));
        }

        ulong Flood(int z)
        {
            ulong seen=1UL<<z,prev;
            do
            {
                prev=seen;
                for(int i=1;i<edges.Length;i++)
                    if((seen&(1UL<<i))!=0) seen|=edges[i];
            } while(seen!=prev);
            return seen;
        }

        internal void Bind(MeshFilter target)
        {
            filter=target;
            full=target.sharedMesh;
            reduced=Object.Instantiate(full);
            parts=new SubMeshDescriptor[full.subMeshCount];
            hidden=new bool[parts.Length];
            for(int i=0;i<parts.Length;i++) parts[i]=full.GetSubMesh(i);
        }

        internal void Begin(Camera camera)
        {
            if(!filter || filter.sharedMesh!=full || (portals && slots.Count!=parts.Length)) return;
            GeometryUtility.CalculateFrustumPlanes(camera,planes);
            var mask=portals ? Visible(camera.transform.position) : ulong.MaxValue;
            int count=0;
            for(int i=0;i<parts.Length;i++)
            {
                var d=parts[i];
                var bounds=d.bounds;
                bounds.Expand(.25f);
                bool skip=(portals && (slots[i]&mask)==0) || !GeometryUtility.TestPlanesAABB(planes,bounds);
                if(skip) count++;
                if(skip==hidden[i]) continue;
                hidden[i]=skip;
                if(skip) d.indexCount=0;
                reduced.SetSubMesh(i,d,MeshUpdateFlags.DontRecalculateBounds|MeshUpdateFlags.DontValidateIndices);
            }
            if(!logged)
            {
                Debug.Log($"BSP capture excluded {count}/{parts.Length} groups, {links.Count} zone boundaries");
                logged=true;
            }
            if(count>0) filter.sharedMesh=reduced;
        }
        internal void End() { if(filter && filter.sharedMesh==reduced) filter.sharedMesh=full; }
        internal void Release() { End(); if(reduced) Object.Destroy(reduced); }
    }
}
