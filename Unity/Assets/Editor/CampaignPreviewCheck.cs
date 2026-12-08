using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Packages;
using Hp2.Models;
using Hp2.Preview;
using UnityEditor;
using UnityEngine;

namespace Hp2.Editor
{
    [InitializeOnLoad]
    public static class CampaignPreviewCheck
    {
        private const string Deadline = "Hp2.Preview.CheckDeadline";
        private const string Opening = "Hp2.Preview.CheckOpening";
        private const string Travel = "Hp2.Preview.CheckTravel";
        private static IEnumerator<string> travelSteps;
        private static bool reloadLocked;
        private const string Result = "Hp2.Preview.CheckResult";

        static CampaignPreviewCheck()
        {
            EditorApplication.update += Check;
            EditorApplication.playModeStateChanged += ExitOnEditMode;
        }

        public static void Run()
        {
            StartCheck("Ch1Rictusempra", false);
        }

        public static void RunState() => StartCheck("Entryhall_hub", false, stateCheck: true);

        public static void RunHub() => StartCheck("Entryhall_hub", false);

        public static void RunTravel() => StartCheck("PrivetDr", true);

        public static void RunOpening() => StartCheck("PrivetDr", false, true);

        private static void StartCheck(string map, bool travel, bool opening = false, bool stateCheck = false)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../GameData/Maps", map + ".unr"));
            SessionState.SetBool("Hp2.Preview.CheckState", stateCheck);
            SessionState.SetBool(Travel, travel);
            SessionState.SetBool(Opening, opening);
            SessionState.EraseInt(Result);
            SessionState.SetFloat(Deadline, (float)EditorApplication.timeSinceStartup + 90f);
            CampaignMapPlay.Start(path, opening);
        }

        private static void Check()
        {
            float deadline = SessionState.GetFloat(Deadline, 0f);
            if (deadline == 0f) return;
            if (EditorApplication.timeSinceStartup >= deadline)
            {
                Finish("Play mode check timed out at " + travelSteps?.Current);
                return;
            }
            if (!EditorApplication.isPlaying || !Application.isPlaying) return;
            var preview = UnityEngine.Object.FindFirstObjectByType<MapPreview>();
            if (!preview) return;
            // A live source edit must not discard a running map or its test enumerator.
            if (!reloadLocked)
            {
                EditorApplication.LockReloadAssemblies();
                reloadLocked = true;
            }
            bool opening = SessionState.GetBool(Opening, false);
            bool stateCheck = SessionState.GetBool("Hp2.Preview.CheckState", false);
            if (opening || stateCheck || SessionState.GetBool(Travel, false))
            {
                try
                {
                    if (travelSteps == null) travelSteps = (stateCheck ? CheckStates(preview) : opening ? CheckOpening(preview) : CheckTravel(preview)).GetEnumerator();
                    if (!travelSteps.MoveNext()) Finish(null);
                }
                catch (Exception error) { Finish(error.ToString()); }
                return;
            }
            var collider = preview.GetComponentInChildren<MeshCollider>();
            var controller = preview.GetComponentInChildren<CharacterController>();
            var camera = preview.GetComponentInChildren<Camera>();
            if (!camera || !controller || !collider || !collider.sharedMesh)
            {
                Finish("Incomplete preview components");
                return;
            }
            if (!controller.isGrounded) return;
            Vector3 start = controller.transform.position;
            controller.Move(controller.transform.forward * .3f + Vector3.down * .05f);
            float distance = Vector3.ProjectOnPlane(controller.transform.position - start, Vector3.up).magnitude;
            if (distance < .2f || !controller.isGrounded || !camera.enabled)
            {
                Finish("Player did not advance across the floor with an active camera.");
                return;
            }
            var visual = preview.GetComponentInChildren<MeshFilter>().sharedMesh;
            var materials = preview.GetComponentInChildren<MeshRenderer>().sharedMaterials;
            int textured = 0;
            foreach (var material in materials)
                if (material.mainTexture) textured++;
            if (textured == 0 || visual.subMeshCount != materials.Length)
            {
                Finish("The challenge map has no textured surfaces or inconsistent material slots.");
                return;
            }
            if (Path.GetFileNameWithoutExtension(preview.MapPath).Equals("Ch1Rictusempra", StringComparison.OrdinalIgnoreCase))
                Hp2.Preview.Editor.ThirdPersonCheck.Verify(preview);
            int characters = CheckCharacters(preview);
            int lightCount = preview.GetComponentInChildren<WorldLights>().LightCount;
            if (lightCount <= 1)
            {
                Finish("The challenge map's light actors were not installed.");
                return;
            }
            Debug.Log($"Campaign preview passed: {visual.vertexCount} render vertices, {collider.sharedMesh.vertexCount} collision vertices, {lightCount} map lights, {characters} skinned actors, {textured}/{materials.Length} textured slots, grounded at {start}, advanced {distance:F2} m.");
            Finish(null);
        }

