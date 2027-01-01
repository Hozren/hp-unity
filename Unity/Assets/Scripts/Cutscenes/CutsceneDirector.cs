using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Dialogue;
using Hp2.Models;
using System.Globalization;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Cutscenes
{
    public sealed partial class CutsceneDirector : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private sealed class Actor
        {
            public string Script;
            public bool TriggerStarts, PlayOnce, Played, Inside;
            public ActorProperties Properties;
            public CutsceneScript Embedded;
            public Instance Running;
        }

        private sealed class Track
        {
            public CutsceneThread Thread;
            public bool WaitingOnSpeech;
            public AudioSource Speech;
            public bool WaitingOnAnimation, AnimationComplete;
            public bool WaitingOnCamera, CameraComplete;
            public string BlockedCommand;
        }

        [Serializable]
        private sealed class PendingAnimation
        {
            public string actor, clip, cue;
            public int track;
            public bool ready;
            [NonSerialized] public CharacterModel Model;
            [NonSerialized] public int Version;

            public bool IsPlaying => Model && !string.IsNullOrEmpty(clip) &&
                Model.PlaybackVersion == Version && Model.ActiveOneShot == clip;
        }

        [Serializable]
        private sealed class PendingMotion
        {
            public int motion, track;
            public string cue;
            public MotionKind kind;
        }

        private enum MotionKind { Path, Walk, Turn, Lead, Fade }

        [Serializable]
        private sealed class BeanReward
        {
            public int remaining, perBean;
            public string cue;
            public double due;
        }

        private sealed class Instance
        {
            public Actor Owner;
            public readonly List<Track> Tracks = new List<Track>();
            public readonly HashSet<string> Cues = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly List<KeyValuePair<AudioSource, string>> PendingCues =
                new List<KeyValuePair<AudioSource, string>>();
            public readonly List<PendingAnimation> PendingAnimations = new List<PendingAnimation>();
            public readonly List<PendingMotion> PendingMotions = new List<PendingMotion>();
            public readonly List<BeanReward> BeanRewards = new List<BeanReward>();
            public int CheckNumber;
            public bool HoldsPlayer;
        }

        private readonly Dictionary<string, List<Actor>> byTag =
            new Dictionary<string, List<Actor>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Track> capturedActors =
            new Dictionary<string, Track>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Transform> scriptedBlockers = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        private CharacterController playerCylinder;
        private static readonly RaycastHit[] syncHits = new RaycastHit[16];
        private float? originalTimeScale;
        [Serializable]
        private sealed class BoneAttachment
        {
            public string carrier, item, bone;
            public bool particles, emitting;
            [NonSerialized] public Transform PreviousParent;
        }
        private readonly Dictionary<string,BoneAttachment> carriedActors =
            new Dictionary<string,BoneAttachment>(StringComparer.OrdinalIgnoreCase);
        public event Action<string, bool> ActorCaptureChanged;
        internal event Action PlayerReleased;
        public void SetMarkPosition(string name, Vector3 position) => marks.SetPosition(name, position);
        private bool campaignTouch;
        private readonly List<Actor> touchActors = new List<Actor>();
        private readonly List<Actor> levelStarts = new List<Actor>();
        private string screenMessage;
        private float messageUntil;
        private DialogueTable menuTexts;

        internal void ShowMessage(string message)
        {
            screenMessage = message;
            messageUntil = Time.time + 4f;
        }

        private void OnGUI()
        {
            if (creditLines != null) { DrawCredits(); return; }
            if (borderFraction > 0f)
            {
                float maxHeight = Screen.height * DialoguePlayback.SubtitleBorderFraction;
                float height = maxHeight * borderFraction;
                var previous = GUI.color;
                GUI.color = Color.black;
                GUI.DrawTexture(new Rect(0, 0, Screen.width, height), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0, Screen.height - height, Screen.width, height), Texture2D.whiteTexture);
                GUI.color = previous;
                // Anchor the text to the full bar so the first 0.25 s of the fade-in
                // does not silently hide the line.
                if (dialogue) dialogue.DrawCutsceneText(maxHeight);
            }
            if (DrawFastForward()) return;
            DrawChallenge();
            if (Time.time < messageUntil && !string.IsNullOrEmpty(screenMessage))
                GUI.Box(new Rect(12, 12, Mathf.Min(Screen.width - 24, 460), 32), screenMessage);
        }
        private readonly Dictionary<string, List<ActorProperties>> viewTriggers =
            new Dictionary<string, List<ActorProperties>>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<ActorProperties> usedViewTriggers = new HashSet<ActorProperties>();
        private double? levelStartTime;
        private Renderer[] openingPlayerRenderers;
        private readonly List<Instance> running = new List<Instance>();
        private readonly Dictionary<string, CutsceneScript> scripts =
            new Dictionary<string, CutsceneScript>(StringComparer.OrdinalIgnoreCase);
        private CutsceneActorPaths actorPaths;
        private CutsceneFacing facing;
        private CutsceneWalking walking;
        private CutsceneLeadActor lead;
        private CutsceneMarks marks;
        private CutsceneCamera cameraRig;
        internal Camera CheckpointShot => cameraRig ? cameraRig.ReadyShot : null;
        private Instance cameraOwner;
        private UnrealPackage cameraMap;
        private CutActorRegistry characters;
        private string dataRoot;
        private Func<string, bool> dispatchTrigger;
        private CampaignState state;
        private DialoguePlayback dialogue;
        internal void BindDialogue(DialoguePlayback playback) => dialogue = playback;
        private PreviewMovement movement;
        private BeanRoomTimer roomTimer;
        private bool RunMatchCondition(string command, HashSet<string> cues)
        {
            var parts = command.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 4 || !parts[0].Equals("If", StringComparison.OrdinalIgnoreCase) ||
                !parts[2].Equals("Cue", StringComparison.OrdinalIgnoreCase)) return false;
            int match = state.QuidditchMatchIndex;
            bool applies;
            switch (parts[1].ToLowerInvariant())
            {
                case "firsttimeplayedmatch": applies = !snitchLesson.PlayedBefore; break;
                case "notfirsttimeplayedmatch": applies = snitchLesson.PlayedBefore; break;
                case "firsttimeplayedopponent": applies = match < 3; break;
                case "secondtimeplayedopponent": applies = match >= 3; break;
                case "wonquidditchcup": applies = snitchLesson.LeagueCupWon; break;
                case "gryffindorwon": applies = snitchLesson.LeagueWon; break;
                case "gryffindorlost": applies = !snitchLesson.LeagueWon; break;
                case "opponentisgryffindor": case "opponentishufflepuff": case "opponentisravenclaw": case "opponentisslytherin":
                    applies = parts[1].Substring(10).Equals(snitchLesson.OpponentHouse,StringComparison.OrdinalIgnoreCase); break;
                case "firstmatch": applies = match == 0; break;
                case "finalmatch": applies = match >= 5; break;
                case "notfirstnorfinalmatch": applies = match != 0 && match < 5; break;
                default: return false;
            }
            if (applies) cues.Add(parts[3]);
            return true;
        }

        private SnitchLesson snitchLesson;
        private bool leagueMatch;
        private ActorProperties beanJar;
        private Transform beanJarPlacement;
        private Hp2.Spells.MapBeanPickups beanPickups;
        internal bool PlayerCaptured => captures > 0;
        internal bool ScriptOwnsCamera => cameraOwner != null;
        internal bool HoldsActor(string cutName) => !string.IsNullOrEmpty(cutName) && capturedActors.ContainsKey(cutName);

        internal bool HasFinishedScript(string script)
        {
            foreach (var group in byTag.Values)
                foreach (var actor in group)
                    if (actor.Played && actor.Running == null && string.Equals(actor.Script, script, StringComparison.OrdinalIgnoreCase))
                        return true;
            return false;
        }
        private int captures;
        private float borderFraction;
        private bool logSceneChecks;
        private readonly bool traceLines = Array.IndexOf(Environment.GetCommandLineArgs(), "--trace-cutscene-lines") >= 0;
        private string checkFrames;
        private float nextCheckFrame;

        private void SampleSceneView()
        {
            if (checkFrames == null || running.Count == 0 || Time.unscaledTime < nextCheckFrame) return;
            nextCheckFrame = Time.unscaledTime + 4f;
            var instance = cameraOwner ?? running[running.Count - 1];
            var name = Path.GetFileNameWithoutExtension(cameraMap.Path) + "-" + Path.GetFileName(instance.Owner.Script) +
                "-" + instance.CheckNumber + "-frame" + Time.frameCount + ".png";
            string output = Path.Combine(checkFrames, name);
            if (Application.isBatchMode)
            {
                foreach (var view in GetComponentsInChildren<Camera>())
                    if (view.isActiveAndEnabled) { Hp2.Player.CampaignPlayer.WriteCameraFrame(view, output); break; }
            }
            else ScreenCapture.CaptureScreenshot(output);
        }
        private int sceneNumber;
        private bool saveRequested;
        private void LogSceneCheck(string stage, Instance instance)
        {
            if (!logSceneChecks) return;
            Debug.Log($"Scene check {Path.GetFileNameWithoutExtension(cameraMap.Path)} #{instance.CheckNumber} {stage} " +
                $"{Path.GetFileName(instance.Owner.Script)} frame={Time.frameCount} time={Time.time:F2} state={state.Current} playerCaptures={captures}");
        }

        // A level change requested by the last cutscene thread can destroy the map
        // before Update observes the finished tracks. Flush the finish line so the
        // scene-run inventory still pairs start/finish for 14050Riddle.int.
        private void OnDestroy()
        {
            // Merged with CutsceneChallenge's cleanup — both lived in a same-named OnDestroy in
            // separate files of this partial class, which is a duplicate-member compile error.
            if (scoreIcons != null) foreach (var icon in scoreIcons) if (icon) Destroy(icon);
            if (running.Count == 0 || !logSceneChecks) return;
            foreach (var instance in running)
            {
                if (instance.Tracks.Exists(t => !t.Thread.Finished)) continue;
                LogSceneCheck("finish", instance);
            }
        }

        public int ActiveScripts { get { return running.Count; } }
        internal void ResumeWatcher(string key, CharacterModel actor)
        {
            if (characters && !string.IsNullOrEmpty(key) && characters.PatrolStarts.TryGetValue(key, out var first))
                lead.ResumeWatcher(cameraMap, key, actor, first, walking);
        }

        public static CutsceneDirector Install(UnrealPackage map, Transform root, Func<string, bool> trigger, CampaignState state)
        {
            var host = root.gameObject.AddComponent<CutsceneDirector>();
            if (root.TryGetComponent<DialoguePlayback>(out var existingDialogue)) existingDialogue.BindDirector(host);
            host.checkFrames = Hp2.Player.CampaignPlayer.Option("--verify-scene-frames");
            if (host.checkFrames != null) Directory.CreateDirectory(host.checkFrames);
            host.logSceneChecks = host.checkFrames != null || Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
            host.dataRoot = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
            host.dispatchTrigger = trigger;
            host.state = state;
            host.actorPaths = new CutsceneActorPaths(map);
            host.marks = new CutsceneMarks(map, root.GetComponent<Hp2.Preview.MapMoverAttachments>());
            host.cameraMap = map;
            host.cameraRig = root.gameObject.AddComponent<CutsceneCamera>();
            host.cameraRig.SetMarks(host.marks);
            if (root.TryGetComponent<Hp2.Preview.MapSceneContents>(out var scene))
                HousePointPlaques.Install(map, scene.Bsp, root, state);
            host.characters = root.GetComponent<CutActorRegistry>();
            host.beanPickups = root.GetComponent<Hp2.Spells.MapBeanPickups>();
            host.facing = new CutsceneFacing(map, host.marks, host.characters);
            host.walking = new CutsceneWalking(map, host.marks, host.characters, host.actorPaths, host.facing, root);
            host.lead = root.gameObject.AddComponent<CutsceneLeadActor>();
            if (host.characters && host.characters.PatrolStarts.Count > 0)
                host.lead.StartWatchers(map, host.characters, host.walking);
            MapLightSettings blockerSettings = null;
            foreach (var item in LevelActors.InLevel(map))
            {
                string type = map.ClassName(item);
                if (type == "BlockPlayer")
                {
                    blockerSettings ??= new MapLightSettings(map);
                    var blocker = blockerSettings.Read(item);
                    if (!string.IsNullOrEmpty(blocker.CutName) && blocker.PresentIn(state.Current))
                        host.BindBlocker(item.Name, blocker);
                }
                if (type == "BeanRoomTimerManager")
                    host.roomTimer = BeanRoomTimer.Install(map, item, host, state, trigger);
                if (type == "JarBeans" && host.beanJar == null)
                {
                    blockerSettings ??= new MapLightSettings(map);
                    var jar = blockerSettings.Read(item);
                    if (jar.PresentIn(state.Current))
                    {
                        host.beanJar = jar;
                        host.beanJarPlacement = root.Find(item.Name);
                    }
                }
                if (type == "QuidditchDirector")
                {
                    host.leagueMatch = true;
                    if (ActorProperties.Read(map, item).ForceFinalMatch) state.QuidditchMatchIndex = 5;
                    host.snitchLesson = SnitchLesson.Install(map, item, host, trigger, state);
                }
                if (type == "QuidditchLessonDirector")
                    host.snitchLesson = SnitchLesson.Install(map, item, host, trigger);
                if (type == "ChallengeStar") host.challengeStarCount++;
                if (type == "ChallengeScoreManager")
                    host.LoadChallenge(map, item);
                if (type != "CutScene" && type != "FadeViewTrigger") continue;
                var properties = ActorProperties.Read(map, item);
                if (host.isolatedScenes && properties.EmbeddedThreads != null)
                    Debug.Log($"EMBED {item.Name} tag=[{properties.Tag}] file=[{properties.FileName}] group=[{properties.Group}] excluded=[{properties.ExcludeGameStates}]");
                if (string.IsNullOrEmpty(properties.Tag) || !properties.PresentIn(state.Current))
                    continue;
                if (type == "FadeViewTrigger")
                {
                    if (!host.viewTriggers.TryGetValue(properties.Tag, out var views))
                        host.viewTriggers.Add(properties.Tag, views = new List<ActorProperties>());
                    views.Add(properties);
                    continue;
                }
                var actor = new Actor { Properties = properties, TriggerStarts = properties.CutTriggerStarts,
                    PlayOnce = properties.CutPlayOnce };
                // Some maps retain unused threads alongside the overriding .int file.
                string file = host.isolatedScenes && properties.EmbeddedThreads != null ? null : properties.FileName;
                if (!string.IsNullOrEmpty(file))
                {
                    if (file != Path.GetFileName(file)) throw new InvalidDataException("Invalid cutscene name " + file);
                    if (!file.EndsWith(".int", StringComparison.OrdinalIgnoreCase)) file += ".int";
                    actor.Script = ResolveScriptFile(host.dataRoot, file);
                }
                else
                {
                    if (properties.EmbeddedThreads == null) continue;
                    actor.Script = Path.GetFileName(map.Path) + "." + item.Name;
                    actor.Embedded = CutsceneScript.FromActor(properties.EmbeddedThreads);
                }
                if (!host.byTag.TryGetValue(properties.Tag, out var actors))
                    host.byTag.Add(properties.Tag, actors = new List<Actor>());
                actors.Add(actor);
                if (properties.CutLevelLoadStarts) host.levelStarts.Add(actor);
                if (properties.CollideActors && (properties.CutBumpStarts || properties.CutToggleBump))
                    host.touchActors.Add(actor);
            }
            return host;
        }

        private static string ResolveScriptFile(string dataRoot, string file)
        {
            string folder = Path.Combine(dataRoot, "System", "cutscenes");
            string path = Path.Combine(folder, file);
            string actual = UnrealPackage.FindFile(path);
            if (actual != null) return actual;

            // The Quidditch intro refers to these two shipped files by misspelled names.
            string alias = file.ToLowerInvariant() switch
            {
                "qudditchcamlesson1.int" => "00307QuidditchCamLesson1.int",
                "qudditchcamlesson2.int" => "00307QuidditchCamLesson2.int",
                _ => null
            };
            return alias == null ? path : UnrealPackage.FindFile(Path.Combine(folder, alias)) ?? path;
        }

        public bool SendTrigger(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return false;
            bool handled = roomTimer && roomTimer.Trigger(tag);
            if (viewTriggers.TryGetValue(tag, out var views))
            {
                foreach (var view in views)
                    if (!view.OnceOnly || usedViewTriggers.Add(view))
                        cameraRig.ViewEffect(view.ViewFade, view.ViewFadeTime, view.Flash);
                handled = true;
            }
            if (!byTag.TryGetValue(tag, out var actors)) return handled;
            foreach (var actor in actors)
            {
                if (actor.Properties.CutToggleBump)
                {
                    actor.Properties.CutBumpStarts = !actor.Properties.CutBumpStarts;
                    handled = true;
                }
                if (actor.TriggerStarts) handled |= Activate(actor);
            }
            return handled;
        }

        private readonly bool isolatedScenes = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-embedded-only") >= 0;
        private bool checkedMarks;

        private void CheckGroundMarks()
        {
            checkedMarks = true;
            var plan = Environment.GetEnvironmentVariable("HP2_GROUND_MARKS");
            if (string.IsNullOrEmpty(plan)) return;
            Physics.SyncTransforms();
            foreach (var pair in plan.Split(';'))
            {
                var fields = pair.Split('|');
                if (fields.Length != 3 || !characters.TryFind(fields[0], out var model) || !model ||
                    !marks.TryPosition(fields[2], out var target))
                {
                    Debug.Log($"MARKCHECK {pair} unavailable");
                    continue;
                }
                model.CheckGroundMark(pair, target, fields[1] == "teleport");
            }
        }

        public void ScheduleLevelStart(double now)
        {
            levelStartTime = now + .2;
            campaignTouch = true;
            playerCylinder = GetComponentInChildren<CharacterController>(true);
            if (isolatedScenes)
            {
                levelStartTime = null;
                campaignTouch = false;
                return;
            }
            // The title sequence starts on BaseCam. During its startup delay the
            // gameplay camera otherwise shows Harry falling from the staging PlayerStart.
            if (levelStarts.Exists(actor => string.Equals(Path.GetFileName(actor.Script), "00001PrivetIntro.int",
                StringComparison.OrdinalIgnoreCase) && File.Exists(actor.Script)))
            {
                var player = GetComponentInChildren<PlayableHarryVisual>(true);
                if (player && player.Model)
                {
                    openingPlayerRenderers = player.Model.GetComponentsInChildren<Renderer>(true);
                    foreach (var renderer in openingPlayerRenderers) renderer.forceRenderingOff = true;
                }
            }
        }

        private bool Activate(Actor actor)
        {
            if (actor.Running != null || (actor.Played && actor.PlayOnce)) return true;
            var script = actor.Embedded;
            if (script == null && !scripts.TryGetValue(actor.Script, out script))
            {
                if (!File.Exists(actor.Script)) return false;
                scripts.Add(actor.Script, script = CutsceneScript.Load(actor.Script));
            }
            StartScript(actor, script);
            actor.Played = true;
            return true;
        }

        public void Play(CutsceneScript script)
        {
            StartScript(new Actor { Script="in-memory script" },script);
        }

        private void StartScript(Actor actor,CutsceneScript script)
        {
            var instance = new Instance { Owner = actor, CheckNumber = ++sceneNumber };
            LogSceneCheck("start", instance);
            foreach (var lines in script.Threads.Values)
                instance.Tracks.Add(new Track { Thread = new CutsceneThread(lines) });
            actor.Running = instance;
            running.Add(instance);
        }

        private void Update()
        {
            if (Hp2.Player.CampaignPauseMenu.DebugOpen) return;
            if (isolatedScenes && !checkedMarks && playerCylinder) CheckGroundMarks();
            TickChallenge();
            Advance(UpdateFastForward(Time.timeAsDouble));
            // Only cutscene speech keeps the letterbox after Release <player>; ordinary
            // gameplay lines use DialoguePlayback's plate and must not resize the frame.
            borderFraction = Mathf.MoveTowards(borderFraction,
                PlayerCaptured || (dialogue && dialogue.HasCutsceneSubtitle) ? 1f : 0f, Time.deltaTime / .25f);
            SampleSceneView();
        }

        public void Advance(double now)
        {
            walking.Advance(now);
            lead?.AdvanceCompleted();
            facing.Advance(now);
            cameraRig.Advance(now);
            if (campaignTouch && playerCylinder && playerCylinder.enabled)
            {
                Vector3 center = playerCylinder.transform.TransformPoint(playerCylinder.center);
                foreach (var actor in touchActors)
                {
                    var p = actor.Properties;
                    bool inside = TriggerVolume.Overlaps(p, center, playerCylinder.radius, playerCylinder.height * .5f);
                    if (inside && !actor.Inside && p.CutBumpStarts) Activate(actor);
                    actor.Inside = inside;
                }
            }
            if (levelStartTime.HasValue && now >= levelStartTime.Value)
            {
                levelStartTime = null;
                foreach (var actor in levelStarts)
                    if (Activate(actor)) Debug.Log("Level-start cutscene " + Path.GetFileName(actor.Script));
            }
            actorPaths.Advance(now);
            // Events can queue additional instances while this frame is advancing.
            int initial = running.Count;
            for (int i = 0; i < initial; i++)
            {
                var instance = running[i];
                AdvancePendingAnimations(instance);
                AdvancePendingMotions(instance);
                if (!Hp2.Player.CampaignPauseMenu.BlocksGameplayInput)
                    AdvanceBeanRewards(instance, now, skippedScenes.Contains(instance));
                for (int j = instance.PendingCues.Count - 1; j >= 0; j--)
                {
                    var pending = instance.PendingCues[j];
                    if (pending.Key && (pending.Key.isPlaying || AudioListener.pause)) continue;
                    instance.Cues.Add(pending.Value);
                    instance.PendingCues.RemoveAt(j);
                }
                foreach (var track in instance.Tracks)
                {
                    int previousLine = traceLines && !track.Thread.Finished ? track.Thread.Line : -1;
                    track.Thread.Advance(now, instance.Cues.Contains, cue => instance.Cues.Add(cue),
                        command => Execute(instance, track, command, now));
                    if (traceLines && !track.Thread.Finished && previousLine != track.Thread.Line)
                        Debug.Log($"Scene {Path.GetFileName(instance.Owner.Script)} waiting at line {track.Thread.Line}, cues {string.Join(",", instance.Cues)}");
                }
            }
            for (int i = initial - 1; i >= 0; i--)
            {
                var instance = running[i];
                if (instance.Tracks.Exists(t => !t.Thread.Finished)) continue;
                AdvanceBeanRewards(instance, now, true);
                // RunCredits leaves its camera and player captured while the credits page is open.
                if (creditLines == null)
                {
                    if (instance.HoldsPlayer) SetCapture(instance, false);
                    if (cameraOwner == instance) ReleaseCamera();
                }

                if (capturedActors.Count > 0)
                {
                    var release = new List<string>();
                    foreach (var claim in capturedActors)
                        if (instance.Tracks.Contains(claim.Value)) release.Add(claim.Key);
                    foreach (string key in release)
                    {
                        capturedActors.Remove(key);
                        ActorCaptureChanged?.Invoke(key, false);
                    }
                }
                LogSceneCheck("finish", instance);
                instance.Owner.Running = null;
                running.RemoveAt(i);
            }
            if (saveRequested)
            {
                saveRequested = false;
                GetComponentInParent<MapPreview>()?.SaveBook();
            }
        }

        private void AdvanceBeanRewards(Instance instance, double now, bool finish)
        {
            for (int i = instance.BeanRewards.Count - 1; i >= 0; i--)
            {
                var reward = instance.BeanRewards[i];
                if (!finish && now < reward.due) continue;
                if (reward.remaining > 0)
                {
                    if (finish)
                    {
                        state.AddBeans(reward.remaining);
                        reward.remaining = 0;
                    }
                    else
                    {
                        int amount = Math.Min(Math.Max(1, reward.perBean), reward.remaining);
                        reward.remaining -= amount;
                        reward.due = now + (reward.remaining == 0 ? .5 : .1);
                        state.AddBeans(amount);
                        if (beanPickups && beanJar != null)
                        {
                            Vector3 position = beanJarPlacement ? beanJarPlacement.position : beanJar.Position;
                            beanPickups.AnimateRewardItem("Jellybean", position + Vector3.up * beanJar.CollisionHeight,
                                PickupBanner.Kind.Beans);
                        }
                        PickupBanner.Current?.Show(PickupBanner.Kind.Beans, state.BeanCount);
                        continue;
                    }
                }
                if (!string.IsNullOrEmpty(reward.cue)) instance.Cues.Add(reward.cue);
                instance.BeanRewards.RemoveAt(i);
            }
        }

        private bool Execute(Instance instance, Track track, string command, double now)
        {
            if (command.Equals("SaveGame", StringComparison.OrdinalIgnoreCase))
            {
                saveRequested = true;
                return true;
            }
            if (command.Equals("ForceFinish", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var other in instance.Tracks) other.Thread.Finish();
                return true;
            }
            if (track.WaitingOnCamera)
            {
                if (!track.CameraComplete) return false;
                track.WaitingOnCamera = track.CameraComplete = false;
                return true;
            }
            if (track.WaitingOnAnimation)
            {
                if (!track.AnimationComplete) return false;
                track.WaitingOnAnimation=false;
                track.AnimationComplete=false;
                return true;
            }
            if (track.WaitingOnSpeech)
            {
                if (track.Speech && (track.Speech.isPlaying || AudioListener.pause)) return false;
                track.WaitingOnSpeech = false;
                return true;
            }
            string playerName = characters ? characters.PlayerCutName : "Harry";
            if (command.StartsWith("SloMo ", StringComparison.OrdinalIgnoreCase) &&
                float.TryParse(command.Substring(6), NumberStyles.Float, CultureInfo.InvariantCulture, out float speedScale) &&
                speedScale > 0f && !float.IsInfinity(speedScale))
            {
                originalTimeScale ??= Time.timeScale;
                Time.timeScale = originalTimeScale.Value * speedScale;
                if (speedScale == 1f) originalTimeScale = null;
                return true;
            }
            if (command.Equals(playerName + " HideWeapon", StringComparison.OrdinalIgnoreCase) ||
                command.Equals(playerName + " ShowWeapon", StringComparison.OrdinalIgnoreCase))
            {
                var harry = GetComponentInChildren<PlayableHarryVisual>(true);
                if (!harry) return false;
                harry.SetWeaponVisible(command.EndsWith("ShowWeapon", StringComparison.OrdinalIgnoreCase));
                return true;
            }
            if (command.Equals("DisablePlayerInput", StringComparison.OrdinalIgnoreCase) ||
                command.Equals("DisableInput", StringComparison.OrdinalIgnoreCase)) return SetCapture(instance, true);
            if (command.Equals("EnablePlayerInput", StringComparison.OrdinalIgnoreCase)) return SetCapture(instance, false);
            if (roomTimer && roomTimer.Command(command, instance.Cues)) return true;
            if (leagueMatch && RunMatchCondition(command, instance.Cues)) return true;
            if (snitchLesson && snitchLesson.Command(command, instance.Cues)) return true;
            if (challenge != null && RunChallengeCommand(instance, command)) return true;
            if (state.TryExecute(command, instance.Cues, playerName)) return true;
            if (command.StartsWith("Comment ", StringComparison.OrdinalIgnoreCase))
            {
                if (menuTexts == null) menuTexts = DialogueTable.Load(Path.Combine(dataRoot, "System", "HPMenu.rus"));
                if (menuTexts.TryGet(command.Substring(8).Trim(), out var comment))
                {
                    screenMessage = comment.Text;
                    messageUntil = Time.time + 4f;
                    return true;
                }
            }
            foreach (string prefix in MessagePrefixes)
                if (command.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    screenMessage = command.Substring(prefix.Length);
                    messageUntil = Time.time + 4f;
                    return true;
                }
            string[] musicArgs = command.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (musicArgs.Length >= 3 && musicArgs[1].Equals("PlayMusic", StringComparison.OrdinalIgnoreCase))
            {
                bool asyncMusic = musicArgs[musicArgs.Length - 1] == "*";
                int count = musicArgs.Length - (asyncMusic ? 1 : 0);
                float fade = 0;
                bool valid = count == 3 || (count == 4 &&
                    musicArgs[3].StartsWith("fade=", StringComparison.OrdinalIgnoreCase) &&
                    float.TryParse(musicArgs[3].Substring(5), NumberStyles.Float, CultureInfo.InvariantCulture, out fade) &&
                    fade >= 0 && !float.IsInfinity(fade));
                if (valid && GetComponent<Hp2.Music.MapMusic>() is Hp2.Music.MapMusic player &&
                    player.PlayScriptTrack(musicArgs[2], fade)) return true;
            }
            if (TryCamera(instance, track, command, out bool cameraAdvance)) return cameraAdvance;
            int cueIndex = command.IndexOf('*');
            string turnBody = cueIndex < 0 ? command : command.Substring(0, cueIndex);
            string turnCue = cueIndex < 0 ? null : command.Substring(cueIndex + 1).Trim();
            var actorArgs = turnBody.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (actorArgs.Length == 2 && actorArgs[0].Equals(playerName, StringComparison.OrdinalIgnoreCase) &&
                actorArgs[1].Equals("RunCredits", StringComparison.OrdinalIgnoreCase))
            {
                StartCredits();
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            if (actorArgs.Length == 2 && actorArgs[0].Equals(playerName, StringComparison.OrdinalIgnoreCase) &&
                actorArgs[1].Equals("ToggleUseSword", StringComparison.OrdinalIgnoreCase))
            {
                var visual = GetComponentInChildren<PlayableHarryVisual>(true);
                if (!visual || !visual.ToggleSword()) return false;
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            if (actorArgs.Length == 3 && actorArgs[1].Equals("PlayFacialAnim", StringComparison.OrdinalIgnoreCase) &&
                characters && characters.TryFind(actorArgs[0], out var facialActor))
            {
                string sequence = actorArgs[2].ToLowerInvariant() switch
                {
                    "normal" or "rest" or "calm" => "brow_rest",
                    "mad" or "upset" or "angry" or "annoyed" or "scolding" or "mean" => "brow_1",
                    "sad" or "worried" or "scared" => "brow_2",
                    "whisper" or "firm" => "brow_3",
                    "happy" or "excited" or "suprised" or "surprised" => "brow_4",
                    "smug" or "sarcastic" or "question" => "brow_5",
                    _ => actorArgs[2]
                };
                if (facialActor.FacialAnimations)
                    facialActor.PlayBoneSequence("brow_root", sequence, false, 1f, 1f, null);
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            if (actorArgs.Length == 4 && actorArgs[1].Equals("FadeTo", StringComparison.OrdinalIgnoreCase) &&
                characters && characters.TryFind(actorArgs[0], out var fadingActor) &&
                actorArgs[2].StartsWith("Opacity=", StringComparison.OrdinalIgnoreCase) &&
                actorArgs[3].StartsWith("Time=", StringComparison.OrdinalIgnoreCase) &&
                float.TryParse(actorArgs[2].Substring(8), NumberStyles.Float, CultureInfo.InvariantCulture, out float opacity) &&
                float.TryParse(actorArgs[3].Substring(5), NumberStyles.Float, CultureInfo.InvariantCulture, out float fadeTime))
            {
                if (fadeTime <= 0f)
                {
                    fadingActor.SetOpacity(opacity);
                    if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                    return true;
                }
                track.WaitingOnAnimation = turnCue == null;
                track.AnimationComplete = false;
                StartCoroutine(FadeActor(fadingActor, opacity, fadeTime, () =>
                {
                    if (turnCue == null) track.AnimationComplete = true;
                    else if (turnCue.Length > 0) instance.Cues.Add(turnCue);
                }));
                return !track.WaitingOnAnimation;
            }
            if (actorArgs.Length >= 2 && actorArgs[1].Equals("CastSpell", StringComparison.OrdinalIgnoreCase))
            {
                string spellTarget = null, spellName = null;
                // HPawn parses the two optional command arguments in either order.
                for (int i = 2; i < actorArgs.Length && i < 4; i++)
                {
                    string argument = actorArgs[i];
                    if (argument.StartsWith("SpellTarget=", StringComparison.OrdinalIgnoreCase))
                        spellTarget = argument.Substring(12);
                    else if (argument.StartsWith("SpellName=", StringComparison.OrdinalIgnoreCase))
                        spellName = argument.Substring(10);
                }
                var spells = GetComponent<Hp2.Spells.SpellInteraction>();
                if (!spells || !characters || !characters.TryFind(actorArgs[0], out var caster) || !caster ||
                    !spells.CastFromCutscene(
                        spellTarget, spellName, caster, caster == characters.Player))
                    Debug.LogWarning($"Could not execute cutscene CastSpell for {actorArgs[0]} targeting {spellTarget}");
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            if (actorArgs.Length == 2 &&
                (actorArgs[1].Equals("EnableEmission", StringComparison.OrdinalIgnoreCase) ||
                 actorArgs[1].Equals("DisableEmission", StringComparison.OrdinalIgnoreCase)))
            {
                var effects = GetComponent<MapParticleEffects>();
                if (effects && effects.SetEmission(actorArgs[0], actorArgs[1].Equals("EnableEmission", StringComparison.OrdinalIgnoreCase)))
                {
                    if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                    return true;
                }
            }
            if (actorArgs.Length == 4 && actorArgs[1].Equals("AttachActorToBone",StringComparison.OrdinalIgnoreCase) &&
                AttachToBone(new BoneAttachment {carrier=actorArgs[0], item=actorArgs[2], bone=actorArgs[3]}))
            {
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            if (actorArgs.Length == 3 && actorArgs[1].Equals("UnAttachActor", StringComparison.OrdinalIgnoreCase) &&
                characters && characters.TryFind(actorArgs[2], out var dropped) &&
                carriedActors.TryGetValue(actorArgs[2], out var attachment) && !attachment.particles)
            {
                var itemRoot = dropped.transform.parent;
                var owner = itemRoot.parent;
                itemRoot.SetParent(attachment.PreviousParent, true);
                carriedActors.Remove(actorArgs[2]);
                var velocity = Vector3.up * (1.5f * 75f * .0254f);
                if (characters.TryFind(actorArgs[0], out var carrier))
                    velocity += Vector3.ProjectOnPlane(owner.position - carrier.transform.parent.position, Vector3.up).normalized * (75f * .0254f);
                StartCoroutine(DropCarriedActor(itemRoot, velocity));
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            if (walking.Start(actorArgs, out int walk))
            {
                lead.LeavePatrol(actorArgs[0], false);
                return AwaitMotion(instance, track, walk, turnCue, MotionKind.Walk);
            }
            // Like Teleport, a move to a removed mark cannot produce a pending motion.
            if (actorArgs.Length == 3 && (actorArgs[1].Equals("WalkTo", StringComparison.OrdinalIgnoreCase) ||
                actorArgs[1].Equals("RunTo", StringComparison.OrdinalIgnoreCase)) &&
                characters && characters.TryFind(actorArgs[0], out _) &&
                !characters.TryFind(actorArgs[2], out _) && !marks.TryPosition(actorArgs[2], out _))
            {
                Debug.LogWarning($"Missing cutscene walk mark: {command}");
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            if (facing.Start(actorArgs, out int turn, out bool waitForTurn))
            {
                // DoTurnTo enters stateTurningTo, replacing HPawn's stateLeadingActor or waiting state.
                if ((actorArgs[1].Equals("TurnTo", StringComparison.OrdinalIgnoreCase) ||
                    actorArgs[1].Equals("Face", StringComparison.OrdinalIgnoreCase)) &&
                    !Array.Exists(actorArgs, arg => arg.Equals("FollowPermanent", StringComparison.OrdinalIgnoreCase)))
                    lead.LeavePatrol(actorArgs[0], true);
                if (waitForTurn) return AwaitMotion(instance, track, turn, turnCue, MotionKind.Turn);
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            string[] words = command.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length >= 2 && (words[1].Equals("Enable", StringComparison.OrdinalIgnoreCase) ||
                words[1].Equals("Disable", StringComparison.OrdinalIgnoreCase)))
                foreach (var pot in GetComponentsInChildren<Hp2.Preview.MixingCauldrons>())
                    if (pot.Configure(words[0], words[1].Equals("Enable", StringComparison.OrdinalIgnoreCase)))
                    {
                        if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                        return true;
                    }
            if (words.Length == 4 && words[1].Equals("Set", StringComparison.OrdinalIgnoreCase) && characters &&
                characters.TryFind(words[0], out var bumpSpeaker) && GetComponent<PawnBumpLines>() is PawnBumpLines bumps &&
                bumps.Set(bumpSpeaker, words[2], words[3])) return true;
            if (words.Length >= 3 && words[1].Equals("SetOnPatrolPointPath", StringComparison.OrdinalIgnoreCase) &&
                lead.SetPath(cameraMap, characters, walking, words)) return true;
            if (words.Length >= 2 && words[1].Equals("LeadActor", StringComparison.OrdinalIgnoreCase) &&
                lead.StartPatrol(cameraMap, characters, walking, words, out int route))
            {
                if (route > 0 && !string.IsNullOrEmpty(turnCue))
                    return AwaitMotion(instance, track, route, turnCue, MotionKind.Lead);
                return true;
            }
            if (words.Length == 3 && words[1].Equals("GotoState", StringComparison.OrdinalIgnoreCase) &&
                words[2].Equals("stateHidden", StringComparison.OrdinalIgnoreCase) &&
                GetComponent<Hp2.Spells.BasiliskEncounter>()?.CutsceneHide(words[0]) == true)
            {
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            if (turnBody.Trim().EndsWith(" stateDestroy", StringComparison.OrdinalIgnoreCase) &&
                words.Length >= 3 && words[1].Equals("GotoState", StringComparison.OrdinalIgnoreCase) &&
                characters && characters.TryFind(words[0], out var retiringActor))
            {
                StartCoroutine(RetirePawn(retiringActor.transform.parent.gameObject));
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            if (words.Length == 3 && words[1].Equals("GotoState", StringComparison.OrdinalIgnoreCase) &&
                (words[2].Equals("stateIdle", StringComparison.OrdinalIgnoreCase) ||
                 words[2].Equals("Idle", StringComparison.OrdinalIgnoreCase)) && characters &&
                characters.TryFind(words[0], out var idleActor))
            {
                lead.StopPatrol(idleActor);
                idleActor.GetComponentInParent<GhostBehavior>()?.EnterIdle();
                return true;
            }
            if (words.Length == 2 &&
                (words[1].Equals("FacialAnimsOff", StringComparison.OrdinalIgnoreCase) ||
                 words[1].Equals("FacialAnimsOn", StringComparison.OrdinalIgnoreCase)) &&
                characters && characters.TryFind(words[0], out var face))
            {
                face.FacialAnimations = words[1].EndsWith("On", StringComparison.OrdinalIgnoreCase);
                return true;
            }
            if (words.Length >= 3 && (words.Length == 3 || (words.Length == 4 && words[3].StartsWith("*"))) &&
                (words[1].Equals("SetIdle", StringComparison.OrdinalIgnoreCase) ||
                 words[1].Equals("ReallySetIdle", StringComparison.OrdinalIgnoreCase) ||
                 words[1].Equals("SetAmbientSound", StringComparison.OrdinalIgnoreCase)) &&
                characters && characters.TryFind(words[0], out var subject))
            {
                bool changed = words[1].Equals("SetAmbientSound", StringComparison.OrdinalIgnoreCase)
                    ? GetComponent<Hp2.Music.MapSoundEffects>().SetAmbientSound(subject.transform.parent, words[2])
                    : subject.SetIdle(words[2]);
                if (changed && words.Length == 4 && words[3].Length > 1) instance.Cues.Add(words[3].Substring(1));
                if (changed) return true;
            }
            if (words.Length > 3 && words[1].Equals("FlyTo", StringComparison.OrdinalIgnoreCase) &&
                characters && characters.TryFind(words[0], out var flyer) && marks.TryPose(words[2], out var landing, out var landingRotation) &&
                actorPaths.FlyTo(flyer.transform.parent, landing, landingRotation,
                    actorArgs, out int flight))
            {
                StopNpcGroundMotion(words[0], flyer);
                flyer.SetSurfaceContact(false);
                return AwaitMotion(instance, track, flight, turnCue);
            }
            // Engine.Actor.Teleport uses the named destination and ignores trailing positional arguments.
            if (words.Length >= 3 &&
                words[0].Equals(playerName, StringComparison.OrdinalIgnoreCase) &&
                words[1].Equals("Teleport", StringComparison.OrdinalIgnoreCase) &&
                marks.TryPosition(words[2], out var destination))
            {
                var player = GetComponentInChildren<CharacterController>();
                if (player)
                {
                    bool enabled = player.enabled;
                    player.enabled = false;
                    player.transform.position = destination;
                    if (characters && characters.TryFind(playerName, out var authoredHarry))
                    {
                        // The load-time settle was measured at Harry's staging position. Teleport
                        // to a cutscene mark must not carry that old downward shift into the new pose.
                        authoredHarry.CancelSettle();
                        authoredHarry.transform.parent.position = destination;
                        authoredHarry.SetSurfaceContact(true);
                        authoredHarry.SnapSoleToFloor(.02f, 2.5f);
                    }
                    player.enabled = enabled;
                    Physics.SyncTransforms();
                    if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                    return true;
                }
            }
            if (words.Length >= 3 &&
                words[1].Equals("Teleport", StringComparison.OrdinalIgnoreCase) &&
                (scriptedBlockers.TryGetValue(words[0], out var blocker) ||
                 (GetComponent<Hp2.Music.MapSoundEffects>() is Hp2.Music.MapSoundEffects mapSounds &&
                  mapSounds.TryFindHiddenEmitter(words[0], out blocker))))
            {
                if (marks.TryPosition(words[2], out var blockerMark))
                {
                    blocker.position = blockerMark;
                    Physics.SyncTransforms();
                }
                else Debug.LogWarning($"Can't find Teleport location '{words[2]}' for {words[0]}");
                // Engine.Actor sends its completion cue even when the named destination is missing.
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            if (words.Length >= 3 &&
                !words[0].Equals(playerName, StringComparison.OrdinalIgnoreCase) &&
                characters && characters.TryFind(words[0], out var movingActor) &&
                ((words.Length == 3 || (words.Length == 4 && words[3].StartsWith("*"))) && words[1].Equals("FlyTo", StringComparison.OrdinalIgnoreCase) ||
                 words[1].Equals("Teleport", StringComparison.OrdinalIgnoreCase)) &&
                marks.TryPosition(words[2], out var marker))
            {
                bool teleport = words[1].Equals("Teleport", StringComparison.OrdinalIgnoreCase);
                if (teleport && movingActor.transform.parent.name == "ron0" &&
                    Path.GetFileNameWithoutExtension(cameraMap.Path).Equals("PrivetDr", StringComparison.OrdinalIgnoreCase))
                    movingActor.Renderer.forceRenderingOff = false;
                if (movingActor.UsesGroundMotion)
                {
                    StopNpcGroundMotion(words[0], movingActor);
                    actorPaths.Stop(movingActor.transform.parent);
                    // CutMark154 places Flitwick on the Charms desk, whose top is above the room BSP.
                    bool onCharmsDesk = teleport && movingActor.transform.parent.name == "ProfFlitwick1" &&
                        words[2].Equals("CutMark154", StringComparison.OrdinalIgnoreCase) &&
                        Path.GetFileNameWithoutExtension(cameraMap.Path).Equals("Grandstaircase_hub", StringComparison.OrdinalIgnoreCase);
                    movingActor.SetNpcGroundMark(marker, teleport, preserveHeight: onCharmsDesk);
                }
                else
                {
                    movingActor.transform.parent.position = marker;
                    movingActor.SetSurfaceContact(teleport);
                    movingActor.SnapSoleToFloor(.02f, 2.5f);
                }
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            // The Great Hall seating tracks also name unused places. With no subject the
            // original command creates no pending wait, so the next seated pupil still moves.
        if (actorArgs.Length == 3 && turnCue == null &&
            actorArgs[1].Equals("Teleport", StringComparison.OrdinalIgnoreCase) &&
            characters && !characters.IsDeclared(actorArgs[0]) && !marks.TryPosition(actorArgs[0], out _) &&
            marks.TryPosition(actorArgs[2], out _))
            return true;
        // HousePointCeremony.int sends GMaleHuf2 and GFemRav1 to JustinHidden,
        // a destination that Entryhall_hub does not contain. Engine.Actor.Teleport
        // has no place to move to, but the cutscene thread must still advance.
        if (words.Length >= 3 &&
            words[1].Equals("Teleport", StringComparison.OrdinalIgnoreCase) &&
            !words[0].Equals(playerName, StringComparison.OrdinalIgnoreCase) &&
            characters && characters.TryFind(words[0], out _) &&
            !marks.TryPosition(words[2], out _))
        {
            Debug.LogWarning($"Can't find Teleport location '{words[2]}' for {words[0]}");
            if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
            return true;
        }
        if (words.Length >= 2 && words[1].Equals("DestroyControllers", StringComparison.OrdinalIgnoreCase) &&
                characters && characters.TryFind(words[0], out var controlledActor))
            {
                var actor = controlledActor.transform.parent;
                actorPaths.Stop(actor);
                facing.Stop(actor);
                walking.Stop(controlledActor);
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            if (words.Length >= 3 && words[1].Equals("FollowSpline", StringComparison.OrdinalIgnoreCase) &&
                characters && characters.TryFind(words[0], out var rider) &&
                actorPaths.Start(rider, actorArgs, out int spline, out bool waitsForDestination))
            {
                StopNpcGroundMotion(words[0], rider);
                rider.SetSurfaceContact(false);
                if (waitsForDestination) return AwaitMotion(instance, track, spline, turnCue);
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            if (words.Length == 2 &&
                (words[1].Equals("ShadowOff", StringComparison.OrdinalIgnoreCase) ||
                 words[1].Equals("ShadowOn", StringComparison.OrdinalIgnoreCase)) &&
                characters && characters.TryFind(words[0], out var shadowActor))
            {
                var mode = words[1].Equals("ShadowOn", StringComparison.OrdinalIgnoreCase)
                    ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                foreach (var renderer in shadowActor.GetComponentsInChildren<Renderer>(true))
                    renderer.shadowCastingMode = mode;
                return true;
            }
            if (words.Length >= 3 && words[1].Equals("Animate",StringComparison.OrdinalIgnoreCase) &&
                TryAnimate(instance,track,command,out bool advance))
                return advance;

            if (words.Length >= 1 && words[0].Equals("Trigger", StringComparison.OrdinalIgnoreCase))
            {
                // CutScript broadcasts the second token even when a trailing star is present.
                if (words.Length >= 2) dispatchTrigger(words[1]);
                return true;
            }
            if (actorArgs.Length == 2 && characters && characters.IsPlayer(actorArgs[0]) &&
                actorArgs[1].Equals("ResetLevel", StringComparison.OrdinalIgnoreCase))
            {
                GetComponent<PawnBumpLines>()?.ClearPursuit();
                lead.RestartPatrols(cameraMap, characters, walking);
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            if (words.Length == 3 && words[1].Equals("AddHPointsG", StringComparison.OrdinalIgnoreCase) &&
                state != null && int.TryParse(words[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int houseDelta))
            {
                state.AwardGryffindorPoints(houseDelta);
                if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                return true;
            }
            if (words.Length >= 3 && words[0].Equals("JarBeans", StringComparison.OrdinalIgnoreCase) &&
                words[1].Equals("AddBeans", StringComparison.OrdinalIgnoreCase) && state != null &&
                int.TryParse(words[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int beans) && beans > 0)
            {
                var amount = state.TakeDuelPayout(beans);
                if (beanJar == null || skippedScenes.Contains(instance) || amount <= 0)
                {
                    state.AddBeans(amount);
                    if (!string.IsNullOrEmpty(turnCue)) instance.Cues.Add(turnCue);
                }
                else
                {
                    instance.BeanRewards.Add(new BeanReward { remaining = amount, perBean = Math.Max(1, amount / 30),
                        cue = turnCue, due = now });
                }
                return true;
            }
            if (words.Length == 1 && (command == "--" || marks.TryPosition(command, out _))) return true;
            if (words.Length == 2)
            {
                if (words[1].Equals(playerName, StringComparison.OrdinalIgnoreCase))
                {
                    if (words[0].Equals("Capture", StringComparison.OrdinalIgnoreCase)) return SetCapture(instance, true);
                    if (words[0].Equals("ReCapture", StringComparison.OrdinalIgnoreCase)) return true;
                    if (words[0].Equals("Release", StringComparison.OrdinalIgnoreCase)) return SetCapture(instance, false);
                }
            }
            if (words.Length == 2 && !words[1].Equals("BaseCam", StringComparison.OrdinalIgnoreCase) &&
                !words[1].Equals(playerName, StringComparison.OrdinalIgnoreCase) &&
                characters && characters.IsDeclared(words[1]))
            {
                capturedActors.TryGetValue(words[1], out var owner);
                if (words[0].Equals("Capture", StringComparison.OrdinalIgnoreCase) && owner == null)
                {
                    capturedActors.Add(words[1], track);
                    ActorCaptureChanged?.Invoke(words[1], true);
                    return true;
                }
                if (words[0].Equals("ReCapture", StringComparison.OrdinalIgnoreCase) && owner != null)
                {
                    capturedActors[words[1]] = track;
                    return true;
                }
                if (words[0].Equals("Release", StringComparison.OrdinalIgnoreCase) && owner == track)
                {
                    capturedActors.Remove(words[1]);
                    ActorCaptureChanged?.Invoke(words[1], false);
                    return true;
                }
            }
            // CutScript advances after calling CaptureActor, ReCaptureActor or ReleaseActor, even on refusal.
            if (words.Length == 2 && (words[0].Equals("Release", StringComparison.OrdinalIgnoreCase) ||
                words[0].Equals("ReCapture", StringComparison.OrdinalIgnoreCase) ||
                words[0].Equals("Capture", StringComparison.OrdinalIgnoreCase))) return true;
            if (words.Length >= 3
                && (words[1].Equals("Say", StringComparison.OrdinalIgnoreCase) ||
                    words[1].Equals("Think", StringComparison.OrdinalIgnoreCase) ||
                    words[1].Equals("Talk", StringComparison.OrdinalIgnoreCase)))
            {
                if (!dialogue)
                {
                    dialogue = DialoguePlayback.GetOrCreate(gameObject, dataRoot);
                }
                if (StartSpeech(words, out var source, out var cue))
                {
                    if (cue == null)
                    {
                        track.Speech = source;
                        track.WaitingOnSpeech = true;
                        return false;
                    }
                    if (cue.Length > 0)
                        instance.PendingCues.Add(new KeyValuePair<AudioSource, string>(source, cue));
                    return true;
                }
            }
            if (track.BlockedCommand != command)
            {
                track.BlockedCommand = command;
                Debug.LogWarning("Cutscene waiting at " + Path.GetFileName(instance.Owner.Script) +
                    " line " + track.Thread.Line + ": " + command);
            }
            return false;
        }

        private void BindBlocker(string actorName, ActorProperties props)
        {
            var scene = GetComponent<MapSceneContents>();
            Transform actor;
            if (scene && scene.Blockers.TryGet(actorName, out var collider)) actor = collider.transform;
            else actor = MapBlockers.Create(transform, actorName, props, true).transform;
            // CutScript.CaptureActor uses the first matching actor in the level array.
            if (scriptedBlockers.ContainsKey(props.CutName)) return;
            scriptedBlockers.Add(props.CutName, actor);
            characters.Declare(props.CutName);
        }

        private void ReleaseCamera()
        {
            cameraRig.Release();
            cameraOwner = null;
        }

        private static readonly string[] MessagePrefixes = { "Message ", "BaseCam Message " };

        private bool StartSpeech(string[] words, out AudioSource voice, out string cue)
        {
            voice = null;
            cue = null;
            string start = null, loop = null, end = null;
            for (int i = 3; i < words.Length; i++)
            {
                if (words[i].StartsWith("*", StringComparison.Ordinal))
                {
                    if (cue != null) return false;
                    cue = words[i].Substring(1);
                    continue;
                }
                string[] option = words[i].Split('=');
                if (option.Length != 2 || option[1].Length == 0) continue;
                string name = option[1].Equals("none", StringComparison.OrdinalIgnoreCase) ? null : option[1];
                switch (option[0].ToLowerInvariant())
                {
                    case "startanim": start = name; break;
                    case "loopanim": loop = name; break;
                    case "endanim": end = name; break;
                    default: continue;
                }
            }
            if (!dialogue.TryStart(words[2], out voice, true, true) &&
                !dialogue.TryStartSilent(words[2], out voice, true, true))
            {
                // No source can finish or send a cue for an absent line. Treat
                // it as already stopped, including the asynchronous cue path.
                Debug.LogWarning($"Missing cutscene speech and subtitle: {words[2]}");
                return true;
            }
            if (!characters || !characters.TryFind(words[0], out var speaker)) return true;
            if (start != null && !speaker.HasSequence(start)) start = null;
            if (loop != null && !speaker.HasSequence(loop)) loop = null;
            if (end != null && !speaker.HasSequence(end)) end = null;
            if (start == null && loop == null && end == null) return true;
            var speechSource = voice;
            StartCoroutine(SpeechAnimation(speaker, () => speechSource && (speechSource.isPlaying || AudioListener.pause),
                start, loop, end));
            return true;
        }

        private static System.Collections.IEnumerator RetirePawn(GameObject pawn)
        {
            // HPawn.stateDestroy yields three times so the scene can release the actor.
            yield return null;
            yield return null;
            yield return null;
            if (pawn) pawn.SetActive(false);
        }
        private static System.Collections.IEnumerator SpeechAnimation(CharacterModel speaker, Func<bool> speaking,
            string start, string loop, string end)
        {
            const float blend = .75f;
            bool starting = false;
            bool started = start != null && speaker.PlaySequence(start, tween: blend,
                onFinished: () => starting = false, holdAtEnd: true);
            starting = started;
            bool enterSpeechLoop = started || loop != null;
            bool looping = false;
            int version = speaker.PlaybackVersion;
            while (speaking())
            {
                if (!speaker || speaker.PlaybackVersion != version) yield break;
                if (!starting && enterSpeechLoop)
                {
                    looping = loop != null && speaker.PlaySequence(loop, true, tween: blend);
                    if (!looping) speaker.ResumeIdle();
                    version = speaker.PlaybackVersion;
                    enterSpeechLoop = false;
                }
                yield return null;
            }
            if (!speaker || speaker.PlaybackVersion != version) yield break;
            if (end != null) speaker.PlaySequence(end, tween: blend);
            else if (looping) speaker.FinishSpeechLoop(version);
            else if (started && enterSpeechLoop)
                speaker.OnSequenceFinished(start, () => speaker.ResumeIdle(), completeIfHeld: true);
        }

        private bool TryCamera(Instance instance, Track track, string command, out bool advance)
        {
            advance = false;
            int star = command.IndexOf('*');
            string body = star < 0 ? command : command.Substring(0, star);
            string[] words = body.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 2) return false;
            if (words.Length == 2 && words[1].Equals("BaseCam", StringComparison.OrdinalIgnoreCase))
            {
                if (words[0].Equals("Capture", StringComparison.OrdinalIgnoreCase) ||
                    words[0].Equals("ReCapture", StringComparison.OrdinalIgnoreCase))
                {
                    if (cameraOwner == null || cameraOwner == instance)
                    {
                        GetComponent<VendorInteractions>()?.CancelForScript();
                        advance = cameraRig.Capture();
                        if (advance)
                        {
                            cameraOwner = instance;
                            if (openingPlayerRenderers != null)
                            {
                                foreach (var renderer in openingPlayerRenderers) renderer.forceRenderingOff = false;
                                openingPlayerRenderers = null;
                            }
                        }
                    }
                    return true;
                }
                if (words[0].Equals("Release", StringComparison.OrdinalIgnoreCase) && cameraOwner == instance)
                {
                    ReleaseCamera();
                    advance = true;
                    return true;
                }
            }
            bool fadeOut = words[1].Equals("FadeOut", StringComparison.OrdinalIgnoreCase);
            bool isScreenFade = fadeOut || words[1].Equals("FadeIn", StringComparison.OrdinalIgnoreCase);
            if ((!isScreenFade && cameraOwner != instance) || !words[0].Equals("BaseCam", StringComparison.OrdinalIgnoreCase))
                return false;
            string cue = star < 0 ? null : command.Substring(star + 1).Trim();
            if (isScreenFade)
            {
                if (!cameraRig.StartFade(words, fadeOut, out int fade)) return false;
                if (cameraRig.IsFadeActive(fade)) advance = AwaitMotion(instance, track, fade, cue, MotionKind.Fade);
                else
                {
                    if (!string.IsNullOrEmpty(cue)) instance.Cues.Add(cue);
                    advance = true;
                }
                return true;
            }
            bool complete = false;
            Action done = () =>
            {
                complete = true;
                if (cue == null) track.CameraComplete = true;
                else if (cue.Length > 0) instance.Cues.Add(cue);
            };
            if (words.Length >= 3 && words[0].Equals("BaseCam", StringComparison.OrdinalIgnoreCase) &&
                words[1].Equals("FlyTo", StringComparison.OrdinalIgnoreCase))
            {
                if (words[2].Equals("PointsCamPos", StringComparison.OrdinalIgnoreCase))
                {
                    var settle = done;
                    done = () =>
                    {
                        if (Environment.GetEnvironmentVariable("HP2_CREST_PROBE") != null)
                            foreach (var camera in Camera.allCameras)
                                if (camera.enabled)
                                    Debug.Log($"POINTPOSE {camera.name} pos={camera.transform.position.ToString("F3")} " +
                                              $"rot={camera.transform.eulerAngles.ToString("F3")} " +
                                              $"fov={camera.fieldOfView} aspect={camera.aspect}");
                        settle();
                    };
                }
            }
            int waitingTrack = cue == null ? instance.Tracks.IndexOf(track) : -1;
            if (!cameraRig.Command(cameraMap, words, marks, characters, done, waitingTrack, cue)) return false;
            advance = cue != null || complete;
            track.WaitingOnCamera = !advance;
            if (advance) track.CameraComplete = false;
            return true;
        }

        private System.Collections.IEnumerator DropCarriedActor(Transform item, Vector3 velocity)
        {
            Vector3 last = item.position;
            while (item && item.position == last)
            {
                float dt = Time.deltaTime;
                velocity += Vector3.down * (950f * .0254f * dt);
                Vector3 step = velocity * dt;
                if (Physics.Raycast(last, step.normalized, out var hit, step.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    item.position = hit.point;
                    yield break;
                }
                item.position = last += step;
                yield return null;
            }
        }

        private System.Collections.IEnumerator FadeActor(CharacterModel actor, float target, float seconds, Action completed)
        {
            float initial = actor.Opacity;
            for (float elapsed = 0; actor && elapsed < seconds; elapsed += Time.deltaTime)
            {
                actor.SetOpacity(Mathf.Lerp(initial, target, elapsed / seconds));
                yield return null;
            }
            if (actor) actor.SetOpacity(target);
            completed();
        }

        private bool TryAnimate(Instance instance,Track track,string command,out bool advance)
        {
            advance=false;
            int star=command.IndexOf('*');
            string cue=star<0 ? null : command.Substring(star+1).Trim();
            string body=star<0 ? command : command.Substring(0,star);
            string[] args=body.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            if (args.Length<3 || characters==null || !characters.TryFind(args[0],out var model)) return false;
            bool loop=false;
            string bone=null;
            float rate=1f, tween=1f;
            for(int i=3; i<args.Length; i++)
            {
                if (args[i].Equals("loop",StringComparison.OrdinalIgnoreCase)) loop=true;
                else if (args[i].StartsWith("bone=",StringComparison.OrdinalIgnoreCase)) bone=args[i].Substring(5);
                else if (args[i].StartsWith("rate=",StringComparison.OrdinalIgnoreCase))
                {
                    if (!float.TryParse(args[i].Substring(5),NumberStyles.Float,CultureInfo.InvariantCulture,out rate) ||
                        !(rate>0f) || float.IsInfinity(rate)) return false;
                }
                else if (args[i].StartsWith("tween=",StringComparison.OrdinalIgnoreCase))
                {
                    if (!float.TryParse(args[i].Substring(6),NumberStyles.Float,CultureInfo.InvariantCulture,out tween) ||
                        !(tween>=0f) || float.IsInfinity(tween)) return false;
                }
                else return false; // The MOVE option requires animation-driven actor movement.
            }
            // Pawn.CutCommand_Animate sends CutCue even when StringToAnimName fails.
            if (!model.HasSequence(args[2]))
            {
                Debug.LogWarning($"Missing cutscene animation {args[0]} {args[2]}");
                if (!string.IsNullOrEmpty(cue)) instance.Cues.Add(cue);
                advance = true;
                return true;
            }
            // A bone channel starts alongside actor movement. Only a full-body one-shot waits on playback.
            bool asynchronous = loop || bone != null;
            bool played = bone == null ? model.PlaySequence(args[2],loop,rate,tween) :
                model.PlayBoneSequence(bone,args[2],loop,rate,tween,null,saveWithActor:true);
            if (!played)
                Debug.LogWarning($"Cannot play cutscene animation {args[0]} {args[2]} bone={bone}");
            if ((asynchronous || !played) && !String.IsNullOrEmpty(cue)) instance.Cues.Add(cue);
            track.WaitingOnAnimation=played && !asynchronous && cue==null;
            if (played && !asynchronous && (track.WaitingOnAnimation || !string.IsNullOrEmpty(cue)))
                instance.PendingAnimations.Add(new PendingAnimation {
                    actor=args[0], clip=model.ActiveOneShot, cue=cue, Model=model, Version=model.PlaybackVersion,
                    track=track.WaitingOnAnimation ? instance.Tracks.IndexOf(track) : -1
                });
            advance=!track.WaitingOnAnimation;
            return true;
        }

        private void AdvancePendingAnimations(Instance instance)
        {
            for (int i = instance.PendingAnimations.Count - 1; i >= 0; i--)
            {
                var pending = instance.PendingAnimations[i];
                // Restored checkpoints bind after the model children have restored their phases.
                if (!pending.ready && !pending.Model && characters && characters.TryFind(pending.actor, out var model) && model)
                {
                    pending.Model = model;
                    pending.Version = model.PlaybackVersion;
                }
                if (!pending.ready && pending.IsPlaying) continue;

                if (!string.IsNullOrEmpty(pending.cue)) instance.Cues.Add(pending.cue);
                if ((uint)pending.track < instance.Tracks.Count) instance.Tracks[pending.track].AnimationComplete = true;
                instance.PendingAnimations.RemoveAt(i);
            }
        }

        private static bool AwaitMotion(Instance instance, Track track, int motion, string cue, MotionKind kind = MotionKind.Path)
        {
            track.WaitingOnAnimation = cue == null;
            track.AnimationComplete = false;
            if (cue != string.Empty)
                instance.PendingMotions.Add(new PendingMotion {
                    motion = motion, cue = cue, kind = kind, track = cue == null ? instance.Tracks.IndexOf(track) : -1
                });
            return !track.WaitingOnAnimation;
        }

        private void AdvancePendingMotions(Instance instance)
        {
            for (int i = instance.PendingMotions.Count - 1; i >= 0; i--)
            {
                var pending = instance.PendingMotions[i];
                bool active = pending.kind switch {
                    MotionKind.Walk => walking.IsActive(pending.motion),
                    MotionKind.Turn => facing.IsActive(pending.motion),
                    MotionKind.Lead => lead.IsActive(pending.motion),
                    MotionKind.Fade => cameraRig.IsFadeActive(pending.motion),
                    _ => actorPaths.IsActive(pending.motion)
                };
                if (active) continue;
                if (!string.IsNullOrEmpty(pending.cue)) instance.Cues.Add(pending.cue);
                if ((uint)pending.track < instance.Tracks.Count)
                    instance.Tracks[pending.track].AnimationComplete = true;
                instance.PendingMotions.RemoveAt(i);
            }
        }

        private void StopNpcGroundMotion(string actorName, CharacterModel model)
        {
            if (!model.UsesGroundMotion) return;
            lead.LeavePatrol(actorName, false);
            walking.Stop(model, resumeIdle: false);
        }

        private bool AttachToBone(BoneAttachment attachment, bool restoring = false)
        {
            if (attachment == null || string.IsNullOrEmpty(attachment.carrier) || string.IsNullOrEmpty(attachment.item) ||
                string.IsNullOrEmpty(attachment.bone) || !characters ||
                !characters.TryFind(attachment.carrier, out var owner) || !owner) return false;
            bool weapon = string.Equals(attachment.bone, "weapon", StringComparison.OrdinalIgnoreCase);
            string boneName = weapon ? "WeaponRight" : attachment.bone;
            var bone = Array.Find(owner.Bones,b => b.name.Equals(boneName,StringComparison.OrdinalIgnoreCase));
            if (!bone && weapon && attachment.carrier.Equals("Fawkes",StringComparison.OrdinalIgnoreCase))
                bone = Array.Find(owner.Bones,b => b.name.Equals("RightFoot",StringComparison.OrdinalIgnoreCase));
            if (!bone) return false;

            if (characters.TryFind(attachment.item, out var model) && model)
            {
                var item = model.transform.parent;
                if (!item || bone == item || bone.IsChildOf(item)) return false;
                attachment.PreviousParent = carriedActors.TryGetValue(attachment.item, out var previous)
                    ? previous.PreviousParent : item.parent;
                model.SetSurfaceContact(false);
                item.SetParent(bone,true);
                item.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                attachment.particles = false;
            }
            else
            {
                var effects = GetComponent<MapParticleEffects>();
                if (!effects || !effects.Attach(attachment.item, bone, owner.transform.parent)) return false;
                attachment.particles = true;
                if (restoring) effects.SetEmission(attachment.item,attachment.emitting);
            }
            carriedActors[attachment.item] = attachment;
            return true;
        }

        private bool SetCapture(Instance instance, bool hold)
        {
            if (instance.HoldsPlayer == hold) return true;
            if (hold) GetComponent<VendorInteractions>()?.CancelForScript();
            if (!movement) movement = GetComponentInChildren<PreviewMovement>(true);
            if (!movement) return false;
            if (!playerCylinder) playerCylinder = GetComponentInChildren<CharacterController>(true);
            instance.HoldsPlayer = hold;
            captures += hold ? 1 : -1;
            if (hold && captures == 1) SyncAuthoredPlayerFromCylinder();
            if (!hold && captures == 0) SyncCylinderFromAuthoredPlayer();
            movement.enabled = captures == 0;
            if (!hold && captures == 0) PlayerReleased?.Invoke();
            return true;
        }

        private Transform AuthoredPlayerPlacement()
        {
            if (!characters || !characters.Player) return null;
            return characters.Player.transform.parent;
        }

        // Cutscenes drive the placed Harry actor; gameplay drives the CharacterController.
        // Keep both at the same spot so the player never appears at a staging start or in mid-air.
        private void SyncAuthoredPlayerFromCylinder()
        {
            var placement = AuthoredPlayerPlacement();
            if (!placement || !playerCylinder) return;
            // The offset measured at the map's staging point is invalid at the live cylinder.
            characters.Player.CancelSettle();
            placement.SetPositionAndRotation(playerCylinder.transform.position,
                Quaternion.Euler(0f, playerCylinder.transform.eulerAngles.y, 0f));
        }

        private void SyncCylinderFromAuthoredPlayer()
        {
            var placement = AuthoredPlayerPlacement();
            if (!placement || !playerCylinder) return;
            bool wasEnabled = playerCylinder.enabled;
            playerCylinder.enabled = false;
            var position = placement.position;
            float half = playerCylinder.height * .5f;
            // Cutscene marks can sit at the sole or at the cylinder centre, and some scenes end
            // while the authored pawn is still above the floor. Resolve the actual floor so the
            // gameplay cylinder never starts embedded or falling from the staging height.
            var origin = new Vector3(position.x, position.y + 2f, position.z);
            if (Physics.Raycast(origin, Vector3.down, out var hit, 4f + half,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.normal.y >= .7f)
                position.y = hit.point.y + half;
            else
                position.y += half;
            playerCylinder.transform.SetPositionAndRotation(position,
                Quaternion.Euler(0f, placement.eulerAngles.y, 0f));
            playerCylinder.enabled = wasEnabled;
            movement.ResetAfterCutscene();
        }
    }
}
