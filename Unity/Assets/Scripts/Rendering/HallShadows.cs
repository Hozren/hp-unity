using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Feature = Hp2.Player.PlayerSettings.Feature;
using static Hp2.Player.PlayerSettings;
using static Hp2.Player.PerfStats;

namespace Hp2.Rendering
{
    // HallCaster blends maximum inverse depth. A copy of the stationary
    // layer is therefore an exact starting point for the moving casters.
    internal sealed class HallShadows
    {
        sealed class Actor
        {
            internal readonly Renderer renderer;
            Transform[] bones;
            internal readonly Hp2.Models.CharacterModel model;
            internal int revision, slotVersion=-1;
            internal bool Unchanged() => model && !model.ExternalPose && revision==model.ShadowRevision && model.Opacity>=1 && initialized &&
                parts.Count>0 && ((SkinnedMeshRenderer)renderer).sharedMesh==mesh &&
                matrix.Equals(renderer.localToWorldMatrix);
            Matrix4x4[] pose;
            Matrix4x4 matrix;
            int validBones;
            Mesh mesh;
            readonly MeshFilter filter;
            internal bool moving, initialized, dirty;
            internal Bounds bounds;
            internal readonly List<(int index,float cutoff,Texture mask)> parts = new();

            internal Actor(Renderer r)
            {
                renderer=r;
                if (r is SkinnedMeshRenderer skin)
                {
                    model=skin.GetComponent<Hp2.Models.CharacterModel>();
                    bones=skin.bones;
                    pose=new Matrix4x4[bones.Length];
                }
                else filter=r.GetComponent<MeshFilter>();
            }

