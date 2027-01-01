using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Models;
using Hp2.Packages;
using Hp2.Player;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class MapSceneContents : MonoBehaviour
    {
        internal WorldVisibility Visibility { get; private set; }
        private Mesh worldMesh;
        private Mesh collisionMesh;
        private WorldMaterials worldMaterials;
        private BspLighting lighting;
        private BspBrushSeams brushSeams;
        private ActorProperties skyZone;
        private RenderTexture sky, stormSky;
        private BspLighting calmLighting;
        private SkyThunderstorm thunderstorm;
        private Material skyBackground;
        private float skyYaw;
        private readonly Dictionary<string, List<ToggleMover>> movers =
            new Dictionary<string, List<ToggleMover>>(StringComparer.OrdinalIgnoreCase);

        public bool TriggerMovers(string tag, string touchSource)
        {
            if (!movers.TryGetValue(tag, out var group)) return false;
            foreach (var mover in group) mover.Trigger(touchSource);
            return true;
        }

        public void ReleaseMovers(string tag, string touchSource)
        {
            if (!movers.TryGetValue(tag, out var group)) return;
            foreach (var mover in group) mover.Release(touchSource);
        }

        private string duelTrigger;
        internal bool StartDuelCamera(string tag)
        {
            if (duelTrigger == null || !tag.Equals(duelTrigger,StringComparison.OrdinalIgnoreCase)) return false;
            var follow=Player.GetComponentInChildren<StandardFollowCamera>(true);
            var actors=GetComponent<CutActorRegistry>();
            if (!actors || !actors.TryFind("Duellist",out var opponent) || !follow || !follow.SetDueling(true)) return false;
            opponent.SetIdle("duel_idle");
            opponent.PlaySequence("duel_idle",true,1f,.1f);
            var duel=GetComponent<Hp2.Spells.DuelEncounter>();
            if (duel) duel.Begin(opponent, follow);
            return true;
        }

        internal Hp2.Spells.PeevesEncounter Peeves;
        internal MapBlockers Blockers { get; private set; }
        public CharacterController Player { get; private set; }
        internal BspWorld Bsp { get; private set; }
        internal BspBrushSeams BrushSeams => brushSeams ??= new BspBrushSeams(Bsp, worldMaterials, lighting);

        public System.Collections.IEnumerator Build(UnrealPackage package, string stateAtLoad, string previousLevel = null, string selectedStart = null)
        {
            var sliceClock = System.Diagnostics.Stopwatch.StartNew();
            Hp2.Player.PlayerSettings.BeginMap();
            MapLoadingScreen.SetProgress(0f);
            foreach (var actor in LevelActors.InLevel(package))
                if (package.ClassName(actor) == "DuelTrigger")
                    duelTrigger=ActorProperties.Read(package,actor).Tag ?? "DuelTrigger";
            BspWorld.PackageFolder=Hp2.Player.PlayerSettings.Enabled(Hp2.Player.PlayerSettings.Feature.CompiledMaps)
                ? System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,"../PreparedMaps")) : null;
            var bsp = BspWorld.LoadScene(package);
            if(bsp.Precompiled) Hp2.Player.PerfStats.Hit(Hp2.Player.PlayerSettings.Feature.CompiledMaps);
            if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
            Bsp = bsp;
            string name = System.IO.Path.GetFileNameWithoutExtension(package.Path);
            if (string.Equals(name, "Grandstaircase_hub", StringComparison.OrdinalIgnoreCase))
                GrandStaircasePortraitOverrides.PrepareWalls(bsp, package);
            worldMaterials = new WorldMaterials(package);
            if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
            var triggerLights = MapTriggerLights.Install(package, transform, stateAtLoad);
            Hp2.Spells.LumosLightFixtures fixtures = null;
            if (Hp2.Spells.LumosLightFixtures.CanInstall(package))
            {
                if (!triggerLights) triggerLights = transform.gameObject.AddComponent<MapTriggerLights>();
                fixtures = Hp2.Spells.LumosLightFixtures.Prepare(package, transform, triggerLights, stateAtLoad);
            }
            if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
            foreach (var actor in LevelActors.InLevel(package))
            {
                if (package.ClassName(actor) != "SkyZoneInfo") continue;
                skyZone = ActorProperties.Read(package, actor);
                worldMaterials.EnableSky();
                break;
            }
            if (skyZone != null)
            {
                foreach (var actor in LevelActors.InLevel(package))
                {
                    if (package.ClassName(actor) != "ThunderLightning") continue;
                    var settings = ActorProperties.Read(package, actor);
                    int zone = bsp.FindZone(settings.Position.z / .0254f, settings.Position.x / .0254f, settings.Position.y / .0254f);
                    if ((uint)zone >= bsp.ZoneActors.Length || bsp.ZoneActors[zone] <= 0 ||
                        package.ClassName(package.Exports[bsp.ZoneActors[zone] - 1]) != "SkyZoneInfo") continue;
                    calmLighting = new BspLighting(package, bsp, triggerLights, Array.IndexOf(package.Exports, actor) + 1);
                    thunderstorm = SkyThunderstorm.Create(transform, actor.Name, settings);
                    break;
                }
            }
            if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
            lighting = new BspLighting(package, bsp, triggerLights, 0, null, fixtures?.VirtualLights);
            MapLoadingScreen.SetProgress(.06f);
            if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
            worldMesh = null;
            worldMaterials.DeferHD=Hp2.Player.PlayerSettings.Enabled(Hp2.Player.PlayerSettings.Feature.TextureStream);
            yield return WorldGeometry.LoadRoutine(bsp, name, worldMaterials, lighting, mesh => worldMesh = mesh,
                separateMirrors: true, separateLumosPanels: true,
                visibility: Visibility = new WorldVisibility(bsp),
                progress: f => MapLoadingScreen.SetProgress(.06f + .15f * f));
            ProbeBspNear(package, bsp);
            if (System.Environment.GetEnvironmentVariable("HP2_BSP_PROBE") != null)
            {
                for (int s = 0; s < bsp.Surfaces.Length; s++)
                {
                    int reference = bsp.Surfaces[s].Texture;
                    if (reference == 0) continue;
                    string tex = package.ObjectName(reference);
                    if (tex.IndexOf("stex", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Vector3 sum = Vector3.zero, min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                    int n = 0;
                    for (int ni = 0; ni < bsp.Nodes.Length; ni++)
                    {
                        var node = bsp.Nodes[ni];
                        if (node.Surface != s) continue;
                        for (int i = 0; i < node.VertexCount; i++)
                        {
                            var p = bsp.Points[bsp.VertexPool[node.FirstVertex + i]];
                            var v = new Vector3(p.Y, p.Z, p.X) * .0254f;
                            sum += v; min = Vector3.Min(min, v); max = Vector3.Max(max, v); n++;
                        }
                    }
                    if (n > 0) Debug.Log($"BSPSURF {tex} center={(sum / n).ToString("F2")} " +
                                         $"min={min.ToString("F2")} max={max.ToString("F2")} verts={n}");
                }
            }
            if (worldMesh == null || worldMesh.vertexCount == 0 || worldMesh.subMeshCount == 0)
                throw new InvalidOperationException("This map has no playable world geometry.");

            var geometry = new GameObject("Map geometry");
            geometry.transform.SetParent(transform, false);
            geometry.AddComponent<MeshFilter>().sharedMesh = worldMesh;
            Visibility.Bind(geometry.GetComponent<MeshFilter>());
            geometry.AddComponent<MeshRenderer>().sharedMaterials = worldMaterials.Materials;
            worldMaterials.StartStreaming(geometry.GetComponent<MeshRenderer>(),worldMesh);
            Hp2.Spells.LumosBspPanels.Install(bsp, geometry.transform, worldMaterials, lighting);
            lighting.Apply(worldMaterials.Materials);
            if (string.Equals(name, "Grandstaircase_hub", StringComparison.OrdinalIgnoreCase))
                GrandStaircasePortraitOverrides.Install(transform, bsp, lighting);
            BspMirror.Create(bsp, geometry.transform);
            collisionMesh = WorldGeometry.LoadCollision(bsp, name);
            MapLoadingScreen.SetProgress(.225f);
            if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
            var worldCollider=geometry.AddComponent<MeshCollider>();
            worldCollider.sharedMesh = collisionMesh;
            Blockers = new MapBlockers(package, transform, stateAtLoad);
            MapLoadingScreen.SetProgress(.23f);
            if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }

            foreach (var actor in LevelActors.InLevel(package))
            {
                if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
                string type = package.ClassName(actor);
                if (type != "Mover" && type != "LoopMover") continue;
                var props = ActorProperties.Read(package, actor);
                bool validKeys = props.NumKeys >= 2 && props.NumKeys <= 8 && props.KeyNum < props.NumKeys;
                // Engine.Mover defaults to BumpOpenTimed. A moving brush can activate a
                // class-proximity trigger by entering it, even with no outgoing Event.
                if (type == "Mover" && validKeys && string.IsNullOrEmpty(props.InitialState) &&
                    HasKeyTravel(props))
                    props.InitialState = "BumpOpenTimed";
                bool bump = string.Equals(props.InitialState, "BumpOpenTimed", StringComparison.OrdinalIgnoreCase);
                if (((type == "LoopMover" && string.Equals(props.InitialState, "LoopMove", StringComparison.OrdinalIgnoreCase)) ||
                    string.Equals(props.InitialState, "TriggerToggle", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(props.InitialState, "TriggerOpenTimed", StringComparison.OrdinalIgnoreCase) ||
                    (type == "Mover" && props.PresentIn(stateAtLoad) &&
                        (bump || string.Equals(props.InitialState, "TriggerControl", StringComparison.OrdinalIgnoreCase)))) &&
                    props.Brush > 0 && validKeys)
                {
                    var mover = ToggleMover.Create(package, actor, props, transform);
                    if (bump || string.IsNullOrEmpty(mover.EventTag)) continue;
                    if (!movers.TryGetValue(mover.EventTag, out var group))
                        movers.Add(mover.EventTag, group = new List<ToggleMover>());
                    group.Add(mover);
                }
                else if (props.Brush > 0 && props.PresentIn(stateAtLoad) &&
                    (props.MoverSlave || (type == "Mover" &&
                        Array.TrueForAll(props.Elevator.Positions, position => position == Vector3.zero) &&
                        Array.TrueForAll(props.Elevator.Rotations, rotation => rotation == Vector3.zero))))
                {
                    // Unmoving mover brushes can still form walkable architecture (the office spiral stairs).
                    var placed = new GameObject(actor.Name).transform;
                    placed.SetParent(transform, false);
                    placed.SetLocalPositionAndRotation(props.Position, props.Rotation);
                    MoverBrush.Create(package, actor, props, placed, moving: false);
                    if (props.Hidden) placed.GetComponentInChildren<MeshRenderer>().enabled = false;
                }
            }
            MapLoadingScreen.SetProgress(.28f);
            if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }

            if (!MapStart.TryFind(package, null, previousLevel, out var position, out var rotation, selectedStart))
                throw new InvalidOperationException("This map has no supported player start.");

            var player = new GameObject("Player");
            player.transform.SetParent(transform, false);
            player.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, rotation.eulerAngles.y, 0f));
            var controller = player.AddComponent<CharacterController>();
            Player = controller;
            var eyes = new GameObject("Preview camera");
            eyes.transform.SetParent(player.transform, false);

            var camera = eyes.AddComponent<Camera>();
            Hp2.Rendering.Hp2PostEffect.Ensure(camera);
            eyes.AddComponent<AudioListener>();
            camera.renderingPath = RenderingPath.DeferredShading;
            camera.nearClipPlane = .04f;
            camera.farClipPlane = Mathf.Max(500f, worldMesh.bounds.size.magnitude * 2f);
            player.AddComponent<PreviewMovement>().Initialize(controller, eyes.transform, package, worldCollider);
            MapLoadingScreen.SetProgress(.30f);
            if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
            yield return WorldCharacterModels.Create(package, transform, controller, stateAtLoad,
                f => MapLoadingScreen.SetProgress(.30f + .36f * f));
            if(Hp2.Player.PlayerSettings.Enabled(Hp2.Player.PlayerSettings.Feature.MeshLod))
                gameObject.AddComponent<ScreenDetail>();
            MapLoadingScreen.SetProgress(.66f);
            WorldLights.Create(package, transform, bsp, worldCollider, stateAtLoad);
            if (Hp2.Rendering.HallSources.Supports(name) && worldCollider)
            {
                // Forest, flight and cutscene maps may have no interactive lights.
                if (!fixtures) fixtures = gameObject.AddComponent<Hp2.Spells.LumosLightFixtures>();
                Hp2.Rendering.SceneLamps.For(transform);
                gameObject.AddComponent<Hp2.Rendering.HallSources>().Initialize(package, bsp, worldCollider, fixtures);
            }
            MapLoadingScreen.SetProgress(.68f);
            if (sliceClock.ElapsedMilliseconds >= 18) { yield return null; sliceClock.Restart(); }
        }

        private static bool HasKeyTravel(ActorProperties props)
        {
            var keys = props.Elevator;
            for (int i = 1; i < props.NumKeys; i++)
                if (keys.Positions[i] != keys.Positions[0] || keys.Rotations[i] != keys.Rotations[0]) return true;
            return false;
        }

        // Diagnostic: HP2_BSP_NEAR="x,z,radius" (metres, Unity axes) lists every near-horizontal
        // BSP polygon around a point with its texture and visibility/collision flags. This shows
        // whether a decorative floor (e.g. a carpet) and the collision floor are different planes.
        private static void ProbeBspNear(UnrealPackage package, BspWorld bsp)
        {
            string setting = System.Environment.GetEnvironmentVariable("HP2_BSP_NEAR");
            if (string.IsNullOrEmpty(setting)) return;
            var parts = setting.Split(',');
            if (parts.Length < 2 ||
                !float.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float x) ||
                !float.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float z)) return;
            float radius = 3f;
            if (parts.Length > 2) float.TryParse(parts[2], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out radius);
            int found = 0;
            for (int ni = 0; ni < bsp.Nodes.Length; ni++)
            {
                var node = bsp.Nodes[ni];
                if (node.VertexCount < 3) continue;
                var surface = bsp.Surfaces[node.Surface];
                var normal = Axis(bsp.Vectors[surface.Normal]).normalized;
                if (Mathf.Abs(normal.y) < .5f) continue;
                float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
                Vector3 sum = Vector3.zero;
                float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
                float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
                for (int i = 0; i < node.VertexCount; i++)
                {
                    var p = Axis(bsp.Points[bsp.VertexPool[node.FirstVertex + i]]) * .0254f;
                    sum += p;
                    minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y);
                    minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                    minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
                }
                var center = sum / node.VertexCount;
                if (x < minX - radius || x > maxX + radius || z < minZ - radius || z > maxZ + radius) continue;
                string texture = surface.Texture == 0 ? "none" : package.ObjectName(surface.Texture);
                Debug.Log($"BSPNEAR node={ni} surface={node.Surface} tex={texture} " +
                    $"center={center.ToString("F2")} y={minY:F3}..{maxY:F3} " +
                    $"x={minX:F2}..{maxX:F2} z={minZ:F2}..{maxZ:F2} " +
                    $"normal={normal.ToString("F2")} solid={surface.IsSolid} visible={surface.IsVisible} " +
                    $"flags=0x{surface.Flags:X8} brushPoly={surface.BrushPoly}");
                found++;
            }
            Debug.Log($"BSPNEAR done x={x:F2} z={z:F2} r={radius:F2} polys={found}");
        }

        private static Vector3 Axis(BspVector value) => new Vector3(value.Y, value.Z, value.X);

        private void OnDestroy() => ReleaseResources();

        private void LateUpdate()
        {
            lighting?.RefreshTriggerLights();
            calmLighting?.RefreshTriggerLights();
            const byte rotatingPhysics = 5;
            if (!sky || skyZone.PhysicsMode != rotatingPhysics || skyZone.YawRate == 0f) return;

            skyYaw = (skyYaw + skyZone.YawRate * Time.deltaTime) % 360f;
            // Rotate both samples of the same captured cubemap without recapturing the sky zone.
            var rotation = Matrix4x4.Rotate(Quaternion.AngleAxis(skyYaw, Vector3.up) * skyZone.Rotation);
            worldMaterials.SkyPortal.SetMatrix("_SkyRotation", rotation);
            if (skyBackground) skyBackground.SetMatrix("_SkyRotation", rotation);
        }

        public void CaptureSky()
        {
            if (skyZone == null || !worldMaterials.UsesSky) return;
            var host = new GameObject("SkyZone capture");
            host.transform.SetParent(transform, false);
            host.transform.localPosition = skyZone.Position;
            try
            {
                var camera = host.AddComponent<Camera>();
                camera.enabled = false;
                camera.nearClipPlane = .02f;
                camera.farClipPlane = Mathf.Max(500f, worldMesh.bounds.size.magnitude * 2f);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                sky = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32)
                {
                    dimension = UnityEngine.Rendering.TextureDimension.Cube,
                    name = "Original sky zone"
                };
                if (calmLighting != null)
                {
                    stormSky = new RenderTexture(sky) { name = "Original sky zone with lightning" };
                    camera.RenderToCubemap(stormSky);
                    calmLighting.Apply(worldMaterials.Materials);
                    foreach (var brush in GetComponentsInChildren<MoverBrush>(true))
                        brush.UseBspAtlas(calmLighting.Atlas);
                }
                if (camera.RenderToCubemap(sky))
                {
                    worldMaterials.SetSky(sky, skyZone.Rotation);
                    var backgroundShader = Resources.Load<Shader>("Hp2SkyBackground");
                    if (backgroundShader)
                    {
                        skyBackground = new Material(backgroundShader);
                        skyBackground.SetTexture("_Sky", sky);
                        skyBackground.SetMatrix("_SkyRotation", Matrix4x4.Rotate(skyZone.Rotation));
                        var view = Player.GetComponentInChildren<Camera>(true);
                        view.clearFlags = CameraClearFlags.Skybox;
                        view.gameObject.AddComponent<Skybox>().material = skyBackground;
                        if (thunderstorm) thunderstorm.SetSky(stormSky, worldMaterials.SkyPortal, skyBackground);
                    }
                }
            }
            finally { Destroy(host); }
        }

        public void ReleaseResources()
        {
            Visibility?.Release();
            Visibility = null;
            if (worldMesh != null) Destroy(worldMesh);
            if (collisionMesh != null) Destroy(collisionMesh);
            if (sky) { sky.Release(); Destroy(sky); sky = null; }
            if (stormSky) { stormSky.Release(); Destroy(stormSky); stormSky = null; }
            if (skyBackground) { Destroy(skyBackground); skyBackground = null; }
            calmLighting?.Dispose();
            calmLighting = null;
            worldMaterials?.Dispose();
            lighting?.Dispose();
            lighting = null;
            worldMaterials = null;
            brushSeams = null;
            worldMesh = null;
            collisionMesh = null;
        }
    }
}
