using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Dialogue;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Preview;
using Hp2.Player;
using UnityEngine;

namespace Hp2.Spells
{
    [DefaultExecutionOrder(110)]
    public sealed class SpellLesson : MonoBehaviour
    {
        private enum Phase { Idle, FlyingCamera, Introduction, Announce, Trace, FadeResultMusic, Award, AwardPoints, NextRound, Finish }
        private const float MusicFade = .5f;
        private static readonly byte[] Spells = {22,20,19,21};
        private static readonly string[] ArrowNames = { "Up", "Down", "Left", "Right" };
        private static readonly KeyCode[] ArrowKeys = { KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow };
        private sealed class Lesson
        {
            internal ActorProperties Trigger;
            internal SpellLessonView Board;
            internal List<ActorProperties> Knots;
            internal CutsceneSpline Spline;
            internal Vector3 LastInputWand;
            internal readonly bool[] Held = new bool[4];
        }

        private readonly bool traceLines = Array.IndexOf(Environment.GetCommandLineArgs(), "--trace-cutscene-lines") >= 0;
        private readonly List<Lesson> lessons = new List<Lesson>();
        private CampaignState campaign;
        private Func<string,bool> dispatch;
        private MapMusic music;
        private MapParticleEffects particles;
        private DialoguePlayback speech;
        private PreviewMovement movement;
        private SpellLessonLines lines;
        private Lesson active;
        private Phase phase;
        private int round, attempt, hits, required, nextKnot, passedArrows, introLine, recentArrow;
        private float elapsed, wait, frameTravel;
        private Vector3 wand;
        private bool[] unavailable;
        private bool restoreMovement;
        private float awardWait;
        private int pointsRemaining;
        private string roundLabel;
        private Phase phaseAfterFade;
        private float waitAfterFade;
        private readonly int[] keyboardBindings = new int[4];
        private readonly int[] dpadBindings = new int[4];
        private readonly List<(int Arrow, bool Vertical, float Direction, float Threshold)> stickButtons =
            new List<(int, bool, float, float)>();
        private bool rawStickX, rawStickY;

        public static SpellLesson Install(UnrealPackage map, Transform root, CampaignState state, string group, Func<string,bool> dispatch)
        {
            var triggers = new List<ActorProperties>();
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (map.ClassName(actor) != "SpellLessonTrigger") continue;
                var data = ActorProperties.Read(map, actor);
                if (data.PresentIn(group)) triggers.Add(data);
            }
            if (triggers.Count == 0) return null;
            var lesson = root.gameObject.AddComponent<SpellLesson>();
            lesson.campaign = state;
            lesson.dispatch = dispatch;
            lesson.music = root.GetComponent<MapMusic>();
            lesson.particles = root.GetComponent<MapParticleEffects>();
            lesson.movement = root.GetComponentInChildren<PreviewMovement>(true);
            var gameRoot = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
            var game = UnrealPackage.Open(Path.Combine(gameRoot,"System","hgame.u"));
            var defaults = Array.Find(game.Exports,e => e.Name == "SpellLessonTrigger" && e.ClassIndex == 0);
            PlayerSettings.Load(gameRoot);
            lesson.LoadArrowBindings();
            foreach (var trigger in triggers)
            {
                var cfg = trigger.Lesson;
                if (cfg.Shape >= Spells.Length) continue;
                for (int i = 0; i < cfg.Loops.Length; i++)
                    if (cfg.Loops[i] == 0) TaggedDefaults.TryInt(game,defaults,"nMaxLoops",out cfg.Loops[i],i);
                lesson.AddLesson(map, root, trigger, game, group);
            }
            return lesson;
        }

