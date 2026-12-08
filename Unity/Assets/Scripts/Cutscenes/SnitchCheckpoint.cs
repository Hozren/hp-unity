using System;
using System.Collections;
using System.Collections.Generic;
using Hp2.Models;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Cutscenes
{
    internal sealed partial class SnitchLesson
    {
        private float speechResumeUntil, whistleResumeUntil;

        [Serializable] private sealed class Snapshot
        {
            public Phase phase;
            public bool mock, reach, stunned, inTrench, resultPending, won, moving, following, hadCueSink;
            public int catcher, gryffScore, opponentScore, scorePhase, flyingHealth, historyCount, historyNext;
            public float start, pathTime, progress, speed, finishAt, speakAt, trackDistance, nextPenalty;
            public float health, rivalSpeed, nextRivalOffset, nextRivalKick, rivalFallAt, nextScore, resultAt;
            public float historyAt, catchAt, winPathTime, speechWait, whistleWait;
            public float riderBank, rivalBank;
            public Vector2 offset, rivalOffset;
            public Vector3 baseSnitchScale, shownSnitchScale, cameraPosition;
            public Quaternion cameraRotation;
            public float[] flyerTimes;
            public Vector3[] history;
            public List<string> spoken;
            public string resultEvent, endCue;
        }

        internal bool UsesCueSink(HashSet<string> cues) => pendingCues == cues;
        internal void RestoreCueSink(HashSet<string> cues) => pendingCues = cues;

        private static float AudioRemaining(AudioSource source) =>
            source && source.isPlaying && source.clip ? Mathf.Max(0f, source.clip.length - source.time) : 0f;

        public string CaptureCheckpoint()
        {
            if (phase == Phase.Idle && pendingCues == null) return null;
            float now = Time.time;
            var view = cameraRig ? cameraRig.transform : null;
            var saved = new Snapshot {
                phase = phase, mock = mockGame, reach = canReach, stunned = stunned, inTrench = inTrench,
                resultPending = resultPending, won = LeagueWon, moving = walking && walking.enabled,
                hadCueSink = pendingCues != null,
                following = cameraRig && cameraRig.enabled, catcher = !catcher ? 0 : catcher == rider ? 1 : 2,
                gryffScore = gryffScore, opponentScore = opponentScore, scorePhase = scorePhase, flyingHealth = flyingHealth,
                historyCount = historyCount, historyNext = historyNext, start = start - now, pathTime = pathTime,
                progress = progress, speed = speed, finishAt = finishAt - now, speakAt = speakAt - now,
                trackDistance = trackDistance, nextPenalty = nextPenalty - now, health = rivalHealth, rivalSpeed = rivalSpeed,
                nextRivalOffset = nextRivalOffset - now, nextRivalKick = nextRivalKick - now, rivalFallAt = rivalFallAt - now,
                nextScore = nextScore - now, resultAt = resultEventTime - now, historyAt = historyTime - now,
                catchAt = catchStarted - now, winPathTime = winPathTime, speechWait = Mathf.Max(0f, SpeechRemaining()),
                riderBank = riderBank, rivalBank = rivalBank,
                whistleWait = phase == Phase.Whistle ? Mathf.Max(AudioRemaining(effects), whistleResumeUntil - now) : 0f,
                offset = offset, rivalOffset = rivalOffset, baseSnitchScale = snitchScale,
                shownSnitchScale = snitch ? snitch.transform.localScale : Vector3.one,
                cameraPosition = view ? view.position : Vector3.zero, cameraRotation = view ? view.rotation : Quaternion.identity,
                flyerTimes = flyers.ConvertAll(flyer => flyer.Time).ToArray(), history = snitchHistory,
                spoken = new List<string>(spoken), resultEvent = resultEvent, endCue = endCue
            };
            return JsonUtility.ToJson(saved);
        }

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            endCue = saved.endCue;
            if (saved.hadCueSink) pendingCues ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            else pendingCues = null;
            if (saved.phase == Phase.Idle) return;
            var registry = GetComponent<CutActorRegistry>();
            if (!registry || !registry.TryFind("Harry", out rider) || !rider ||
                !registry.TryFind("Snitch", out snitch) || !snitch) return;
            string rival = league != null ? leagueSeeker : "GryffSeeker";
            if (saved.mock && (string.IsNullOrEmpty(rival) || !registry.TryFind(rival, out seeker) || !seeker)) return;
            var savedPath = saved.inTrench ? trench : stadiumPath;
            if (savedPath == null) return;
            walking = GetComponentInChildren<PreviewMovement>(true);
            cameraRig = GetComponentInChildren<StandardFollowCamera>(true);
            if (!walking || !cameraRig) return;
            walking.enabled = saved.moving;
            cameraRig.enabled = saved.following;
            cameraRig.transform.SetPositionAndRotation(saved.cameraPosition, saved.cameraRotation);
            stadium = transform.Find("Map geometry")?.GetComponent<Collider>();
            path = savedPath;
            float now = Time.time;
            phase = saved.phase;
            mockGame = saved.mock;
            canReach = saved.reach;
            stunned = saved.stunned;
            inTrench = saved.inTrench;
            resultPending = saved.resultPending;
            LeagueWon = saved.won;
            gryffScore = saved.gryffScore;
            opponentScore = saved.opponentScore;
            scorePhase = saved.scorePhase;
            flyingHealth = saved.flyingHealth;
            start = now + saved.start;
            pathTime = saved.pathTime;
            progress = saved.progress;
            speed = saved.speed;
            riderBank = saved.riderBank;
            rivalBank = saved.rivalBank;
            finishAt = now + saved.finishAt;
            speakAt = now + saved.speakAt;
            trackDistance = saved.trackDistance;
            nextPenalty = now + saved.nextPenalty;
            rivalHealth = saved.health;
            rivalSpeed = saved.rivalSpeed;
            nextRivalOffset = now + saved.nextRivalOffset;
            nextRivalKick = now + saved.nextRivalKick;
            rivalFallAt = now + saved.rivalFallAt;
            nextScore = now + saved.nextScore;
            resultEventTime = now + saved.resultAt;
            historyTime = now + saved.historyAt;
            catchStarted = now + saved.catchAt;
            winPathTime = saved.winPathTime;
            speechResumeUntil = now + saved.speechWait;
            whistleResumeUntil = now + saved.whistleWait;
            offset = saved.offset;
            rivalOffset = saved.rivalOffset;
            resultEvent = saved.resultEvent;
            snitchScale = saved.baseSnitchScale;
            snitch.transform.localScale = saved.shownSnitchScale;
            spoken.Clear();
            if (saved.spoken != null) spoken.UnionWith(saved.spoken);
            if (saved.history?.Length == snitchHistory.Length)
            {
                Array.Copy(saved.history, snitchHistory, snitchHistory.Length);
                historyCount = Mathf.Clamp(saved.historyCount, 0, snitchHistory.Length);
                historyNext = Mathf.Clamp(saved.historyNext, 0, snitchHistory.Length - 1);
            }
            if (saved.flyerTimes != null)
                for (int i = 0; i < Mathf.Min(flyers.Count, saved.flyerTimes.Length); i++)
                    flyers[i].Time = saved.flyerTimes[i];
            catcher = saved.catcher == 1 ? rider : saved.catcher == 2 ? seeker : null;
            if (catcher)
            {
                catchingHand = Array.Find(catcher.Bones, bone => bone && bone.name.Equals("RightHand", StringComparison.OrdinalIgnoreCase));
                StartCoroutine(ResumeCatch());
            }
        }

        private IEnumerator ResumeCatch()
        {
            yield return null;
            var winner = catcher;
            if (phase == Phase.Caught && winner)
                winner.OnSequenceFinished("Catch", () => HoldCatch(winner), completeIfHeld: true);
        }
    }
}