            internal Mesh source => mesh;
            Matrix4x4 bind;
            internal bool Rigid(out Matrix4x4 poseMatrix)
            {
                poseMatrix=matrix;
                if(!mesh || !mesh.isReadable) return false;
                if(bones==null) return !renderer.isPartOfStaticBatch;
                if(bones.Length!=1 || !bones[0] || mesh.bindposeCount!=1) return false;
                poseMatrix=bones[0].localToWorldMatrix*bind;
                return true;
            }
            internal Mesh joined;
            internal int[] indices;
            internal int baked=-1;
            internal void DisposeBatch()
            {
                if(gpu) Object.Destroy(gpu);
                if(stream) Object.Destroy(stream);
                stream=null;
                uploaded=-1;
                if(joined) Object.Destroy(joined);
                joined=null;
                indices=null;
                baked=-1;
            }
            Mesh stream;
            Matrix4x4[] bindposes,palette;
            Material gpu;
            int uploaded=-1;
            internal bool Skin(Material caster)
            {
                if(bones==null || bones.Length<2 || bones.Length>256 || !mesh || !mesh.isReadable ||
                    mesh.blendShapeCount!=0 || mesh.bindposeCount!=bones.Length) return false;
                if(uploaded>=0) return true;
                if(!stream)
                {
                    var sourceWeights=mesh.boneWeights;
                    if(sourceWeights.Length!=mesh.vertexCount) return false;
                    foreach(var part in parts) if(part.index>=mesh.subMeshCount) return false;
                    var ids=new List<Vector4>(mesh.vertexCount);
                    var weights=new List<Vector4>(mesh.vertexCount);
                    foreach(var w in sourceWeights)
                    {
                        ids.Add(new Vector4(w.boneIndex0,w.boneIndex1,w.boneIndex2,w.boneIndex3));
                        weights.Add(new Vector4(w.weight0,w.weight1,w.weight2,w.weight3));
                    }
                    stream=new Mesh{name="GPU shadow stream",indexFormat=mesh.indexFormat};
                    stream.vertices=mesh.vertices;
                    stream.uv=mesh.uv;
                    stream.SetUVs(1,ids);
                    stream.SetUVs(2,weights);
                    stream.subMeshCount=mesh.subMeshCount;
                    for(int i=0;i<mesh.subMeshCount;i++) stream.SetTriangles(mesh.GetTriangles(i),i,false);
                    if(Enabled(Feature.ShadowMerge))
                    {
                        var opaque=new List<int>();
                        int n=0;
                        foreach(var p in parts) if(p.cutoff<=0) {n++;opaque.AddRange(mesh.GetTriangles(p.index));}
                        if(n>1)
                        {
                            stream.subMeshCount++;
                            stream.SetTriangles(opaque,mesh.subMeshCount,false);
                        }
                    }
                    bindposes=mesh.bindposes;
                    palette=new Matrix4x4[bones.Length];
                    gpu=new Material(caster){enableInstancing=false};
                    gpu.EnableKeyword("HP2_SKIN");
                }
                for(int i=0;i<bones.Length;i++)
                {
                    if(!bones[i]) return false;
                    palette[i]=bones[i].localToWorldMatrix*bindposes[i];
                }
                gpu.SetMatrixArray("_Bones",palette);
                uploaded=Time.frameCount;
                return true;
            }
            internal void DrawSkin(HallShadows owner)
            {
                Hit(Feature.GpuSkin);
                bool grouped=stream.subMeshCount>mesh.subMeshCount;
                if(grouped)
                {
                    Hit(Feature.ShadowMerge);
                    owner.cmd.SetGlobalFloat("_CasterCutoff",owner.currentCutoff=0);
                    owner.cmd.DrawMesh(stream,Matrix4x4.identity,gpu,mesh.subMeshCount,0);
                    if(ShadowBenchmark.Mode!=null) ShadowBenchmark.Draws++;
                }
                foreach(var part in parts)
                {
                    if(grouped && part.cutoff<=0) continue;
                    if(owner.currentCutoff!=part.cutoff) owner.cmd.SetGlobalFloat("_CasterCutoff",owner.currentCutoff=part.cutoff);
                    if(part.cutoff>0) owner.cmd.SetGlobalTexture("_CasterTex",part.mask?part.mask:Texture2D.whiteTexture);
                    owner.cmd.DrawMesh(stream,Matrix4x4.identity,gpu,part.index,0);
                    if(ShadowBenchmark.Mode!=null) ShadowBenchmark.Draws++;
                }
            }
            internal bool Merge()
            {
                if(!(renderer is SkinnedMeshRenderer skin) || !mesh || !mesh.isReadable) return false;
                if(indices==null)
                {
                    var combined=new List<int>();
                    int count=0;
                    foreach(var part in parts)
                    {
                        if(part.cutoff>0 || part.index>=mesh.subMeshCount) continue;
                        combined.AddRange(mesh.GetTriangles(part.index));
                        count++;
                    }
                    indices=count>1 ? combined.ToArray() : System.Array.Empty<int>();
                }
                if(indices.Length==0) return false;
                if(baked<0)
                {
                    if(!joined) { joined=new Mesh {name="Opaque shadow",indexFormat=mesh.indexFormat}; joined.MarkDynamic(); }
                    skin.BakeMesh(joined,false);
                    joined.subMeshCount=1;
                    joined.SetTriangles(indices,0,false);
                    baked=Time.frameCount;
                }
                return true;
            }

            internal bool PoseChanged()
            {
                var current=renderer.localToWorldMatrix;
                var geometry=renderer is SkinnedMeshRenderer skin ? skin.sharedMesh : filter ? filter.sharedMesh : null;
                bool dirty=current!=matrix || geometry!=mesh;
                matrix=current;
                if(mesh!=geometry)
                {
                    DisposeBatch();
                    if(bones!=null && mesh)
                    {
                        bones=((SkinnedMeshRenderer)renderer).bones;
                        pose=new Matrix4x4[bones.Length];
                        validBones=0;
                    }
                    if(bones?.Length==1 && geometry && geometry.isReadable && geometry.bindposeCount==1)
                        bind=geometry.bindposes[0];
                }
                mesh=geometry;
                if (bones==null) return dirty;
                if(dirty) uploaded=baked=-1;
                // A single changed joint already forces a full redraw. The suffix
                // must be resampled before a later frame can reuse the atlas.
                if (dirty && moving) { validBones=0; return true; }
                for (int i=0;i<bones.Length;i++)
                {
                    var m=bones[i] ? bones[i].localToWorldMatrix : default;
                    if (i<validBones && pose[i]!=m)
                    {
                        pose[i]=m;
                        uploaded=baked=-1;
                        validBones=i+1;
                        return true;
                    }
                    if (i>=validBones) pose[i]=m;
                }
                dirty|=initialized && validBones<bones.Length;
                if(dirty) uploaded=baked=-1;
                validBones=bones.Length;
                return dirty;
            }
        }

