using System;
using System.IO;
using Hp2.Preview;
using Hp2.Spells;
using UnityEngine;

namespace Hp2.Player.Verification
{
    // Replay ordinary controls in the standalone player, including camera selection, line of sight and projectile travel.
    internal sealed partial class WillowRouteVerification : MonoBehaviour
    {
        private enum Stage { Arrival, ApproachRon, WaitForLesson, ApproachTarget, Aim, Hit, Rescue, Exit }

        private static readonly Vector3 Lesson = new Vector3(-10.31f, -10.88f, 18.61f);
        // Center of the painted spiral on the bark in the HoldRon pose.
        private static readonly Vector3 Target = new Vector3(-3.854f, -7.313f, 4.599f);
        private static readonly Vector3 CastingSpot = new Vector3(-4.2f, -12f, 10f);
        private static readonly Vector2[] ExitRoute =
        {
            new Vector2(-8.1f,31f), new Vector2(-8.1f,38.9f), // First gargoyle from beyond RonGate.
            new Vector2(-17f,39f), new Vector2(-24f,39f), new Vector2(-30f,39f),
            new Vector2(-35f,36f), new Vector2(-39f,33.5f), // Push the grid block to the north.
            new Vector2(-39f,40f), new Vector2(-39f,46.4f), new Vector2(-39f,54f),
            new Vector2(-39f,60f), new Vector2(-39f,65f),
            new Vector2(-39f,70f), new Vector2(-45f,70f), // The alcove opens to the north.
            new Vector2(-56.5f,70f), new Vector2(-62.5f,70f),
            new Vector2(-68.3f,70f), new Vector2(-68.3f,54f), new Vector2(-68.3f,37f),
            new Vector2(-69.8f,16f), new Vector2(-72.2f,13.2f), new Vector2(-74.97f,5.42f)
        };
        private static readonly Vector2[] WillowCourtyard =
        {
            new Vector2(17,23), new Vector2(25,14), new Vector2(29,6), new Vector2(32,-6),
            new Vector2(37.5f,-8.1f), new Vector2(43.9f,-8.1f), new Vector2(45.5f,-15),
            new Vector2(45.5f,-20), new Vector2(45.5f,-24), new Vector2(36.6f,-24),
            new Vector2(36.6f,-35), new Vector2(35.8f,-40), new Vector2(30.2f,-45.2f),
            new Vector2(25.8f,-45.2f), new Vector2(22.2f,-40.8f), new Vector2(21.8f,-34.8f),
            new Vector2(20.2f,-30.8f), new Vector2(14.8f,-24.8f), new Vector2(5,-24.8f),
            new Vector2(-5.8f,-24.8f), new Vector2(-24,-1.2f), new Vector2(-27,-1.2f),
            new Vector2(-27,1.5f), new Vector2(-23.8f,4.4f)
        };
        private int courtyard;
        private static readonly Vector2[] GroundsRoute =
        {
            new Vector2(53.23f,.08f), new Vector2(39.38f,0), new Vector2(21.59f,-1.31f),
            new Vector2(15.97f,-.09f), new Vector2(-.03f,-4.05f), new Vector2(-23.78f,-.13f),
            new Vector2(-48.64f,-.11f), new Vector2(-59.95f,-.05f), new Vector2(-63f,-.05f),
            new Vector2(-68f,0)
        };
        private int groundsPoint;
        private bool walkToCastle;
        // Hermione's GoToHCCStart patrol leads from HarryEnd to TriggerGreatHall.
        private static readonly Vector2[] HouseCupRoute =
        {
            new Vector2(-45.08f,-17.35f), new Vector2(-29.56f,-16.46f),
            new Vector2(-27.44f,-5.28f), new Vector2(-27.50f,.29f),
            new Vector2(-20.89f,6.59f), new Vector2(-21.15f,27.39f)
        };
        private bool walkToHouseCup;
        private int houseCupPoint;
        private MapPreview preview;
        private PreviewMovement movement;
        private SpellInteraction spells;
        private Camera eyes;
        private Stage stage;
        private int waypoint;
        private SpellObjectLumos lumos;
        private Transform gridBlock, stair;
        private bool routeCast, atWaypoint;
        private float nextReport, startTime, aimTime, launchTime, lastJump;
        private bool wasAiming;
        private string frameDirectory;
        private string pendingDisplay;
        private Transform[] treeBones;
        private Vector3[] treePositions;
        private static readonly Vector3 TrunkCenter = new Vector3(-.76f, -6.46f, .65f);

