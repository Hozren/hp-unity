using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Hp2.Actors;
using Hp2.Dialogue;
using Hp2.Geometry;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Cutscenes
{
    internal sealed partial class SnitchLesson : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private enum Phase { Idle, Pursuit, Caught, Whistle, TrenchIntro }
        internal bool DebugFlightActive => league != null && phase == Phase.Pursuit;
        internal int DebugFlightHealth
        {
            get => flyingHealth;
            set => flyingHealth = value;
        }
        internal void DebugLoseFlight() => HurtInFlight(flyingHealth, debugDeath: true);
        private const float Metres = .0254f;
        private const float QuidIconSize = 128f;
        private const float CrestIconSize = 64f;
        private Phase phase;
        private ActorProperties rules;
        private CutsceneSpline path, stadiumPath;
        private Func<string, bool> trigger;
        private CharacterModel rider, snitch;
        private PreviewMovement walking;
        private StandardFollowCamera cameraRig;
        private AudioSource effects, speech;
        private DialoguePlayback dialogue;
        private readonly List<string>[] comments = new List<string>[8];
        private readonly HashSet<string> spoken = new HashSet<string>();
        private float pursuitRate, maxDistance, minDistance, trackingOffset, horizontalRange, verticalRange;
        private float pathSpeed, start, pathTime, progress, speed, finishAt, speakAt;
        private float riderBank, rivalBank;
        private float trackDistance, hitPenalty, nextPenalty;
        private float cameraDistance, flashPeriod;
        private Collider stadium;
        private readonly Vector3[] snitchHistory = new Vector3[4];
        private int historyCount, historyNext;
        private float historyTime;

        private Vector2 offset;
        private bool canReach;
        private Vector3 snitchScale;
        private HashSet<string> pendingCues;
        private string endCue;
        private Texture2D emptyHud, fullHud, barHud;
        private Texture2D seekerHud, seekerBar;
        private CharacterModel seeker;
        private bool mockGame, stunned;
        private float rivalHealth, rivalSpeed, nextRivalOffset, nextRivalKick, rivalFallAt, rivalRange, rivalVertical;
        private float rivalPursuit, rivalRecovery, rivalKickPenalty, minOffsetTime, maxOffsetTime, minKickTime, maxKickTime, harryKickPenalty;
        private Vector2 rivalOffset;
        private int Duration => mockGame ? rules.MockGameSeconds : rules.SnitchLessonSeconds;
        private string EndEvent => mockGame ? rules.MockEndEvent : rules.SnitchEndEvent;
        private sealed class Flyer
        {
            internal CharacterModel Model;
            internal CutsceneSpline Path;
            internal bool Bludger;
            internal float Time;
        }
        private readonly List<Flyer> flyers = new List<Flyer>();
        private float bludgerPenalty;
        private float broomRadius, rivalRadius, rivalHeight, bludgerRadius;
        private CharacterModel catcher;
        private Transform catchingHand;
        private CutsceneSpline winPath;
        private float catchStarted, winPathTime;

        internal static SnitchLesson Install(UnrealPackage map, PackageExport placed, CutsceneDirector director, Func<string,bool> dispatch, CampaignState league = null)
        {
            var gameRoot = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
            var game = UnrealPackage.Open(Path.Combine(gameRoot, "System", "hgame.u"));
            PackageExport Type(string name) => Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name == name);
            var lesson = director.gameObject.AddComponent<SnitchLesson>();
            lesson.rules = ActorProperties.Read(map, placed);
            lesson.league = league;
            int matchIndex = league == null ? 0 : Mathf.Clamp(league.QuidditchMatchIndex, 0, 5);
            var registry = director.GetComponent<CutActorRegistry>();
            if (!registry.IsDeclared(lesson.rules.CutName)) registry.Declare(lesson.rules.CutName);
            lesson.trigger = dispatch;
            lesson.dialogue = DialoguePlayback.GetOrCreate(director.gameObject, gameRoot);
            var broom = Type("BroomHarry");
            var settings = Type("QuidditchDirector");
            TaggedDefaults.TryFloat(game, settings, "SnitchTrackDistMax", out lesson.maxDistance);
            TaggedDefaults.TryFloat(game, settings, "SnitchTrackDistMin", out lesson.minDistance);
            TaggedDefaults.TryFloat(game, settings, "fSnitchTrackingOffset", out lesson.trackingOffset);
            TaggedDefaults.TryFloat(game, settings, "CameraTrailDist", out lesson.cameraDistance);
            TaggedDefaults.TryFloat(game, Type("QuidditchBar"), "fFlashTotalSeconds", out lesson.flashPeriod);
            TaggedDefaults.TryStruct(game, settings, "Tuning_HarryProgress", "HarryParameters", 0, out var tuning);
            float pursuitSeconds = BitConverter.ToSingle(tuning, league?.HasNimbus == true ? 4 : 0);
            lesson.pursuitRate = pursuitSeconds > .01f ? 100f / pursuitSeconds : 10f;
            lesson.hitPenalty = BitConverter.ToSingle(tuning, 16);
            lesson.bludgerPenalty = BitConverter.ToSingle(tuning, 8);
            lesson.harryKickPenalty = BitConverter.ToSingle(tuning, 20 + matchIndex * 4);
            TaggedDefaults.TryStruct(game, settings, "Tuning_Seeker", "SeekerParameters", matchIndex, out var rival);
            lesson.rivalPursuit = BitConverter.ToSingle(rival, 0);
            lesson.rivalRecovery = BitConverter.ToSingle(rival, 4);
            lesson.rivalKickPenalty = BitConverter.ToSingle(rival, 12);
            lesson.minOffsetTime = BitConverter.ToSingle(rival, 16);
            lesson.maxOffsetTime = BitConverter.ToSingle(rival, 20);
            lesson.minKickTime = BitConverter.ToSingle(rival, 24);
            lesson.maxKickTime = BitConverter.ToSingle(rival, 28);
            if (league != null)
            {
                TaggedDefaults.TryInt(game,broom,"WallDamage",out lesson.wallDamage);
                TaggedDefaults.TryFloat(game,broom,"AirSpeedNormal",out lesson.normalAirSpeed);
                TaggedDefaults.TryInt(game,Type("Bludger"),"Damage",out lesson.bludgerDamage);
                TaggedDefaults.TryBool(game,broom,"bInvincible",out lesson.invincible);
                if (league.HasArmor && TaggedDefaults.TryFloat(game, broom, "ArmorDamageScale", out float damageScale))
                    lesson.armorDamageScale = damageScale;
                lesson.seekerDamage=BitConverter.ToInt32(rival,32);
            }
            var quidPlayer = Type("QuidditchPlayer");
            TaggedDefaults.TryFloat(game, quidPlayer, "TrackingOffsetRange_Horz", out lesson.rivalRange);
            TaggedDefaults.TryFloat(game, quidPlayer, "TrackingOffsetRange_Vert", out lesson.rivalVertical);
            TaggedDefaults.TryFloat(game, quidPlayer, "CollisionRadius", out lesson.rivalRadius);
            TaggedDefaults.TryFloat(game, quidPlayer, "CollisionHeight", out lesson.rivalHeight);
            TaggedDefaults.TryFloat(game, broom, "CollisionRadius", out lesson.broomRadius);
            TaggedDefaults.TryFloat(game, Type("Bludger"), "CollisionRadius", out lesson.bludgerRadius);
            if (lesson.rules.MockGameSeconds == 0)
                TaggedDefaults.TryInt(game, Type("QuidditchLessonDirector"), "MockGameTime", out lesson.rules.MockGameSeconds);
            TaggedDefaults.TryFloat(game, broom, "TrackingOffsetRange_Horz", out lesson.horizontalRange);
            TaggedDefaults.TryFloat(game, broom, "TrackingOffsetRange_Vert", out lesson.verticalRange);
            var ball = Type("Snitch");
            TaggedDefaults.TryFloat(game, ball, "IPSpeed", out lesson.pathSpeed);
            TaggedDefaults.TryName(game, ball, "Path", out var pathName);
            CutsceneSpline.TryCreate(map, new[] {pathName, "speed=" + lesson.pathSpeed.ToString(CultureInfo.InvariantCulture)},
                0, out lesson.stadiumPath);
            CutsceneSpline.TryCreate(map, new[] {"IP_HarryWin_Loop", "speed=900"}, 0, out lesson.winPath);
            foreach (var e in LevelActors.InLevel(map))
            {
                string cls = map.ClassName(e);
                if (cls != "Chaser" && cls != "Keeper" && cls != "Bludger" && cls != "Quaffle" &&
                    cls != "Beater" && !cls.StartsWith("Beater", StringComparison.OrdinalIgnoreCase)) continue;
                var placedFlyer = ActorProperties.Read(map, e);
                if (string.IsNullOrEmpty(placedFlyer.QuidditchFlightPath) || string.IsNullOrEmpty(placedFlyer.CutName) ||
                    !registry.TryFind(placedFlyer.CutName, out var model)) continue;
                var flyerClass = Type(cls);
                float flightSpeed = 0;
                while (flyerClass != null && !TaggedDefaults.TryFloat(game, flyerClass, "IPSpeed", out flightSpeed))
                    flyerClass = flyerClass.SuperIndex > 0 ? game.Exports[flyerClass.SuperIndex - 1] : null;
                if (flightSpeed <= 0 || !CutsceneSpline.TryCreate(map, new[] {placedFlyer.QuidditchFlightPath,
                    "speed=" + flightSpeed.ToString(CultureInfo.InvariantCulture)}, 0, out var route)) continue;
                lesson.flyers.Add(new Flyer { Model = model, Path = route, Bludger = cls == "Bludger" });
            }
            for (int i = 1; i < lesson.comments.Length; i++)
            {
                lesson.comments[i] = new List<string>();
                if (!TaggedDefaults.TryStruct(game, Type("OliverWoodCommentMgr"), "Comments", "VarCommentInfo", i, out var group)) continue;
                foreach (Match match in Regex.Matches(System.Text.Encoding.ASCII.GetString(group), @"PC_[a-zA-Z0-9_]+"))
                    lesson.comments[i].Add(match.Value);
            }
            var menu = UnrealPackage.Open(Path.Combine(gameRoot, "Textures", "HP2_Menu.utx"));
            var textures = new SurfaceTextures(menu);
            lesson.emptyHud = BeanRoomTimer.ReadIcon(menu, textures, "HP2_QuidBarEmpty");
            lesson.fullHud = BeanRoomTimer.ReadIcon(menu, textures, "HP2_QuidBarFull");
            lesson.barHud = BeanRoomTimer.ReadIcon(menu, textures, "HP2QuidditchBarWhite");
            if (league == null) lesson.seekerHud = BeanRoomTimer.ReadIcon(menu, textures, "HP2_QuidBarGryf");
            lesson.seekerBar = BeanRoomTimer.ReadIcon(menu, textures, "HP2EnemyHealthEmpty");
            if (league != null) lesson.LoadLeague(map, game, Type("harry"), menu, textures);
            lesson.effects = director.gameObject.AddComponent<AudioSource>();
            lesson.effects.playOnAwake = false;
            return lesson;
        }

        internal bool Command(string command, HashSet<string> cues)
        {
            var words = command.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 2 || !string.Equals(words[0], rules.CutName, StringComparison.OrdinalIgnoreCase)) return false;
            if (words[1].Equals("SetEventCue", StringComparison.OrdinalIgnoreCase) && words.Length == 3 &&
                words[2].StartsWith("End=", StringComparison.OrdinalIgnoreCase))
            {
                pendingCues = cues;
                endCue = words[2].Substring(4);
                return true;
            }
            if (league != null && words[1].Equals("ContinueGame", StringComparison.OrdinalIgnoreCase)) return ResumeTrench();
            if (words[1].Equals("MakeSeekerLetGoOfSnitch", StringComparison.OrdinalIgnoreCase)) return ReleaseSnitch();
            bool leagueStart = league != null && words[1].Equals("StartGame", StringComparison.OrdinalIgnoreCase);
            bool mock = leagueStart || (league == null && words[1].Equals("StartMockGame", StringComparison.OrdinalIgnoreCase));
            if ((!mock && !words[1].Equals("StartSnitchLesson", StringComparison.OrdinalIgnoreCase)) ||
                phase != Phase.Idle || stadiumPath == null) return false;
            var registry = GetComponent<CutActorRegistry>();
            if (!registry.TryFind("Harry", out rider) || !registry.TryFind("Snitch", out snitch)) return false;
            if (mock && !registry.TryFind(leagueStart ? leagueSeeker : "GryffSeeker", out seeker)) return false;
            mockGame = mock;
            path = stadiumPath;
            walking = GetComponentInChildren<PreviewMovement>(true);
            cameraRig = GetComponentInChildren<StandardFollowCamera>(true);
            walking.enabled = false;
            cameraRig.enabled = false;
            snitch.Renderer.enabled = true;
            rider.Renderer.enabled = true;
            snitchScale = snitch.transform.localScale;
            pathTime = NearestPathTime(path, snitch.transform.parent.position);
            if (mockGame)
                foreach (var flyer in flyers)
                    flyer.Time = NearestPathTime(flyer.Path, flyer.Model.transform.parent.position);
            stadium = transform.Find("Map geometry")?.GetComponent<Collider>();
            trackDistance = maxDistance;
            nextPenalty = 0;
            start = Time.time;
            speakAt = start + 1f;
            progress = speed = 0;
            riderBank = rivalBank = 0f;
            offset = new Vector2(UnityEngine.Random.Range(-horizontalRange, horizontalRange),
                                 UnityEngine.Random.Range(-verticalRange, verticalRange));
            canReach = false;
            rivalHealth = 25f;
            stunned = false;
            rivalSpeed = nextRivalOffset = nextRivalKick = 0;
            spoken.Clear();
            phase = Phase.Pursuit;
            rider.PlaySequence("Fly_forward", true);
            if (!snitch.IsLoopingSequence("flap")) snitch.PlaySequence("flap", true);
            if (mock && seeker && !seeker.IsLoopingSequence("Fly_forward")) seeker.PlaySequence("Fly_forward", true);
            Play("Q_whistle_short");
            if (leagueStart) StartLeague();
            else Debug.Log((mockGame ? "Quidditch practice match started: " : "Snitch lesson started: ") + Duration + " s");
            return true;
        }

        private static float NearestPathTime(CutsceneSpline path, Vector3 point)
        {
            float result = 0, distance = float.PositiveInfinity;
            for (float t = 0; t < path.Duration; t += .1f)
            {
                float d = (path.Sample(t, out _) - point).sqrMagnitude;
                if (d < distance) { result = t; distance = d; }
            }
            return result;
        }

        private bool autoFinal = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-final-quidditch") >= 0;
        private float autoNextLog;

	private void Update()
	{
		if (league != null)
		{
			// A league match uses cutscene staging for the repeat intro, the win
			// hand-off to the hub and the final trench entry; those drops are not
			// player-caused and must not cost walking health (or kill a low-health
			// player in a reload loop). Walking falls are not part of a match, so
			// the protection stays active for every phase of the loaded league.
			if (!walking) walking = GetComponentInChildren<PreviewMovement>(true);
			walking?.ProtectFromFall();
		}
		if (Hp2.Player.CampaignPauseMenu.BlocksDebugInput) return;
		if (phase == Phase.Pursuit && autoFinal)
            {
                if (league != null && Time.time >= nextPenalty && flyingHealth < 60 &&
                    league.DrinkWiggenwell(flyingHealth, out int restored))
                {
                    flyingHealth = restored;
                    rider.PlaySequence("DrinkPotion", holdAtEnd: true);
                    Debug.Log($"Wiggenwell restored flight health to {restored}, {league.WiggenwellPotions} potions left");
                }
                Vector2 steering = new Vector2(Mathf.Clamp(-offset.x * .25f, -1f, 1f),
                    Mathf.Clamp((32f - offset.y) * .25f, -1f, 1f));
                float rivalDistance = seeker != null
                    ? Vector3.Distance(rider.transform.parent.position, seeker.transform.parent.position) / Metres
                    : float.PositiveInfinity;
                bool attack = rivalDistance < horizontalRange * 2f;
                bool catchNow = progress > 98f && canReach;
                ApplyFlight(steering, catchNow || attack, Time.deltaTime);
                if (Time.time >= autoNextLog)
                {
                    autoNextLog = Time.time + 1f;
                    Debug.Log($"QUID AUTO progress={progress:F2} reach={canReach} health={flyingHealth} rival={rivalHealth:F1} " +
                        $"rivalDistance={rivalDistance:F1} trench={inTrench} offset={offset} score={gryffScore}-{opponentScore}");
                }
            }
            else if (phase == Phase.Pursuit && !walking.ReplayInput)
            {
                if (Hp2.Player.CampaignPauseMenu.BlocksGameplayInput) return;
                if (PreviewMovement.UpdateMouseCapture())
                {
                    float gain = Hp2.Player.CampaignFrontEnd.MouseGain;
                    offset.x += Input.GetAxisRaw("Mouse X") * gain * horizontalRange;
                    offset.y += Input.GetAxisRaw("Mouse Y") * gain * verticalRange * (Hp2.Player.CampaignFrontEnd.InvertMouse ? -1 : 1);
                }
                if (league != null && Time.time >= nextPenalty &&
                    (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Q)) &&
                    league.DrinkWiggenwell(flyingHealth, out int restored))
                {
                    flyingHealth = restored;
                    rider.PlaySequence("DrinkPotion", holdAtEnd: true);
                    Debug.Log($"Wiggenwell restored flight health to {restored}, {league.WiggenwellPotions} potions left");
                }
                ApplyFlight(new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")),
                    Input.GetKeyDown(KeyCode.LeftControl) || Input.GetKeyDown(KeyCode.RightControl) ||
                    Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1), Time.deltaTime);
            }
            else if (phase == Phase.Caught)
            {
                if (league != null) SendLeagueResult();
                if (Time.time >= finishAt && (league == null || pendingCues != null)) Finish();
                else if (Time.time - catchStarted >= 25f / 30f)
                {
                    if (catcher == rider && !inTrench && winPath != null)
                    {
                        winPathTime += Time.deltaTime;
                        var destination = winPath.Sample(winPathTime, out var heading);
                        catcher.transform.parent.position = Vector3.MoveTowards(catcher.transform.parent.position, destination, 900f * Metres * Time.deltaTime);
                        if (heading.sqrMagnitude > .00001f) catcher.transform.parent.rotation = Quaternion.LookRotation(heading);
                    }
                    if (catchingHand)
                    {
                        snitch.transform.parent.position = catchingHand.TransformPoint(new Vector3(-3f, 0, 3f) * Metres);
                        snitch.Renderer.enabled = true;
                    }
                }
            }
            else if (phase == Phase.Whistle && !effects.isPlaying && Time.time >= whistleResumeUntil)
                Finish();
        }

        internal void ApplyFlight(Vector2 steer, bool action, float dt)
        {
            if (phase != Phase.Pursuit || dt <= 0) return;
            var actor = rider.transform.parent;
            Vector3 previousHeading = actor.forward;
            var ball = snitch.transform.parent;
            if (league != null && !TickLeague()) return;
            pathTime += dt;
            ball.position = path.Sample(pathTime, out var heading);
            if (heading.sqrMagnitude > .00001f) ball.rotation = Quaternion.LookRotation(heading);
            if (Time.time >= historyTime)
            {
                snitchHistory[historyNext] = ball.position;
                historyNext = (historyNext + 1) % snitchHistory.Length;
                historyCount = Mathf.Min(historyCount + 1, snitchHistory.Length);
                historyTime = Time.time + .15f;
            }
            offset += steer * (350f * dt);
            offset.x = Mathf.Clamp(offset.x, -horizontalRange, horizontalRange);
            offset.y = Mathf.Clamp(offset.y, -verticalRange, verticalRange);
            var target = ball.position + Metres * (ball.right * offset.x + ball.up * (offset.y - 32f));
            var delta = target - actor.position;
            float distance = delta.magnitude / Metres;
            trackDistance = Mathf.Max(minDistance, trackDistance - pursuitRate * dt);
            if (league != null && scorePhase == 1)
                trackDistance = Mathf.Max(trackDistance, Mathf.Lerp(maxDistance, minDistance, Mathf.Min(.9f, opponentScore / 100f)));
            if (distance > .01f)
            {
                actor.rotation = Quaternion.LookRotation(delta);
                float desiredSpeed = Mathf.Clamp(pathSpeed + (distance - maxDistance) / 50f * (1200f - pathSpeed), 0, 1200);
                speed = Mathf.MoveTowards(speed, desiredSpeed, (speed < 200 ? 1100f : 5000f) * dt);
                float travel = Mathf.Min(delta.magnitude, speed * Metres * dt);
                Vector3 headingToTarget = delta.normalized;
                if (stadium && stadium.Raycast(new Ray(actor.position, headingToTarget), out var hit, travel) && hit.normal.y > -.9999f)
                {
                    float untilWall = Mathf.Max(0, hit.distance - .01f);
                    actor.position += headingToTarget * untilWall;
                    Vector3 remainder = Vector3.ProjectOnPlane(headingToTarget * (travel - untilWall), hit.normal);
                    if (Mathf.Abs(hit.normal.y) < .985f)
                    {
                        Vector3 aim = ball.position;
                        float best = float.MaxValue;
                        for (int i = 0; i < historyCount; i++)
                        {
                            float error = Mathf.Abs(Vector3.Distance(actor.position, snitchHistory[i]) - 300f * Metres);
                            if (error >= best) continue;
                            best = error;
                            aim = snitchHistory[i];
                        }
                        Vector3 dodge = ((aim - actor.position).normalized + hit.normal * .8f) * .5f;
                        dodge.y = (dodge.y > 0 ? 1f : -1f) * (Mathf.Abs(dodge.z) + Mathf.Abs(dodge.x) * .5f);
                        remainder += Vector3.ProjectOnPlane(dodge.normalized * (175f * Metres * dt), hit.normal);
                    }
                    travel = remainder.magnitude;
                    headingToTarget = remainder.normalized;
                    if (travel > 0 && stadium.Raycast(new Ray(actor.position, headingToTarget), out var corner, travel))
                        travel = Mathf.Max(0, corner.distance - .01f);
                    if (Time.time >= nextPenalty)
                    {
                        if (normalAirSpeed > 0 && HurtInFlight((int)(wallDamage*speed/normalAirSpeed))) return;
                        trackDistance = Mathf.Min(maxDistance, trackDistance + .01f * hitPenalty * (maxDistance - minDistance));
                        nextPenalty = Time.time + 1f;
                        rider.PlaySequence("Bump", holdAtEnd: true);
                    }
                }
                actor.position += headingToTarget * travel;
            }
            float fraction = Mathf.InverseLerp(maxDistance, minDistance, trackDistance);
            var testPoint = ball.position - actor.forward * ((1f - fraction) * trackingOffset * Metres);
            if (mockGame)
            {
                foreach (var flyer in flyers)
                {
                    var pawn = flyer.Model.transform.parent;
                    flyer.Time += dt;
                    pawn.position = flyer.Path.Sample(flyer.Time, out var tangent);
                    if (tangent.sqrMagnitude > .00001f) pawn.rotation = Quaternion.LookRotation(tangent);
                    if (flyer.Bludger && Time.time >= nextPenalty &&
                        Vector3.Distance(pawn.position, actor.position) < (bludgerRadius + broomRadius) * Metres)
                    {
                        if (HurtInFlight((int)(bludgerDamage * .5f * armorDamageScale))) return;
                        trackDistance = Mathf.Min(maxDistance, trackDistance + .01f * bludgerPenalty * (maxDistance - minDistance));
                        nextPenalty = Time.time + 1f;
                        rider.PlaySequence("Bump", holdAtEnd: true);
                    }
                }
                if (AdvanceRival(ball, actor, dt)) return;
            }
            float rivalDistance = mockGame ? Vector3.Distance(actor.position, seeker.transform.parent.position) / Metres : float.PositiveInfinity;
            bool reach = Vector3.Dot(ball.position - actor.position, actor.forward) > 0 &&
                         Vector3.Distance(actor.position, testPoint) < 300f * Metres && rivalDistance > horizontalRange * 2.8f;
            canReach = reach;
            riderBank = UpdateBank(riderBank, previousHeading, actor.forward, dt);
            UpdateFlightLoop(rider, actor.forward.y, speed, riderBank, reach);
            progress = Mathf.Min(fraction * 100f, reach ? 100f : 98f);
            snitch.transform.localScale = snitchScale * (.5f + 1.5f * fraction);
            var view = cameraRig.transform;
            var cameraPosition = actor.position + (actor.up * 25f - actor.forward * cameraDistance) * Metres;
            float smoothing = 1f - Mathf.Exp(-10f * dt);
            view.SetPositionAndRotation(Vector3.Lerp(view.position, cameraPosition, smoothing),
                Quaternion.Slerp(view.rotation, actor.rotation, smoothing));
            if (action && rivalDistance < horizontalRange * 2f && !stunned)
            {
                var targetDelta = seeker.transform.parent.position - actor.position;
                bool kick = targetDelta.y <= -rivalHeight * Metres / 3f ||
                    (targetDelta.y < rivalHeight * Metres / 3f && UnityEngine.Random.value < .5f);
                string side = Vector3.Dot(actor.right, targetDelta) < 0 ? "Left" : "Right";
                rider.PlaySequence((kick ? "Kick" : "Push") + side, tween: .2f, holdAtEnd: true);
                if (rivalDistance < 3f * broomRadius)
                {
                    rivalHealth -= rivalKickPenalty;
                    stunned = rivalHealth <= 1;
                    if (stunned) { rivalHealth = .1f; rivalFallAt = Time.time + 3f; }
                    seeker.PlaySequence(stunned ? "Stunned" : "Bump", holdAtEnd: true);
                }
            }
            else if (action && canReach)
            {
                if (progress > 98f && (league == null || !finalMatch || inTrench))
                {
                    BeginCatch(rider);
                    if (league != null) { ResolveLeague(true); return; }
                    string wonEvent = mockGame ? rules.MockWonEvent : rules.SnitchCaughtEvent;
                    Debug.Log("Snitch caught on action at " + progress + "%: " + wonEvent);
                    trigger(wonEvent);
                    return;
                }
                rider.PlaySequence("Miss", holdAtEnd: true);
            }
            if (league != null) return;
            if (Time.time - start >= Duration)
            {
                if (SpeechRemaining() > .01f) return;
                phase = Phase.Whistle;
                Play("Q_whistle_long");
                return;
            }
            if (Time.time >= speakAt)
            {
                int group = progress > 98 ? 6 : rivalDistance <= horizontalRange * 2.8f ? 3 : progress > 97 && !reach ? 5 : progress > 80 ? 4 : mockGame ? 2 : 1;
                if (!Speak(group)) Speak(2);
                speakAt = Time.time + SpeechRemaining() + UnityEngine.Random.Range(2f,4f);
            }
        }

        private static float UpdateBank(float bank, Vector3 previous, Vector3 current, float dt)
        {
            Vector3 before = Vector3.ProjectOnPlane(previous, Vector3.up);
            Vector3 after = Vector3.ProjectOnPlane(current, Vector3.up);
            float degreesPerSecond = Vector3.SignedAngle(before, after, Vector3.up) / dt;
            float target = Mathf.Clamp(.18f * degreesPerSecond, -30f, 30f);
            return Mathf.Lerp(bank, target, 1f - Mathf.Exp(-8f * dt));
        }

        private static void UpdateFlightLoop(CharacterModel model, float verticalHeading, float airSpeed, float bank, bool reach)
        {
            if (model.ActiveOneShot != null) return;
            // Unreal compares the signed pitch with 1000 of its 65536 units per full turn.
            const float pitchThreshold = .09572699f;
            string clip;
            if (reach) clip = "GrabAttemptRight";
            else if (bank > 5.5f) clip = "Turn_Right";
            else if (bank < -5.5f) clip = "Turn_Left";
            else if (verticalHeading > pitchThreshold) clip = "Pull_Up";
            else if (verticalHeading < -pitchThreshold) clip = "Dive";
            else clip = airSpeed < 50f ? "hover" : "Fly_forward";
            if (!model.HasSequence(clip)) clip = "Fly_forward";
            if (!model.IsLoopingSequence(clip)) model.PlaySequence(clip, true, tween: .2f);
        }

        private float SpeechRemaining() => Mathf.Max(AudioRemaining(speech), speechResumeUntil - Time.time);
        private bool AdvanceRival(Transform ball, Transform player, float dt)
        {
            var actor = seeker.transform.parent;
            Vector3 previousHeading = actor.forward;
            if (Time.time >= nextRivalOffset)
            {
                rivalOffset = rivalHealth < 95 ? new Vector2(UnityEngine.Random.Range(-rivalRange,rivalRange),
                    UnityEngine.Random.Range(-rivalVertical,rivalVertical)) : Vector2.zero;
                nextRivalOffset = Time.time + UnityEngine.Random.Range(minOffsetTime,maxOffsetTime);
            }
            var target = ball.position + (ball.right * rivalOffset.x + ball.up * (rivalOffset.y - 32f)) * Metres;
            if (stunned && Time.time > rivalFallAt) target -= ball.forward * (500f * Metres);
            var direction = target - actor.position;
            float speedGoal = Mathf.Clamp(pathSpeed + (direction.magnitude / Metres - maxDistance) / 50f * (1200f - pathSpeed), 0, 1200);
            rivalSpeed = Mathf.MoveTowards(rivalSpeed, speedGoal, dt * (rivalSpeed < 150 ? 500 : 5000));
            actor.position = Vector3.MoveTowards(actor.position, target, rivalSpeed * Metres * dt);
            if (direction.sqrMagnitude > .001f) actor.rotation = Quaternion.LookRotation(direction);
            if (stunned)
            {
                // Pursue skips QuidditchPlayer.Tick while stunned. Recovery starts on GetBackOnPath.
                if (Time.time >= rivalFallAt) rivalHealth += 25 / rivalRecovery * dt;
                if (rivalHealth >= 25) stunned = false;
            }
            else if (Vector3.Distance(actor.position, ball.position) < 500f * Metres)
                rivalHealth += 75 / rivalPursuit * dt;
            if (!stunned && Time.time >= nextRivalKick)
            {
                if (rivalHealth < 95 && Vector3.Distance(actor.position, player.position) < 3 * rivalRadius * Metres && Time.time >= nextPenalty)
                {
                    if (HurtInFlight((int)(seekerDamage * .5f * armorDamageScale))) return true;
                    trackDistance = Mathf.Min(maxDistance, trackDistance + .01f * harryKickPenalty * (maxDistance - minDistance));
                    nextPenalty = Time.time + 1f;
                    rider.PlaySequence("Bump", holdAtEnd: true);
                }
                nextRivalKick = Time.time + UnityEngine.Random.Range(minKickTime,maxKickTime);
            }
            rivalBank = UpdateBank(rivalBank, previousHeading, actor.forward, dt);
            if (!stunned) UpdateFlightLoop(seeker, actor.forward.y, rivalSpeed, rivalBank, false);
            if (rivalHealth < 100) return false;
            if (league != null && finalMatch && !inTrench) return false;
            BeginCatch(seeker);
            if (league != null) { ResolveLeague(false); return true; }
            Debug.Log("Practice seeker caught the snitch: " + rules.MockLostEvent);
            trigger(rules.MockLostEvent);
            return true;
        }
        private void BeginCatch(CharacterModel winner)
        {
            phase = Phase.Caught;
            catcher = winner;
            catchingHand = Array.Find(winner.Bones, bone => bone && bone.name.Equals("RightHand", StringComparison.OrdinalIgnoreCase));
            catchStarted = Time.time;
            if (winner == rider && !inTrench && winPath != null) winPathTime = NearestPathTime(winPath, winner.transform.parent.position);
            if (!winner.PlaySequence("Catch", tween: .1f, onFinished: () => HoldCatch(winner), holdAtEnd: true))
                HoldCatch(winner);
            Play("Q_snitch_catch");
            snitch.Renderer.enabled = false;
            snitch.transform.localScale = snitchScale;
            finishAt = Time.time + Mathf.Max(5f, SpeechRemaining());
        }

        private void HoldCatch(CharacterModel winner)
        {
            if (phase == Phase.Caught && catcher == winner) winner.PlaySequence("Hold", true);
        }
        private bool Speak(int group)
        {
            var available = comments[group].FindAll(line => !spoken.Contains(line));
            if (available.Count == 0) return false;
            string id = available[UnityEngine.Random.Range(0,available.Count)];
            if (!dialogue.TryStart(id, out speech)) return false;
            spoken.Add(id);
            return true;
        }

        private bool ReleaseSnitch()
        {
            if (catcher != null)
            {
                catcher.PlaySequence("Fly_forward", true);
                catcher = null;
                catchingHand = null;
            }
            if (phase != Phase.Idle) Cursor.lockState = CursorLockMode.None;
            phase = Phase.Idle;
            resultPending = false;
            if (snitch != null)
            {
                snitch.Renderer.enabled = true;
                if (snitchScale != Vector3.zero) snitch.transform.localScale = snitchScale;
            }
            Debug.Log("Snitch released by seeker");
            return true;
        }

        private void Finish()
        {
            string completed = league != null ? (finalMatch ? rules.LeagueFinalEnd : rules.MockEndEvent) : EndEvent;
            Debug.Log((league == null ? "Snitch lesson finished: " : "Quidditch match finished: ") + completed);
            phase = Phase.Idle;
            Cursor.lockState = CursorLockMode.None;
            snitch.Renderer.enabled = false;
            snitch.transform.localScale = snitchScale;
            if (pendingCues != null) pendingCues.Add(endCue);
            pendingCues = null;
            cameraRig.enabled = true;
            if (!string.IsNullOrEmpty(completed) && completed != "None") trigger(completed);
        }

        private void Play(string name) => GetComponent<MapSoundEffects>()?.PlayAt(effects, "Quidditch_sfx." + name);
        private void OnGUI()
        {
            if (phase != Phase.Pursuit || !emptyHud || !barHud || Event.current.type != EventType.Repaint) return;
            float scale = Screen.height / 480f;
            if (league != null) DrawLeagueScore(scale);
            if (mockGame && seekerHud && seekerBar)
            {
                float left = 4f * scale, top = Screen.height - 110f * scale;
                GUI.DrawTextureWithTexCoords(new Rect(left, top, QuidIconSize * scale, QuidIconSize * scale),
                    seekerHud, new Rect(0,1,1,-1));
                float rivalWidth = Mathf.Clamp01(rivalHealth / 100f) * 116f;
                GUI.DrawTextureWithTexCoords(new Rect(left + 5f * scale, top + 83f * scale, rivalWidth * scale, QuidIconSize * scale),
                    seekerBar, new Rect(0,1,rivalWidth / QuidIconSize,-1));
            }
            float x = Screen.width - 132 * scale, y = Screen.height - 80 * scale;
            bool flash = progress > 98 && fullHud && flashPeriod > 0 && Mathf.Repeat(Time.time, flashPeriod) < flashPeriod * .5f;
            var frame = flash ? fullHud : emptyHud;
            GUI.DrawTextureWithTexCoords(new Rect(x, y, QuidIconSize * scale, QuidIconSize * scale), frame, new Rect(0, 1, 1, -1));
            if (flash) return;
            float width = 117f * Mathf.Floor(progress) / 100f;
            var oldColor = GUI.color;
            GUI.color = new Color32(210,145,0,255);
            GUI.DrawTextureWithTexCoords(new Rect(x + 4 * scale, y + 52 * scale, width * scale, QuidIconSize * scale),
                barHud, new Rect(0, 1, width / QuidIconSize, -1));
            GUI.color = oldColor;
        }

        private void OnDestroy()
        {
            if (phase != Phase.Idle) Cursor.lockState = CursorLockMode.None;
            if (emptyHud) Destroy(emptyHud);
            if (fullHud) Destroy(fullHud);
            if (barHud) Destroy(barHud);
            if (seekerHud) Destroy(seekerHud);
            if (seekerBar) Destroy(seekerBar);
            if (gryffIcon) Destroy(gryffIcon);
            if (opponentIcon) Destroy(opponentIcon);
        }
    }
}