        sealed class Slice
        {
            internal List<Actor> fixedActors=new(), next=new();
            internal List<Actor> moving=new(), lastMoving=new();

            internal bool dormant;
            internal bool UpdateMoving()
            {
                bool dirty=moving.Count!=lastMoving.Count;
                for (int i=0; !dirty && i<moving.Count; i++)
                    dirty=moving[i].dirty || moving[i]!=lastMoving[i];
                (lastMoving,moving)=(moving,lastMoving);
                moving.Clear();
                return dirty;
            }

            internal bool Replace()
            {
                bool dirty=fixedActors.Count!=next.Count;
                for (int i=0;!dirty && i<next.Count;i++) dirty=fixedActors[i]!=next[i];
                (fixedActors,next)=(next,fixedActors);
                next.Clear();
                return dirty;
            }
        }

        sealed class Atlas
        {
            internal readonly HashSet<int> sleeping=new();
            internal int used;
            internal readonly Slice[] faces;
            internal readonly Vector4[] origins;
            internal RenderTexture background, live;
            internal Atlas(int capacity)
            {
                faces=new Slice[6*capacity];
                origins=new Vector4[capacity];
            }

            internal bool Ensure(int size)
            {
                if (background && background.IsCreated() && live.IsCreated()) return false;
                Release();
                background=Allocate(origins.Length,size);
                live=Allocate(origins.Length,size);
                return true;
            }

            internal void Release()
            {
                Object.Destroy(background);
                Object.Destroy(live);
                background=live=null;
            }
        }

        internal readonly int Quality = Hp2.Player.PlayerSettings.Quality(Hp2.Player.PlayerSettings.Effect.Shadow);
        const int Capacity=256;
        readonly Atlas lamps=new(16), probes=new(Capacity);
        readonly List<Material> slots=new();
        readonly List<Actor> actors=new(), dynamicActors=new();
        float currentCutoff;
        readonly List<Bounds> changes=new();
        internal bool SunDirty(Plane[] frustum)
        {
            if (frame!=Time.frameCount) return true;
            foreach (var bounds in changes)
                if (GeometryUtility.TestPlanesAABB(frustum,bounds)) return true;
            return false;
        }

        static readonly int Depth=Shader.PropertyToID("_ZWrite"), Opacity=Shader.PropertyToID("_ActorOpacity"),
            Alpha=Shader.PropertyToID("_LumosAlpha"), Masked=Shader.PropertyToID("_Masked"),
            Cutoff=Shader.PropertyToID("_Cutoff");
        readonly Dictionary<Material,(float cutoff, Texture mask)> materials=new();
        readonly HashSet<Renderer> known=new();
        readonly Vector4[] field=new Vector4[Capacity];
        Actor world;
        readonly List<SkinnedMeshRenderer> changed = new List<SkinnedMeshRenderer>();
        readonly CommandBuffer cmd = new CommandBuffer { name = "Hall point shadows" };
        readonly Material caster = new Material(Resources.Load<Shader>("HallCaster"));
        int frame = -1;
        float refresh;

