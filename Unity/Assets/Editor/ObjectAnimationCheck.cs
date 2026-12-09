using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Packages;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Hp2.Editor
{
    [InitializeOnLoad]
    public static class ObjectAnimationCheck
    {
        private const string Pending = "Hp2.ObjectAnimationCheck.Pending";

        static ObjectAnimationCheck() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            SessionState.SetBool(Pending, true);
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            int exitCode = 1;
            try
            {
                CheckModelPlayback();
                CheckKeyTimes();
                CheckKeyRotation();
                CheckMoverControl();
                CheckPathResume();
                CheckCameraPathResume();
                CheckFadeResume();
                CheckPickupFlightResume();
                CheckBookMotion();
                CheckWaitingActorTags();
                CheckPadMotion();
                Debug.Log("Object animation checks passed: playback, checkpoints, movers, book and pad motion, waiting actor tags.");
                exitCode = 0;
            }
            catch (Exception error) { Debug.LogException(error); }
            if (Application.isBatchMode) EditorApplication.Exit(exitCode);
            else EditorApplication.isPlaying = false;
        }

        private static void CheckModelPlayback()
        {
            var package = UnrealPackage.Open(Path.GetFullPath(
                Path.Combine(Application.dataPath, "../../../hp2_orig/System/HPModels.u")));
            var mesh = Array.Find(package.Exports, item => item.Name == "skwoodchestMesh" &&
                package.ClassName(item) == "SkeletalMesh");
            var group = new GameObject("Object animation fixture");
            CharacterModel CreateCopy(string name, PackageExport asset)
            {
                var actor = new GameObject(name).transform;
                actor.SetParent(group.transform);
                return CharacterModel.Create(package, asset, actor);
            }
            try
            {
                var first = CreateCopy("First", mesh);
                var second = CreateCopy("Second", mesh);
                var modelType = typeof(CharacterModel);
                var placed = modelType.GetMethod("ApplyPlacedAnimation", BindingFlags.Instance | BindingFlags.NonPublic);
                var authored = modelType.GetField("AuthoredPlacement", BindingFlags.Instance | BindingFlags.NonPublic);
                authored.SetValue(first, true);
                authored.SetValue(second, true);
                Require(second.PlaySequence("Open"), "Could not begin a clip before restoring a static model");
                second.AdvancePlayback(1f);
                second.RestoreCheckpoint(first.CaptureCheckpoint());
                second.AdvancePlayback(1f);
                SamePose(first, second, "A static checkpoint must clear the model's running animation");
                bool Apply(CharacterModel model, float rate, float phase) =>
                    (bool)placed.Invoke(model, new object[] { "Open", true, rate, phase });

                Require(Apply(first, .5f, .85f) && Apply(second, 0, .10f), "Could not apply initial clip");
                first.AdvancePlayback(.5f);
                SamePose(first, second, "Stored rate and loop phase");
                second.AdvancePlayback(5f);
                SamePose(first, second, "Zero rate must hold the authored pose");

                second.RestoreCheckpoint(first.CaptureCheckpoint());
                first.AdvancePlayback(.25f);
                second.AdvancePlayback(.25f);
                SamePose(first, second, "Restored cycle phase and rate");

                authored.SetValue(first, false);
                Require(first.CaptureCheckpoint() == null, "Spawned model appeared in the placed actor snapshot");
                var visualState = modelType.GetMethod("CaptureVisualState", BindingFlags.Instance | BindingFlags.NonPublic);
                second.RestoreCheckpoint((string)visualState.Invoke(first, null));
                SamePose(first, second, "Restored the spawned model's own visual state");
                authored.SetValue(first, true);

                int completed = 0;
                Require(first.SetIdle("Start") && first.PlaySequence("Open",
                    onFinished: () => completed++, holdAtEnd: true), "Could not begin one-shot");
                first.AdvancePlayback(20f);
                second.RestoreCheckpoint(first.CaptureCheckpoint());
                first.AdvancePlayback(20f);
                second.AdvancePlayback(20f);
                SamePose(first, second, "Restored final pose");
                Require(completed == 1, "One-shot completion ran more than once");
                var openPose = Array.ConvertAll(first.Bones, bone => bone.localRotation);

                Require(first.PlaySequence("Start", tween: 1f, holdAtEnd: true),
                    "Could not begin transition from held pose");
                first.AdvancePlayback(.25f);
                second.RestoreCheckpoint(first.CaptureCheckpoint());
                SamePose(first, second, "Restored visible blend pose");
                first.AdvancePlayback(.9f);
                second.AdvancePlayback(.9f);
                SamePose(first, second, "Resumed blend and clip time");

                Require(first.PlaySequence("Open", holdAtEnd: true), "Could not start saved one-shot");
                first.AdvancePlayback(.25f);
                second.RestoreCheckpoint(first.CaptureCheckpoint());
                var onFinished = modelType.GetMethod("OnSequenceFinished", BindingFlags.Instance | BindingFlags.NonPublic);
                int resumedCompletions = 0;
                Action finish = () => resumedCompletions++;
                Require(!(bool)onFinished.Invoke(second, new object[] { "Start", finish, false }) &&
                    (bool)onFinished.Invoke(second, new object[] { "Open", finish, false }), "Could not rebind restored completion");
                second.AdvancePlayback(.25f);
                Require(resumedCompletions == 0, "Restored completion fired before the end");
                second.AdvancePlayback(10f);
                second.AdvancePlayback(10f);
                Require(resumedCompletions == 1, "Restored completion did not fire exactly once");

                int interruptedCompletions = 0;
                Require(second.PlaySequence("Open", onFinished: () => interruptedCompletions++),
                    "Could not begin interruptible clip");
                second.AdvancePlayback(.25f);
                Require(second.PlaySequence("Open", holdAtEnd: true), "Could not restart interrupted clip");
                second.AdvancePlayback(10f);
                Require(interruptedCompletions == 0, "Restarted clip executed the previous completion");
                Action continueChain = () => second.PlaySequence("Start", true);
                Require((bool)onFinished.Invoke(second, new object[] { "Open", continueChain, true }),
                    "Chain did not resume when restoration found the final pose");

                first.SetIdle("Start");
                bool differentFromIdle = false;
                for (int i = 0; i < first.Bones.Length; i++)
                    differentFromIdle |= Quaternion.Angle(first.Bones[i].localRotation, openPose[i]) > 1f;
                Require(differentFromIdle, "The one-shot returned to idle instead of holding the last pose");
                CheckSpeechAnimation(first);
                CheckPendingCue(group, first);
                CheckWalkAndTurnResume(group, first);
                CheckBoneAttachment(group, first, second);
                CheckSpawnerResume(CreateCopy("Spawner fixture", mesh));
                var ectoplasmMesh = Array.Find(package.Exports, item => item.Name == "skectoblobMesh" &&
                    package.ClassName(item) == "SkeletalMesh");
                CheckEctoplasmLoop(CreateCopy("Ectoplasm", ectoplasmMesh));
                var snailMesh = Array.Find(package.Exports, item => item.Name == "skorangesnailMesh" &&
                    package.ClassName(item) == "SkeletalMesh");
                var snail = CreateCopy("Snail", snailMesh);
                authored.SetValue(snail, true);
                CheckSnailRecovery(snail);
                var mushroomMesh = Array.Find(package.Exports, item => item.Name == "skhorklumpsMesh" &&
                    package.ClassName(item) == "SkeletalMesh");
                CheckMushroomAttack(CreateCopy("Mushroom", mushroomMesh), first.transform.parent, package);
                CheckFrogMotion(package, group.transform);
                CheckHealthPickup(package);
                var basiliskMesh = Array.Find(package.Exports, item => item.Name == "skbasiliskMesh" &&
                    package.ClassName(item) == "SkeletalMesh");
                CheckBasiliskHiddenPose(CreateCopy("Basilisk fixture", basiliskMesh));
                var pixieMesh = Array.Find(package.Exports, item => item.Name == "skcornishpixieMesh" &&
                    package.ClassName(item) == "SkeletalMesh");
                CheckPixieReaction(CreateCopy("Pixie fixture", pixieMesh));
                var plantMesh = Array.Find(package.Exports, item => item.Name == "skvenomous1Mesh" &&
                    package.ClassName(item) == "SkeletalMesh");
                CheckPlantStun(CreateCopy("Plant fixture", plantMesh));
                var gnomeMesh = Array.Find(package.Exports, item => item.Name == "skgnomeMesh" &&
                    package.ClassName(item) == "SkeletalMesh");
                CheckGnomeRecovery(CreateCopy("Gnome fixture", gnomeMesh));
                var riderMesh = Array.Find(package.Exports, item => item.Name == "skharryquidMesh" &&
                    package.ClassName(item) == "SkeletalMesh");
                CheckFlightAnimations(CreateCopy("Flight fixture", riderMesh));
                CheckMatchCheckpoint(CreateCopy("Match fixture", riderMesh));

                var characterMesh = Array.Find(package.Exports, item => item.Name == "skharryMesh" &&
                    package.ClassName(item) == "SkeletalMesh");
                var character = CreateCopy("Bone channel", characterMesh);
                var restored = CreateCopy("Restored bone channel", characterMesh);
                CheckTransformation(CreateCopy("Transformation", characterMesh), package);
                authored.SetValue(character, true);
                authored.SetValue(restored, true);
                var data = SkeletalModel.Read(package, characterMesh);
                var bank = ModelAnimations.Read(package, package.Exports[data.Animation - 1]);
                CheckSpawnedSheetBinding(package);
                CheckFordBinding(package);
                CheckCreatureClips(package);
                var channelType = modelType.Assembly.GetType("Hp2.Models.CutsceneBoneAnimation");
                var seek = channelType.GetMethod("Seek", BindingFlags.Instance | BindingFlags.NonPublic);
                string bone = character.Bones[0].name;
                foreach (var clip in bank.Sequences.Keys)
                {
                    string alias = clip.Replace("_", "");
                    if (clip == alias || bank.Sequences.ContainsKey(alias) || !character.HasSequence(alias)) continue;
                    Require(character.PlayBoneSequence(bone, alias, true, 1.4f, .3f, null, saveWithActor: true),
                        "A resolved alias failed in the bone channel");
                    seek.Invoke(character.GetComponent(channelType), new object[] { bone, .15f });
                    restored.RestoreCheckpoint(character.CaptureCheckpoint());
                    SamePose(character, restored, "Restored bone channel during blend");
                    seek.Invoke(character.GetComponent(channelType), new object[] { bone, .7f });
                    restored.RestoreCheckpoint(character.CaptureCheckpoint());
                    SamePose(character, restored, "Restored bone channel during playback");
                    CheckOwnedBoneChannel(character, restored);
                    return;
                }
                throw new InvalidDataException("Fixture bank has no usable bone sequence alias");
            }
            finally { UnityEngine.Object.Destroy(group); }
        }

        private static void CheckSpawnedSheetBinding(UnrealPackage models)
        {
            var classes = UnrealPackage.Open(Path.Combine(Path.GetDirectoryName(models.Path), "hgame.u"));
            var catalog = new ClassModelCatalog(classes, models);
            Require(catalog.TryFind("SpongifySheet", out var mesh) && mesh.Name == "skSpongifyRugMesh",
                "Spawned sheet did not resolve its original mesh");
            var descriptor = SkeletalModel.Read(models, mesh);
            var clips = ModelAnimations.Read(models, models.Exports[descriptor.Animation - 1]);
            var defaultsType = typeof(CharacterModel).Assembly.GetType("Hp2.Models.PlacedModelDefaults");
            var defaults = Activator.CreateInstance(defaultsType, new object[] { new[] { classes, models } });
            var settings = defaultsType.GetMethod("Get", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(defaults, new object[] { "HGame", "SpongifySheet" });
            string sequence = (string)settings.GetType().GetField("AnimSequence").GetValue(settings);
            if (string.IsNullOrEmpty(sequence) || sequence == "None") sequence = "Idle";
            Require(clips.Sequences.ContainsKey(sequence), "Spawned sheet's loop is missing from its original bank");
        }

        private static void CheckFordBinding(UnrealPackage models)
        {
            string system = Path.GetDirectoryName(models.Path);
            var map = UnrealPackage.Open(Path.Combine(system, "../Maps/Adv1Willow.unr"));
            var placed = Array.Find(map.Exports, item => item.Name == "FordAngliaDamagedLow1");
            Require(placed != null && ActorProperties.Read(map, placed).CutName == "FordCar",
                "The placed damaged car did not resolve the script's alias");
            var game = UnrealPackage.Open(Path.Combine(system, "hgame.u"));
            var props = UnrealPackage.Open(Path.Combine(system, "HProps.u"));
            var catalog = new ClassModelCatalog(game, props);
            Require(catalog.TryFind(map.ClassName(placed), out var mesh) && mesh.Name == "skFordAngliaDamagedLowMesh",
                "The placed Ford resolved the wrong animation mesh");
            var data = SkeletalModel.Read(props, mesh);
            var clips = ModelAnimations.Read(props, props.Exports[data.Animation - 1]).Sequences;
            Require(clips.Count == 1 && clips["All"].Frames == 1,
                "The placed Ford's bank should contain the authored single-frame pose");
        }

        private static void CheckOwnedBoneChannel(CharacterModel source, CharacterModel restored)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            const string bone = "bip01 Spine1";
            const string clip = "throw";
            var type = typeof(CharacterModel).Assembly.GetType("Hp2.Models.CutsceneBoneAnimation");
            var seek = type.GetMethod("Seek", members);
            Require(source.PlayBoneSequence(bone, clip, false, 1.5f, 0f, null),
                "Could not start the throw overlay");
            var channels = source.GetComponent(type);
            seek.Invoke(channels, new object[] { bone, .21f });
            var state = type.GetMethod("CaptureOwnedChannel", members).Invoke(channels, new object[] { bone, clip });
            int completed = 0;
            Action done = () => completed++;
            var restore = typeof(CharacterModel).GetMethod("RestoreOwnedBoneSequence", members);
            Require(state != null && (bool)restore.Invoke(restored, new[] { state, (object)done }),
                "The owner could not restore its active bone channel");
            SamePose(source, restored, "Restored the throw overlay at its saved phase");
            seek.Invoke(restored.GetComponent(type), new object[] { bone, 2f });
            seek.Invoke(restored.GetComponent(type), new object[] { bone, 3f });
            Require(completed == 1, "The restored throw must complete exactly once");
        }

        private static void CheckSpeechAnimation(CharacterModel speaker)
        {
            var speech = typeof(CutsceneDirector).GetMethod("SpeechAnimation", BindingFlags.Static | BindingFlags.NonPublic);
            var playing = typeof(CharacterModel).GetMethod("IsPlayingSequence", BindingFlags.Instance | BindingFlags.NonPublic);
            bool active = true;
            Func<bool> speaking = () => active;
            var stages = (IEnumerator)speech.Invoke(null, new object[] { speaker, speaking, "Open", "Start", "Open" });
            Require(stages.MoveNext(), "Speech ended before its start animation");
            speaker.AdvancePlayback(20f);
            Require(stages.MoveNext() && (bool)playing.Invoke(speaker, new object[] { "Start" }),
                "The speech loop was interrupted by idle");
            active = false;
            Require(!stages.MoveNext() && (bool)playing.Invoke(speaker, new object[] { "Open" }),
                "The speech end animation did not play");
        }

        private static void CheckEctoplasmLoop(CharacterModel art)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(CharacterModel).Assembly.GetType("Hp2.Spells.EctoplasmTargets");
            var blob = art.transform.parent.gameObject.AddComponent(type);
            type.GetField("art", members).SetValue(blob, art);
            type.GetField("unitScale", members).SetValue(blob, Vector3.one);
            type.GetField("spec", members).SetValue(blob, new ActorProperties { AnimSequence = "Idle" });
            var change = type.GetMethod("Change", members);
            int before = art.PlaybackVersion;
            change.Invoke(blob, new object[] { true });
            int visible = art.PlaybackVersion;
            Require(visible > before, "Ectoplasm did not start its assigned loop when shown");
            change.Invoke(blob, new object[] { false });
            type.GetMethod("RestoreCheckpoint").Invoke(blob,
                new object[] { "{\"showing\":false,\"changing\":true,\"size\":0.4}" });
            Require(art.PlaybackVersion == visible && art.gameObject.activeSelf &&
                Mathf.Approximately(art.transform.localScale.x, .4f),
                "Restoring a shrinking obstacle restarted its loop or lost its scale");
        }

        private static void CheckSnailRecovery(CharacterModel model)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(CharacterModel).Assembly.GetType("Hp2.Spells.PlacedSpellTargets");
            var target = model.transform.parent.gameObject.AddComponent(type);
            type.GetField("model", members).SetValue(target, model);
            type.GetField("reaction", members).SetValue(target, Enum.Parse(type.GetNestedType("Reaction",
                BindingFlags.NonPublic), "Snail"));
            Require(model.PlaySequence("spin"), "Snail spin is missing");
            model.AdvancePlayback(1f);
            model.RestoreCheckpoint(model.CaptureCheckpoint());
            int version = model.PlaybackVersion;
            var resume = (IEnumerator)type.GetMethod("ResumeRecovery", members).Invoke(target, null);
            resume.MoveNext();
            resume.MoveNext();
            Require(model.PlaybackVersion == version, "Resuming the creature restarted the spin");
            model.AdvancePlayback(4f);
            var playing = typeof(CharacterModel).GetMethod("IsPlayingSequence", members);
            Require((bool)playing.Invoke(model, new object[] { "Stunned" }),
                "The restored spin did not lead to the stunned loop");
        }

        private static void CheckMushroomAttack(CharacterModel model, Transform nearby, UnrealPackage package)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(CharacterModel).Assembly.GetType("Hp2.Spells.HorklumpsPoison");
            var host = model.transform.parent;
            host.position = nearby.position + Vector3.up * 3f;
            var mushroom = host.gameObject.AddComponent(type);
            type.GetField("model", members).SetValue(mushroom, model);
            type.GetField("harry", members).SetValue(mushroom, nearby);
            type.GetField("triggerDistance", members).SetValue(mushroom, 2f);
            type.GetField("nextCloud", members).SetValue(mushroom, Time.time + 10f);
            var update = type.GetMethod("Update", members);
            var activeOneShot = typeof(CharacterModel).GetProperty("ActiveOneShot", members);
            update.Invoke(mushroom, null);
            Require(activeOneShot.GetValue(model) == null, "The mushroom attacked a player outside its range");
            host.position = nearby.position + Vector3.up;
            type.GetField("nextDecision", members).SetValue(mushroom, Time.time);
            update.Invoke(mushroom, null);
            Require(string.Equals((string)activeOneShot.GetValue(model), "attack", StringComparison.OrdinalIgnoreCase),
                "The mushroom did not start its attack clip inside the range");
            int version = model.PlaybackVersion;
            type.GetField("nextDecision", members).SetValue(mushroom, Time.time);
            update.Invoke(mushroom, null);
            Require(model.PlaybackVersion == version, "The mushroom interrupted its attack on the next update");

            type.GetField("models", members).SetValue(mushroom, package);
            Require((bool)type.GetMethod("CreatePieces", members).Invoke(mushroom, null),
                "Failed to create mushroom replacement pieces");
            var stem = (CharacterModel)type.GetField("stem", members).GetValue(mushroom);
            var head = (CharacterModel)type.GetField("head", members).GetValue(mushroom);
            stem.AdvancePlayback(.25f);
            Vector3 position = head.transform.parent.position;
            var checkpoint = type.GetMethod("CaptureCheckpoint").Invoke(mushroom, null);
            stem.AdvancePlayback(2f);
            head.transform.parent.position += Vector3.up;
            type.GetMethod("RestoreCheckpoint").Invoke(mushroom, new[] { checkpoint });
            Require((string)activeOneShot.GetValue(stem) == "Die" && !model.Renderer.enabled &&
                head.transform.parent.position == position, "The cut mushroom did not restore its pieces");
        }

        private static void CheckTransformation(CharacterModel model, UnrealPackage models)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var actor = model.transform.parent.gameObject;
            var visual = actor.AddComponent<PlayableHarryVisual>();
            typeof(PlayableHarryVisual).GetField("model", members).SetValue(visual, model);
            typeof(PlayableHarryVisual).GetField("meshSource", members).SetValue(visual, models);
            var campaign = new CampaignState(Path.Combine(Path.GetDirectoryName(models.Path), "FrontEnd.ini"));
            var type = typeof(CharacterModel).Assembly.GetType("Hp2.Preview.HarryTransformation");
            var transformation = actor.AddComponent(type);
            type.GetField("player", members).SetValue(transformation, visual);
            type.GetField("campaign", members).SetValue(transformation, campaign);
            var restore = type.GetMethod("RestoreCheckpoint");
            restore.Invoke(transformation,
                new object[] { "{\"shown\":false,\"target\":true,\"waiting\":true,\"remaining\":10}" });
            Require(model.PlaySequence("Idle", true), "The transformation fixture lacks its idle clip");
            int version = model.PlaybackVersion;
            var update = type.GetMethod("Update", members);
            update.Invoke(transformation, null);
            Require(campaign.IsGoyle && model.Renderer.sharedMesh.name == "skharryMesh",
                "Loading a pending transformation changed the model before its effect finished");
            type.GetField("changeAt", members).SetValue(transformation, Time.time);
            update.Invoke(transformation, null);
            Require(model.Renderer.sharedMesh.name == "skGoyleMesh" && model.PlaybackVersion == version,
                "The restored transformation did not swap the model while keeping the clip active");
        }

        private static void CheckFrogMotion(UnrealPackage models, Transform fixture)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var props = UnrealPackage.Open(Path.Combine(Path.GetDirectoryName(models.Path), "HProps.u"));
            var mesh = Array.Find(props.Exports, item => item.Name == "skChocolateFrogMesh");
            var actor = new GameObject("Frog fixture").transform;
            actor.SetParent(fixture);
            var model = CharacterModel.Create(props, mesh, actor);
            var type = typeof(CharacterModel).Assembly.GetType("Hp2.Spells.ChocolateFrogMotion");
            var spec = new ActorProperties();
            typeof(ActorProperties).GetField("FrogJumpSeconds", members).SetValue(spec, 1f);
            var frog = type.GetMethod("Install", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { actor, model, spec, null, null, true });
            var phase = type.GetNestedType("Phase", BindingFlags.NonPublic);
            type.GetMethod("Play", members).Invoke(frog, new[] { Enum.Parse(phase, "Crouch") });
            string saved = (string)type.GetMethod("CaptureCheckpoint").Invoke(frog, null);
            type.GetMethod("Play", members).Invoke(frog, new[] { Enum.Parse(phase, "Croak") });
            type.GetMethod("RestoreCheckpoint").Invoke(frog, new object[] { saved });
            type.GetField("nextAt", members).SetValue(frog, Time.time);
            type.GetMethod("Update", members).Invoke(frog, null);
            var playing = typeof(CharacterModel).GetProperty("ActiveOneShot", members);
            Require((string)playing.GetValue(model) == "hop2", "The restored crouch did not advance to the hop");
            type.GetMethod("RestoreCheckpoint").Invoke(frog, new object[] {
                "{\"phase\":3,\"hopping\":true,\"hopElapsed\":0.5,\"remaining\":0.5,\"to\":{\"x\":2}}"
            });
            type.GetMethod("Update", members).Invoke(frog, null);
            Require(Vector3.Distance(actor.position, Vector3.right - Physics.gravity / 8f) < .001f,
                "The restored hop did not continue from the middle of its arc");
            var evade = type.GetMethod("TryEvasionDirection", BindingFlags.Static | BindingFlags.NonPublic);
            var args = new object[] { new Vector3(.4f, 0f, 1f), Vector3.forward, Vector3.zero };
            Require((bool)evade.Invoke(null, args) && (Vector3)args[2] == Vector3.right,
                "A frog in the path should move sideways");
            args[1] = Vector3.back;
            Require(!(bool)evade.Invoke(null, args), "A departing player should leave the current frog motion alone");
        }

        private static void CheckSpawnerResume(CharacterModel model)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var assembly = typeof(CharacterModel).Assembly;
            var type = assembly.GetType("Hp2.Spells.GenericSpellSpawner");
            var spawner = model.transform.parent.gameObject.AddComponent(type);
            var data = assembly.GetType("Hp2.Actors.GenericSpawnerData");
            var spec = Activator.CreateInstance(data, true);
            data.GetField("Opening", members).SetValue(spec, "Open");
            type.GetField("spec", members).SetValue(spawner, spec);
            type.GetField("model", members).SetValue(spawner, model);
            type.GetField("phase", members).SetValue(spawner,
                Enum.Parse(type.GetNestedType("Phase", BindingFlags.NonPublic), "Ejecting"));
            Require(model.SetIdle("Start"), "Could not set the container's pre-restore pose");
            int version = model.PlaybackVersion;
            var resume = (IEnumerator)type.GetMethod("ResumeOpening", members).Invoke(spawner, null);
            Require(resume.MoveNext() && resume.Current == null && model.PlaybackVersion == version,
                "The spawner ejected an item before its child pose was restored");
            Require(resume.MoveNext() && resume.Current is IEnumerator, "The saved ejection did not resume");
            var playing = typeof(CharacterModel).GetMethod("IsPlayingSequence", members);
            var active = typeof(CharacterModel).GetProperty("ActiveOneShot", members);
            Require((bool)playing.Invoke(model, new object[] { "Open" }) && active.GetValue(model) == null,
                "A legacy ejection did not restore the held opening pose");
        }

        private static void CheckHealthPickup(UnrealPackage models)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            string ini = Path.Combine(Path.GetDirectoryName(models.Path), "FrontEnd.ini");
            var campaign = new CampaignState(ini);
            var type = typeof(CampaignState);
            var health = type.GetProperty("Health");
            health.SetValue(campaign, 75);
            var collect = type.GetMethod("PickUpHealth", members);
            var pickup = new object[] { "Fixture/Health", 40 };
            Require((bool)collect.Invoke(campaign, pickup) && campaign.Health == 100,
                "A health pickup did not apply its increment and respect the health limit");
            var keys = type.GetProperty("HealthPickups", members).GetValue(campaign);
            var restored = new CampaignState(ini);
            health.SetValue(restored, 65);
            type.GetMethod("RestoreHealthPickups", members).Invoke(restored, new[] { keys });
            Require(!(bool)collect.Invoke(restored, pickup) && restored.Health == 65,
                "A previously collected health item granted a second reward after loading");
        }

        private static void CheckBasiliskHiddenPose(CharacterModel model)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var boss = model.transform.parent;
            var type = typeof(CharacterModel).Assembly.GetType("Hp2.Spells.BasiliskEncounter");
            var encounter = (Behaviour)boss.gameObject.AddComponent(type);
            encounter.enabled = false;
            type.GetField("boss", members).SetValue(encounter, boss);
            type.GetField("model", members).SetValue(encounter, model);
            Require(model.PlaySequence("OutHole"), "The basilisk fixture could not start an active clip");
            Require((bool)type.GetMethod("CutsceneHide", members).Invoke(encounter, new object[] { "Basilisk" }),
                "The hidden state was not accepted");
            var playing = typeof(CharacterModel).GetMethod("IsPlayingSequence", members);
            var active = typeof(CharacterModel).GetProperty("ActiveOneShot", members);
            Require(!model.Renderer.enabled && (bool)playing.Invoke(model, new object[] { "birth" }) &&
                active.GetValue(model) == null, "The hidden state did not hold the opening pose");
        }

        private static void CheckPixieReaction(CharacterModel model)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(CharacterModel).Assembly.GetType("Hp2.Spells.PixieAI");
            var pixie = model.transform.parent.gameObject.AddComponent(type);
            type.GetField("model", members).SetValue(pixie, model);
            type.GetField("tagName", members).SetValue(pixie, "Release");
            type.GetField("hitsLeft", members).SetValue(pixie, 2);
            var receive = type.GetMethod("Receive", members);
            Require(!(bool)receive.Invoke(pixie, new object[] { "Other" }) &&
                (bool)receive.Invoke(pixie, new object[] { "Release" }), "The pixie ignored its waiting tag");
            var hit = type.GetMethod("Hit", members);
            Require((bool)hit.Invoke(pixie, null) && !(bool)hit.Invoke(pixie, null), "Stun accepted a repeated hit");
            var playing = typeof(CharacterModel).GetMethod("IsPlayingSequence", members);
            Require((bool)playing.Invoke(model, new object[] { "stun" }), "The first hit skipped the stun animation");
            var advance = type.GetMethod("AdvanceReaction", members);
            var clock = type.GetField("nextStage", members);
            clock.SetValue(pixie, Time.time);
            advance.Invoke(pixie, null);
            clock.SetValue(pixie, Time.time);
            advance.Invoke(pixie, null);
            Require((bool)playing.Invoke(model, new object[] { "Fly" }) && (bool)hit.Invoke(pixie, null) &&
                (bool)playing.Invoke(model, new object[] { "stunspin" }), "The pixie did not recover then start its falling spin");
        }

        private static void CheckGnomeRecovery(CharacterModel model)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(CharacterModel).Assembly.GetType("Hp2.Spells.GnomeAI");
            var gnome = model.transform.parent.gameObject.AddComponent(type);
            type.GetField("model", members).SetValue(gnome, model);
            Require(model.PlaySequence("downbreath", true), "The gnome fixture lacks its rest cycle");
            type.GetMethod("RestoreCheckpoint").Invoke(gnome,
                new object[] { "{\"knocked\":true,\"stage\":1,\"lives\":1,\"knockWait\":2}" });
            var update = type.GetMethod("UpdateKnocked", members);
            int version = model.PlaybackVersion;
            update.Invoke(gnome, null);
            Require(model.PlaybackVersion == version, "Restoring a gnome restarted its resting clip");
            type.GetField("knockAt", members).SetValue(gnome, Time.time);
            update.Invoke(gnome, null);
            var active = typeof(CharacterModel).GetProperty("ActiveOneShot", members);
            Require(string.Equals((string)active.GetValue(model), "downdizzy", StringComparison.OrdinalIgnoreCase),
                "The restored gnome skipped its next recovery stage");
        }

        private static void CheckPlantStun(CharacterModel model)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(CharacterModel).Assembly.GetType("Hp2.Spells.TentaculaMotion");
            var plant = model.transform.parent.gameObject.AddComponent(type);
            type.GetField("model", members).SetValue(plant, model);
            Require(model.SetIdle("idlemad") && (bool)type.GetMethod("Stun", members).Invoke(plant, null),
                "Could not start the plant's stun");
            var playing = typeof(CharacterModel).GetMethod("IsLoopingSequence", members);
            Require((bool)playing.Invoke(model, new object[] { "Idle" }), "The stun did not select the quiet pose");
            var saved = type.GetMethod("CaptureCheckpoint").Invoke(plant, null);
            type.GetMethod("RestoreCheckpoint").Invoke(plant, new[] { saved });
            var update = type.GetMethod("Update", members);
            update.Invoke(plant, null);
            Require((bool)playing.Invoke(model, new object[] { "Idle" }), "The plant recovered before its saved timer expired");
            type.GetField("stunUntil", members).SetValue(plant, Time.time);
            update.Invoke(plant, null);
            Require((bool)playing.Invoke(model, new object[] { "idlemad" }), "The plant did not return to its idle loop");
        }

        private static void CheckFlightAnimations(CharacterModel model)
        {
            var type = typeof(CutsceneDirector).Assembly.GetType("Hp2.Cutscenes.SnitchLesson");
            var update = type.GetMethod("UpdateFlightLoop", BindingFlags.Static | BindingFlags.NonPublic);
            var looping = typeof(CharacterModel).GetMethod("IsLoopingSequence", BindingFlags.Instance | BindingFlags.NonPublic);
            Require(model.PlaySequence("Bump", holdAtEnd: true), "The impact animation is missing");
            int version = model.PlaybackVersion;
            update.Invoke(null, new object[] { model, 0f, 500f, 0f, true });
            Require(model.PlaybackVersion == version, "Reaching interrupted the impact animation");
            model.AdvancePlayback(2f);
            update.Invoke(null, new object[] { model, 0f, 500f, 0f, true });
            Require((bool)looping.Invoke(model, new object[] { "GrabAttemptRight" }), "Reaching did not resume after impact");
            update.Invoke(null, new object[] { model, -.2f, 500f, 0f, false });
            Require((bool)looping.Invoke(model, new object[] { "Dive" }), "The flight did not switch to the descent loop");
            version = model.PlaybackVersion;
            update.Invoke(null, new object[] { model, -.2f, 500f, 0f, false });
            Require(model.PlaybackVersion == version, "The flight loop restarted during continuous descent");
            var updateBank = type.GetMethod("UpdateBank", BindingFlags.Static | BindingFlags.NonPublic);
            var bank = (float)updateBank.Invoke(null, new object[] { 0f, Vector3.forward, Vector3.right, .25f });
            update.Invoke(null, new object[] { model, 0f, 500f, bank, false });
            Require((bool)looping.Invoke(model, new object[] { "Turn_Right" }), "The right turn did not select the right bank loop");
        }

        private static void CheckMatchCheckpoint(CharacterModel model)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var fixture = model.transform.parent.gameObject;
            var registry = fixture.AddComponent<CutActorRegistry>();
            var bind = typeof(CutActorRegistry).GetMethod("Bind", members);
            bind.Invoke(registry, new object[] { "Harry", model });
            bind.Invoke(registry, new object[] { "Snitch", model });
            fixture.AddComponent<Hp2.Preview.PreviewMovement>();
            fixture.AddComponent<Hp2.Preview.StandardFollowCamera>();
            var type = typeof(CutsceneDirector).Assembly.GetType("Hp2.Cutscenes.SnitchLesson");
            var match = (Behaviour)fixture.AddComponent(type);
            match.enabled = false;
            var knots = new List<ActorProperties> { new ActorProperties(), new ActorProperties { Position = Vector3.right * 40f } };
            var path = typeof(CutsceneSpline).GetMethod("Linear", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { knots, 1f });
            type.GetField("stadiumPath", members).SetValue(match, path);
            type.GetMethod("RestoreCheckpoint").Invoke(match,
                new object[] { "{\"phase\":1,\"pathTime\":8,\"nextScore\":3,\"gryffScore\":20," +
                    "\"cameraRotation\":{\"w\":1},\"shownSnitchScale\":{\"x\":1,\"y\":1,\"z\":1}}" });
            Require((float)type.GetField("pathTime", members).GetValue(match) == 8f &&
                (int)type.GetField("gryffScore", members).GetValue(match) == 20 &&
                Mathf.Abs((float)type.GetField("nextScore", members).GetValue(match) - Time.time - 3f) < .01f,
                "The match checkpoint lost progress, score, or the next scoring deadline");
        }

        private static void CheckCreatureClips(UnrealPackage models)
        {
            ModelAnimations Clips(string name)
            {
                var mesh = Array.Find(models.Exports, item => item.Name == name);
                var data = SkeletalModel.Read(models, mesh);
                return ModelAnimations.Read(models, models.Exports[data.Animation - 1]);
            }
            var gnome = typeof(CharacterModel).Assembly.GetType("Hp2.Spells.GnomeAI");
            var movement = gnome.GetMethod("MovementClip", BindingFlags.Static | BindingFlags.NonPublic);
            string Select(bool moving, bool carrying) => (string)movement.Invoke(null, new object[] { moving, carrying });
            var gnomeClips = Clips("skgnomeMesh").Sequences;
            Require(Select(true, true) == "runcarryobject" && Select(false, true) == "idlecarryobject" &&
                gnomeClips.ContainsKey(Select(false, false)) && gnomeClips.ContainsKey("GetUp"),
                "A gnome animation selected a clip other than the original movement or recovery clip");
            var pixieClips = Clips("skcornishpixieMesh").Sequences;
            Require(pixieClips["Fly"].Frames > 1 && pixieClips["Attack"].Frames > 1,
                "The flying actor's original bank lacked its flight or attack animation");
            var limbClips = Clips("skvenomous2Mesh").Sequences;
            foreach (string clip in new[] { "Idle", "attack", "stun", "Stunned", "wake", "Die", "twitch" })
                Require(limbClips.TryGetValue(clip, out var sequence) && sequence.Frames > 0,
                    "The limb's animation bank is missing " + clip);
            Require(Clips("skhorklumpsStemMesh").Sequences["Die"].Frames > 1 &&
                Clips("skhorklumpsHeadMesh").Sequences.ContainsKey("idlehead"),
                "The mushroom replacement meshes are missing their animations");
            var bowtruckleClips = Clips("skBowtruckleMesh").Sequences;
            foreach (string clip in new[] { "Idle", "Walk", "walkexcited", "Attack", "Taunt", "React" })
                Require(bowtruckleClips.ContainsKey(clip), "The Bowtruckle's animation bank is missing " + clip);
        }

        private static void CheckPendingCue(GameObject fixture, CharacterModel model)
        {
            const BindingFlags instanceMembers = BindingFlags.Instance | BindingFlags.NonPublic;
            var registry = fixture.AddComponent<CutActorRegistry>();
            typeof(CutActorRegistry).GetMethod("Bind", instanceMembers).Invoke(registry, new object[] { "Fixture", model });
            var director = fixture.AddComponent<CutsceneDirector>();
            director.enabled = false;
            var type = typeof(CutsceneDirector);
            type.GetField("characters", instanceMembers).SetValue(director, registry);
            var sceneType = type.GetNestedType("Instance", BindingFlags.NonPublic);
            var animationType = type.GetNestedType("PendingAnimation", BindingFlags.NonPublic);
            var scene = Activator.CreateInstance(sceneType, true);
            var cues = (HashSet<string>)sceneType.GetField("Cues").GetValue(scene);
            var pending = (IList)sceneType.GetField("PendingAnimations").GetValue(scene);
            var advance = type.GetMethod("AdvancePendingAnimations", instanceMembers);

            Require(model.PlaySequence("Open", holdAtEnd: true), "Could not start the cue fixture");
            pending.Add(JsonUtility.FromJson("{\"actor\":\"Fixture\",\"clip\":\"Open\",\"cue\":\"Done\",\"track\":-1}",
                animationType));
            advance.Invoke(director, new[] { scene });
            Require(pending.Count == 1 && !cues.Contains("Done"), "Restored cue did not wait for its clip");
            model.AdvancePlayback(20f);
            advance.Invoke(director, new[] { scene });
            Require(pending.Count == 0 && cues.Contains("Done"), "Restored cue was lost at completion");

            Require(model.PlaySequence("Open"), "Could not replay the cue fixture");
            pending.Add(JsonUtility.FromJson("{\"actor\":\"Fixture\",\"clip\":\"Open\",\"cue\":\"Interrupted\",\"track\":-1}",
                animationType));
            advance.Invoke(director, new[] { scene });
            Require(model.PlaySequence("Open"), "Could not interrupt the bound clip with a new play");
            advance.Invoke(director, new[] { scene });
            Require(pending.Count == 0 && cues.Contains("Interrupted"), "Interrupted playback held the previous wait");
        }

        private static void CheckKeyTimes()
        {
            var mover = typeof(CharacterModel).Assembly.GetType("Hp2.Preview.ToggleMover");
            var advance = mover.GetMethod("AdvanceAcrossKeys", BindingFlags.Static | BindingFlags.NonPublic);
            var times = new[] { 2f, 4f, 6f, 0f };
            float Step(float from, int target, float time, int closingFrom) =>
                (float)advance.Invoke(null, new object[] { from, target, time, 1f, times, closingFrom });
            Require(Mathf.Approximately(Step(0, 2, 3, 0), 1.25f), "Opening crossed a key at the wrong time");
            Require(Mathf.Approximately(Step(2, 0, 7, 2), .5f), "Closing used the wrong times");
            Require(Mathf.Approximately(Step(2, 3, 6, 0), 3), "Last timed segment did not finish");
        }

        private static void CheckMoverControl()
        {
            var fixture = new GameObject("Controlled mover fixture");
            try
            {
                const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(CharacterModel).Assembly.GetType("Hp2.Preview.ToggleMover");
                var actor = new GameObject("Controlled mover");
                actor.transform.SetParent(fixture.transform, false);
                var mover = actor.AddComponent(type);
                var sources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                type.GetField("controlSources", fields).SetValue(mover, sources);
                type.GetField("lastKey", fields).SetValue(mover, 2);
                var target = type.GetField("targetKey", fields);
                var trigger = type.GetMethod("Trigger");
                var release = type.GetMethod("Release");
                trigger.Invoke(mover, new object[] { "Left" });
                Require((int)target.GetValue(mover) == 2, "A touch did not open a controlled mover");
                trigger.Invoke(mover, new object[] { "Right" });
                trigger.Invoke(mover, new object[] { "Left" });
                string checkpoint = (string)type.GetMethod("CaptureCheckpoint").Invoke(mover, null);
                sources.Clear();
                type.GetMethod("RestoreCheckpoint").Invoke(mover, new object[] { checkpoint });
                release.Invoke(mover, new object[] { "LEFT" });
                Require((int)target.GetValue(mover) == 2, "The first release closed a mover with another active touch");
                release.Invoke(mover, new object[] { "Right" });
                Require((int)target.GetValue(mover) == 0, "The last release did not close the restored mover");
            }
            finally { UnityEngine.Object.DestroyImmediate(fixture); }
        }

        private static void CheckPathResume()
        {
            var actor = new GameObject("Path fixture");
            try
            {
                const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(CutsceneDirector).Assembly.GetType("Hp2.Cutscenes.CutsceneActorPaths");
                var paths = Activator.CreateInstance(type, new object[] { null });
                var advance = type.GetMethod("Advance");
                advance.Invoke(paths, new object[] { 20d });
                Vector3 end = Vector3.right * 8f;
                var args = new object[] { actor.transform, end, Quaternion.identity,
                    new[] { "Fixture", "FlyTo", "End", "time=4", "linear" }, 0 };
                Require((bool)type.GetMethod("FlyTo").Invoke(paths, args), "Could not start timed movement");
                advance.Invoke(paths, new object[] { 21.5d });
                var state = type.GetMethod("Capture", members).Invoke(paths, null);
                var restored = Activator.CreateInstance(type, new object[] { null });
                Func<string, Transform> find = name => name == "Fixture" ? actor.transform : null;
                var decoded = JsonUtility.FromJson(JsonUtility.ToJson(state), state.GetType());
                type.GetMethod("Restore", members).Invoke(restored, new[] { decoded, (object)find, 90d });
                advance.Invoke(restored, new object[] { 91.5d });
                Require(Mathf.Approximately(actor.transform.position.x, 6f), "The saved flight restarted at its origin");
                advance.Invoke(restored, new object[] { 92.5d });
                Require(actor.transform.position == end && !(bool)type.GetMethod("IsActive", members)
                    .Invoke(restored, new[] { args[4] }), "The restored flight did not finish at its original destination");
            }
            finally { UnityEngine.Object.DestroyImmediate(actor); }
        }

        private static void CheckWalkAndTurnResume(GameObject fixture, CharacterModel model)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var registry = fixture.GetComponent<CutActorRegistry>();
            var assembly = typeof(CutsceneDirector).Assembly;
            var actor = model.transform.parent;
            actor.position = Vector3.right * 4f;
            var walking = assembly.GetType("Hp2.Cutscenes.CutsceneWalking");
            var walk = Activator.CreateInstance(walking, new object[] { null, null, registry, fixture.transform });
            string route = "{\"motions\":[{\"ActorName\":\"Fixture\",\"Id\":1,\"Next\":1,\"Speed\":2,\"SegmentTime\":2," +
                "\"Waypoints\":[{\"x\":2,\"y\":0,\"z\":0},{\"x\":8,\"y\":0,\"z\":0}]}]}";
            var path = JsonUtility.FromJson(route, walking.GetNestedType("Snapshot", BindingFlags.NonPublic));
            walking.GetMethod("Restore", members).Invoke(walk, new[] { path, (object)100d });
            Require((bool)walking.GetMethod("IsActive", members).Invoke(walk, new object[] { 1 }),
                "The walk checkpoint did not bind its actor and remaining waypoints");
            walking.GetMethod("Advance").Invoke(walk, new object[] { 101d });
            Require(Mathf.Approximately(actor.position.x, 6f),
                "The restored walk did not continue its current segment. Position was " + actor.position);
            walking.GetMethod("Advance").Invoke(walk, new object[] { 102d });
            Require(Mathf.Approximately(actor.position.x, 8f), "The restored walk did not reach the final waypoint");

            actor.rotation = Quaternion.Euler(0f, 45f, 0f);
            var facing = assembly.GetType("Hp2.Cutscenes.CutsceneFacing");
            var turn = Activator.CreateInstance(facing, new object[] { null, null, registry });
            var heading = JsonUtility.FromJson("{\"turns\":[{\"ActorName\":\"Fixture\",\"Id\":1,\"Point\":{\"x\":20,\"y\":0,\"z\":0},\"Rate\":30}]}",
                facing.GetNestedType("Snapshot", BindingFlags.NonPublic));
            facing.GetMethod("Restore", members).Invoke(turn, new[] { heading, (object)105d });
            facing.GetMethod("Advance").Invoke(turn, new object[] { 105.5d });
            Require(Mathf.Abs(Mathf.DeltaAngle(actor.eulerAngles.y, 60f)) < .01f,
                "The restored turn lost its progress or rotation rate");
        }

        private static void CheckCameraPathResume()
        {
            var fixture = new GameObject("Camera fixture");
            try
            {
                const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
                fixture.AddComponent<CharacterController>();
                fixture.AddComponent<Camera>();
                var type = typeof(CutsceneDirector).Assembly.GetType("Hp2.Cutscenes.CutsceneCamera");
                var camera = fixture.AddComponent(type);
                Require((bool)type.GetMethod("Capture", members).Invoke(camera, null), "Could not capture the camera");
                var shot = (Camera)type.GetField("shot", members).GetValue(camera);
                shot.aspect = 1f;
                shot.fieldOfView = 60f;
                var moveType = type.GetNestedType("Move", BindingFlags.NonPublic);
                var move = Activator.CreateInstance(moveType, true);
                moveType.GetField("End").SetValue(move, Vector3.right * 8f);
                moveType.GetField("Seconds").SetValue(move, 4f);
                moveType.GetField("Done").SetValue(move, (Action)(() => { }));
                type.GetField("craneMove", members).SetValue(camera, move);
                var zoom = new[] { "BaseCam", "FOV", "Angle=80", "Time=5" };
                Require((bool)type.GetMethod("Command", members).Invoke(camera,
                    new object[] { null, zoom, null, null, (Action)(() => { }), -1, "ZoomDone" }), "Could not start zoom");
                var advance = type.GetMethod("Advance", members);
                advance.Invoke(camera, new object[] { 2d });
                var pose = type.GetMethod("SavePose", members).Invoke(camera, null);
                var decoded = JsonUtility.FromJson(JsonUtility.ToJson(pose), pose.GetType());
                int completed = 0, zoomCompleted = 0;
                Func<int, string, Action> reconnect = (_, cue) => cue == "ZoomDone"
                    ? (Action)(() => zoomCompleted++) : () => completed++;
                type.GetMethod("RestorePose", members).Invoke(camera, new[] { decoded, null, null, 100d, (object)reconnect });
                advance.Invoke(camera, new object[] { 101d });
                Require(Mathf.Approximately(shot.transform.position.x, 7f) && completed == 0,
                    "The camera did not resume the saved easing and wait");
                advance.Invoke(camera, new object[] { 102d });
                Require(Mathf.Approximately(shot.transform.position.x, 8f) && completed == 1,
                    "The restored camera did not complete its movement and signal");
                Require(Mathf.Abs(shot.fieldOfView - 76f) < .01f && zoomCompleted == 0,
                    "The camera zoom lost its phase or fired its signal early");
                advance.Invoke(camera, new object[] { 103d });
                Require(Mathf.Abs(shot.fieldOfView - 80f) < .01f && zoomCompleted == 1,
                    "The restored zoom did not signal completion at its original duration");
            }
            finally { UnityEngine.Object.DestroyImmediate(fixture); }
        }

        private static void CheckFadeResume()
        {
            var fixture = new GameObject("Fade fixture");
            try
            {
                const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(CutsceneDirector).Assembly.GetType("Hp2.Cutscenes.CutsceneCamera");
                var fade = fixture.AddComponent(type);
                var command = new object[] { new[] { "BaseCam", "FadeOut", "Time=4" }, true, 0 };
                Require((bool)type.GetMethod("StartFade", members).Invoke(fade, command), "Could not start screen fade");
                var advance = type.GetMethod("Advance", members);
                advance.Invoke(fade, new object[] { 2d });
                var state = type.GetMethod("CaptureFade", members).Invoke(fade, null);
                var saved = JsonUtility.FromJson(JsonUtility.ToJson(state), state.GetType());
                var restored = fixture.AddComponent(type);
                type.GetMethod("RestoreFade", members).Invoke(restored, new[] { saved, (object)20d });
                var color = type.GetField("fade", members);
                var active = type.GetMethod("IsFadeActive", members);
                advance.Invoke(restored, new object[] { 21d });
                Require(Mathf.Approximately(((Color)color.GetValue(restored)).a, .75f) &&
                    (bool)active.Invoke(restored, new[] { command[2] }), "The restored fade did not retain its phase and wait");
                advance.Invoke(restored, new object[] { 22d });
                Require(Mathf.Approximately(((Color)color.GetValue(restored)).a, 1f) &&
                    !(bool)active.Invoke(restored, new[] { command[2] }), "The fade did not finish at its original deadline");
            }
            finally { UnityEngine.Object.DestroyImmediate(fixture); }
        }

        private static void CheckPickupFlightResume()
        {
            var fixture = new GameObject("Pickup flight fixture");
            try
            {
                const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
                fixture.AddComponent<Camera>();
                var item = new GameObject("Pickup").transform;
                item.SetParent(fixture.transform, false);
                item.position = new Vector3(1f, 0f, 3f);
                var assembly = typeof(CharacterModel).Assembly;
                var type = assembly.GetType("Hp2.Spells.PickupFlight");
                var icon = assembly.GetType("Hp2.Preview.PickupBanner").GetNestedType("Kind", BindingFlags.NonPublic);
                var spec = new ActorProperties { PickupFlyTo = 2, PickupFlyTime = 2f };
                int grants = 0;
                Action complete = () => grants++;
                var attach = type.GetMethod("Attach", BindingFlags.Static | BindingFlags.NonPublic);
                var flight = attach.Invoke(null, new object[] { item, fixture.transform, spec, Enum.Parse(icon, "Card"), complete, true });
                Require((bool)type.GetMethod("Begin", members).Invoke(flight, null), "Could not start the pickup flight");
                var started = type.GetField("started", members);
                started.SetValue(flight, Time.time - 1f);
                var save = type.GetMethod("CaptureCheckpoint").Invoke(flight, null);
                type.GetMethod("RestoreCheckpoint").Invoke(flight, new[] { save });
                var update = type.GetMethod("Update", members);
                update.Invoke(flight, null);
                Require(Mathf.Approximately(item.localScale.x, .625f) && grants == 0,
                    "Restoring the flight skipped its visible phase or granted the item early");
                started.SetValue(flight, Time.time - 3f);
                update.Invoke(flight, null);
                update.Invoke(flight, null);
                Require(grants == 1, "The restored flight must grant the item exactly once");

                string original = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../hp2_orig"));
                var chamber = UnrealPackage.Open(Path.Combine(original, "Maps/Adv12Chamber.unr"));
                var bark = Array.Find(chamber.Exports, export => export.Name == "WiggentreeBark12");
                var barkSpec = new MapLightSettings(chamber).Read(bark);
                var props = UnrealPackage.Open(Path.Combine(original, "System/HProps.u"));
                var mesh = Array.Find(props.Exports, export => export.Name == "skWiggentreeBarkMesh");
                var drop = new GameObject("Ingredient").transform;
                drop.SetParent(fixture.transform, false);
                drop.position = new Vector3(1f, 0f, 3f);
                drop.rotation = Quaternion.Euler(0f, 45f, 0f);
                var artwork = new GameObject("Artwork").transform;
                artwork.SetParent(drop, false);
                artwork.localScale = Vector3.one * .8f;
                CharacterModel.Create(props, mesh, artwork);
                var barkFlight = attach.Invoke(null, new object[] { drop, fixture.transform, barkSpec,
                    Enum.Parse(icon, "Bark"), complete, true });
                Require((bool)type.GetMethod("Begin", members).Invoke(barkFlight, null) &&
                    Mathf.Approximately(artwork.localScale.x, .6f) && drop.localScale == Vector3.one,
                    "The original bark flight must start at DrawScale .6 on the nested artwork");

                var shrink = type.GetMethod("ShrinkHudDrawScale", BindingFlags.Static | BindingFlags.NonPublic);
                float Step(float current) => (float)shrink.Invoke(null, new object[] { current, .1f });
                Require(Mathf.Approximately(Step(.6f), .57f) && Mathf.Approximately(Step(.101f), .1f),
                    "HUD flight must shrink by the original factor and respect the minimum");
                type.GetMethod("SetHudDrawScale", members).Invoke(barkFlight, new object[] { .31f });
                var barkSave = type.GetMethod("CaptureCheckpoint").Invoke(barkFlight, null);
                var orientation = drop.rotation;
                artwork.localScale = Vector3.one;
                drop.rotation = Quaternion.identity;
                type.GetMethod("RestoreCheckpoint").Invoke(barkFlight, new[] { barkSave });
                Require(Mathf.Approximately(artwork.localScale.x, .31f) &&
                    Quaternion.Angle(drop.rotation, orientation) < .01f,
                    "Restoring the HUD flight must keep the current artwork scale and its takeoff orientation");
                update.Invoke(barkFlight, null);
                Require(Quaternion.Angle(drop.rotation, orientation) < .01f && grants == 1,
                    "The HUD flight must hold the pickup orientation and grant only at completion");
            }
            finally { UnityEngine.Object.DestroyImmediate(fixture); }
        }

        private static void CheckBoneAttachment(GameObject fixture, CharacterModel carrier, CharacterModel item)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var registry = fixture.GetComponent<CutActorRegistry>();
            typeof(CutActorRegistry).GetMethod("Bind", members).Invoke(registry, new object[] { "Prop", item });
            var director = fixture.GetComponent<CutsceneDirector>();
            var type = typeof(CutsceneDirector);
            var linkType = type.GetNestedType("BoneAttachment", BindingFlags.NonPublic);
            var link = Activator.CreateInstance(linkType, true);
            var bone = carrier.Bones[0];
            linkType.GetField("carrier").SetValue(link, "Fixture");
            linkType.GetField("item").SetValue(link, "Prop");
            linkType.GetField("bone").SetValue(link, bone.name);
            var itemRoot = item.transform.parent;
            Require((bool)type.GetMethod("AttachToBone", members).Invoke(director, new[] { link, (object)false }) &&
                itemRoot.parent == bone, "The prop did not attach to the requested bone");
            string saved = director.CaptureCheckpoint();
            itemRoot.SetParent(fixture.transform, true);
            ((IDictionary)type.GetField("carriedActors", members).GetValue(director)).Clear();
            director.RestoreCheckpoint(saved);
            Require(itemRoot.parent == bone && itemRoot.localPosition == Vector3.zero &&
                Quaternion.Angle(itemRoot.localRotation, Quaternion.identity) < .01f,
                "The attachment hierarchy was not restored before the prop's pose");
        }

        private static void CheckKeyRotation()
        {
            var keys = typeof(CharacterModel).Assembly.GetType("Hp2.Actors.ElevatorData");
            var wrap = keys.GetMethod("WrapStartRotation", BindingFlags.Static | BindingFlags.NonPublic);
            Vector3 Start(Vector3 basis, Vector3 last, Vector3 first) =>
                (Vector3)wrap.Invoke(null, new object[] { basis + last, last, first });
            var last = new Vector3(-270f, 270f, -10f);
            var first = new Vector3(-90f, 90f, -40f);
            Require(Start(Vector3.zero, last, first) == new Vector3(90f, -90f, -10f),
                "Last-to-first rotation lost the authored direction");
            Require(Start(new Vector3(0f, -25f, 0f), new Vector3(0f, -180f, 0f),
                new Vector3(0f, 30f, 0f)) == new Vector3(0f, 155f, 0f),
                "Rotation spanning opposite signs used the wrong signed start angle");
        }

        private static void CheckBookMotion()
        {
            var books = typeof(CharacterModel).Assembly.GetType("Hp2.Preview.MapSavePoints");
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var offset = books.GetMethod("BookOffset", flags);
            var opacity = books.GetMethod("BookOpacity", flags);
            float phase = Mathf.PI / 12f;
            var rotation = Quaternion.Euler(0f, 90f, 0f);
            Vector3 Sample(float time) => (Vector3)offset.Invoke(null, new object[] { rotation, 2f, time });
            var position = new Vector3(.4f * Mathf.Cos(Mathf.PI / 4f), 2f, 0f);
            Require((Sample(phase) - position).sqrMagnitude < .000001f &&
                (Sample(phase + 2f * Mathf.PI / 3f) - position).sqrMagnitude < .000001f,
                "Book motion took the wrong local path or failed to wrap");
            float Opacity(float remaining, float cooldown) =>
                (float)opacity.Invoke(null, new object[] { remaining, cooldown });
            Require(Mathf.Approximately(Opacity(1f, 4f), .75f) && Opacity(0f, 4f) == 1f && Opacity(0f, 0f) == 1f,
                "Book cooldown fade did not return to full opacity");
        }

        private static void CheckWaitingActorTags()
        {
            var map = UnrealPackage.Open(Path.GetFullPath(
                Path.Combine(Application.dataPath, "../../../hp2_orig/Maps/Adv4Greenhouse.unr")));
            var settings = new MapLightSettings(map);
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var spiderWait = typeof(ActorProperties).GetField("SpiderWait", fields);
            var forwardDistance = typeof(ActorProperties).GetField("SpiderForwardDistance", fields);
            var impWait = typeof(ActorProperties).GetField("ImpWait", fields);
            var actors = new[] { "SpiderLarge0", "SpiderLarge2", "SpiderLarge1" };
            var sources = new[] { "Trigger3", "DiffindoWeb1", "DiffindoWeb2" };
            for (int i = 0; i < actors.Length; i++)
            {
                var actor = Array.Find(map.Exports, item => item.Name == actors[i]);
                var source = Array.Find(map.Exports, item => item.Name == sources[i]);
                var data = settings.Read(actor);
                Require((bool)spiderWait.GetValue(data) && !(bool)impWait.GetValue(data),
                    "A placed actor's wait flag was read as the wrong property");
                Require(Mathf.Approximately((float)forwardDistance.GetValue(data), 64f * .0254f),
                    "The placed actor's entry distance used the wrong units");
                Require(settings.Read(source).Event == data.Tag, "The wait trigger is connected to the wrong actor");
                if (i == 0) CheckForwardStep(data);
            }
        }

        private static void CheckPadMotion()
        {
            var pad = typeof(CharacterModel).Assembly.GetType("Hp2.Spells.SpongifyPads");
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var yaw = typeof(ActorProperties).GetMethod("StepYaw", flags);
            var pulse = pad.GetMethod("StepPulse", flags);
            float Step(float from, float to, float rate, float delta) =>
                (float)yaw.Invoke(null, new object[] { from, to, rate, delta });
            Require(Mathf.Abs(Mathf.DeltaAngle(Step(350f, 10f, 30f, .5f), 5f)) < .003f &&
                Step(350f, 10f, 30f, 1f) == 10f && Step(350f, 10f, 0f, .5f) == 350f &&
                Step(0f, 180f, 30f, .5f) < 0f && Step(180f, 0f, 30f, .5f) > 180f,
                "Pad yaw missed the target or used the long angle across the wrap");
            float Fade(float amount, float scale, float delta) =>
                (float)pulse.Invoke(null, new object[] { amount, scale, delta });
            Require(Mathf.Approximately(Fade(1f, 2f, .25f), .5f) && Fade(.1f, 2f, 1f) == 0f,
                "Pad pulse did not decay in absolute scale units");
        }

        private static void CheckForwardStep(ActorProperties data)
        {
            var fixture = new GameObject("Tagged movement fixture");
            try
            {
                var floor = fixture.AddComponent<BoxCollider>();
                floor.center = new Vector3(0f, -.5f, 0f);
                floor.size = new Vector3(20f, 1f, 20f);
                var player = new GameObject("Player fixture").AddComponent<CharacterController>();
                player.transform.SetParent(fixture.transform);
                player.transform.position = Vector3.back * 8f;
                var body = new GameObject("Moving actor fixture").transform;
                body.SetParent(fixture.transform);
                var type = typeof(CharacterModel).Assembly.GetType("Hp2.Spells.ForestSpiders");
                const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
                var actorSet = fixture.AddComponent(type);
                type.GetField("player", members).SetValue(actorSet, player);
                var actor = type.GetMethod("NewSpider", members).Invoke(actorSet, new object[] { "Fixture", data, body, null });
                var step = type.GetMethod("Advance", members);
                Physics.SyncTransforms();
                step.Invoke(actorSet, new object[] { actor, 2f });
                Require(body.position == Vector3.zero, "The waiting actor moved before the trigger");
                type.GetMethod("Wake", members).Invoke(actorSet, new[] { actor });
                step.Invoke(actorSet, new object[] { actor, 2f });
                Require((body.position - Vector3.forward * (64f * .0254f)).sqrMagnitude < .000001f,
                    "The entry step failed to use the authored heading and stop at the authored distance");
            }
            finally { UnityEngine.Object.Destroy(fixture); }
        }

        private static void SamePose(CharacterModel first, CharacterModel second, string message)
        {
            for (int i = 0; i < first.Bones.Length; i++)
            {
                var a = first.Bones[i];
                var b = second.Bones[i];
                Require((a.localPosition - b.localPosition).sqrMagnitude < .000001f &&
                    Quaternion.Angle(a.localRotation, b.localRotation) < .1f, message);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
    }
}