        private void AddLesson(UnrealPackage map, Transform root, ActorProperties trigger, UnrealPackage game, string group)
        {
            var cfg = trigger.Lesson;
            ActorProperties board = null, camera = null;
            var points = new List<ActorProperties>();
            foreach (var e in LevelActors.InLevel(map))
            {
                if (e.Name == cfg.Board) board = ActorProperties.Read(map,e);
                if (e.Name == cfg.Camera) camera = ActorProperties.Read(map,e);
                if (map.ClassName(e) != "SpellLessonInterpolationPoint") continue;
                var p = ActorProperties.Read(map,e);
                if (!string.Equals(p.Tag,cfg.Path,StringComparison.OrdinalIgnoreCase)) continue;
                p.CutName = e.Name;
                points.Add(p);
            }
            points.Sort((a,b) => a.PathIndex.CompareTo(b.PathIndex));
            int first = points.FindIndex(p => p.CutName == cfg.Start), last = points.FindIndex(p => p.CutName == cfg.End);
            if (board == null || camera == null || first < 0 || last < 0 || cfg.WandSpeed <= 0) throw new InvalidDataException("Invalid lesson path " + cfg.Path);
            var selected = new List<ActorProperties>();
            for (int i = first;;i=(i+1)%points.Count)
            {
                selected.Add(points[i]);
                if (i==last) break;
            }
            lessons.Add(new Lesson { Trigger=trigger, Knots=selected,
                Spline=CutsceneSpline.Linear(selected,(cfg.WandSpeed + 10 * PlayerSettings.Difficulty) * .0254f),
                Board=new SpellLessonView(root, map, game, cfg.Board, board, camera, selected, cfg.Shape, group) });
        }

        public bool ReceiveTrigger(string tag)
        {
            var lesson = lessons.Find(l => string.Equals(l.Trigger.Tag,tag,StringComparison.OrdinalIgnoreCase));
            if (lesson == null) return false;
            if (active != null) return true;
            active = lesson;
            round = lesson.Trigger.Lesson.FirstRound;
            lines = SpellLessonLines.ByShape[lesson.Trigger.Lesson.Shape];
            unavailable = new bool[lesson.Knots.Count];
            restoreMovement = movement.enabled;
            movement.enabled = false;
            if (!speech) speech = DialoguePlayback.GetOrCreate(gameObject, lesson.Board.GameRoot);
            lesson.Board.Open();
            wait = elapsed = introLine = 0;
            lesson.Board.SelectProfessor(movement.transform.position);
            phase = Phase.FlyingCamera;
            Debug.Log($"Started spell lesson {tag} with {lesson.Knots.Count} spline points");
            return true;
        }

        private float Say(string id, bool showSubtitle = true)
        {
            if (string.IsNullOrEmpty(id)) return 0;
            float duration = active.Board.Say(speech, id, showSubtitle);
            if (traceLines) Debug.Log($"Spell lesson dialogue {id} speaker {active.Board.ProfessorName} t={Time.time:F3} wait={duration:F3}");
            return duration;
        }

        private void SayAny(string[] ids)
        {
            if (ids.Length > 0) Say(ids[(int)UnityEngine.Random.Range(0f, ids.Length - 1f)],false);
        }

        private void Update()
        {
            if (active == null || Hp2.Player.CampaignPauseMenu.BlocksDebugInput) return;
            if (phase == Phase.Trace)
            {
                Trace(Time.deltaTime);
                return;
            }
            if (phase == Phase.FlyingCamera)
            {
                elapsed += Time.deltaTime;
                active.Board.FlyTo(Mathf.Clamp01(elapsed/3f));
                if (elapsed < 3f) return;
                phase = Phase.Introduction;
            }
            wait -= Time.deltaTime;
            if (wait > 0) return;
            switch (phase)
            {
                case Phase.Introduction:
                    if (introLine < lines.Intro.Length)
                    {
                        if (introLine == 1) active.Board.ShowWand(active.Knots[0].Position);
                        if (introLine == 2) ResetArrows();
                        wait = Say(lines.Intro[introLine++]);
                    }
                    else BeginRound();
                    break;
                case Phase.Announce:
                    BeginLoop();
                    break;
                case Phase.FadeResultMusic:
                    if (traceLines) Debug.Log($"Spell lesson result fade t={Time.time:F3}");
                    music?.PlayScriptTrack("StopMusic", MusicFade);
                    wait = waitAfterFade;
                    phase = phaseAfterFade;
                    break;
                case Phase.Award:
                    awardWait = Say(lines.Awards[round]) * .5f;
                    wait = awardWait;
                    pointsRemaining = (round+1)*5;
                    phase = Phase.AwardPoints;
                    break;
                case Phase.AwardPoints:
                    if (pointsRemaining == (round+1)*5) active.Board.PlayAwardSound();
                    campaign.AwardGryffindorPoints(1);
                    if (--pointsRemaining > 0) wait = .01f;
                    else { wait = awardWait; phase = Phase.NextRound; }
                    break;
                case Phase.NextRound:
                    if (++round < 3) BeginRound();
                    else EndLesson();
                    break;
                case Phase.Finish:
                    EndLesson();
                    break;
            }
        }