        static RenderTexture Allocate(int lights, int size)
        {
            var rt = new RenderTexture(size, size, 0, RenderTextureFormat.RHalf, RenderTextureReadWrite.Linear)
            {
                dimension = TextureDimension.Tex2DArray, volumeDepth = 6 * lights,
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            rt.Create();
            return rt;
        }

        public void Release()
        {
            Shader.SetGlobalInt("_LampShadows", 0);
            Shader.SetGlobalInt("_FieldShadows", 0);
            probes.Release();
            lamps.Release();
            foreach(var a in actors) a.DisposeBatch();
            foreach (var r in changed) if (r) r.updateWhenOffscreen = false;
            Object.Destroy(caster);
            cmd.Release();
        }

        readonly Plane[] planes=new Plane[6];
        bool singleView, mirror;
        readonly Camera[] cameras=new Camera[12];

        // Ignore utility cameras that cannot see scene geometry. A second
        // world view, a manually rendered game view or a mirror keeps all faces.
        Camera MainView(Camera current)
        {
            if(mirror || !Enabled(Feature.LightCull) || Camera.allCamerasCount>cameras.Length) return null;
            int layer=1<<world.renderer.gameObject.layer;
            Camera selected=null;
            int count=Camera.GetAllCameras(cameras);
            for(int i=0;i<count;i++)
            {
                Camera camera=cameras[i];
                if((camera.cullingMask&layer)==0 || camera.cameraType==CameraType.Reflection) continue;
                if(selected) return null;
                selected=camera;
            }
            if(current!=selected && current.cameraType!=CameraType.Reflection && (current.cullingMask&layer)!=0)
                return null;
            return selected;
        }

        // Test the complete receiver pyramid, including its apex. Allow for
        // normal bias and filtering at face boundaries. Keep offscreen casters.
        bool Hidden(Vector3 p,float reach,int face)
        {
            int a=face/2,u=(a+1)%3,v=(a+2)%3;
            foreach(var plane in planes)
            {
                var d=plane.GetDistanceToPoint(p);
                float margin=.16f*reach+.65f;
                if(d>=-margin) continue;
                var n=plane.normal;
                float support=((face&1)==0?n[a]:-n[a])+Mathf.Abs(n[u])+Mathf.Abs(n[v]);
                if(d+reach*Mathf.Min(1,Mathf.Max(0,support)) < -margin) return true;
            }
            return false;
        }

        public void Prepare(Camera view,Transform root, Vector4[] lights, int length, Hp2.Spells.LumosLightFixtures fixtures, HallField lighting)
        {
            if (!fixtures || lighting == null) return;
            var sky=lighting.SkySources;
            if (frame==Time.frameCount) return;
            frame=Time.frameCount;
            bool refreshLists=false;
            if (world==null)
            {
                mirror=Object.FindFirstObjectByType<Hp2.Geometry.BspMirror>()!=null;
                world=new Actor(root.Find("Map geometry").GetComponent<Renderer>());
                ReadMaterials(world);
            }
            var primary=MainView(view);
            singleView=primary!=null;
            if(singleView) GeometryUtility.CalculateFrustumPlanes(primary,planes);
            if (Time.unscaledTime >= refresh)
            {
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    if (r==world.renderer || !(r is MeshRenderer || r is SkinnedMeshRenderer) || known.Contains(r)) continue;
                    var m=r.sharedMaterial;
                    if (!m || m.GetTag("HallSurface",false)!="Solid") continue;
                    known.Add(r);
                    actors.Add(new Actor(r));
                    if (r is SkinnedMeshRenderer skin && !skin.updateWhenOffscreen)
                    {
                        changed.Add(skin);
                        skin.updateWhenOffscreen=true;
                    }
                }
                refresh=Time.unscaledTime+.5f;
            }
            bool profile=ShadowBenchmark.Mode!=null && frame%120==0;
            double start=profile ? Time.realtimeSinceStartupAsDouble : 0;
            cmd.Clear();
            currentCutoff=-1;
            dynamicActors.Clear();
            changes.Clear();
            materials.Clear();
            for (int i=actors.Count-1;i>=0;i--)
            {
                var a=actors[i];
                var r=a.renderer;
                if (!r)
                {
                    if (a.parts.Count>0) changes.Add(a.bounds);
                    a.DisposeBatch();
                    known.Remove(r);
                    actors.RemoveAt(i);
                    refreshLists |= !a.moving;
                    continue;
                }
                bool wasVisible=a.parts.Count>0;
                var oldBounds=a.bounds;
                bool visible=r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy;
                if(visible && Enabled(Feature.MaterialCache) && a.Unchanged())
                {
                    a.dirty=false;
                    if(a.moving) dynamicActors.Add(a);
                    continue;
                }
                if(a.model) a.revision=a.model.ShadowRevision;
                bool reuse=visible && wasVisible && Enabled(Feature.MaterialCache) && a.model &&
                    a.slotVersion==a.model.MaterialRevision && a.model.Opacity>=1;
                bool dirty=visible ? !reuse && ReadMaterials(a) : wasVisible;
                if(a.model) a.slotVersion=a.model.MaterialRevision;
                if(dirty) a.DisposeBatch();
                if (!visible) a.parts.Clear();
                if (a.parts.Count>0)
                {
                    a.bounds=r.bounds;
                    dirty |= a.PoseChanged();
                    if(a.moving && Enabled(Feature.ShadowEvents)) dirty |= !oldBounds.Equals(a.bounds);
                }
                if (!a.moving && (!a.initialized || dirty))
                {
                    refreshLists=true;
                    // Once animated, never rebake this actor into the background.
                    a.moving=a.initialized;
                }
                if (dirty || !a.initialized)
                {
                    if (wasVisible) changes.Add(oldBounds);
                    if (a.parts.Count>0) changes.Add(a.bounds);
                }
                a.initialized=true;
                a.dirty=dirty;
                if (a.moving && a.parts.Count>0) dynamicActors.Add(a);
            }
            if(Enabled(Feature.SpatialIndex))
            {
                if(refreshLists) allGrid.Index(actors);
                movingGrid.Index(dynamicActors);
            }
            double scan=profile ? Time.realtimeSinceStartupAsDouble : 0;
            Shader.SetGlobalInt("_LampShadows",length);
            if (length==0 && lamps.live) lamps.Release();
            if (length>0)
            {
                int size=Quality==3 ? 256 : Quality==2 ? 192 : 128;
                Shader.SetGlobalFloat("_LampTexel",1f/size);
                Models(lamps,lights,length,size,refreshLists);
                Shader.SetGlobalTexture("_LampDepth",lamps.live);
            }
            // The probe grid already tests walls. Add models to those visibility
            // tests without drawing the entire BSP again for every candle.
            int n=0;
            for (int i=0;i<fixtures.Count;i++)
                if (fixtures.TryFlame(i,out var p,out var reach)) field[n++]=new Vector4(p.x,p.y,p.z,reach);
            int firstPane=n;
            Shader.SetGlobalInt("_FlameCount",n);
            System.Array.Copy(sky,0,field,n,sky.Length);
            n+=sky.Length;
            var wand=Shader.GetGlobalVector("_Hp2WandLight");
            Shader.SetGlobalInt("_WandShadow",wand.w>0?n:-1);
            if (wand.w>0) field[n++]=wand;
            int fieldSize=Quality==3 ? 96 : Quality==2 ? 64 : 48;
            Shader.SetGlobalFloat("_FieldSize",fieldSize);
            Models(probes,field,n,fieldSize,refreshLists,firstPane,lighting.SkyVolumes);
            double submit=profile ? Time.realtimeSinceStartupAsDouble : 0;
            Graphics.ExecuteCommandBuffer(cmd);
            if (profile) Debug.Log($"BENCH casters={actors.Count} moving={dynamicActors.Count} materials={materials.Count} single={singleView} view={view.name} cameras={Camera.allCamerasCount} mirror={mirror} scan={(scan-start)*1000:F2} lists={(submit-scan)*1000:F2} submit={(Time.realtimeSinceStartupAsDouble-submit)*1000:F2}");
            Shader.SetGlobalVectorArray("_FieldLights",field);
            Shader.SetGlobalTexture("_FieldDepth",probes.live);
            Shader.SetGlobalInt("_FieldShadows",1);
        }