        private static int CheckCharacters(MapPreview session)
        {
            int textured = 0;
            var actors = session.GetComponentsInChildren<SkinnedMeshRenderer>();
            foreach (var actor in actors)
            {
                if (!actor.sharedMesh || actor.bones.Length == 0)
                    throw new InvalidDataException("Invalid skeletal renderer " + actor.name);
                foreach (var material in actor.sharedMaterials)
                    if (material && material.mainTexture) { textured++; break; }
            }
            Debug.Log($"{Path.GetFileNameWithoutExtension(session.MapPath)}: {actors.Length} skinned actors, {textured} with textures.");
            return actors.Length;
        }

        private static IEnumerable<string> CheckOpening(MapPreview session)
        {
            var package = UnrealPackage.Open(session.MapPath);
            var points = package.Exports.Where(actor => package.ClassName(actor) == "InterpolationPoint")
                .Select(actor => ActorProperties.Read(package, actor)).Where(p => !string.IsNullOrEmpty(p.CutName))
                .ToDictionary(p => p.CutName, StringComparer.OrdinalIgnoreCase);
            Vector3 crane = points["StartCranePosition"].Position;
            Vector3 target = points["StartTargetPosition"].Position;
            var movement = session.GetComponentInChildren<PreviewMovement>();
            Camera shot = null;
            while (!shot)
            {
                shot = session.GetComponentsInChildren<Camera>().FirstOrDefault(c => c.enabled && c.name == "BaseCam");
                if (!shot) yield return "waiting for authored camera capture";
            }
            if (Vector3.Distance(shot.transform.position, crane) > .02f ||
                Vector3.Angle(shot.transform.forward, target - crane) > .25f)
                throw new InvalidDataException("Opening camera did not take its authored position and aim.");
            if (session.GetComponentsInChildren<AudioListener>().Count(l => l.enabled) != 1)
                throw new InvalidDataException("Expected exactly one listening camera.");
            while (!session.GetComponentsInChildren<AudioSource>().Any(s => s.clip && s.loop && s.isPlaying))
                yield return "waiting for the opening cutscene's music trigger";
            while (movement.enabled) yield return "waiting for Harry capture after DoneWithTitleScreens";
            var startMark = package.Exports.First(actor => package.ClassName(actor) == "CutMark" &&
                string.Equals(ActorProperties.Read(package, actor).CutName ?? actor.Name, "CutMark12", StringComparison.OrdinalIgnoreCase));
            var at = ActorProperties.Read(package, startMark).Position;
            if (Vector3.Distance(movement.transform.position, at) > .02f)
                throw new InvalidDataException("Harry did not reach CutMark12 after hiding the wand.");
            var visibleWands = session.GetComponentsInChildren<SkinnedMeshRenderer>()
                .Count(r => r.enabled && r.sharedMesh && r.sharedMesh.name.Equals("WandMesh", StringComparison.OrdinalIgnoreCase));
            if (visibleWands != 0) throw new InvalidDataException("Harry's wand was visible after HideWeapon.");
            var actors = session.GetComponentInChildren<CutActorRegistry>();
            if (!actors || !actors.TryFind("Owl", out var owl))
                throw new InvalidDataException("Could not identify the opening owl.");
            var faceMark = package.Exports.First(actor => package.ClassName(actor) == "CutMark" &&
                string.Equals(ActorProperties.Read(package, actor).CutName ?? actor.Name, "CutMark23", StringComparison.OrdinalIgnoreCase));
            if (!actors.TryFind("Harry", out var authoredHarry)) throw new InvalidDataException("No authored Harry");
            var heading = Vector3.ProjectOnPlane(ActorProperties.Read(package, faceMark).Position - at, Vector3.up);
            if (Vector3.Angle(authoredHarry.transform.parent.forward, heading) > 1f)
                throw new InvalidDataException("Authored Harry did not face CutMark23 after teleport.");
            bool passedStart = false;
            float nearestDistance = float.PositiveInfinity;
            while (!passedStart)
            {
                float distance = Vector3.Distance(owl.transform.parent.position, points["OwlStart"].Position);
                nearestDistance = Mathf.Min(nearestDistance, distance);
                passedStart = nearestDistance < .5f && distance > nearestDistance + .5f;
                if (!passedStart) yield return "waiting for original OwlPath flight";
            }
            var walkMark = package.Exports.First(actor => package.ClassName(actor) == "CutMark" &&
                string.Equals(ActorProperties.Read(package, actor).CutName ?? actor.Name, "CutMark9", StringComparison.OrdinalIgnoreCase));
            Vector3 walkDestination = ActorProperties.Read(package, walkMark).Position;
            bool sawIntermediate = false;
            while (Vector3.ProjectOnPlane(walkDestination - movement.transform.position, Vector3.up).magnitude > .42f)
            {
                sawIntermediate |= Vector3.Distance(movement.transform.position, at) > .15f;
                yield return "waiting for Harry's original LeanOnWindow and walk to CutMark9";
            }
            if (!sawIntermediate || Vector3.Distance(authoredHarry.transform.parent.position, movement.transform.position) > .05f)
                throw new InvalidDataException("Harry's walk failed to move the captured player and model together.");
            Debug.Log("Original Harry walk to CutMark9 passed after LeanOnWindow.");
            Debug.Log("Campaign opening passed: correct crane and target, one listener, source music trigger, Harry hid his wand and reached CutMark12 after DoneWithTitleScreens, OwlPath flight.");
        }