        private void BeginRound()
        {
            phase = Phase.Announce;
            attempt = 0;
            ResetArrows();
            active.Board.ShowWand(active.Knots[0].Position);
            roundLabel = speech.TextFor(lines.Round[round]);
            wait = Say(lines.Round[round],false);
            Debug.Log($"Spell lesson {active.Trigger.Tag} round {round+1} requires {required} arrows");
        }

        private void ResetArrows()
        {
            hits = required = passedArrows = 0;
            recentArrow = -1;
            for (int i=0;i<unavailable.Length;i++)
            {
                byte arrow = active.Knots[i].LessonArrows[round];
                unavailable[i] = arrow >= 4;
                if (!unavailable[i]) required++;
                active.Board.SetArrow(i,arrow,0);
            }
        }

        private void BeginLoop()
        {
            phase = Phase.Trace;
            elapsed = 0;
            nextKnot = 1;
            ResetArrows();
            wand = active.Knots[0].Position;
            active.Board.BeginWandLap(wand);
            if (traceLines)
                Debug.Log($"Spell lesson lap {round+1}/{attempt+1} duration={active.Spline.Duration:F3} t={Time.time:F3}");
            if (attempt == 0)
            {
                byte shape = active.Trigger.Lesson.Shape;
                music?.PlayScriptTrack(shape == 0 || shape == 2 ? "sm_bur_playful_01_loopedit" : "sm_bur_playful_01V2", .5f);
                active.Board.StartWandSound();
            }
        }

        private void Trace(float dt)
        {
            elapsed += dt;
            wand = active.Spline.Sample(elapsed,out _);
            frameTravel = Vector3.Distance(active.LastInputWand, wand);
            active.Board.ShowWand(wand);
            while (nextKnot < active.Knots.Count-1 && elapsed >= active.Spline.KnotTime(nextKnot))
            {
                int passed = nextKnot++;
                if (active.Knots[passed].LessonArrows[round] >= 4) continue;
                if (recentArrow >= 0 && !unavailable[recentArrow]) ResolveArrow(recentArrow,false);
                recentArrow = unavailable[passed] ? -1 : passed;
                if (++passedArrows == required/2 && attempt%2 == 1)
                    SayAny(passedArrows > 1 && hits >= passedArrows-1 && lines.DoingWell.Length > 0 ? lines.DoingWell : lines.Encourage);
            }
            ReadArrows();
            if (recentArrow>=0 && !unavailable[recentArrow] &&
                Vector3.Distance(wand,active.Knots[recentArrow].Position) > 17.01f*.0254f + frameTravel)
                ResolveArrow(recentArrow,false);
            active.LastInputWand = wand;
            if (elapsed < active.Spline.Duration) return;
            if (hits == required || ++attempt >= active.Trigger.Lesson.Loops[round])
            {
                active.Board.EndWandLap();
                active.Board.HideWand();
                active.Board.StopWandSound();
                music?.PlayScriptTrack("StopMusic", MusicFade);
                if (hits == required)
                {
                    if (round == 2)
                        FinishWithMusic("sm_bur_PlayfulReward_01", 7.5f, lines.Final, Phase.Award);
                    else
                    {
                        wait = Say(lines.Complete);
                        phase = Phase.Award;
                    }
                }
                else
                {
                    FinishWithMusic("sm_bur_PlayfulFail_01", 9f, lines.MoveOn, Phase.Finish);
                }
                Debug.Log($"Spell lesson {active.Trigger.Tag} round {round+1}: {hits}/{required}");
            }
            else
            {
                SayAny(attempt == active.Trigger.Lesson.Loops[round]-1 && lines.LastChance.Length>0 ? lines.LastChance : lines.Again);
                BeginLoop();
            }
        }