        // The scan publishes both old and new bounds, including despawned casters.
        bool Affected(Vector3 origin,float range)
        {
            foreach(var b in changes)
                if(NearSource(b,origin,range)) return true;
            return false;
        }

        // Most pairs are far apart. Avoid native distance calls inside the light loop.
        static bool NearSource(Bounds b,Vector3 p,float range)
        {
            Vector3 d=b.center-p,e=b.extents;
            float x=Mathf.Abs(d.x)-e.x;
            if(x>range) return false;
            float z=Mathf.Abs(d.z)-e.z;
            if(z>range) return false;
            float y=Mathf.Abs(d.y)-e.y;
            return (x>0?x*x:0)+(y>0?y*y:0)+(z>0?z*z:0)<=range*range;
        }

        // Uniform grid in world space. A caster belongs to every cell its AABB crosses.
        sealed class Grid
        {
            readonly Dictionary<Vector3Int,List<Actor>> cells=new();
            readonly HashSet<Actor> unique=new();
            readonly List<Actor> result=new();
            readonly List<Actor> large=new();
            static Vector3Int Cell(Vector3 p)=>Vector3Int.FloorToInt(p/16f);
            internal void Index(List<Actor> items)
            {
                foreach(var bucket in cells.Values) bucket.Clear();
                large.Clear();
                foreach(var item in items)
                {
                    if(item.parts.Count==0) continue;
                    var a=Cell(item.bounds.min);
                    var b=Cell(item.bounds.max);
                    if((b-a).sqrMagnitude>36) {large.Add(item); continue;}
                    for(int x=a.x;x<=b.x;x++) for(int y=a.y;y<=b.y;y++) for(int z=a.z;z<=b.z;z++)
                    {
                        var key=new Vector3Int(x,y,z);
                        if(!cells.TryGetValue(key,out var bucket)) cells.Add(key,bucket=new());
                        bucket.Add(item);
                    }
                }
            }
            internal List<Actor> Near(Vector3 p,float radius,List<Actor> fallback)
            {
                if(radius<=0 || radius>40) return fallback;
                Hit(Feature.SpatialIndex);
                var a=Cell(p-Vector3.one*radius);
                var b=Cell(p+Vector3.one*radius);
                result.Clear();
                unique.Clear();
                result.AddRange(large);
                for(int x=a.x;x<=b.x;x++) for(int y=a.y;y<=b.y;y++) for(int z=a.z;z<=b.z;z++)
                    if(cells.TryGetValue(new Vector3Int(x,y,z),out var bucket))
                        foreach(var item in bucket) if(unique.Add(item)) result.Add(item);
                return result;
            }
        }
        readonly Grid allGrid=new(),movingGrid=new();