        private static IEnumerable<string> CheckTravel(MapPreview session)
        {
            var initial = UnrealPackage.Open(session.MapPath);
            string scripts = Path.Combine(Path.GetDirectoryName(initial.Path), "../System/cutscenes");
            Hp2.Cutscenes.Editor.CutAnimationCheck.Verify(session.GetComponentInChildren<CutsceneDirector>(), Path.GetDirectoryName(Path.GetDirectoryName(initial.Path)));
            if (!session.SendTrigger("MusicTrigger")) throw new InvalidDataException("Original intro music trigger unresolved.");
            AudioSource music = null;
            double musicDeadline = EditorApplication.timeSinceStartup + 15;
            while (!music && EditorApplication.timeSinceStartup < musicDeadline)
            {
                foreach (var source in session.GetComponentsInChildren<AudioSource>())
                    if (source.clip && source.clip.samples > 0 && source.loop && source.isPlaying) music = source;
                if (!music) yield return "waiting for original intro OGG";
            }
            if (!music) throw new InvalidDataException("Original intro OGG did not reach the audio source.");
            Debug.Log($"Original music playback passed: {music.clip.samples} frames at {music.clip.frequency} Hz.");
            var gate = MapTransitions.Read(initial).Single(e => e.Tag == "TriggerChangeLevel");
            if (gate.DirectTouch) throw new InvalidDataException("PrivetDr script exit should require an event.");
            string modelPath = Path.Combine(Path.GetDirectoryName(initial.Path), "../System/HPModels.u");
            var models = UnrealPackage.Open(modelPath);
            var harryMesh = models.Exports.First(e => string.Equals(e.Name, "skharryMesh", StringComparison.OrdinalIgnoreCase)
                                                      && models.ClassName(e) == "SkeletalMesh");
            var harry = CharacterModel.Create(models, harryMesh, session.transform);
            if (!harry.PlaySequence("Walk", true)) throw new InvalidDataException("Walk animation could not start.");
            var initialRotations = harry.Bones.Select(b => b.localRotation).ToArray();
            float until = Time.time + .25f;
            while (Time.time < until) yield return "checking Walk animation";
            int moving = harry.Bones.Select((bone, i) => Quaternion.Angle(initialRotations[i], bone.localRotation)).Count(angle => angle > 1f);
            if (moving == 0) throw new InvalidDataException("Walk animation did not rotate any bones.");
            Debug.Log($"Original Walk animation moved {moving} of {harry.Bones.Length} bones.");
            UnityEngine.Object.Destroy(harry.gameObject);
            var state = session.State;
            if (session.StateAtLoad != "GState000") throw new InvalidDataException("PrivetDr should start in GState000.");
            PlacePlayer(session, gate.Position);
            int frame = Time.frameCount;
            while (Time.frameCount <= frame + 2) yield return "testing event-only gate";
            if (session.MapPath != initial.Path) throw new InvalidDataException("Touch bypassed an event-only gate.");

            string instruction = CutsceneScript.Load(Path.Combine(scripts, "00001PrivetIntroPart3.int")).Threads[0][28];
            if (!session.SendTrigger(instruction.Split(' ')[1])) throw new InvalidDataException(instruction);
            while (session.MapPath == initial.Path) yield return "PrivetDr to FlyingFordCutScene";
            AssertMap(session, "FlyingFordCutScene");
            string ford = session.MapPath;
            instruction = CutsceneScript.Load(Path.Combine(scripts, "00020FlyingFordIntro.int")).Threads[0][28];
            if (!session.SendTrigger(instruction.Split(' ')[1])) throw new InvalidDataException(instruction);
            while (session.MapPath == ford) yield return "FlyingFordCutScene to Adv1Willow";
            AssertMap(session, "Adv1Willow");
            if (session.StateAtLoad != "GState000") throw new InvalidDataException("Willow intro requires GState000.");
            string crashState = CutsceneScript.Load(Path.Combine(scripts, "00030WhompCrash.int")).Threads[0][9];
            if (!state.TryExecute(crashState)) throw new InvalidDataException(crashState);
            Hp2.Spells.Editor.SpellCheck.VerifyWillow(session);

            var willow = UnrealPackage.Open(session.MapPath);
            var relay = MapTransitions.ReadRelays(willow).Single(item => item.Name == "Trigger7");
            if (!relay.InitiallyActive || !relay.DirectTouch || relay.Event != "LoadGroundsHub")
                throw new InvalidDataException("Willow exit relay setup changed.");
            var linked = MapTransitions.Read(willow).Single(exit => string.Equals(exit.Tag, relay.Event, StringComparison.OrdinalIgnoreCase));
            PlacePlayer(session, relay.Position);
            while (session.MapPath == willow.Path) yield return "Willow touch relay to " + linked.Destination;
            AssertMap(session, Path.GetFileNameWithoutExtension(linked.Destination));
            CheckCharacters(session);
            if (!ReferenceEquals(state, session.State) || session.State.Current != "GState010")
                throw new InvalidDataException("Campaign state was lost on travel.");
            if (session.GetComponentsInChildren<AudioListener>().Length != 1 ||
                session.GetComponentsInChildren<CharacterController>().Length != 1)
                throw new InvalidDataException("A prior map remained active.");
            Debug.Log($"Campaign travel passed: PrivetDr event-only gate, FlyingFordCutScene event, Adv1Willow player touch relay to {linked.Destination}, shared campaign state.");
        }