        private void FinishWithMusic(string track, float trackDuration, string line, Phase next)
        {
            music?.PlayScriptTrack(track, MusicFade);
            float dialogueWait = Say(line);
            wait = dialogueWait > trackDuration + MusicFade ? trackDuration - MusicFade : dialogueWait;
            waitAfterFade = Mathf.Max(MusicFade, dialogueWait - wait);
            phaseAfterFade = next;
            phase = Phase.FadeResultMusic;
        }

        private void LoadArrowBindings()
        {
            for (int i = 0; i < ArrowNames.Length; i++)
            {
                keyboardBindings[i] = ButtonMask(ArrowNames[i]);
                dpadBindings[i] = ButtonMask("XBDPad" + ArrowNames[i]);
            }
            rawStickX = LoadStickAxis("XBLeftStickX", false, "aSpellLessonX");
            rawStickY = LoadStickAxis("XBLeftStickY", true, "aSpellLessonY");
        }

        private static IEnumerable<string[]> Bindings(string key)
        {
            foreach (string command in PlayerSettings.InputBinding(key).Split('|'))
            {
                var words = command.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length >= 2) yield return words;
            }
        }

        private static int ArrowButton(string[] words)
        {
            if (!string.Equals(words[0], "Button", StringComparison.OrdinalIgnoreCase)) return -1;
            return Array.FindIndex(ArrowNames,
                name => string.Equals(words[1], "bSpellLesson" + name, StringComparison.OrdinalIgnoreCase));
        }

        private static int ButtonMask(string key)
        {
            int mask = 0;
            foreach (var words in Bindings(key))
            {
                int arrow = ArrowButton(words);
                if (arrow >= 0) mask |= 1 << arrow;
            }
            return mask;
        }

        private bool LoadStickAxis(string binding, bool vertical, string rawAxis)
        {
            bool hasRawAxis = false;
            foreach (var words in Bindings(binding))
            {
                if (string.Equals(words[0], "Axis", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(words[1], rawAxis, StringComparison.OrdinalIgnoreCase))
                    hasRawAxis = true;
                int arrow = ArrowButton(words);
                if (arrow < 0) continue;
                float direction = BindingNumber(words, "Direction", arrow == 0 || arrow == 3 ? 1f : -1f);
                float threshold = BindingNumber(words, "PressDelta", .5f);
                stickButtons.Add((arrow, vertical, Mathf.Sign(direction), threshold));
            }
            return hasRawAxis;
        }

        private static float BindingNumber(string[] words, string name, float fallback)
        {
            string prefix = name + "=";
            foreach (string word in words)
                if (word.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                    float.TryParse(word.Substring(prefix.Length), NumberStyles.Float, CultureInfo.InvariantCulture,
                        out float value) && !float.IsNaN(value) && !float.IsInfinity(value))
                    return value;
            return fallback;
        }

        private void ReadArrows()
        {
            float stickX = Input.GetAxisRaw("Lesson Stick X"), stickY = Input.GetAxisRaw("Lesson Stick Y");
            float dpadX = Input.GetAxisRaw("Lesson DPad X"), dpadY = Input.GetAxisRaw("Lesson DPad Y");
            float rawX = rawStickX ? stickX : 0f;
            float rawY = rawStickY ? stickY : 0f;
            bool vertical = Mathf.Abs(rawY) > Mathf.Abs(rawX);
            bool horizontal = Mathf.Abs(rawX) > Mathf.Abs(rawY);
            int buttons = 0;
            for (int i = 0; i < ArrowKeys.Length; i++)
            {
                if (Input.GetKey(ArrowKeys[i])) buttons |= keyboardBindings[i];
                if (Direction(i, dpadX, dpadY) > .5f) buttons |= dpadBindings[i];
            }
            foreach (var button in stickButtons)
                if (button.Direction * (button.Vertical ? stickY : stickX) > button.Threshold)
                    buttons |= 1 << button.Arrow;
            // PlayerInput dispatches the optional dominant-axis input together with the button state.
            for (int i = 0; i < ArrowKeys.Length; i++)
            {
                bool axis = (i < 2 ? vertical : horizontal) && Direction(i, rawX, rawY) > 0f;
                bool down = (buttons & (1 << i)) != 0 || axis;
                if (down && !active.Held[i]) Press(i);
                active.Held[i] = down;
            }
        }

        private static float Direction(int key, float x, float y) =>
            key == 0 ? y : key == 1 ? -y : key == 2 ? -x : x;

        private void Press(int key)
        {
            // DoArrowKeyPressed first checks the last still-active point behind the wand.
            int i = nextKnot-1;
            while (i>=0 && unavailable[i]) i--;
            bool behind = i>=0;
            if (!behind)
            {
                i=nextKnot;
                while (i<unavailable.Length && unavailable[i]) i++;
                if (i==unavailable.Length) return;
            }
            float distance = Vector3.Distance(wand,active.Knots[i].Position);
            float hit = 14.01f * .0254f + frameTravel;
            if (distance <= hit)
                ResolveArrow(i,active.Knots[i].LessonArrows[round] == key);
            else if (distance < hit + (behind ? 3f : 12f)*.0254f)
                ResolveArrow(i,false);
        }

        private void ResolveArrow(int i,bool success)
        {
            unavailable[i]=true;
            byte arrow = active.Knots[i].LessonArrows[round];
            if (success) hits++;
            if (traceLines)
                Debug.Log($"Spell lesson arrow {active.Knots[i].CutName} {(success ? "hit" : "miss")} round={round+1} lap={attempt+1} elapsed={elapsed:F3}");
            active.Board.SetArrow(i,arrow,success ? 1 : 2);
            active.Board.PlayArrowSound(arrow, success, active.Knots[i].Position);
            particles?.SpawnAt(success ? "SpellLessonHit" : "SpellLessonMiss", active.Knots[i].Position);
        }

        private void EndLesson()
        {
            var lesson = active;
            active = null;
            phase = Phase.Idle;
            lesson.Board.Close();
            movement.enabled = restoreMovement;
            byte spell=Spells[lesson.Trigger.Lesson.Shape];
            campaign.LearnSpell(spell);
            Debug.Log($"Spell lesson {lesson.Trigger.Tag} learned {spell}, emitting {lesson.Trigger.Event}");
            if (!string.IsNullOrEmpty(lesson.Trigger.Event) && lesson.Trigger.Event!="None") dispatch(lesson.Trigger.Event);
        }

        private void LateUpdate() => active?.Board.UpdateSpeech();

        private void OnGUI()
        {
            if (phase != Phase.Announce || string.IsNullOrEmpty(roundLabel)) return;
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.Max(16, Screen.height / 22) };
            style.normal.textColor = Color.yellow;
            GUI.Label(new Rect(0,0,Screen.width,Screen.height),roundLabel,style);
        }

        private void OnDestroy()
        {
            if (active != null)
            {
                active.Board.Close();
                if (movement) movement.enabled = restoreMovement;
            }
            foreach (var lesson in lessons) lesson.Board.Dispose();
        }
    }
}