        void Models(Atlas atlas,Vector4[] lights,int length,int size,bool refreshLists,int firstPane=0,Bounds[] volumes=null)
        {
            bool grid=atlas==probes;
            bool reset=atlas.Ensure(size);
            for (int k=0;k<length;k++)
            {
                int first=k*6;
                bool changed=reset || atlas.faces[first]==null || lights[k]!=atlas.origins[k];
                atlas.origins[k]=lights[k];
                bool rebuild=changed || refreshLists;
                Vector4 p=grid ? lights[k] : ShadowOrigin(lights[k]);
                float scale=lights[k].w;
                float range=grid ? scale : scale>0 ? 15.75f*Mathf.Max(1,scale) : scale < -1.5f ? 8 : 12.75f;
                if(!rebuild && !atlas.sleeping.Contains(k) && Enabled(Feature.ShadowEvents) && !Affected(p,range))
                {
                    Hit(Feature.ShadowEvents);
                    continue;
                }
                atlas.sleeping.Remove(k);
                if (grid) p.w=.15f;
                for (int i=first;i<first+6;i++) atlas.faces[i] ??= new Slice();
                int pane=k-firstPane;
                bool window=volumes!=null && pane>=0 && pane<volumes.Length;
                var candidates=rebuild ? actors : dynamicActors;
                if(Enabled(Feature.SpatialIndex) && (!rebuild || refreshLists))
                    candidates=(rebuild?allGrid:movingGrid).Near(p,range,candidates);
                foreach (var actor in candidates)
                {
                    if (actor.parts.Count==0 || range<=0) continue;
                    var b=actor.bounds;
                    if (window && !volumes[pane].Intersects(b)) continue;
                    Vector3 origin=p;
                    if (!NearSource(b,origin,range)) continue;
                    Vector3 d = b.center-origin, e = b.extents;
                    for (int face=0; face<6; face++)
                    {
                        int a = face/2, u = (a+1)%3, v = (a+2)%3;
                        float far = ((face&1)==0 ? d[a] : -d[a])+e[a];
                        if (far <= 0 || Mathf.Abs(d[u])-e[u]>far || Mathf.Abs(d[v])-e[v]>far) continue;
                        var slice=atlas.faces[first+face];
                        (actor.moving ? slice.moving : slice.next).Add(actor);
                    }
                }
                for (int i=first;i<first+6;i++)
                {
                    var slice=atlas.faces[i];
                    bool dirty=(rebuild && slice.Replace()) || changed;
                    if (dirty)
                    {
                        Face(atlas.background,i,p,grid);
                        cmd.ClearRenderTarget(false,true,Color.clear);
                        if (!grid) Draw(world);
                        DrawStatic(slice.fixedActors);
                    }
                    if (!slice.UpdateMoving() && !dirty && !slice.dormant) continue;
                    if(singleView && !window && Hidden(p,range,i-first))
                    {
                        slice.dormant=true;
                        atlas.sleeping.Add(k);
                        Hit(Feature.LightCull);
                        continue;
                    }
                    slice.dormant=false;
                    // Restore the old footprint even when the last caster left this face.
                    cmd.CopyTexture(atlas.background,i,0,atlas.live,i,0);
                    if (slice.lastMoving.Count==0) continue;
                    Face(atlas.live,i,p,grid);
                    foreach (var actor in slice.lastMoving) Draw(actor);
                }
            }
            // A compacted list can reuse the same index after a light was off.
            for (int i=length;i<atlas.used;i++)
                for (int face=0;face<6;face++) atlas.faces[i*6+face]=null;
            atlas.used=length;
        }

