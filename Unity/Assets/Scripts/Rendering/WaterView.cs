using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Settings=Hp2.Player.PlayerSettings;

namespace Hp2.Rendering
{
    // Only the visible transparent submeshes need a copy of the opaque scene.
    internal sealed class WaterView
    {
        static readonly List<Bounds> surfaces=new();
        static readonly List<MeshRenderer> movers=new();
        static readonly int scene=Shader.PropertyToID("_HpWaterScene");
        static readonly int active=Shader.PropertyToID("_HpWaterCapture");
        static readonly int foot=Shader.PropertyToID("_HpWaterFoot");
        static readonly int spell=Shader.PropertyToID("_HpWaterSpell");
        static bool hasWater;
        static MeshRenderer fountain;
        static readonly int jetOrigin=Shader.PropertyToID("_HpJetOrigin");
        static float nextStep;
        static Vector3 lastStep;
        readonly Plane[] planes=new Plane[6];
        Camera camera;
        CommandBuffer copy,finish;
        int width,height;
        bool attached;

        internal static void ResetMap()
        {
            surfaces.Clear();
            movers.Clear();
            nextStep=0;
            lastStep=Vector3.positiveInfinity;
            hasWater=false;
            fountain=null;
            Shader.SetGlobalVector(jetOrigin,Vector4.zero);
            Shader.SetGlobalVector(foot,new Vector4(0,0,0,-10));
            Shader.SetGlobalVector(spell,new Vector4(0,0,0,-10));
            Shader.SetGlobalFloat(active,0);
        }

        internal static void Register(Bounds bounds,bool transparent)
        {
            hasWater=true;
            if(!transparent) return;
            bounds.Expand(.3f);
            surfaces.Add(bounds);
        }

        internal static void RegisterMover(MeshRenderer renderer)
        {
            hasWater=true;
            if(!movers.Contains(renderer)) movers.Add(renderer);
        }

        internal static void RegisterJet(MeshRenderer renderer)
        {
            fountain=renderer;
            Debug.Log("WATER stream "+renderer.bounds);
        }

        internal static void Step(CharacterController body)
        {
            if(!hasWater || !Settings.WaterEnabled(Settings.Water.Contact) || Time.time<nextStep) return;
            var p=body.transform.position;
            if((p-lastStep).sqrMagnitude<.28f) return;
            nextStep=Time.time+.24f;
            lastStep=p;
            Shader.SetGlobalVector(foot,new Vector4(p.x,body.bounds.min.y,p.z,Time.time));
        }

        internal static void Impact(Vector3 p)
        {
            if(hasWater && Settings.WaterEnabled(Settings.Water.Contact))
                Shader.SetGlobalVector(spell,new Vector4(p.x,p.y,p.z,Time.time));
        }

        internal void Prepare(Hp2PostEffect owner)
        {
            if(!camera) camera=owner.GetComponent<Camera>();
            if(fountain)
            {
                var b=fountain.bounds;
                Shader.SetGlobalVector(jetOrigin,new Vector4(b.center.x,b.min.y,b.center.z,
                    fountain.enabled && fountain.gameObject.activeInHierarchy && Settings.WaterEnabled(Settings.Water.Jets) ? 1 : 0));
            }
            bool visible=false;
            if((surfaces.Count>0 || movers.Count>0) && (Settings.WaterEnabled(Settings.Water.Refraction) ||
                Settings.WaterEnabled(Settings.Water.Reflection)))
            {
                GeometryUtility.CalculateFrustumPlanes(camera,planes);
                foreach(var box in surfaces)
                    if(GeometryUtility.TestPlanesAABB(planes,box)) { visible=true; break; }
                if(!visible)
                    foreach(var mover in movers)
                        if(mover && mover.enabled && mover.gameObject.activeInHierarchy &&
                           GeometryUtility.TestPlanesAABB(planes,mover.bounds)) { visible=true; break; }
            }
            if(visible && (width!=camera.pixelWidth || height!=camera.pixelHeight))
            {
                Release();
                width=camera.pixelWidth;
                height=camera.pixelHeight;
            }
            if(visible==attached) return;
            if(!visible) { Detach(); return; }
            if(copy==null)
            {
                copy=new CommandBuffer { name="Water background" };
                var format=camera.allowHDR ? RenderTextureFormat.DefaultHDR : RenderTextureFormat.Default;
                copy.GetTemporaryRT(scene,Mathf.Max(1,width/2),Mathf.Max(1,height/2),0,FilterMode.Bilinear,format);
                copy.Blit(BuiltinRenderTextureType.CurrentActive,scene);
                copy.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                copy.SetGlobalFloat(active,1);
                finish=new CommandBuffer { name="Release water background" };
                finish.SetGlobalFloat(active,0);
                finish.ReleaseTemporaryRT(scene);
            }
            camera.AddCommandBuffer(CameraEvent.BeforeForwardAlpha,copy);
            camera.AddCommandBuffer(CameraEvent.AfterForwardAlpha,finish);
            attached=true;
        }
        void Detach()
        {
            if(camera && attached)
            {
                camera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha,copy);
                camera.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha,finish);
            }
            attached=false;
        }
        internal void Release()
        {
            Detach();
            copy?.Release();
            finish?.Release();
            copy=finish=null;
        }
    }
}
