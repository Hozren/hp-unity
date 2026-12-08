using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Packages;
using Hp2.Preview;
using Hp2.Spells;
using UnityEngine;

namespace Hp2.Player
{
    internal sealed class MoverInventoryVerification : MonoBehaviour
    {
        [Serializable] private sealed class Plan
        {
            public string map, output;
            public bool screenshots;
            public AttachmentCase[] attachments;
            public PanelCase[] panels;
            public UnresolvedCase[] unresolved;
            public string checkpointPhase, checkpointTrigger, checkpointExpected;
        }

        [Serializable] private class MoverCase
        {
            public string mover;
            public int mover_ref;
        }

        [Serializable] private sealed class AttachmentCase : MoverCase
        {
            public string child, child_class, status;
            public int child_ref;
        }

        [Serializable] private sealed class PanelCase : MoverCase
        {
            public string review, visibility, unity_brush_path;
            public int best_wall_node = -1;
            public Vector3 point;
        }

        [Serializable] private sealed class UnresolvedCase
        {
            public string actor, property, value, existing_tag_targets;
            public int export_ref;
        }

        [Serializable] private sealed class Result
        {
            public string map, state, build;
            public List<AttachmentResult> attachments = new List<AttachmentResult>();
            public List<PanelResult> panels = new List<PanelResult>();
            public List<UnresolvedResult> unresolved = new List<UnresolvedResult>();
        }

        [Serializable] private sealed class AttachmentResult
        {
            public string mover, child, selectedParent, status;
            public bool simulatedTransit;
            public string[] otherStates;
            public bool hasEndpoint;
            public int colliders;
            public List<PoseResult> poses = new List<PoseResult>();
            public bool restoredMover, restoredEndpoint;
        }

        [Serializable] private sealed class PoseResult
        {
            public int key;
            public bool exists, active;
            public float positionError, rotationError, colliderError;
            public Vector3 moverPosition, childPosition;
            public Quaternion moverRotation, childRotation;
        }

        [Serializable] private sealed class PanelResult
        {
            public string mover, review, status, screenshot, openScreenshot, sightCollider, openPose;
            public string[] otherStates;
            public bool rendering, bakedAtlas, uv2, hasBrushCollider;
            public bool openingObserved;
            public float closedSeamWeight, openSeamWeight;
            public Vector3 spellOrigin, spellDisplacement;
            public string[] textures, shaders;
        }

        [Serializable] private sealed class UnresolvedResult
        {
            public string actor, property, value, status, knownTargets, selectedParent;
            public bool actorLoaded;
        }

        private struct Endpoint
        {
            internal bool Exists, Active, HasOrientation;
            internal Transform Transform;
            internal Vector3 Position;
            internal Quaternion Rotation;
        }

        [Serializable] private sealed class DiskSnapshot
        {
            public string map, state, mover, child, trigger, phase;
            public Vector3 moverPosition, childPosition;
            public Quaternion moverRotation, childRotation;
            public bool movedThroughEvent, childFollowed, matchesSavedPose;
            public float parentPositionError, parentRotationError, childPositionError, childRotationError;
            public string screenshot;
        }

        private struct SavedCollider
        {
            internal Collider Collider;
            internal Vector3 Center;
            internal Quaternion Rotation;
        }

        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private Plan plan;
        private Result result;
        private UnrealPackage map;
        private MapPreview preview;
        private MapSceneContents scene;
        private Transform root;
        private MapMoverAttachments attachments;
        private Camera gameplayCamera;
        private MapLightSettings actorSettings;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            string path = Environment.GetEnvironmentVariable("HP2_MOVER_QA_PLAN");
            if (string.IsNullOrEmpty(path)) return;
            var probe = new GameObject("Mover inventory verification").AddComponent<MoverInventoryVerification>();
            DontDestroyOnLoad(probe.gameObject);
            probe.StartCoroutine(probe.RunSafely(path));
        }

        private IEnumerator RunSafely(string path)
        {
            var work = Run(path);
            while (true)
            {
                try
                {
                    if (!work.MoveNext()) break;
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    Application.Quit(1);
                    break;
                }
                yield return work.Current;
            }
        }

