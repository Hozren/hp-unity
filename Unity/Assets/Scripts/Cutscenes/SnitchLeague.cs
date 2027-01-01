using System;
using System.Collections.Generic;
using System.Text;
using System.IO;
using Hp2.Geometry;
using Hp2.Actors;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Cutscenes
{
    internal sealed partial class SnitchLesson
    {
        private CampaignState league;
        private string leagueSeeker;
        private bool finalMatch, inTrench, resultPending;
        private float nextScore, resultEventTime;
        private int scorePhase, gryffScore, opponentScore;
        private int flyingHealth, wallDamage, bludgerDamage, seekerDamage;
        private float armorDamageScale = 1f;
        private float normalAirSpeed;
        private bool invincible;
        private string resultEvent;
        private CutsceneSpline trench;
        private Vector3? trenchStart;
        private readonly Dictionary<string,List<string>> leagueLines = new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
        private string opponentHouse, opponentCode;
        private Texture2D gryffIcon, opponentIcon;
        internal bool LeagueWon {get;private set;}
        internal bool LeagueCupWon => finalMatch && LeagueWon;
        internal bool PlayedBefore {get;private set;}
        internal string OpponentHouse => opponentHouse;
        private GUIStyle scoreStyle;

        private void LoadLeague(UnrealPackage map, UnrealPackage game, PackageExport harryClass, UnrealPackage menu, SurfaceTextures textures)
        {
            finalMatch = league.QuidditchMatchIndex >= 5;
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (finalMatch && map.ClassName(actor) == "InterpolationPoint")
                {
                    var point = ActorProperties.Read(map, actor);
                    if (point.PathIndex == 20 && string.Equals(point.Tag, "IPSnitchTrench", StringComparison.OrdinalIgnoreCase))
                        trenchStart = point.Position;
                    continue;
                }
                if (map.ClassName(actor) != "Seeker") continue;
                var data = ActorProperties.Read(map, actor);
                if (string.Equals(data.Tag, "OSeeker", StringComparison.OrdinalIgnoreCase))
                    leagueSeeker = data.CutName;
            }
            if (finalMatch)
                CutsceneSpline.TryCreate(map, new[] {"IPSnitchTrench", "speed=" + pathSpeed.ToString(System.Globalization.CultureInfo.InvariantCulture)}, 0, out trench);
            int match = Mathf.Clamp(league.QuidditchMatchIndex,0,5);
            var previous=league.QuidditchResults[match];
            PlayedBefore=previous.gryffindor!=0 || previous.opponent!=0;
            if (TaggedDefaults.TryStruct(game,harryClass,"quidGameResults","QuidGameResult",match,out var entry))
            {
                using (var reader=new BinaryReader(new MemoryStream(entry)))
                {
                    int size=UnrealPackage.Compact(reader);
                    if (size>0 && size<=entry.Length-reader.BaseStream.Position)
                        opponentHouse=Encoding.ASCII.GetString(reader.ReadBytes(size)).TrimEnd('\0');
                }
            }
            if (string.IsNullOrEmpty(opponentHouse)) opponentHouse="Slytherin";
            string seekerBarName;
            switch (opponentHouse)
            {
                case "Hufflepuff": seekerBarName = "HP2_QuidBarHuff"; break;
                case "Ravenclaw": seekerBarName = "HP2_QuidBarRave"; break;
                case "Slytherin": seekerBarName = "HP2_QuidBarSlyth"; break;
                default: seekerBarName = "HP2_QuidBarGryf"; break;
            }
            seekerHud = BeanRoomTimer.ReadIcon(menu, textures, seekerBarName);
            opponentCode="QC"+char.ToUpperInvariant(opponentHouse[0]);
            gryffIcon=BeanRoomTimer.ReadIcon(menu,textures,"HP2GriffindorCrestSm");
            opponentIcon=BeanRoomTimer.ReadIcon(menu,textures,"HP2"+opponentHouse+"CrestSm");
            string file=Path.Combine(Path.GetDirectoryName(map.Path),"../System/QuidSet.int");
            if (!File.Exists(file)) return;
            List<string> group=null;
            foreach(string row in File.ReadLines(file))
            {
                string line=row.Trim();
                if(line.StartsWith("[") && line.EndsWith("]"))
                    leagueLines[line.Substring(1,line.Length-2)]=group=new List<string>();
                else if(group!=null && line.StartsWith("Line",StringComparison.OrdinalIgnoreCase))
                {
                    int delimiter=line.IndexOf('=');
                    if(delimiter>0) group.Add(line.Substring(delimiter+1).Trim());
                }
            }
        }

        private void StartLeague()
        {
            flyingHealth = 100;
            scorePhase = 1;
            gryffScore = opponentScore = 0;
            nextScore = Time.time;
            resultPending = inTrench = false;
            Debug.Log($"Quidditch league match {league.QuidditchMatchIndex} started with {leagueSeeker} and {flyers.Count} flyers");
            if (league.HasNimbus || league.HasArmor)
                Debug.Log($"Quidditch gear Nimbus={league.HasNimbus} pursuitRate={pursuitRate:F2} armor={league.HasArmor} damageScale={armorDamageScale:F2}");
        }

        private bool TickLeague()
        {
            if (finalMatch && !inTrench && Time.time - start >= 30f)
            {
                if (SpeechRemaining() > 0) return true;
                phase = Phase.TrenchIntro;
                cameraRig.enabled = true;
                trigger(rules.LeagueTrenchEvent);
                return false;
            }
            if (Time.time >= nextScore)
            {
                bool opponent;
                int lead = opponentScore - gryffScore;
                switch (scorePhase)
                {
                    case 1:
                        opponent = gryffScore >= 20 || UnityEngine.Random.value < .95f;
                        nextScore = Time.time + UnityEngine.Random.Range(4f,5f);
                        if (lead >= 100) scorePhase = 2;
                        break;
                    case 2:
                        opponent = lead <= 100 || gryffScore >= 30 || UnityEngine.Random.value < .95f;
                        nextScore = Time.time + UnityEngine.Random.Range(4f,6f);
                        if (lead >= 140) scorePhase = 3;
                        break;
                    default:
                        opponent = lead < 140;
                        nextScore = Time.time + UnityEngine.Random.Range(6f,9f);
                        break;
                }
                if (opponent) opponentScore += 10;
                else gryffScore += 10;
                if (SpeechRemaining()<=0 && UnityEngine.Random.value<.5f) SayLeague(opponent ? opponentCode : "QCG","Scores");
            }
            if (Time.time >= speakAt && SpeechRemaining() <= 0)
            {
                string comment=inTrench?"InTrenchRun":progress>98?"ReachingSnitch":progress>65?"ClosingOnSnitch":scorePhase>1?"SeekerBattle":"TheresTheSnitch";
                SayLeague("QCN",comment);
                speakAt = Time.time + SpeechRemaining() + UnityEngine.Random.Range(1f,2.4f);
            }
            return true;
        }

        private void SayLeague(string team,string comment)
        {
            if(leagueLines.TryGetValue(team+"_"+comment,out var lines) && lines.Count>0)
                dialogue.TryStart(lines[UnityEngine.Random.Range(0,lines.Count)],out speech);
        }

        private bool ResumeTrench()
        {
            if (phase != Phase.TrenchIntro || trench == null) return false;
            path = trench;
            pathTime = NearestPathTime(path, trenchStart ?? snitch.transform.parent.position);
            snitch.transform.parent.position = path.Sample(pathTime, out var heading);
            if (heading.sqrMagnitude > .00001f) snitch.transform.parent.rotation = Quaternion.LookRotation(heading);
            // QuidditchDirector.SetSeekersToFollowSnitch repositions both seekers at the trench entrance.
            var ball = snitch.transform.parent;
            var harryTarget = ball.position + (ball.right * (7f + broomRadius) - ball.up * 16f) * Metres;
            var rivalTarget = ball.position + (ball.right * 5f - ball.up * 16f) * Metres;
            var harry = rider.transform.parent;
            var opponent = seeker.transform.parent;
            harry.position = harryTarget - ball.forward * ((maxDistance + 60f) * Metres);
            harry.rotation = Quaternion.LookRotation(harryTarget - harry.position);
            opponent.position = harryTarget - ball.forward * ((maxDistance - 60f) * Metres);
            opponent.rotation = Quaternion.LookRotation(rivalTarget - opponent.position);
            trackDistance = maxDistance;
            rivalHealth = 25f;
            stunned = false;
            riderBank = rivalBank = 0f;
            inTrench = true;
            cameraRig.enabled = false;
            phase = Phase.Pursuit;
            return true;
        }

        private bool HurtInFlight(int amount, bool debugDeath = false)
        {
            if (league == null || amount <= 0 || (!debugDeath && (invincible || league.DebugInvulnerable))) return false;
            flyingHealth = Mathf.Max(0, flyingHealth - amount);
            if (flyingHealth > 0) return false;
            phase = Phase.Caught;
            catcher = null;
            catchingHand = null;
            finishAt = Time.time + 5f;
            rider.PlaySequence("Fall", holdAtEnd: true);
            ResolveLeague(false, true);
            return true;
        }

        private void ResolveLeague(bool won, bool died = false)
        {
            LeagueWon=won;
            if (won) gryffScore += 150;
            else opponentScore += 150;
            league.RecordQuidditch(Mathf.Clamp(league.QuidditchMatchIndex,0,5),gryffScore,opponentScore,won);
            // A finished match advances the league counter. Death returns the
            // player to the hub to replay the same match, so it must not skip it.
            if (!died) league.QuidditchMatchIndex = Mathf.Min(5, league.QuidditchMatchIndex + 1);
            resultEvent = died ? (finalMatch ? rules.LeagueFinalDied : rules.LeagueDied) : finalMatch ? (won ? rules.LeagueFinalWon : rules.LeagueFinalLost) :
                (won ? rules.MockWonEvent : rules.MockLostEvent);
            resultEventTime = Time.time + Mathf.Max(3f, SpeechRemaining());
            resultPending = true;
            Debug.Log($"Quidditch league result {gryffScore}-{opponentScore}, Gryffindor won={won}, event={resultEvent}");
        }

        // Test hook: make the opponent catch the snitch without killing Harry,
        // so QA can exercise the normal (non-death) league completion path.
        internal bool DebugRivalCatch()
        {
            if (league == null || phase != Phase.Pursuit || seeker == null) return false;
            BeginCatch(seeker);
            ResolveLeague(false);
            return true;
        }

        private void SendLeagueResult()
        {
            if (!resultPending || Time.time < resultEventTime) return;
            resultPending = false;
            Play("Q_whistle_long");
            trigger("Silence");
            trigger(LeagueWon ? "Fanfare_Win" : "FanFare_Lose");
            trigger(resultEvent);
        }

        private void DrawLeagueScore(float scale)
        {
            if (scoreStyle == null) scoreStyle = new GUIStyle(GUI.skin.label) { alignment=TextAnchor.MiddleCenter, fontStyle=FontStyle.Bold };
            scoreStyle.fontSize = Mathf.RoundToInt(18 * scale);
            float x=Screen.width-120f*scale;
            DrawScore(gryffIcon,x,gryffScore,scale);
            DrawScore(opponentIcon,x+58f*scale,opponentScore,scale);
        }
        private void DrawScore(Texture2D crest,float x,int score,float scale)
        {
            if(crest) GUI.DrawTexture(new Rect(x,4f*scale,CrestIconSize*scale,CrestIconSize*scale),crest);
            GUI.Label(new Rect(x+15f*scale,42f*scale,60f*scale,24f*scale),score.ToString(),scoreStyle);
        }
    }
}