        private void MeasureTree()
        {
            if (treeBones == null || !treeBones[0])
            {
                float closest = float.PositiveInfinity;
                foreach (var tree in preview.GetComponentsInChildren<Hp2.Models.WillowTree>())
                {
                    var model = tree.GetComponent<Hp2.Models.CharacterModel>();
                    float distance = (tree.transform.position - TrunkCenter).sqrMagnitude;
                    if (!model || distance >= closest) continue;
                    closest = distance;
                    treeBones = model.Bones;
                }
                if (treeBones == null) return;
                treePositions = Array.ConvertAll(treeBones, bone => bone.position);
            }
            float maxDistance = 0;
            string movingBone = "";
            for (int i = 0; i < treeBones.Length; i++)
            {
                Vector3 position = treeBones[i].position;
                float distance = (position - treePositions[i]).magnitude;
                if (distance > maxDistance) { maxDistance = distance; movingBone = treeBones[i].name; }
                treePositions[i] = position;
            }
            var controller = movement.GetComponent<CharacterController>();
            Vector3 start = TrunkCenter + Vector3.left * 7f;
            Vector3 half = Vector3.up * Mathf.Max(0, controller.height / 2f - controller.radius);
            bool blocked = Physics.CapsuleCast(start - half, start + half, controller.radius, Vector3.right,
                out var hit, 7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            string obstacle = blocked ? hit.collider.name + "@" + hit.point : "none";
            Debug.Log($"Willow trunk sweep {stage}: {obstacle}, furthest bone {movingBone} moved {maxDistance:F4} m since previous sample");
        }

        private void Awake()
        {
            walkToCastle = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-castle-entry") >= 0;
            walkToHouseCup = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-house-cup") >= 0;
            frameDirectory = CampaignPlayer.Option("--verify-willow-frames");
            if (frameDirectory != null) Directory.CreateDirectory(frameDirectory);
        }

        private void RecordView(string name)
        {
            if (frameDirectory == null || !eyes) return;
            string path = Path.Combine(frameDirectory, name + ".png");
            if (File.Exists(path)) return;
            if (Application.isBatchMode) CampaignPlayer.WriteCameraFrame(eyes, path);
            else if (pendingDisplay != path) StartCoroutine(RecordDisplay(path));
        }

        private System.Collections.IEnumerator RecordDisplay(string path)
        {
            pendingDisplay = path;
            yield return new WaitForEndOfFrame();
            var pixels = ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(path, pixels.EncodeToPNG()); }
            finally { Destroy(pixels); pendingDisplay = null; }
        }

        internal static void Install(MapPreview preview)
        {
            WillowTrunkVerification.Install(preview);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-willow-route") < 0) return;
            Application.runInBackground = true;
            if (!preview.GetComponent<WillowRouteVerification>())
                preview.gameObject.AddComponent<WillowRouteVerification>().preview = preview;
        }

        private void Next(Stage value)
        {
            if (value == Stage.ApproachRon || value == Stage.ApproachTarget || value == Stage.Exit)
                RecordView(value.ToString());
            stage = value;
            startTime = Time.unscaledTime;
            Debug.Log($"Willow input replay {stage} at {movement.transform.position}");
        }