        private IEnumerator Run(string path)
        {
            plan = JsonUtility.FromJson<Plan>(File.ReadAllText(path));
            Directory.CreateDirectory(plan.output);
            float until = Time.realtimeSinceStartup + 60;
            while (Time.realtimeSinceStartup < until)
            {
                preview = FindFirstObjectByType<MapPreview>();
                scene = preview ? preview.GetComponentInChildren<MapSceneContents>() : null;
                if (scene && string.Equals(Path.GetFileNameWithoutExtension(preview.MapPath), plan.map, StringComparison.OrdinalIgnoreCase))
                    break;
                yield return null;
            }
            if (!scene || !string.Equals(Path.GetFileNameWithoutExtension(preview.MapPath), plan.map, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Mover verification did not load " + plan.map);

            root = scene.transform;
            attachments = root.GetComponent<MapMoverAttachments>();
            map = attachments ? attachments.MapPackage : UnrealPackage.Open(preview.MapPath);
            gameplayCamera = scene.Player.GetComponentInChildren<Camera>();
            actorSettings = new MapLightSettings(map);
            if (scene.Player.TryGetComponent<PreviewMovement>(out var movement)) movement.ReplayInput = true;
            string stamp = Path.Combine(Application.dataPath, "build-time.txt");
            result = new Result { map = plan.map, state = preview.StateAtLoad,
                build = File.Exists(stamp) ? File.ReadAllText(stamp).Trim() : "unavailable" };
            if (!string.IsNullOrEmpty(plan.checkpointPhase))
            {
                var diskRun = RunDiskCheckpoint();
                while (diskRun.MoveNext()) yield return diskRun.Current;
                yield break;
            }
            yield return null;

            foreach (var row in plan.panels)
                result.panels.Add(ObservePanel(row));
            foreach (var row in plan.unresolved)
                result.unresolved.Add(ObserveUnresolved(row));

            // Synthetic key checks freeze the state machines, while authored attachments and
            // collider transforms continue to run through their normal update paths.
            var paused = new List<Behaviour>();
            foreach (var toggle in root.GetComponentsInChildren<ToggleMover>(true)) Pause(toggle, paused);
            foreach (var grid in root.GetComponentsInChildren<GridSpellMovers>(true)) Pause(grid, paused);
            if (root.TryGetComponent<MapElevators>(out var elevators)) Pause(elevators, paused);
            for (int i = 0; i < plan.panels.Length; i++)
            {
                var probe = ObservePanelOpening(plan.panels[i], result.panels[i]);
                while (probe.MoveNext()) yield return probe.Current;
            }
            foreach (var row in plan.attachments)
            {
                var probe = ObserveAttachment(row);
                while (probe.MoveNext()) yield return probe.Current;
            }
            foreach (var behaviour in paused) behaviour.enabled = true;

            File.WriteAllText(Path.Combine(plan.output, "observations.json"), JsonUtility.ToJson(result, true));
            Debug.Log($"Mover inventory observed {result.attachments.Count} attachment cases and {result.panels.Count} panels on {result.map}");
            Application.Quit(0);
        }

        private IEnumerator RunDiskCheckpoint()
        {
            const int slot = 6;
            if (plan.attachments.Length != 1) throw new InvalidDataException("Disk checkpoint plan needs one attachment");
            var row = plan.attachments[0];
            var child = Export(row.child_ref, row.child);
            var parent = root.Find(row.mover);
            if (!parent || !parent.TryGetComponent<ToggleMover>(out var mover))
                throw new InvalidOperationException("Disk checkpoint did not load mover " + row.mover);
            var initial = FindEndpoint(row, child);
            if (!initial.Exists || !initial.Active || !attachments || attachments.GetParent(child) != parent)
                throw new InvalidOperationException("Disk checkpoint did not load attachment " + row.child);
            var observation = new DiskSnapshot { map = plan.map, state = preview.StateAtLoad, mover = row.mover,
                child = row.child, trigger = plan.checkpointTrigger, phase = plan.checkpointPhase };
            bool verified;
            if (plan.checkpointPhase == "write")
            {
                var start = new Pose(parent.position, parent.rotation);
                var relativePosition = parent.InverseTransformPoint(initial.Position);
                var relativeRotation = Quaternion.Inverse(parent.rotation) * initial.Rotation;
                bool dispatched = preview.SendTrigger(plan.checkpointTrigger);
                float deadline = Time.realtimeSinceStartup + 30f;
                do
                {
                    yield return null;
                    observation.movedThroughEvent = dispatched && (Vector3.Distance(parent.position, start.position) > .03f ||
                        Quaternion.Angle(parent.rotation, start.rotation) > 1f);
                }
                while ((mover.Moving || !observation.movedThroughEvent) && Time.realtimeSinceStartup < deadline);
                ReadWorldPose(observation, parent, FindEndpoint(row, child));
                observation.childPositionError = Vector3.Distance(observation.childPosition, parent.TransformPoint(relativePosition));
                observation.childRotationError = Quaternion.Angle(observation.childRotation, parent.rotation * relativeRotation);
                observation.childFollowed = observation.childPositionError < .015f && observation.childRotationError < .5f;
                verified = observation.movedThroughEvent && !mover.Moving && observation.childFollowed;
                CampaignSaves.Begin(preview, slot);
                preview.SaveBook();
                File.WriteAllText(plan.checkpointExpected, JsonUtility.ToJson(observation, true));
            }
            else if (plan.checkpointPhase == "read")
            {
                var expected = JsonUtility.FromJson<DiskSnapshot>(File.ReadAllText(plan.checkpointExpected));
                if (expected.map != plan.map || expected.state != preview.StateAtLoad || expected.mover != row.mover ||
                    expected.child != row.child)
                    throw new InvalidDataException("Disk checkpoint load does not match the recorded case");
                ReadWorldPose(observation, parent, initial);
                observation.parentPositionError = Vector3.Distance(observation.moverPosition, expected.moverPosition);
                observation.parentRotationError = Quaternion.Angle(observation.moverRotation, expected.moverRotation);
                observation.childPositionError = Vector3.Distance(observation.childPosition, expected.childPosition);
                observation.childRotationError = Quaternion.Angle(observation.childRotation, expected.childRotation);
                observation.matchesSavedPose = observation.parentPositionError < .015f && observation.parentRotationError < .5f &&
                    observation.childPositionError < .015f && observation.childRotationError < .5f;
                verified = expected.movedThroughEvent && expected.childFollowed && observation.matchesSavedPose;
            }
            else throw new InvalidDataException("Unrecognized disk checkpoint phase " + plan.checkpointPhase);

            if (plan.screenshots) observation.screenshot = CaptureAttachment(observation);
            File.WriteAllText(Path.Combine(plan.output, "disk-observation.json"), JsonUtility.ToJson(observation, true));
            Debug.Log($"Mover disk checkpoint {plan.checkpointPhase} {plan.map}/{row.mover}/{row.child}: {verified}");
            Application.Quit(verified ? 0 : 1);
        }

        private static void ReadWorldPose(DiskSnapshot observation, Transform parent, Endpoint child)
        {
            if (!child.Exists || !child.Active)
                throw new InvalidOperationException("Attachment disappeared during disk checkpoint verification");
            observation.moverPosition = parent.position;
            observation.moverRotation = parent.rotation;
            observation.childPosition = child.Position;
            observation.childRotation = child.Rotation;
        }

        private string CaptureAttachment(DiskSnapshot observation)
        {
            if (!gameplayCamera) return null;
            var view = gameplayCamera.transform;
            var previous = new Pose(view.position, view.rotation);
            try
            {
                Physics.SyncTransforms();
                var subject = observation.childPosition + Vector3.up * .35f;
                var direction = observation.childRotation * Vector3.forward;
                float distance = 2.5f;
                if (Physics.Raycast(subject + direction * .12f, direction, out var obstruction, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    distance = Mathf.Max(.3f, obstruction.distance - .1f);
                var origin = subject + direction * distance + Vector3.up * .45f;
                view.SetPositionAndRotation(origin, Quaternion.LookRotation(subject - origin));
                const string filename = "saved-attachment.png";
                return CampaignPlayer.WriteCameraFrame(gameplayCamera, Path.Combine(plan.output, filename)) == 0 ? filename : null;
            }
            finally
            {
                view.SetPositionAndRotation(previous.position, previous.rotation);
            }
        }

        private static void Pause(Behaviour behaviour, List<Behaviour> paused)
        {
            if (!behaviour || !behaviour.enabled) return;
            paused.Add(behaviour);
            behaviour.enabled = false;
        }

        private PackageExport Export(int reference, string expected)
        {
            if (reference < 1 || reference > map.Exports.Length || map.Exports[reference - 1].Name != expected)
                throw new InvalidDataException($"Inventory object {reference} {expected} does not match {plan.map}");
            return map.Exports[reference - 1];
        }

        private PanelResult ObservePanel(PanelCase row)
        {
            var actor = actorSettings.Read(Export(row.mover_ref, row.mover));
            var info = new PanelResult { mover = row.mover, review = row.review };
            var mover = root.Find(row.mover);
            if (!mover)
            {
                info.otherStates = OtherStates(actor);
                info.status = actor.PresentIn(result.state) ? "mover_not_loaded" : "mover_excluded_in_state";
                return info;
            }
            var brush = mover.GetComponentInChildren<MoverBrush>(true);
            if (!brush)
            {
                info.status = "mover_brush_not_loaded";
                return info;
            }
            var renderer = brush.GetComponent<MeshRenderer>();
            var mesh = brush.GetComponent<MeshFilter>()?.sharedMesh;
            if (!renderer || !mesh)
            {
                info.status = "mover_mesh_not_loaded";
                return info;
            }
            var materials = renderer.sharedMaterials;
            info.textures = Array.ConvertAll(materials, material => material && material.mainTexture ? material.mainTexture.name : "");
            info.shaders = Array.ConvertAll(materials, material => material && material.shader ? material.shader.name : "");
            info.bakedAtlas = Array.Exists(materials, material =>
                material && material.HasProperty("_BspLight") && material.GetTexture("_BspLight") is Texture2D atlas && atlas.width > 2);
            info.uv2 = mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord2) &&
                mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord3);
            info.hasBrushCollider = brush.GetComponent<Collider>();
            info.rendering = renderer.enabled && renderer.gameObject.activeInHierarchy;
            info.status = !info.rendering ? "renderer_hidden" :
                info.bakedAtlas && info.uv2 ? "projection_streams_observed" : "mesh_observed_only";
            return info;
        }

        private string[] OtherStates(ActorProperties data, ActorProperties child = null)
        {
            if (data.PresentIn(result.state) && (child == null || child.PresentIn(result.state))) return Array.Empty<string>();
            var possible = new List<string>();
            foreach (string state in preview.State.ValidStates)
                if (data.PresentIn(state) && (child == null || child.PresentIn(state))) possible.Add(state);
            return possible.ToArray();
        }

        private UnresolvedResult ObserveUnresolved(UnresolvedCase row)
        {
            var actor = Export(row.export_ref, row.actor);
            var parent = attachments ? attachments.GetParent(actor) : null;
            string status;
            if (parent && !string.IsNullOrEmpty(row.existing_tag_targets) && Array.Exists(row.existing_tag_targets.Split('|'),
                tag => tag.StartsWith(parent.name + ":", StringComparison.OrdinalIgnoreCase)))
                status = "original_tag_runtime_parent_resolved";
            else if (parent)
                status = "separate_resolved_parent";
            else
                status = !string.IsNullOrEmpty(row.existing_tag_targets)
                    ? "original_tag_has_nonbinding_targets" : "no_serialized_target_in_level";
            return new UnresolvedResult { actor = row.actor, property = row.property, value = row.value, status = status,
                knownTargets = row.existing_tag_targets, selectedParent = parent ? parent.name : null, actorLoaded = root.Find(row.actor) };
        }

        private IEnumerator ObservePanelOpening(PanelCase row, PanelResult result)
        {
            if (!result.rendering || (!result.bakedAtlas && !plan.screenshots)) yield break;
            var platform = root.Find(row.mover);
            var renderer = platform.GetComponentInChildren<MoverBrush>(true).GetComponent<MeshRenderer>();
            var actor = actorSettings.Read(Export(row.mover_ref, row.mover));
            var keys = actor.Elevator;
            if (!attachments || keys == null || (uint)actor.KeyNum >= keys.Positions.Length)
            {
                if (platform.TryGetComponent<GridSpellMovers>(out var grid))
                {
                    var push = ObserveGridPush(row, result, grid, renderer, actor);
                    while (push.MoveNext()) yield return push.Current;
                }
                else if (plan.screenshots) result.screenshot = CapturePanel(row, result, "placed", true);
                yield break;
            }

            var original = attachments.NativePose(platform);
            var origin = keys.BasePosition ?? actor.Position - keys.Positions[actor.KeyNum];
            var euler = keys.BaseRotation ?? (keys.PlacedRotation ?? actor.Rotation.eulerAngles) - keys.Rotations[actor.KeyNum];
            bool placedAtClosedKey = actor.KeyNum == 0 && map.ClassName(Export(row.mover_ref, row.mover)) == "Mover";
            var closed = placedAtClosedKey ? new Pose(actor.Position, actor.Rotation)
                : new Pose(origin + keys.Positions[0], Quaternion.Euler(euler + keys.Rotations[0]));
            attachments.Move(platform, closed.position, closed.rotation);
            yield return null;
            yield return null;
            result.closedSeamWeight = Weight(renderer);
            if (plan.screenshots) result.screenshot = CapturePanel(row, result, "closed", true);

            int open = 0;
            for (int i = 1; i < Mathf.Min(actor.NumKeys, keys.Positions.Length); i++)
                if (keys.Positions[i] != keys.Positions[0] || keys.Rotations[i] != keys.Rotations[0]) open = i;
            if (open > 0)
            {
                var openPosition = origin + keys.Positions[open];
                var openRotation = Quaternion.Euler(euler + keys.Rotations[open]);
                bool wrapped = Vector3.Distance(closed.position, openPosition) < .001f &&
                    Quaternion.Angle(closed.rotation, openRotation) < .05f && keys.Rotations[open] != keys.Rotations[0];
                if (wrapped)
                {
                    // Preserve authored turns such as 360 degrees whose endpoint quaternion equals key 0.
                    openPosition = Vector3.Lerp(closed.position, openPosition, .5f);
                    openRotation = Quaternion.Euler(euler + Vector3.Lerp(keys.Rotations[0], keys.Rotations[open], .5f));
                }
                attachments.Move(platform, openPosition, openRotation);
                yield return null;
                yield return null;
                result.openingObserved = true;
                result.openSeamWeight = Weight(renderer);
                result.openPose = wrapped ? "authored_mid_turn" : "authored_open_key";
                if (plan.screenshots) result.openScreenshot = CapturePanel(row, result, wrapped ? "mid-turn" : "open", false);
            }
            if (result.bakedAtlas && result.uv2)
                result.status = result.closedSeamWeight < .99f ? "closed_blend_not_verified"
                    : !result.openingObserved ? "closed_projection_observed"
                    : result.openSeamWeight < .01f ? "closed_open_blend_observed" : "open_blend_not_verified";
            attachments.Move(platform, original.position, original.rotation);
            yield return null;
        }

        private IEnumerator ObserveGridPush(PanelCase row, PanelResult result, GridSpellMovers grid, Renderer renderer,
            ActorProperties actor)
        {
            result.closedSeamWeight = Weight(renderer);
            if (plan.screenshots) result.screenshot = CapturePanel(row, result, "closed", true);
            var brush = renderer.GetComponent<Collider>();
            if (!brush || !root.TryGetComponent<SpellInteraction>(out var spells) || actor.MoveIncrement <= 0f)
            {
                result.openPose = "grid_spell_target_unavailable";
                yield break;
            }
            Physics.SyncTransforms();
            if (!FindGridSpellOrigin(grid.transform, brush, actor.MoveIncrement, out var origin))
            {
                result.openPose = "grid_clear_spell_path_unavailable";
                yield break;
            }

            string saved = grid.CaptureCheckpoint();
            bool paused = !grid.enabled;
            var start = grid.transform.position;
            result.spellOrigin = origin;
            grid.enabled = true;
            try
            {
                if (!spells.CastFromActor(row.mover, origin))
                {
                    result.openPose = "grid_spell_was_not_launched";
                    yield break;
                }
                float deadline = Time.realtimeSinceStartup + Mathf.Max(2f, actor.DelayTime + actor.MoveTime + 1.5f);
                do
                {
                    yield return null;
                    result.spellDisplacement = grid.transform.position - start;
                    result.openSeamWeight = Weight(renderer);
                    result.openingObserved = Vector3.ProjectOnPlane(result.spellDisplacement, Vector3.up).magnitude > .02f;
                }
                while ((!result.openingObserved || result.openSeamWeight >= .01f) && Time.realtimeSinceStartup < deadline);
                result.openPose = result.openingObserved ? "flipendo_push" : "grid_spell_no_horizontal_motion";
                if (plan.screenshots && result.openingObserved) result.openScreenshot = CapturePanel(row, result, "flipendo", false);
                if (result.bakedAtlas && result.uv2)
                    result.status = result.closedSeamWeight < .99f ? "closed_blend_not_verified"
                        : !result.openingObserved ? "grid_push_not_verified"
                        : result.openSeamWeight < .01f ? "closed_open_blend_observed" : "open_blend_not_verified";
            }
            finally
            {
                grid.RestoreCheckpoint(saved);
                grid.enabled = !paused;
            }
            yield return null;
        }

        private static bool FindGridSpellOrigin(Transform grid, Collider brush, float increment, out Vector3 origin)
        {
            var bounds = brush.bounds;
            const float projectileRadius = 2f * .0254f;
            const float inset = .008f;
            var half = Vector3.Max(bounds.extents - Vector3.one * inset, Vector3.one * inset);
            float best = 0f;
            origin = default;
            foreach (var direction in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
            {
                float extent = direction.x != 0f ? bounds.extents.x : bounds.extents.z;
                var source = bounds.center - direction * (extent + .28f);
                if (Physics.CheckSphere(source, projectileRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    continue;
                Collider first = null;
                float firstDistance = float.PositiveInfinity;
                foreach (var hit in Physics.SphereCastAll(source, projectileRadius, direction, extent + .28f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider is CharacterController || hit.distance >= firstDistance) continue;
                    first = hit.collider;
                    firstDistance = hit.distance;
                }
                if (first != brush) continue;

                float clearance = increment;
                foreach (var hit in Physics.BoxCastAll(bounds.center, half, direction, Quaternion.identity,
                    increment + inset, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider == brush || hit.collider.transform.IsChildOf(grid)) continue;
                    clearance = Mathf.Min(clearance, Mathf.Max(0f, hit.distance - inset));
                }
                if (clearance <= best) continue;
                best = clearance;
                origin = source;
            }
            return best > .02f;
        }

        private static float Weight(Renderer renderer)
        {
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            return block.GetFloat("_BrushSeamWeight");
        }

        private string CapturePanel(PanelCase row, PanelResult info, string phase, bool recordSight)
        {
            var bsp = scene.Bsp;
            if (!gameplayCamera || (uint)row.best_wall_node >= bsp.Nodes.Length) return null;
            var n = bsp.Nodes[row.best_wall_node].PlaneNormal;
            var normal = new Vector3(n.Y, n.Z, n.X).normalized;
            if (normal.sqrMagnitude == 0f) return null;
            var view = gameplayCamera.transform;
            var oldPosition = view.position;
            var oldRotation = view.rotation;
            try
            {
                Physics.SyncTransforms();
                float distance = 2.5f;
                if (Physics.Raycast(row.point + normal * .07f, normal, out var obstruction, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    distance = Mathf.Max(.25f, obstruction.distance - .12f);
                var origin = row.point + normal * distance;
                if (recordSight && Physics.Raycast(origin, -normal, out var sight, distance + .12f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    info.sightCollider = sight.collider.transform.parent ? sight.collider.transform.parent.name : sight.collider.name;
                view.SetPositionAndRotation(origin, Quaternion.LookRotation(-normal));
                string filename = row.mover + "-" + phase + ".png";
                return CampaignPlayer.WriteCameraFrame(gameplayCamera, Path.Combine(plan.output, filename)) == 0 ? filename : null;
            }
            finally
            {
                view.SetPositionAndRotation(oldPosition, oldRotation);
            }
        }

        private IEnumerator ObserveAttachment(AttachmentCase row)
        {
            var child = Export(row.child_ref, row.child);
            var moverExport = Export(row.mover_ref, row.mover);
            var report = new AttachmentResult { mover = row.mover, child = row.child, status = "unresolved" };
            var mover = actorSettings.Read(moverExport);
            var childData = actorSettings.Read(child);
            report.otherStates = OtherStates(mover, childData);
            result.attachments.Add(report);
            var platform = root.Find(row.mover);
            var selected = attachments ? attachments.GetParent(child) : null;
            report.selectedParent = selected ? selected.name : null;
            if (!platform)
            {
                report.status = mover.PresentIn(result.state) ? "mover_not_loaded" : "mover_excluded_in_state";
                yield break;
            }
            if (platform != selected)
            {
                report.status = selected ? "different_parent_selected" : "no_loaded_attachment_parent";
                yield break;
            }
            var initial = FindEndpoint(row, child);
            report.hasEndpoint = initial.Exists;
            if (!initial.Exists)
            {
                report.status = childData.PresentIn(result.state) ? "endpoint_not_loaded" : "endpoint_excluded_in_state";
                yield break;
            }
            if (!initial.Active)
            {
                report.status = childData.PresentIn(result.state) ? "endpoint_inactive" : "endpoint_excluded_in_state";
                yield break;
            }
            if (mover.Elevator == null || mover.KeyNum < 0 || mover.KeyNum >= mover.Elevator.Positions.Length)
            {
                report.status = "authored_keys_unavailable";
                yield break;
            }
            var keys = mover.Elevator;
            var origin = keys.BasePosition ?? mover.Position - keys.Positions[mover.KeyNum];
            var euler = keys.BaseRotation ?? (keys.PlacedRotation ?? mover.Rotation.eulerAngles) - keys.Rotations[mover.KeyNum];
            int keyCount = Mathf.Min(mover.NumKeys, keys.Positions.Length);
            for (int i = keyCount; i < keys.Positions.Length; i++)
                if (keys.Positions[i] != Vector3.zero || keys.Rotations[i] != Vector3.zero) keyCount = i + 1;
            if (keyCount < 2)
            {
                report.status = "multiple_authored_keys_unavailable";
                yield break;
            }

            var baseline = preview.CaptureWorld();
            report.simulatedTransit = SetSyntheticTransit(platform, initial.Transform, keyCount);
            var original = attachments.NativePose(platform);
            var childPoint = platform.InverseTransformPoint(initial.Position);
            var childRotation = Quaternion.Inverse(platform.rotation) * initial.Rotation;
            var colliders = SaveColliders(initial.Transform, platform);
            report.colliders = colliders.Count;
            bool moved = false, stable = true;
            for (int key = 0; key < keyCount; key++)
            {
                attachments.Move(platform, origin + keys.Positions[key], Quaternion.Euler(euler + keys.Rotations[key]));
                yield return new WaitForFixedUpdate();
                yield return null;
                yield return null;
                Physics.SyncTransforms();
                var pose = Measure(row, child, platform, childPoint, childRotation, colliders, key);
                report.poses.Add(pose);
                stable &= PoseMatches(pose, row.child_class);
                var native = attachments.NativePose(platform);
                moved |= Vector3.Distance(native.position, original.position) > .005f ||
                    Quaternion.Angle(native.rotation, original.rotation) > .25f;
            }

            var checkpoint = preview.CaptureWorld();
            var expectedPosition = platform.position;
            var expectedRotation = platform.rotation;
            var checkpointPose = attachments.NativePose(platform);
            attachments.Move(platform, checkpointPose.position + new Vector3(.31f, .37f, .41f), checkpointPose.rotation);
            if (initial.Transform) initial.Transform.position += Vector3.right * .73f;
            yield return new WaitForFixedUpdate();
            yield return null;
            checkpoint.Apply(preview, root, scene.Player);
            yield return new WaitForFixedUpdate();
            yield return null;
            yield return null;
            report.restoredMover = Vector3.Distance(platform.position, expectedPosition) < .005f &&
                Quaternion.Angle(platform.rotation, expectedRotation) < .25f;
            report.restoredEndpoint = PoseMatches(Measure(row, child, platform, childPoint, childRotation, colliders, -1), row.child_class);
            baseline.Apply(preview, root, scene.Player);
            yield return new WaitForFixedUpdate();
            yield return null;
            report.status = !moved ? "no_authored_motion_observed" : stable && report.restoredMover && report.restoredEndpoint
                ? "pose_and_checkpoint_observed" : !stable ? "pose_disagrees_with_parent" : "checkpoint_disagrees";
        }

        private static bool SetSyntheticTransit(Transform platform, Transform child, int keyCount)
        {
            if (!child || !child.GetComponent<PlacedSpellTargets>() || !platform.TryGetComponent<ToggleMover>(out var mover))
                return false;
            // Keep independent patrol suppressed as in real transit. The mover is paused
            // by the harness and the live resolver still makes the actual pose changes.
            var target = typeof(ToggleMover).GetField("targetKey", Fields);
            if (target?.GetValue(mover) is int previous)
            {
                if (!mover.Moving) target.SetValue(mover, previous == 0 && keyCount > 1 ? 1 : 0);
                return mover.Moving;
            }
            throw new InvalidOperationException("Synthetic mover transit cannot read its target key");
        }

        private static List<SavedCollider> SaveColliders(Transform child, Transform platform)
        {
            var result = new List<SavedCollider>();
            if (!child) return result;
            foreach (var collider in child.GetComponentsInChildren<Collider>(true))
            {
                if (!collider.enabled || !collider.gameObject.activeInHierarchy) continue;
                result.Add(new SavedCollider { Collider = collider,
                    Center = platform.InverseTransformPoint(collider.transform.position),
                    Rotation = Quaternion.Inverse(platform.rotation) * collider.transform.rotation });
            }
            return result;
        }

        private PoseResult Measure(AttachmentCase row, PackageExport child, Transform parent, Vector3 childPoint,
            Quaternion childRotation, List<SavedCollider> colliders, int key)
        {
            var end = FindEndpoint(row, child);
            var sample = new PoseResult { key = key, exists = end.Exists, active = end.Active,
                moverPosition = parent.position, moverRotation = parent.rotation, childPosition = end.Position, childRotation = end.Rotation };
            if (!end.Exists) return sample;
            sample.positionError = Vector3.Distance(end.Position, parent.TransformPoint(childPoint));
            if (end.HasOrientation) sample.rotationError = Quaternion.Angle(end.Rotation, parent.rotation * childRotation);
            foreach (var saved in colliders)
            {
                if (!saved.Collider || !saved.Collider.enabled || !saved.Collider.gameObject.activeInHierarchy)
                {
                    sample.colliderError = -1f;
                    break;
                }
                var transform = saved.Collider.transform;
                sample.colliderError = Mathf.Max(sample.colliderError,
                    Vector3.Distance(transform.position, parent.TransformPoint(saved.Center)));
                if (!row.child_class.StartsWith("WC", StringComparison.OrdinalIgnoreCase))
                    sample.rotationError = Mathf.Max(sample.rotationError, Quaternion.Angle(transform.rotation, parent.rotation * saved.Rotation));
            }
            return sample;
        }

        private static bool PoseMatches(PoseResult pose, string type) => pose.exists && pose.active && pose.positionError < .015f &&
            pose.colliderError >= 0f && pose.colliderError < .02f &&
            (type.StartsWith("WC", StringComparison.OrdinalIgnoreCase) || pose.rotationError < .5f);

        private Endpoint FindEndpoint(AttachmentCase row, PackageExport actor)
        {
            var placed = attachments ? attachments.FindAttachedTransform(actor) : null;
            if (!placed) placed = root.Find(row.child);
            if (placed) return new Endpoint { Exists = true, Active = placed.gameObject.activeInHierarchy, HasOrientation = true,
                Position = placed.position, Rotation = placed.rotation, Transform = placed };
            if (row.child_class.Equals("spellTrigger", StringComparison.OrdinalIgnoreCase) &&
                root.TryGetComponent<SpellInteraction>(out var spells) &&
                typeof(SpellInteraction).GetField("targets", Fields)?.GetValue(spells) is IEnumerable targets)
            {
                foreach (var target in targets)
                {
                    var targetType = target.GetType();
                    if ((string)targetType.GetField("Name", Fields)?.GetValue(target) != actor.Name) continue;
                    if (targetType.GetProperty("Pose", Fields)?.GetValue(target) is Pose pose)
                        return new Endpoint { Exists = true, Active = targetType.GetProperty("Available", Fields)?.GetValue(target) is true,
                            HasOrientation = true, Position = pose.position, Rotation = pose.rotation };
                }
            }
            if (row.child_class.Equals("CutCameraPos", StringComparison.OrdinalIgnoreCase) &&
                root.TryGetComponent<CutsceneDirector>(out var director) &&
                typeof(CutsceneDirector).GetField("marks", Fields)?.GetValue(director) is CutsceneMarks marks &&
                marks.TryPose(actor.Name, out var mark, out var rotation))
                return new Endpoint { Exists = true, Active = true, HasOrientation = true, Position = mark, Rotation = rotation };
            return default;
        }
    }
}
