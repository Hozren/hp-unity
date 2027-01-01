using UnityEngine;
using UnityEngine.Rendering;

namespace Hp2.Rendering
{
    // One light-space slice for each sunlit opening in supported interiors.
    internal sealed class HallSun
    {
        private const int Count=64, Size=256;
        private const float HalfWidth=5, Reach=28;
        private readonly Vector4[] centers=new Vector4[Count];
        private readonly Vector4[] horizontal = new Vector4[Count], vertical = new Vector4[Count];
        private readonly Vector4[] planes = new Vector4[Count], directions = new Vector4[Count];
        private readonly Shader shader = Resources.Load<Shader>("HallSun");
        private RenderTexture slice, atlas, outdoor;
        private int visible, captured=-1;
        private readonly Plane[][] frusta=new Plane[Count][];
        private SceneLamps previousScene;
        private Matrix4x4 skyMatrix;
        private Vector4 skyColor;
        private static readonly Vector3 ToSky=new Vector3(.51f,.79f,-.34f).normalized;
        private void PrepareSky(Camera camera,HallSources sources,Material pass)
        {
            Vector3 power=sources.OutdoorLight;
            skyColor=power;
            if (power!=Vector3.zero)
            {
                var bounds=sources.WorldBounds;
                float half=bounds.extents.magnitude+2;
                int quality=Hp2.Player.PlayerSettings.Quality(Hp2.Player.PlayerSettings.Effect.Shadow);
                int size=quality>=3 ? 2048 : quality==2 ? 1536 : 1024;
                if (!outdoor || outdoor.width!=size)
                {
                    if (outdoor) Object.Destroy(outdoor);
                    outdoor=new RenderTexture(size,size,24,RenderTextureFormat.ARGBHalf) {
                        filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp };
                    Debug.Log($"HALL directional resolution={size} extent={half} power={power}");
                }
                camera.transform.SetPositionAndRotation(bounds.center+ToSky*half,Quaternion.LookRotation(-ToSky));
                camera.orthographic=true;
                camera.orthographicSize=half;
                camera.nearClipPlane=.05f;
                camera.farClipPlane=2*half;
                camera.aspect=1;
                camera.targetTexture=outdoor;
                camera.ResetProjectionMatrix();
                camera.ResetCullingMatrix();
                camera.RenderWithShader(geometry,"HallSurface");
                camera.targetTexture=null;
                skyMatrix=camera.projectionMatrix*camera.worldToCameraMatrix;
                skyMatrix.SetRow(2,-camera.worldToCameraMatrix.GetRow(2));
                skyColor.w=half*1.5f/size;
                pass.SetTexture("_Outdoor",outdoor);
                pass.SetVector("_ToSky",ToSky);
                pass.SetMatrix("_SkyMatrix",skyMatrix);
            }
            pass.SetVector("_SkyColor",skyColor);
        }
        private readonly Shader geometry=Resources.Load<Shader>("HallGeometry");
        internal bool BindTransport(ComputeShader shader,int kernel)
        {
            // The compute kernel needs an array even in windowless rooms.
            if (!atlas)
            {
                if (!SystemInfo.supports2DArrayTextures) return false;
                atlas=new RenderTexture(1,1,0,RenderTextureFormat.ARGB32) {
                    dimension=TextureDimension.Tex2DArray, volumeDepth=1 };
                atlas.Create();
            }
            shader.SetVector("_ToSky",ToSky);
            shader.SetVector("_SkyColor",skyColor);
            shader.SetMatrix("_SkyMatrix",skyMatrix);
            shader.SetTexture(kernel,"_Outdoor",outdoor ? (Texture)outdoor : Texture2D.blackTexture);
            shader.SetTexture(kernel,"_SunAtlas",atlas);
            shader.SetVectorArray("_Centers",centers);
            shader.SetVectorArray("_SunX",horizontal);
            shader.SetVectorArray("_SunY",vertical);
            shader.SetVectorArray("_SunPlanes",planes);
            shader.SetVectorArray("_SunDir",directions);
            shader.SetInt("_SunCount",visible);
            return true;
        }

