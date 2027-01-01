using System.Collections.Generic;
using Hp2.Spells;
using UnityEngine;

namespace Hp2.Rendering
{
    // Diffuse light travels between world-space probes connected through open space.
    // Red stores accumulated flame energy, green stores the nearest daylight path.
    internal sealed partial class HallField
    {
        private readonly Vector3Int dimensions;
        private readonly Vector3 origin;
        private readonly float step, skyDecay, skyReach;
        private readonly int width, plane, size;
        private readonly int[] offsets, queue, visited;
        private readonly byte[] blocked;
        private readonly Color32[] pixels;
        private readonly Texture3D texture, directions;
        private readonly Texture3D skyIndices, cuts;
        private Color32[] intersections;
        internal readonly Vector4[] SkySources;
        internal readonly Bounds[] SkyVolumes;
        private readonly Color32[] skyDirection, direction;
        private readonly MeshCollider walls;
        // B and A store visible window and flame intensity. Directions use
        // the strongest visible source; the diffuse channels still sum fires.
        private int[] pane;
        private List<Vector3> panes;
        private Vector3 flame;
        internal int VisibleProbes { get; private set; }
        private int stamp, tail, revision = -1;

        internal HallField(MeshCollider collider, List<Vector3> windows, LumosLightFixtures fixtures, bool tall, bool wholeMap)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            skyDecay=tall ? .038f : .079f;
            skyReach=tall ? 85 : 55;
            walls = collider;
            panes = windows;
            var bounds = wholeMap || windows.Count==0 ? collider.bounds : new Bounds(windows[0], Vector3.zero);
            foreach (var p in windows) bounds.Encapsulate(p);
            for (int i=0; i<fixtures.Count; i++)
                bounds.Encapsulate(fixtures.FixtureCenter(i));
            bounds.Expand(36);
            origin = bounds.min;
            step = 1.05f;
            Vector3Int dims;
            do
            {
                dims = Vector3Int.CeilToInt(bounds.size/step) + Vector3Int.one;
                if (dims.x*(long)dims.y*dims.z <= 3000000 && Mathf.Max(dims.x,dims.y,dims.z)<=512) break;
                step *= 1.15f;
            } while (true);
            width = dims.x;
            plane = width*dims.y;
            size = plane*dims.z;
            offsets = new[] {1,-1,width,-width,plane,-plane};
            queue = new int[size];
            visited = new int[size];
            dimensions = dims;
            blocked = new byte[size];
            intersections = new Color32[size];
            Rasterize(collider);
            cuts = new Texture3D(width,dims.y,dims.z,TextureFormat.RGBA32,false) {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            cuts.SetPixels32(intersections);
            cuts.Apply(false,true);
            intersections = null;
            pixels = new Color32[size];
            texture = new Texture3D(width,dims.y,dims.z,TextureFormat.RGBA32,false) {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            directions = new Texture3D(width,dims.y,dims.z,TextureFormat.RGBA32,false) {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            direction = new Color32[size];
            skyDirection = new Color32[size];
            pane = new int[size];
            SkySources = new Vector4[windows.Count];
            SkyVolumes=new Bounds[windows.Count];
            for (int w=0;w<windows.Count;w++)
            {
                SkySources[w]=windows[w];
                SkyVolumes[w]=new Bounds(windows[w],Vector3.zero);
            }
            // A pane sits on a wall. Seed the adjacent air on both sides.
            ++stamp;
            for (int w=0; w<windows.Count; w++)
            {
                var a = Vector3Int.FloorToInt((windows[w]-origin)/step);
                for (int k=0; k<8; k++)
                {
                    int cell = a.x+(k&1)+width*(a.y+((k>>1)&1))+plane*(a.z+(k>>2));
                    pane[cell] = w;
                    Add(cell);
                }
            }
            Spread(skyReach,true);
            // Enclose the entire segment from each pane to its receivers.
            // Pad for trilinear interpolation, surface offset and filter taps.
            for (int i=0;i<SkyVolumes.Length;i++) SkyVolumes[i].Expand(6*step);
            var indices = new byte[size];
            for (int i=0;i<size;i++) indices[i]=(byte)pane[i];
            skyIndices = new Texture3D(width,dims.y,dims.z,TextureFormat.R8,false) {
                wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Point };
            skyIndices.SetPixelData(indices,0);
            skyIndices.Apply(false,true);
            pane = null;
            panes = null;
            Debug.Log($"HALL field {dims} spacing={step} daylight probes={tail} bakeMs={timer.ElapsedMilliseconds}");
        }

        // Project triangles on each grid plane. A covered grid line intersects
        // the triangle once and cuts the link between two neighbouring probes.
        private void Rasterize(MeshCollider collider)
        {
            var mesh = collider.sharedMesh;
            var vertices = mesh.vertices;
            var indices = mesh.triangles;
            var matrix = collider.transform.localToWorldMatrix;
            for (int i=0; i<vertices.Length; i++)
                vertices[i] = (matrix.MultiplyPoint3x4(vertices[i])-origin)/step;
            for (int i=0; i<indices.Length; i+=3)
            {
                var a = vertices[indices[i]];
                var b = vertices[indices[i+1]];
                var c = vertices[indices[i+2]];
                for (int axis=0; axis<3; axis++)
                    CutLinks(a,b,c,axis,(axis+1)%3,(axis+2)%3);
            }
        }

        private void CutLinks(Vector3 a, Vector3 b, Vector3 c, int z, int x, int y,
            int tile=-1, Vector2 uv=default, Vector2 du=default, Vector2 dv=default)
        {
            Vector3 u = b-a, v = c-a;
            float det = u[x]*v[y]-u[y]*v[x];
            if (Mathf.Abs(det)<1e-6f) return;
            // Only planar axis-aligned dividers have the same crossing
            // across a whole cell. A sloped vault still blocks propagation,
            // but snapping its neighbours to one side draws a staircase.
            bool snap = det*det >= .999f * Vector3.Cross(u,v).sqrMagnitude;
            Vector3 lo = Vector3.Max(Vector3.zero,Vector3.Min(a,Vector3.Min(b,c)));
            Vector3 hi = Vector3.Min((Vector3)dimensions-Vector3.one,Vector3.Max(a,Vector3.Max(b,c)));
            int stride = offsets[2*z];
            for (int j=Mathf.CeilToInt(lo[y]); j<=hi[y]; j++)
            for (int i=Mathf.CeilToInt(lo[x]); i<=hi[x]; i++)
            {
                float s = ((i-a[x])*v[y]-(j-a[y])*v[x])/det;
                float t = ((j-a[y])*u[x]-(i-a[x])*u[y])/det;
                if (s<-.00001f || t<-.00001f || s+t>1.00001f) continue;
                int k = Mathf.FloorToInt(a[z]+s*u[z]+t*v[z]);
                if (k<0 || k>=dimensions[z]-1) continue;
                int p = i*offsets[2*x]+j*offsets[2*y]+k*stride;
                if (tile>=0)
                {
                    if ((blocked[p] & (1<<(2*z)))!=0)
                        AddSurface(p,z,a+u*s+v*t,Vector3.Cross(u,v).normalized,tile,uv+du*s+dv*t);
                    continue;
                }
                // First intersection on each positive link. Zero denotes open space.
                byte cut = (byte)(1+Mathf.RoundToInt(254*Mathf.Clamp01(a[z]+s*u[z]+t*v[z]-k)));
                if (snap && (intersections[p][z]==0 || cut<intersections[p][z])) intersections[p][z]=cut;
                blocked[p] |= (byte)(1<<(2*z));
                blocked[p+stride] |= (byte)(2<<(2*z));
            }
        }

        private void Add(int i)
        {
            if (visited[i] == stamp) return;
            visited[i] = stamp;
            queue[tail++] = i;
        }

        private void Illuminate(int i, Vector3 point, bool sky, float range)
        {
            Vector3 delta = (sky ? panes[pane[i]] : flame)-point;
            float d2 = delta.sqrMagnitude;
            float intensity = Mathf.Clamp01(1-d2/(range*range))/(1+(sky ? .00065f : .085f)*d2);
            int level = Mathf.RoundToInt(255*intensity);
            if (level==0 || (!sky && level<=pixels[i].a)) return;
            float distance = Mathf.Sqrt(d2);
            Vector3 dir = delta/Mathf.Max(.001f,distance);
            if (distance>.18f && walls.Raycast(new Ray(point,dir),out _,distance-.18f)) return;
            Color32 encoded = new Color(.5f+.5f*dir.x,.5f+.5f*dir.y,.5f+.5f*dir.z,1);
            if (sky)
            {
                VisibleProbes++;
                SkyVolumes[pane[i]].Encapsulate(point);
                SkySources[pane[i]].w = Mathf.Max(SkySources[pane[i]].w,distance+step);
                pixels[i].b = (byte)level;
                skyDirection[i] = encoded;
            }
            else
            {
                pixels[i].a = (byte)level;
                if (level*2>=pixels[i].b) direction[i] = encoded;
            }
        }

        private void Spread(float reach, bool sky)
        {
            int head = 0;
            for (int level=0; head<tail && level*step<reach; level++)
            {
                float d = level*step;
                float falloff = 1-d*d/(reach*reach);
                int power = Mathf.RoundToInt(255*(sky ? .91f*Mathf.Exp(-skyDecay*d)*falloff :
                    .34f*falloff*falloff/(1+.047f*d*d)));
                if (power == 0) break;
                int end = tail;
                while (head<end)
                {
                    int i = queue[head++];
                    if (sky) pixels[i].g = (byte)power;
                    else pixels[i].r = (byte)Mathf.Min(255,pixels[i].r+power);
                    int x = i%width, y = i%plane/width, z = i/plane;
                    Illuminate(i,origin+step*new Vector3(x,y,z),sky,reach);
                    if (x==0 || x==width-1 || y==0 || y==plane/width-1 || z==0 || z==size/plane-1) continue;
                    for (int k=0; k<6; k++)
                    {
                        int j = i+offsets[k];
                        if (visited[j]==stamp) continue;
                        byte bit = (byte)(1<<k);
                        if ((blocked[i]&bit)!=0) continue;
                        if (sky) pane[j] = pane[i];
                        Add(j);
                    }
                }
            }
        }

        internal void Bind(LumosLightFixtures fixtures)
        {
            if (revision != fixtures.LightingRevision)
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                System.Array.Copy(skyDirection,direction,size);
                for (int i=0; i<size; i++) pixels[i].r = pixels[i].a = 0;
                for (int i=0; i<fixtures.Count; i++)
                {
                    if (!fixtures.TryFlame(i,out var p,out var reach)) continue;
                    var a = Vector3Int.RoundToInt((p-origin)/step);
                    if (a.x<0 || a.y<0 || a.z<0 || a.x>=width || a.y>=plane/width || a.z>=size/plane) continue;
                    ++stamp;
                    tail = 0;
                    Add(a.x+width*a.y+plane*a.z);
                    flame = p;
                    Spread(reach,false);
                }
                directions.SetPixels32(direction);
                directions.Apply(false);
                texture.SetPixels32(pixels);
                texture.Apply(false);
                revision = fixtures.LightingRevision;
                Debug.Log($"HALL flames revision={revision} updateMs={timer.ElapsedMilliseconds}");
            }
            Shader.SetGlobalTexture("_HallDirections",directions);
            Shader.SetGlobalTexture("_SkyIndices",skyIndices);
            Shader.SetGlobalTexture("_HallCuts",cuts);
            Shader.SetGlobalTexture("_HallField",texture);
            Shader.SetGlobalVector("_HallOrigin",new Vector4(origin.x,origin.y,origin.z,step));
            Shader.SetGlobalVector("_HallInvSize",new Vector4(1f/width,(float)width/plane,(float)plane/size,0));
        }

        internal void Dispose()
        {
            ReleaseTransport();
            Object.Destroy(cuts);
            Object.Destroy(texture);
            Object.Destroy(directions);
            Object.Destroy(skyIndices);
        }
    }
}