        static Vector4 ShadowOrigin(Vector4 p)
        {
            // Sample the upper flame so the lip of the bowl doesn't hide the entire floor.
            if (p.w < 0) p.y += .48f;
            p.w = p.w > 0 ? .46f*p.w : .055f;
            return p;
        }

        void Face(RenderTexture target, int index, Vector4 p, bool grid)
        {
            if (ShadowBenchmark.Mode!=null) ShadowBenchmark.Faces++;
            int face=index%6;
            Vector4 dir=Vector4.zero;
            dir[face/2] = (face&1)==0 ? 1 : -1;
            dir.w = grid ? 1f/64 : 1f/32;
            cmd.SetRenderTarget(target,0,CubemapFace.Unknown,index);
            cmd.SetGlobalVector("_CasterOrigin",p);
            cmd.SetGlobalVector("_FaceDir",dir);
        }

        // Only cache shader invariants. Fades, masks and Lumos still change in play.
        readonly Dictionary<Shader,(bool solid,bool opacity,bool alpha)> layout=new();
        bool Solid(Material m)
        {
            if(!Enabled(Feature.MaterialCache))
                return m.GetTag("HallSurface",false)=="Solid" && m.GetFloat(Depth)>=.5f &&
                    (!m.HasProperty(Opacity) || m.GetFloat(Opacity)>=.45f) &&
                    (!m.HasProperty(Alpha) || m.GetFloat(Alpha)>=.45f);
            var shader=m.shader;
            if(!layout.TryGetValue(shader,out var flags))
                layout[shader]=flags=(m.GetTag("HallSurface",false)=="Solid",m.HasProperty(Opacity),m.HasProperty(Alpha));
            else Hit(Feature.MaterialCache);
            return flags.solid && m.GetFloat(Depth)>=.5f &&
                (!flags.opacity || m.GetFloat(Opacity)>=.45f) && (!flags.alpha || m.GetFloat(Alpha)>=.45f);
        }