        private void Update()
        {
            if (!preview) return;
            if (Environment.GetEnvironmentVariable("HP2_MECH_SKIP_INTRO") == "1")
            {
                var director = preview.GetComponentInChildren<Hp2.Cutscenes.CutsceneDirector>();
                if (director && director.ActiveScripts > 0) director.StartFastForward();
            }
            string map = Path.GetFileNameWithoutExtension(preview.MapPath);
            if (verifyPotions && map.Equals("Entryhall_hub", StringComparison.OrdinalIgnoreCase)
                && preview.State.Current == "GState040")
            {
                PlayPotionsLesson();
                return;
            }
            if (walkToHouseCup && map.Equals("Entryhall_hub", StringComparison.OrdinalIgnoreCase)
                && preview.State.ObjectiveId == "PC_Hry_LastChance_08" && houseCupPoint < HouseCupRoute.Length)
            {
                movement = preview.GetComponentInChildren<PreviewMovement>(true);
                if (!movement || !movement.enabled) return;
                movement.ReplayInput = true;
                Vector2 point = HouseCupRoute[houseCupPoint];
                if (Walk(new Vector3(point.x, 0, point.y), false)) houseCupPoint++;
                return;
            }
            if (string.Equals(map, "Grounds_Night", StringComparison.OrdinalIgnoreCase))
            {
                if (walkToCastle)
                {
                    movement = preview.GetComponentInChildren<PreviewMovement>(true);
                    if (!movement || !movement.enabled || groundsPoint >= GroundsRoute.Length) return;
                    movement.ReplayInput = true;
                    Vector2 point = GroundsRoute[groundsPoint];
                    if (Walk(new Vector3(point.x, 0, point.y), false)) groundsPoint++;
                    return;
                }
                Debug.Log($"Willow input replay reached {map} in {preview.State.Current} after {stage}");
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "--quit-after-willow") >= 0)
                    Application.Quit(0);
                enabled = false;
                return;
            }
            if (!string.Equals(map, "Adv1Willow", StringComparison.OrdinalIgnoreCase)) return;
            if (!movement)
            {
                movement = preview.GetComponentInChildren<PreviewMovement>();
                spells = preview.GetComponentInChildren<SpellInteraction>();
                if (!movement || !spells) return;
                eyes = movement.GetComponentInChildren<Camera>();
                movement.ReplayInput = spells.ReplayInput = true;
                lumos = spells.GetComponent<SpellObjectLumos>();
                gridBlock = spells.transform.Find("GridMover1");
                stair = spells.transform.Find("Mover2");
                if (stage == Stage.ApproachRon && courtyard > 0)
                {
                    // A lethal root restores the actual book and its map objects.
                    // Resume walking from the saved position along the same courtyard.
                    var saved = new Vector2(movement.transform.position.x, movement.transform.position.z);
                    int nearest = 0;
                    for (int i = 1; i <= Mathf.Min(courtyard, WillowCourtyard.Length - 1); i++)
                        if ((WillowCourtyard[i] - saved).sqrMagnitude < (WillowCourtyard[nearest] - saved).sqrMagnitude) nearest = i;
                    courtyard = nearest;
                    routeCast = atWaypoint = wasAiming = false;
                    Next(Stage.ApproachRon);
                }
                else Next(Stage.Arrival);
            }
            if (Time.unscaledTime >= nextReport)
            {
                nextReport = Time.unscaledTime + 10f;
                MeasureTree();
                Debug.Log($"Willow input replay {stage} at {movement.transform.position}, control={movement.enabled}, waypoint={waypoint}, courtyard={courtyard}");
                if (stage == Stage.Exit && waypoint < ExitRoute.Length)
                {
                    Vector2 point = ExitRoute[waypoint];
                    Vector3 heading = new Vector3(point.x - movement.transform.position.x, 0, point.y - movement.transform.position.z).normalized;
                    foreach (float y in new[] { -.65f, 0f, .65f })
                    {
                        if (Physics.Raycast(movement.transform.position + Vector3.up * y, heading, out var hit, 1.5f, ~0, QueryTriggerInteraction.Ignore))
                            Debug.Log($"Willow obstacle {hit.collider.transform.parent?.name}/{hit.collider.name} at {hit.point}, normal {hit.normal}");
                    }
                }
            }
            if (Time.unscaledTime - startTime > 180f)
            {
                Debug.LogError($"Willow input replay timed out during {stage} at {movement.transform.position}, waypoint={waypoint}");
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "--quit-after-willow") >= 0)
                    Application.Quit(2);
                movement.ReplayInput = spells.ReplayInput = false;
                enabled = false;
                return;
            }
            switch (stage)
            {
                case Stage.Arrival:
                    if (movement.enabled && preview.State.ObjectiveId == "PC_Hry_ObTxt_04") Next(Stage.ApproachRon);
                    break;
                case Stage.ApproachRon:
                    if (courtyard < WillowCourtyard.Length)
                    {
                        if (!movement.enabled) break;
                        var pt = WillowCourtyard[courtyard];
                        if (!atWaypoint) atWaypoint = Walk(new Vector3(pt.x,0,pt.y), true);
                        if (!atWaypoint) break;
                        if (courtyard == 5 && !CastRoute(new Vector3(47.1f,-15.7f,-8.1f), routeCast && spells.FlyingCount == 0)) break;
                        if (courtyard == 7 && !CastRoute(new Vector3(45.5f,-10,-28), lumos && lumos.IsLit)) break;
                        if (courtyard == 17 && !CastRoute(new Vector3(13.2f,-12.2f,-24.8f), spells.transform.Find("Mover41").position.x < 5f)) break;
                        Debug.Log($"Willow courtyard checkpoint {courtyard} at {movement.transform.position}");
                        courtyard++;
                        atWaypoint = routeCast = false;
                        startTime = Time.unscaledTime;
                    }
                    else if (!movement.enabled) Next(Stage.WaitForLesson);
                    else Walk(Lesson, false);
                    break;
                case Stage.WaitForLesson:
                    if (movement.enabled) Next(Stage.ApproachTarget);
                    break;
                case Stage.ApproachTarget:
                    if (Walk(CastingSpot, false)) Next(Stage.Aim);
                    break;
                case Stage.Aim:
                    if (AimAndCast(Target)) Next(Stage.Hit);
                    break;
                case Stage.Hit:
                    if (!movement.enabled) Next(Stage.Rescue);
                    else if (Time.time > launchTime + 2f) Next(Stage.Aim);
                    break;
                case Stage.Rescue:
                    if (movement.enabled) Next(Stage.Exit);
                    break;
                case Stage.Exit:
                    if (!movement.enabled || waypoint >= ExitRoute.Length) break;
                    Vector2 point = ExitRoute[waypoint];
                    if (!atWaypoint) atWaypoint = Walk(new Vector3(point.x, 0, point.y), true);
                    if (!atWaypoint || !RouteAction()) break;
                    Debug.Log($"Willow input replay passed waypoint {waypoint} at {movement.transform.position}");
                    waypoint++;
                    atWaypoint = routeCast = false;
                    startTime = Time.unscaledTime;
                    break;
            }
        }

        private bool Walk(Vector3 target, bool jumpAtStep)
        {
            // The controller waits for a fresh movement press after climbing a ledge.
            if (movement.IsMounting)
            {
                movement.ApplyInput(Vector2.zero, false, 0, 0, Time.deltaTime);
                return false;
            }
            Vector3 position = movement.transform.position;
            Vector3 gap = Vector3.ProjectOnPlane(target - position, Vector3.up);
            float yaw = movement.transform.eulerAngles.y;
            float turn = jumpAtStep && gap.magnitude >= .45f ? Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(gap.x, gap.z) * Mathf.Rad2Deg, 160f * Time.deltaTime) : yaw;
            var axes = Quaternion.Inverse(Quaternion.Euler(0, turn, 0)) * gap.normalized;
            bool near = gap.magnitude < .45f;
            // Build running speed before jumping from the pushed block.
            bool jumpFromBlock = stage == Stage.Exit && waypoint == 9 &&
                position.z >= 46.75f && position.z < 47.4f && position.y > -9.55f;
            bool jump = !near && jumpAtStep && Time.time > lastJump + .8f &&
                (jumpFromBlock || Physics.Raycast(position - Vector3.up * .6f, gap.normalized, 1.25f, ~0, QueryTriggerInteraction.Ignore));
            if (jump) lastJump = Time.time;
            movement.ApplyInput(near ? Vector2.zero : new Vector2(axes.x, axes.z), jump, Mathf.DeltaAngle(yaw, turn) * .5f, 0, Time.deltaTime);
            return near;
        }

        private bool RouteAction()
        {
            switch (waypoint)
            {
                case 1: return CastRoute(new Vector3(-8.15f,-10.01f,44.7f), lumos && lumos.IsLit);
                case 6: return gridBlock && CastRoute(gridBlock.position, gridBlock.position.z > 44.5f);
                case 7: return gridBlock && CastRoute(gridBlock.position, gridBlock.position.z >= 46.3f);
                case 13: return CastRoute(new Vector3(-45.47f,-10.04f,64.29f), routeCast && spells.FlyingCount == 0 && lumos && lumos.IsLit);
                case 15: return CastRoute(new Vector3(-70.37f,-10f,69.9f), stair && stair.position.y > -16.1f);
                default: return true;
            }
        }

        private bool CastRoute(Vector3 target, bool completed)
        {
            if (completed) return true;
            if (awaitingWandLaunch != -1 || (spells.FlyingCount == 0 && (!routeCast || Time.time - launchTime > 2f)))
                routeCast |= AimAndCast(target);
            return false;
        }

        private int awaitingWandLaunch = -1;

        private bool AimAndCast(Vector3 target)
        {
            if (awaitingWandLaunch != -1)
            {
                if (spells.WandLaunchCount != awaitingWandLaunch)
                {
                    awaitingWandLaunch = -1;
                    launchTime = Time.time;
                    return true;
                }
                if (spells.WandCastInProgress) return false;
                awaitingWandLaunch = -1;
            }
            if (spells.WandCastInProgress) return false;
            var forward = eyes.transform.forward;
            Vector3 toward = (target - eyes.transform.position).normalized;
            float yaw = Vector3.SignedAngle(Vector3.ProjectOnPlane(forward, Vector3.up),
                Vector3.ProjectOnPlane(toward, Vector3.up), Vector3.up);
            float pitch = Mathf.Asin(toward.y) * Mathf.Rad2Deg - Mathf.Asin(forward.y) * Mathf.Rad2Deg;
            float gain = Mathf.Min(.08f, Time.deltaTime * 2f);
            movement.ApplyInput(Vector2.zero, false, yaw * gain, pitch * gain, Time.deltaTime);
            bool aligned = Vector3.Angle(forward, toward) < 3f;
            aimTime = aligned ? aimTime + Time.deltaTime : 0f;
            bool release = wasAiming && aimTime >= .15f;
            if (aligned && wasAiming && !release)
            {
                string subject = stage == Stage.ApproachRon ? $"CourtyardTarget-{courtyard}" :
                    stage == Stage.Aim ? "RonTarget" : $"RouteTarget-{waypoint}";
                RecordView(subject);
            }
            spells.ApplyInput(!wasAiming, release);
            wasAiming = !release;
            if (!release) return false;
            aimTime = 0f;
            if (spells.WandCastInProgress) awaitingWandLaunch = spells.WandLaunchCount;
            return false;
        }
    }
}
