using System;
using System.Collections.Generic;
using Hp2.Geometry;
using Hp2.Packages;
using Hp2.Spells;
using UnityEngine;

namespace Hp2.Rendering
{
    // Indoor lighting. Classic Light actors remain available to the legacy path.
    internal sealed class HallSources : MonoBehaviour
    {
        private readonly List<Vector3> windows = new List<Vector3>();
        private HallField field;
        internal HallField Field => field;
        private readonly List<Renderer> oldRays = new List<Renderer>();
        internal readonly List<Plane> SunWindows = new List<Plane>();
        internal readonly List<Vector3> SunCenters = new List<Vector3>();
        private bool shafts, tall;
        private readonly List<Transform> armour = new List<Transform>();
        private MeshCollider walls;
        private LumosLightFixtures fixtures;
        internal int VisibleProbes => field?.VisibleProbes ?? 0;

        internal bool EntryHall { get; private set; }
        private Vector4 ambient;
        internal Vector3 OutdoorLight { get; private set; }
        internal Bounds WorldBounds => walls.bounds;
        internal static bool Supports(string map) => !string.IsNullOrEmpty(map) &&
            !map.Equals("Entry",StringComparison.OrdinalIgnoreCase) &&
            !map.Equals("startup",StringComparison.OrdinalIgnoreCase) &&
            !map.Equals("Credits",StringComparison.OrdinalIgnoreCase);