        private static IEnumerable<string> CheckStates(MapPreview session)
        {
            const string npc = "MrsNorris0";
            const string arena = "ChangeLevelDueling";
            if (session.StateAtLoad != "GState000" || session.GetComponentInChildren<CutActorRegistry>().IsDeclared(npc))
                throw new InvalidDataException("Unexpected initial Entryhall population");
            session.State.TryExecute("Harry ChangeGameState GState020");
            if (!session.SendTrigger("ReloadEntryHall")) throw new InvalidDataException("Missing Entryhall reload");
            while (session.StateAtLoad != "GState020") yield return "loading Entryhall in GState020";
            var registry = session.GetComponentInChildren<CutActorRegistry>();
            if (!registry.TryFind(npc, out var cat) || !cat.Renderer.enabled || session.SendTrigger(arena))
                throw new InvalidDataException("Mrs Norris or Dueling exit has incorrect GState020 eligibility");
            session.State.TryExecute("Harry ChangeGameState GState070");
            if (!registry.TryFind(npc, out _) || session.SendTrigger(arena))
                throw new InvalidDataException("Active level changed population before reload");
            if (!session.SendTrigger("ReloadEntryHall")) throw new InvalidDataException("Missing second reload");
            while (session.StateAtLoad != "GState070") yield return "loading Entryhall in GState070";
            if (session.GetComponentInChildren<CutActorRegistry>().IsDeclared(npc) || !session.SendTrigger(arena))
                throw new InvalidDataException("Mrs Norris or Dueling exit has incorrect GState070 eligibility");
            while (!Path.GetFileNameWithoutExtension(session.MapPath).Equals("Arena", StringComparison.OrdinalIgnoreCase))
                yield return "traveling through the state-gated Dueling exit";
            Debug.Log("Entryhall state check passed: GState020 displayed Mrs Norris, GState070 enabled Arena, and changes took effect on reload.");
        }

        private static void PlacePlayer(MapPreview map, Vector3 position)
        {
            var player = map.GetComponentInChildren<CharacterController>();
            player.enabled = false;
            player.transform.position = position;
            player.enabled = true;
            Physics.SyncTransforms();
        }

        private static void AssertMap(MapPreview session, string name)
        {
            if (!name.Equals(Path.GetFileNameWithoutExtension(session.MapPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unexpected map " + session.MapPath);
        }

        private static void Finish(string error)
        {
            SessionState.EraseFloat(Deadline);
            if (reloadLocked)
            {
                EditorApplication.UnlockReloadAssemblies();
                reloadLocked = false;
            }
            if (error != null) Debug.LogError(error);
            SessionState.SetInt(Result, error == null ? 0 : 1);
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
            else EditorApplication.Exit(SessionState.GetInt(Result, 1));
        }

        private static void ExitOnEditMode(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetInt(Result, -1) >= 0)
                EditorApplication.Exit(SessionState.GetInt(Result, 1));
        }
    }
}

