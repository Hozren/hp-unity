using Hp2.Actors;
using UnityEngine;
using Settings = Hp2.Player.PlayerSettings;

namespace Hp2.Rendering
{
    // Owned by a single view so cuts and verification cameras cannot share depth.
    internal sealed class HallLighting
    {
        ComputeShader reduce;
        RenderTexture coarse;
        void BuildHiZ()
        {
            pass.SetInt("_UseHiZ",0);
            if(!Settings.Enabled(Settings.Feature.HiZ) || !SystemInfo.supportsComputeShaders ||
                !SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.RFloat)) return;
            if(!reduce) reduce=Resources.Load<ComputeShader>("HallHiZ");
            if(!reduce) return;
            int w=(surface.width+7)/8,h=(surface.height+7)/8;
            if(!coarse || coarse.width!=w || coarse.height!=h)
            {
                if(coarse) Object.Destroy(coarse);
                coarse=new RenderTexture(w,h,0,RenderTextureFormat.RFloat)
                    { enableRandomWrite=true,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp };
                coarse.Create();
            }
            if(!coarse.IsCreated()) return;
            reduce.SetInts("_Pixels",surface.width,surface.height);
            reduce.SetTexture(0,"_DepthInput",surface);
            reduce.SetTexture(0,"_Farthest",coarse);
            reduce.Dispatch(0,w,h,1);
            pass.SetTexture("_FarTiles",coarse);
            pass.SetVector("_TileScale",new Vector4(surface.width/8f,surface.height/8f,1f/w,1f/h));
            pass.SetInt("_UseHiZ",1);
            Hp2.Player.PerfStats.Hit(Settings.Feature.HiZ);
        }

        private Camera capture;
        private RenderTexture surface, shadow;
        private readonly RenderTexture[] localShadows = new RenderTexture[4];
        private readonly Plane[] planes = new Plane[6];
        private static readonly string[] depthNames = {"_DepthA","_DepthB","_DepthC","_DepthD"};
        private static readonly string[] vpNames = {"_VpA","_VpB","_VpC","_VpD"};
        private static readonly string[] windowNames = {"_WindowA","_WindowB","_WindowC","_WindowD"};
        private static readonly string[] suitNames = {"_SuitA","_SuitB","_SuitC","_SuitD"};
        private Material pass;
        private int qualityKey=-1;
        private Shader geometry;
        private HallSources lights;
        private bool logged;
        private static Transform bolt;
        private static Vector3 flash;
        private static Color tint;
        private static float flashTime = -10;

        internal static void Flight(Transform target, byte type)
        {
            if (!target || Shader.GetGlobalFloat("_Hp2TrialProfile") != 1) return;
            bolt = target;
            tint = type == 22 ? new Color(1,.42f,.09f) : type == 21 ?
                new Color(.62f,.26f,1) : new Color(.26f,.68f,1);
        }

        internal static void Impact(Transform target)
        {
            if (!target || target != bolt) return;
            flash = target.position;
            flashTime = Time.time;
            bolt = null;
        }

