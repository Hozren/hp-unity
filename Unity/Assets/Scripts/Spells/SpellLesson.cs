using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Dialogue;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    public sealed class SpellLesson : MonoBehaviour
    {
        private enum Phase { Idle, FlyingCamera, Introduction, Announce, Trace, Award, AwardPoints, NextRound, Finish }
        private static readonly byte[] Spells = {22,20,19,21};
        private sealed class Lesson
        {
            internal ActorProperties Trigger;
            internal SpellLessonView Board;
            internal List<ActorProperties> Knots;
            internal CutsceneSpline Spline;
        }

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
        private readonly bool[] held = new bool[4];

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
            int difficulty = ReadDifficulty(Path.Combine(gameRoot,"System","DefUser.ini"));
            foreach (var trigger in triggers)
            {
                var cfg = trigger.Lesson;
                if (cfg.Shape >= Spells.Length) continue;
                for (int i = 0; i < cfg.Loops.Length; i++)
                    if (cfg.Loops[i] == 0) TaggedDefaults.TryInt(game,defaults,"nMaxLoops",out cfg.Loops[i],i);
                lesson.AddLesson(map,root,trigger,game,difficulty);
            }
            return lesson;
        }

        internal static int ReadDifficulty(string file)
        {
            if (File.Exists(file))
                foreach (string line in File.ReadLines(file))
                {
                    if (!line.StartsWith("Difficulty=", StringComparison.OrdinalIgnoreCase)) continue;
                    if (line.EndsWith("Hard", StringComparison.OrdinalIgnoreCase)) return 2;
                    if (line.EndsWith("Medium", StringComparison.OrdinalIgnoreCase) || line.EndsWith("Normal", StringComparison.OrdinalIgnoreCase)) return 1;
                }
            return 0;
        }

        private void AddLesson(UnrealPackage map, Transform root, ActorProperties trigger, UnrealPackage game, int difficulty)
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
                Spline=CutsceneSpline.Linear(selected,(cfg.WandSpeed + 10*difficulty)*.0254f),
                Board=new SpellLessonView(root,map,game,cfg.Board,board,camera,selected) });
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
            Array.Clear(held, 0, held.Length);
            phase = Phase.FlyingCamera;
            Debug.Log($"Started spell lesson {tag} with {lesson.Knots.Count} spline points");
            return true;
        }

        private float Say(string id, bool showSubtitle = true)
        {
            if (string.IsNullOrEmpty(id)) return 0;
            if (speech.TryStart(id,out var voice,showSubtitle)) return voice.clip.length + .5f;
            return (speech.TextFor(id)?.Length ?? 0) * .01f + 3f;
        }

        private void SayAny(string[] ids)
        {
            if (ids.Length > 0) Say(ids[UnityEngine.Random.Range(0,ids.Length)],false);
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
                case Phase.Award:
                    if (round == 2) music?.PlayScriptTrack("StopMusic",.5f);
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
            active.Board.ShowWand(wand);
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
            Vector3 previous = wand;
            wand = active.Spline.Sample(elapsed,out _);
            frameTravel = Vector3.Distance(previous,wand);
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
            float x=Input.GetAxisRaw("Horizontal"), y=Input.GetAxisRaw("Vertical");
            for (int i=0;i<4;i++)
            {
                bool down = i==0 ? y>.5f : i==1 ? y<-.5f : i==2 ? x<-.5f : x>.5f;
                if (down && !held[i]) Press(i);
                held[i] = down;
            }
            if (recentArrow>=0 && !unavailable[recentArrow] &&
                Vector3.Distance(wand,active.Knots[recentArrow].Position) > 17.01f*.0254f + frameTravel)
                ResolveArrow(recentArrow,false);
            if (elapsed < active.Spline.Duration) return;
            if (hits == required || ++attempt >= active.Trigger.Lesson.Loops[round])
            {
                active.Board.HideWand();
                active.Board.StopWandSound();
                music?.PlayScriptTrack("StopMusic",.5f);
                if (hits == required)
                {
                    if (round==2) music?.PlayScriptTrack("sm_bur_PlayfulReward_01",.5f);
                    wait = Say(round==2 ? lines.Final : lines.Complete);
                    phase = Phase.Award;
                }
                else
                {
                    music?.PlayScriptTrack("sm_bur_PlayfulFail_01",.5f);
                    wait = Say(lines.MoveOn) + .5f;
                    phase = Phase.Finish;
                }
                Debug.Log($"Spell lesson {active.Trigger.Tag} round {round+1}: {hits}/{required}");
            }
            else
            {
                SayAny(attempt == active.Trigger.Lesson.Loops[round]-1 && lines.LastChance.Length>0 ? lines.LastChance : lines.Again);
                BeginLoop();
            }
        }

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
            active.Board.SetArrow(i,arrow,success ? 1 : 2);
            active.Board.PlayArrowSound(arrow,success);
            particles?.SpawnAt(success ? "SpellLessonHit" : "SpellLessonMiss", active.Knots[i].Position);
        }

        private void EndLesson()
        {
            var lesson = active;
            active = null;
            phase = Phase.Idle;
            music?.PlayScriptTrack("StopMusic",.5f);
            lesson.Board.Close();
            movement.enabled = restoreMovement;
            byte spell=Spells[lesson.Trigger.Lesson.Shape];
            campaign.LearnSpell(spell);
            Debug.Log($"Spell lesson {lesson.Trigger.Tag} learned {spell}, emitting {lesson.Trigger.Event}");
            if (!string.IsNullOrEmpty(lesson.Trigger.Event) && lesson.Trigger.Event!="None") dispatch(lesson.Trigger.Event);
        }

        private void OnGUI()
        {
            if (phase != Phase.Announce || string.IsNullOrEmpty(roundLabel)) return;
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.Max(16, Screen.height / 22) };
            style.normal.textColor = Color.yellow;
            GUI.Label(new Rect(0,0,Screen.width,Screen.height),roundLabel,style);
        }

        private void OnDestroy()
        {
            foreach (var lesson in lessons) lesson.Board.Dispose();
        }
    }
}