        // Read each material once per frame, even if the model spans many lights.
        bool ReadMaterials(Actor actor)
        {
            var parts=actor.parts;
            int count=0;
            bool dirty=false;
            actor.renderer.GetSharedMaterials(slots);
            for (int i=0; i<slots.Count; i++)
            {
                var m = slots[i];
                if (!m) continue;
                if (!materials.TryGetValue(m,out var state))
                {
                    bool solid=Solid(m);
                    float cutoff=solid ? Mathf.Max(m.GetFloat(Masked)*.5f,m.GetFloat(Cutoff)) : -1;
                    materials.Add(m,state=(cutoff,cutoff>0 ? m.mainTexture : null));
                }
                if (state.cutoff<0) continue;
                var part=(i,state.cutoff,state.mask);
                if (count==parts.Count) { parts.Add(part); dirty=true; }
                else if (parts[count]!=part) { parts[count]=part; dirty=true; }
                count++;
            }
            if (parts.Count==count) return dirty;
            parts.RemoveRange(count,parts.Count-count);
            return true;
        }

        readonly Dictionary<(Mesh mesh,int part),List<Matrix4x4>> groups=new();
        readonly Matrix4x4[] batch=new Matrix4x4[511];
        void DrawStatic(List<Actor> items)
        {
            if(!Enabled(Feature.Instancing) || !SystemInfo.supportsInstancing || items.Count<2)
            {
                foreach(var a in items) Draw(a);
                return;
            }
            foreach(var a in items)
            {
                if(!a.Rigid(out var transform)) { Draw(a); continue; }
                bool solid=true;
                foreach(var part in a.parts)
                    if(part.cutoff>0 || part.index>=a.source.subMeshCount) solid=false;
                if(!solid) { Draw(a); continue; }
                foreach(var part in a.parts)
                {
                    var key=(a.source,part.index);
                    if(!groups.TryGetValue(key,out var list)) groups.Add(key,list=new());
                    list.Add(transform);
                }
            }
            foreach(var pair in groups)
            {
                var list=pair.Value;
                if(list.Count==0) continue;
                if(currentCutoff!=0) cmd.SetGlobalFloat("_CasterCutoff",currentCutoff=0);
                for(int i=0;i<list.Count;i+=batch.Length)
                {
                    int n=Mathf.Min(list.Count-i,batch.Length);
                    list.CopyTo(i,batch,0,n);
                    if(n==1) cmd.DrawMesh(pair.Key.mesh,batch[0],caster,pair.Key.part,0);
                    else
                    {
                        Hit(Feature.Instancing);
                        caster.enableInstancing=true;
                        cmd.DrawMeshInstanced(pair.Key.mesh,pair.Key.part,caster,0,batch,n);
                    }
                    if(ShadowBenchmark.Mode!=null) ShadowBenchmark.Draws++;
                }
                list.Clear();
            }
        }

        void Draw(Actor actor)
        {
            if(Enabled(Feature.GpuSkin) && actor.Skin(caster))
            {
                actor.DrawSkin(this);
                return;
            }
            bool merged=Enabled(Feature.ShadowMerge) && actor.Merge();
            if(merged)
            {
                Hit(Feature.ShadowMerge);
                if(currentCutoff!=0) cmd.SetGlobalFloat("_CasterCutoff",currentCutoff=0);
                cmd.DrawMesh(actor.joined,actor.renderer.localToWorldMatrix,caster,0,0);
                if(ShadowBenchmark.Mode!=null) ShadowBenchmark.Draws++;
            }
            foreach (var part in actor.parts)
            {
                if(merged && part.cutoff<=0 && part.index<actor.source.subMeshCount) continue;
                if (currentCutoff!=part.cutoff)
                {
                    currentCutoff=part.cutoff;
                    cmd.SetGlobalFloat("_CasterCutoff",currentCutoff);
                }
                if (part.cutoff>0) cmd.SetGlobalTexture("_CasterTex",part.mask ? part.mask : Texture2D.whiteTexture);
                cmd.DrawRenderer(actor.renderer,caster,part.index,0);
                if (ShadowBenchmark.Mode!=null) ShadowBenchmark.Draws++;
            }
        }
    }
}