        private static RenderTexture Buffer(int width, int height)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBHalf)
            {
                hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point
            };
            rt.Create();
            return rt;
        }

        internal bool Prepare(Camera view)
        {
            if (!capture)
            {
                geometry = Resources.Load<Shader>("HallGeometry");
                var shader = Resources.Load<Shader>("HallLight");
                if (!geometry || !shader || !shader.isSupported || !geometry.isSupported) return false;
                pass = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                var host = new GameObject("Entry hall capture") { hideFlags = HideFlags.HideAndDontSave };
                capture = host.AddComponent<Camera>();
                capture.enabled = false;
                shadow = Buffer(768, 768);
            }
            if (!lights) lights = Object.FindFirstObjectByType<HallSources>();
            if (lights) lights.Bind(view);
            var t = view.transform;
            var origin = t.position;
            if (!surface || surface.width != view.pixelWidth || surface.height != view.pixelHeight)
            {
                if (surface) Object.Destroy(surface);
                surface = Buffer(view.pixelWidth, view.pixelHeight);
            }
            capture.CopyFrom(view);
            int shadows=Settings.Quality(Settings.Effect.Shadow);
            int bounce=Settings.Quality(Settings.Effect.Bounce);
            int shafts=Settings.Quality(Settings.Effect.Shaft);
            int reflections=Settings.Quality(Settings.Effect.Reflection);
            int key=shadows+4*bounce+16*shafts+64*reflections;
            if (qualityKey!=key)
            {
                qualityKey=key;
                pass.SetInt("_ShadowQuality",shadows);
                pass.SetInt("_ShaftSteps",shafts==3 ? 40 : shafts==2 ? 20 : shafts==1 ? 10 : 0);
                pass.SetInt("_ReflectionSteps",reflections==3 ? 14 : reflections==2 ? 9 : reflections==1 ? 5 : 0);
                Debug.Log($"HALL quality shadows={shadows} bounce={bounce} shafts={shafts} reflections={reflections}");
            }
            capture.enabled = false;
            capture.cameraType = CameraType.Reflection;
            capture.renderingPath = RenderingPath.Forward;
            capture.allowMSAA = false;
            capture.allowHDR = true;
            capture.depthTextureMode = DepthTextureMode.None;
            capture.rect = new Rect(0,0,1,1);
            capture.transform.SetPositionAndRotation(origin, t.rotation);
            capture.ResetWorldToCameraMatrix();
            capture.targetTexture = null;
            capture.clearFlags = CameraClearFlags.SolidColor;
            capture.backgroundColor = Color.clear;
            capture.targetTexture = surface;
            capture.projectionMatrix = view.projectionMatrix;
            capture.ResetCullingMatrix();
            var visibility=lights ? lights.GetComponent<Hp2.Preview.MapSceneContents>()?.Visibility : null;
            try
            {
                visibility?.Begin(capture);
                capture.RenderWithShader(geometry, "HallSurface");
            }
            finally { visibility?.End(); }
            BuildHiZ();
            pass.SetTexture("_Geometry", surface);
            Shader.SetGlobalTexture("_HpWaterDepth",surface);
            pass.SetMatrix("_Eye", t.localToWorldMatrix);
            var p = view.projectionMatrix;
            pass.SetVector("_Lens", new Vector4(1/p.m00, 1/p.m11, p.m02, p.m12));

            // A camera rotation changes neither the light nor its shadow frustum.
            Vector4 source = Vector4.zero;
            Color color = Color.black;
            int slot = 0;
            if (lights)
            {
                GeometryUtility.CalculateFrustumPlanes(view,planes);
                for (int i=0; i<lights.ArmourCount && slot<localShadows.Length; i++)
                {
                    if (!lights.ArmourKey(i,planes,out var receiver,out var window)) continue;
                    if (!localShadows[slot]) localShadows[slot] = Buffer(768,768);
                    var vp = CaptureShadow(localShadows[slot],window,(Vector3)receiver-(Vector3)window,42);
                    pass.SetTexture(depthNames[slot],localShadows[slot]);
                    pass.SetMatrix(vpNames[slot],vp);
                    pass.SetVector(windowNames[slot],window);
                    pass.SetVector(suitNames[slot],receiver);
                    slot++;
                }
            }
            for (; slot<localShadows.Length; slot++) pass.SetVector(suitNames[slot],Vector4.zero);
            var wand = Shader.GetGlobalVector("_Hp2WandLight");
            if (wand.w > 0)
            {
                source = wand;
                var wandColor = Shader.GetGlobalVector("_Hp2WandColor");
                color = new Color(wandColor.x, wandColor.y, wandColor.z);
            }
            float power = bolt ? 1 : Mathf.Clamp01(1 - (Time.time - flashTime)/.32f);
            if (power > 0)
            {
                Vector3 point = bolt ? bolt.position : flash;
                source = new Vector4(point.x, point.y, point.z, bolt ? 4 : 6);
                color = tint * (power * (bolt ? 1.5f : 2.5f));
            }
            if (source.w > 0)
            {
                Vector3 aim = origin + t.forward*3 - (Vector3)source;
                pass.SetMatrix("_LightVP",CaptureShadow(shadow,source,aim,138));
            }
            capture.targetTexture = null;
            pass.SetTexture("_Occluders", shadow);
            pass.SetVector("_Key", source);
            pass.SetColor("_Radiance", color);
            if (lights) lights.Bounce(capture,pass,power>0 ? source : Vector4.zero,color);
            if (!logged)
            {
                Debug.Log($"HALL lighting view={view.name} visibleProbes={lights?.VisibleProbes} HDR={view.allowHDR}");
                logged = true;
            }
            return true;
        }

        private Matrix4x4 CaptureShadow(RenderTexture target, Vector4 source, Vector3 aim, float fov)
        {
            if (aim.sqrMagnitude < .01f) aim = Vector3.forward;
            capture.transform.SetPositionAndRotation(source, Quaternion.LookRotation(aim));
            capture.targetTexture = target;
            capture.nearClipPlane = .06f;
            capture.farClipPlane = Mathf.Max(1,source.w);
            capture.aspect = 1;
            capture.fieldOfView = fov;
            capture.ResetProjectionMatrix();
            capture.ResetCullingMatrix();
            capture.RenderWithShader(geometry,"HallSurface");
            return capture.projectionMatrix * capture.worldToCameraMatrix;
        }

        internal void Render(RenderTexture src, RenderTexture dst)
        {
            float mode=Shader.GetGlobalFloat("_HallDiagnostic");
            if (mode!=0 && mode!=4 && mode!=9)
            {
                Graphics.Blit(src,dst,pass,0);
                return;
            }
            if (Settings.Quality(Settings.Effect.Reflection)==0)
                Graphics.Blit(src,dst,pass,0);
            else
            {
                var lit=RenderTexture.GetTemporary(dst.width,dst.height,0,RenderTextureFormat.ARGBHalf);
                try
                {
                    Graphics.Blit(src,lit,pass,0);
                    Graphics.Blit(lit,dst,pass,2);
                }
                finally { RenderTexture.ReleaseTemporary(lit); }
            }
            if (mode!=0) return;
            var saved = RenderTexture.active;
            RenderTexture.active = dst;
            pass.SetVector("_Viewport", new Vector4(1f/dst.width, 1f/dst.height,0,0));
            if (pass.SetPass(1)) Graphics.DrawProceduralNow(MeshTopology.Triangles, 4096*6);
            RenderTexture.active = saved;
        }

        internal void Release()
        {
            if(coarse) Object.Destroy(coarse);
            if (capture) Object.Destroy(capture.gameObject);
            if (pass) Object.Destroy(pass);
            if (surface) Object.Destroy(surface);
            if (shadow) Object.Destroy(shadow);
            foreach (var map in localShadows) if (map) Object.Destroy(map);
        }
    }
}
