using System;
using System.IO;
using Hp2.Models;
using UnityEngine;

namespace Hp2.Preview.Editor
{
    public static class ThirdPersonCheck
    {
        public static void VerifyWillowCamera()
        {
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../GameData/Maps/Adv1Willow.unr"));
            var package = Hp2.Packages.UnrealPackage.Open(path);
            var session = MapPreview.Open(package);
            try
            {
                var player = session.GetComponentInChildren<CharacterController>();
                var camera = player.GetComponentInChildren<StandardFollowCamera>();
                var source = Array.Find(package.Exports, e => e.Name == "gargoyle0");
                var props = new Hp2.Actors.MapLightSettings(package).Read(source);
                var target = Array.Find(session.GetComponentsInChildren<Transform>(), t => t.name == source.Name);
                if (!target || !props.BlocksCamera) throw new InvalidDataException("Missing original gargoyle camera blocker");
                player.enabled = false;
                for (int sample = 0; sample < 2; sample++)
                {
                    var direction = sample == 0 ? Vector3.right : Vector3.left;
                    player.transform.rotation = Quaternion.LookRotation(direction);
                    camera.Snap();
                    var cameraOffset = camera.LookAt - player.transform.position;
                    player.transform.position = target.position + direction * (props.CollisionRadius + 1f) - cameraOffset;
                    camera.Snap();
                    float blocked = Vector3.Distance(camera.LookAt, camera.transform.position);
                    target.gameObject.SetActive(false);
                    camera.Snap();
                    float open = Vector3.Distance(camera.LookAt, camera.transform.position);
                    target.gameObject.SetActive(true);
                    if (Mathf.Abs(blocked - .746f) > .025f || open <= blocked + .05f)
                        throw new InvalidDataException($"Camera trace at {source.Name} from {direction}: blocked={blocked}, open={open}");
                    Debug.Log($"Original bBlockCamera on {source.Name} from {direction}: {blocked:F3}m, without actor {open:F3}m");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(session.gameObject); }
        }

        public static void Verify(MapPreview session)
        {
            var player=session.GetComponentInChildren<CharacterController>();
            var movement=player.GetComponent<PreviewMovement>();
            var follow=player.GetComponentInChildren<StandardFollowCamera>();
            var visual=player.GetComponent<PlayableHarryVisual>();
            var world=session.GetComponentInChildren<MeshCollider>();
            if (!follow || !visual || !visual.Model.Renderer.enabled || !world)
                throw new InvalidDataException("Missing third-person player components");
            var savedPosition=player.transform.position;
            var savedRotation=player.transform.rotation;
            var mesh=world.sharedMesh;
            var vertices=mesh.vertices;
            var triangles=mesh.triangles;
            bool verified=false;
            try
            {
                player.enabled=false;
                for(int i=0; i<triangles.Length && !verified; i+=3)
                {
                    Vector3 a=vertices[triangles[i]], b=vertices[triangles[i+1]], c=vertices[triangles[i+2]];
                    var area=Vector3.Cross(b-a,c-a);
                    if(area.sqrMagnitude<10f || Mathf.Abs(area.normalized.y)>.01f) continue;
                    var n=world.transform.TransformDirection(area.normalized);
                    var center=world.transform.TransformPoint((a+b+c)/3f);
                    var at=center+n;
                    if(!world.Raycast(new Ray(at,-n),out var hit,1.1f) || Mathf.Abs(hit.distance-1f)>.01f) continue;
                    player.transform.SetPositionAndRotation(at-Vector3.up*(55f*.0254f),Quaternion.LookRotation(n));
                    follow.Snap();
                    float dist=Vector3.Distance(follow.transform.position,follow.LookAt);
                    float expected=1f-10f*.0254f;
                    verified=Mathf.Abs(dist-expected)<.025f;
                }
            }
            finally
            {
                player.transform.SetPositionAndRotation(savedPosition,savedRotation);
                player.enabled=true;
                Physics.SyncTransforms();
                follow.Snap();
            }
            if(!verified) throw new InvalidDataException("Camera did not shorten against a real BSP wall at its authored cushion");
            for(int i=0;i<12;i++) movement.Simulate(Vector2.up,false,1f/60f);
            if(Vector3.ProjectOnPlane(player.transform.position-savedPosition,Vector3.up).magnitude<.03f ||
                !String.Equals(visual.ActiveMotion,"run",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Forward movement did not select the original run sequence");
            var distance=Vector3.Distance(follow.transform.position,follow.LookAt);
            if(distance<.01f || distance>follow.StandardDistance+.01f)
                throw new InvalidDataException("Invalid third-person camera distance");
            Debug.Log($"Third-person Harry passed: {visual.Model.Renderer.bones.Length} bones, {visual.ActiveMotion}, " +
                $"full camera {follow.StandardDistance:F3} m, 0.254 m cushion at a real BSP wall.");
        }
    }
}