        internal static bool IsWindow(string name) =>
            name.IndexOf("window", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.StartsWith("BigWin", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Winthree", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Win12", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Win15", StringComparison.OrdinalIgnoreCase);

        internal void Initialize(UnrealPackage package, BspWorld world, MeshCollider collider, LumosLightFixtures flames)
        {
            tall=System.IO.Path.GetFileNameWithoutExtension(package.Path).Equals("Grandstaircase_hub",StringComparison.OrdinalIgnoreCase);
            string map=System.IO.Path.GetFileNameWithoutExtension(package.Path).ToLowerInvariant();
            EntryHall=map=="entryhall_hub";
            bool night=map is "grounds_night" or "adv1willow" or "adv8forest" or "adv9aragog" or "privetdr" or "flyingfordcutscene";
            bool day=map is "grounds_hub" or "quidditch" or "quidditch_intro" or "adv4greenhouse" or "ch3diffindo" or "beanrewardroom";
            OutdoorLight=night ? new Vector3(.12f,.19f,.32f) :
                day ? new Vector3(.52f,.45f,.32f) : Vector3.zero;
            ambient=EntryHall || tall ? Vector4.zero :
                night ? new Vector4(.25f,.30f,.42f,.35f) :
                day ? new Vector4(.52f,.56f,.63f,1) :
                new Vector4(.32f,.33f,.37f,.8f);
            walls = collider;
            fixtures = flames;
            // The staircase package also stores glazing under abbreviated names.
            var glazing=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!EntryHall)
            {
                foreach (var surface in world.Surfaces)
                {
                    int id=surface.Texture;
                    if (id>=0) continue;
                    var import=package.Imports[-id-1];
                    var group=package.ObjectName(import.OuterIndex);
                    if (group.Equals("windows",StringComparison.OrdinalIgnoreCase))
                        glazing.Add(import.Name);
                }
                foreach (var mat in collider.GetComponent<Renderer>().sharedMaterials)
                {
                    if (!mat || !mat.HasProperty("_HallWindow")) continue;
                    if (glazing.Contains(mat.name)) mat.SetFloat("_HallWindow",1);
                    if (mat.HasProperty("_NeutralGlass") && (mat.name.Equals("TransWindow",StringComparison.OrdinalIgnoreCase) || mat.name.EndsWith("Wind13_C",StringComparison.OrdinalIgnoreCase) || mat.name.StartsWith("sunnywind_",StringComparison.OrdinalIgnoreCase)))
                        mat.SetFloat("_NeutralGlass",1);
                }
            }
            var markers = new List<Vector3>();
            var strips = new List<Vector3>();
            foreach (Transform child in transform)
            {
                if (child.name.StartsWith("Knightspawn", StringComparison.OrdinalIgnoreCase))
                    armour.Add(child);
                if (child.name.StartsWith("Knightspawn",StringComparison.OrdinalIgnoreCase) ||
                    child.name.StartsWith("LampEntrance",StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var part in child.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        var block=new MaterialPropertyBlock();
                        part.GetPropertyBlock(block);
                        block.SetFloat("_HallGloss",child.name.StartsWith("Knight",StringComparison.OrdinalIgnoreCase) ? 1.25f : .53f);
                        part.SetPropertyBlock(block);
                    }
                }
                bool large=child.name.StartsWith("LightRayBig",StringComparison.OrdinalIgnoreCase);
                bool strip=!EntryHall && (child.name.StartsWith("ChLightRay",StringComparison.OrdinalIgnoreCase) ||
                           (child.name.StartsWith("LightRay",StringComparison.OrdinalIgnoreCase) &&
                           child.name.Length>8 && char.IsDigit(child.name[8])));
                if (!large && !strip) continue;
                var legacy = child.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (!legacy) continue;
                oldRays.Add(legacy);
                if (strip)
                {
                    strips.Add(child.position);
                    continue;
                }
                markers.Add(child.position);
                SunWindows.Add(default);
                SunCenters.Add(default);
            }
            // Several stacked translucent strips mark a single tall window.
            // Keep exactly one projection per opening, independent of view.
            while (strips.Count>0)
            {
                var anchor=strips[0];
                Vector3 total=Vector3.zero;
                int count=0;
                for (int i=strips.Count-1;i>=0;i--)
                {
                    var offset=strips[i]-anchor;
                    if (offset.x*offset.x+offset.z*offset.z>1 || Mathf.Abs(offset.y)>7) continue;
                    total+=strips[i];
                    strips.RemoveAt(i);
                    count++;
                }
                markers.Add(total/count);
                SunWindows.Add(default);
                SunCenters.Add(default);
            }
            var surfaces=new string[markers.Count];
            var distances = new float[markers.Count];
            for (int i=0;i<distances.Length;i++) distances[i]=float.PositiveInfinity;
            var panes = new HashSet<int>();
            for (int i = 0; i < world.Surfaces.Length; ++i)
            {
                var s = world.Surfaces[i];
                if (!EntryHall && !tall && (s.Flags&0x80)!=0) panes.Add(i);
                else if (s.IsVisible && s.Texture != 0 && (IsWindow(package.ObjectName(s.Texture)) || glazing.Contains(package.ObjectName(s.Texture)))) panes.Add(i);
            }
            foreach (var node in world.Nodes)
            {
                if (node.VertexCount < 3 || !panes.Contains(node.Surface)) continue;
                Vector3 center = Vector3.zero;
                for (int v = 0; v < node.VertexCount; ++v)
                {
                    var p = world.Points[world.VertexPool[node.FirstVertex + v]];
                    center += new Vector3(p.Y,p.Z,p.X);
                }
                center *= .0254f/node.VertexCount;
                // The old effect identifies which opening admits direct sun.
                // Its mesh, orientation and texture are not used for lighting.
                var axis = node.PlaneNormal;
                var normal = transform.TransformDirection(new Vector3(axis.Y,axis.Z,axis.X)).normalized;
                var point = transform.TransformPoint(center);
                // The library uses a window-group texture on the stone surround,
                // 1.63 m in front of BotWind13_C. Only the glass admits sun.
                if (tall && world.Surfaces[node.Surface].Texture!=0 &&
                    package.ObjectName(world.Surfaces[node.Surface].Texture)
                    .StartsWith("sunnywind_",StringComparison.OrdinalIgnoreCase)) continue;
                if (Mathf.Abs(normal.y)<.25f && (world.Surfaces[node.Surface].Flags&0x80)==0)
                for (int i=0;i<markers.Count;i++)
                {
                    var delta = markers[i]-point;
                    float distance = delta.sqrMagnitude;
                    if (distance>=distances[i]) continue;
                    distances[i] = distance;
                    var pane=world.Surfaces[node.Surface];
                    surfaces[i]=$"{package.ObjectName(pane.Texture)} flags={pane.Flags:X} at={point}";
                    var plane = new Plane(Vector3.Dot(normal,delta)<0 ? -normal : normal,point);
                    SunWindows[i] = plane;
                    var projected=plane.ClosestPointOnPlane(markers[i]);
                    // Some ray pivots are a whole floor below the skylight.
                    SunCenters[i] = !EntryHall && (projected-point).sqrMagnitude>25 ? point : projected;
                }
                // Do not count cuts of the same pane as independent windows.
                if (!windows.Exists(p => (p-center).sqrMagnitude < 10)) windows.Add(center);
            }
            // Some shafts come through ceiling openings with no glass material.
            // Use their world position and trace up to the underside of the roof.
            for (int i=0;i<markers.Count;i++)
            {
                if (SunWindows[i].normal.sqrMagnitude>.9f) continue;
                Vector3 p=markers[i];
                float rise=walls.Raycast(new Ray(p,Vector3.up),out var hit,6) ? hit.distance : 3;
                SunCenters[i]=p+Vector3.up*rise;
                SunWindows[i]=new Plane(Vector3.down,SunCenters[i]);
                surfaces[i]="overhead";
            }
            // Share 256 shadow slots with active flames and the wand. Thin
            // uniformly across the level, never by distance to the camera.
            int available=Mathf.Max(0,255-fixtures.Count);
            if (windows.Count>available)
            {
                int total=windows.Count;
                for(int i=0;i<available;i++) windows[i]=windows[i*total/available];
                windows.RemoveRange(available,total-available);
            }
            Debug.Log($"HALL physical fixtures={fixtures.Count} window samples={windows.Count}");
            // Multiple decorative strips on one pane must not multiply its energy.
            if (!EntryHall && !tall)
            {
                var weights=new int[markers.Count];
                for(int i=0;i<SunCenters.Count;i++)
                {
                    weights[i]=1;
                    for(int j=SunCenters.Count-1;j>i;j--)
                    {
                        if (Vector3.Dot(SunWindows[i].normal,SunWindows[j].normal)<.999f ||
                            Mathf.Abs(SunWindows[i].GetDistanceToPoint(SunCenters[j]))>.05f ||
                            (SunCenters[i]-SunCenters[j]).sqrMagnitude>16) continue;
                        SunCenters[i]=Vector3.Lerp(SunCenters[i],SunCenters[j],1f/++weights[i]);
                        SunCenters.RemoveAt(j);
                        SunWindows.RemoveAt(j);
                        markers.RemoveAt(j);
                        Array.Copy(surfaces,j+1,surfaces,j,markers.Count-j);
                    }
                }
            }
            for(int i=0;i<markers.Count;i++)
                Debug.Log($"HALL pane {i} center={SunCenters[i]} normal={SunWindows[i].normal} marker={markers[i]} texture={surfaces[i]}");
        }

        private void OnEnable() => Camera.onPreCull += Bind;
        private void OnDisable()
        {
            Camera.onPreCull -= Bind;
            SetShafts(false);
        }

        internal void SetShafts(bool active)
        {
            if (active==shafts) return;
            shafts=active;
            foreach (var ray in oldRays) if (ray) ray.forceRenderingOff=active;
            Debug.Log($"HALL shafts {(active ? "active" : "restored")}={oldRays.Count}");
        }

        private HallSun sun;
        private void OnDestroy()
        {
            sun?.Release();
            field?.Dispose();
        }

        internal void Bounce(Camera capture, Material pass, Vector4 spell, Color power)
        {
            if (sun==null) sun=new HallSun();
            sun.Prepare(capture,this,pass);
            field?.Transport(pass,sun,fixtures,GetComponent<SceneLamps>(),spell,power);
        }

        internal void Bind(Camera view)
        {
            if (Shader.GetGlobalFloat("_Hp2TrialProfile")!=1) SetShafts(false);
            if (!fixtures || view.cameraType == CameraType.Reflection ||
                Shader.GetGlobalFloat("_Hp2TrialProfile") != 1) return;
            Shader.SetGlobalVector("_HallAmbient",ambient);
            if (field == null) field = new HallField(walls, windows.ConvertAll(transform.TransformPoint), fixtures, tall, !EntryHall && !tall);
            field.Bind(fixtures);
        }

        // Each pair is in a separate hall. Give both suits a shadow map
        // anchored to the receiver, with no nearest-suit handover.
        internal int ArmourCount => armour.Count;
        internal bool ArmourKey(int index, Plane[] planes, out Vector4 focus, out Vector4 position)
        {
            focus = position = Vector4.zero;
            var receiver = armour[index];
            if (!receiver || !receiver.gameObject.activeInHierarchy) return false;
            Vector3 point = receiver.position;
            if (!GeometryUtility.TestPlanesAABB(planes,new Bounds(point,Vector3.one*15))) return false;
            float best = 0;
            foreach (var window in windows)
            {
                var p = transform.TransformPoint(window);
                var delta = p-point;
                float distance = delta.magnitude;
                if (distance<1 || distance>45 || delta.y<0) continue;
                float score = Vector3.Dot(receiver.forward,delta.normalized)/(1+.025f*distance);
                if (score<=best || walls.Raycast(new Ray(point,delta.normalized),out _,distance-.18f)) continue;
                position = new Vector4(p.x,p.y,p.z,58);
                best = score;
            }
            if (best<=0) return false;
            focus = new Vector4(point.x,point.y,point.z,1);
            return true;
        }
    }
}