        internal void Prepare(Camera camera, HallSources sources, Material pass)
        {
            if(captured==Time.frameCount && visible>0)
            {
                Bind(pass);
                return;
            }
            pass.SetInt("_SunCount",0);
            visible=0;
            if (!sources || !shader || !shader.isSupported || !SystemInfo.supports2DArrayTextures ||
                !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGHalf) ||
                (SystemInfo.copyTextureSupport & CopyTextureSupport.DifferentTypes)==0) return;
            PrepareSky(camera,sources,pass);
            sources.SetShafts(true);
            var scene=sources.GetComponent<SceneLamps>();
            bool retained=atlas && atlas.IsCreated() && previousScene==scene &&
                          scene && captured==Time.frameCount-1;
            previousScene=scene;
            bool updated=false;
            int count=0;
            for(int i=0; i<sources.SunCenters.Count && count<Count; i++)
            {
                Plane plane = sources.SunWindows[i];
                Vector3 center = sources.SunCenters[i];
                Vector3 normal = plane.normal;
                if (normal.sqrMagnitude<.9f) continue;
                // A cached opening is valid only across consecutive frames.
                // Both old and new caster bounds invalidate its projection.
                if (retained && frusta[count]!=null && !scene.SunDirty(frusta[count]))
                {
                    count++;
                    continue;
                }
                updated=true;
                bool overhead=normal.y<-.99f;
                Vector3 sun = overhead ? new Vector3(.11f,-1,.09f).normalized : (normal+Vector3.down*.93f+Vector3.Cross(Vector3.up,normal)*.14f).normalized;
                // Off-screen windows can illuminate surfaces visible in this view.
                if (!atlas)
                {
                    slice = new RenderTexture(Size,Size,0,RenderTextureFormat.RGHalf);
                    atlas = new RenderTexture(Size,Size,0,RenderTextureFormat.RGHalf) {
                        dimension=TextureDimension.Tex2DArray, volumeDepth=Count,
                        useMipMap=true,autoGenerateMips=false,filterMode=FilterMode.Trilinear,
                        wrapMode=TextureWrapMode.Clamp };
                    slice.Create();
                    atlas.Create();
                }
                camera.transform.SetPositionAndRotation(center-sun*9,Quaternion.LookRotation(sun));
                camera.targetTexture=slice;
                camera.orthographic=true;
                camera.orthographicSize=HalfWidth;
                camera.aspect=1;
                camera.nearClipPlane=.05f;
                camera.farClipPlane=52;
                camera.useOcclusionCulling=false;
                camera.ResetProjectionMatrix();
                camera.ResetCullingMatrix();
                planes[count]=new Vector4(normal.x,normal.y,normal.z,plane.distance)/Reach;
                directions[count]=new Vector4(sun.x,sun.y,sun.z,overhead?1:0);
                centers[count]=center+normal*.68f;
                Shader.SetGlobalVector("_SunPlane",planes[count]);
                GeometryUtility.CalculateFrustumPlanes(camera,frusta[count] ??= new Plane[6]);
                camera.RenderWithShader(shader,"HallSurface");
                camera.targetTexture=null;
                Graphics.CopyTexture(slice,0,0,atlas,count,0);
                var map=camera.projectionMatrix*camera.worldToCameraMatrix;
                horizontal[count]=map.GetRow(0);
                vertical[count]=map.GetRow(1);
                count++;
            }
            camera.targetTexture=null;
            if (count==0) return;
            if (updated) atlas.GenerateMips();
            if (captured<0) Debug.Log($"HALL solar slices={count} openings={sources.SunCenters.Count}");
            visible=count;
            captured=Time.frameCount;
            Bind(pass);
        }

        private void Bind(Material pass)
        {
            pass.SetTexture("_SunAtlas",atlas);
            pass.SetVectorArray("_SunX",horizontal);
            pass.SetVectorArray("_SunY",vertical);
            pass.SetVectorArray("_SunPlanes",planes);
            pass.SetVectorArray("_SunDir",directions);
            pass.SetInt("_SunCount",visible);
        }

        internal void Release()
        {
            if (outdoor) Object.Destroy(outdoor);
            if (slice) Object.Destroy(slice);
            if (atlas) Object.Destroy(atlas);
        }
    }
}
