using System;
using System.IO;
using Hp2.Actors;
using Hp2.Packages;
using Hp2.Geometry;
using Hp2.Music;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Actors
{
    internal sealed class ChallengeSettings
    {
        public int? Max, Start, Points, WarnAt, StarValue;
        public string TimeUp, Restart, Warning;
    }
}

namespace Hp2.Cutscenes
{
    public sealed partial class CutsceneDirector
    {
        private ChallengeSettings challenge;
        private string challengeLevel;
        private int challengeScore, challengeStarCount, collectedStars;
        private bool challengeActive, warningSent, challengeTallied;
        private float scoreClock;
        private enum TallyPhase { Idle, Count, HoldScore, HoldAwards }
        [Serializable]
        private sealed class TallyCheckpoint
        {
            public TallyPhase phase;
            public string cue;
            public int high, award, step;
            public float time;
        }
        private TallyPhase tallyPhase;
        private Instance tallyOwner;
        private string tallyCue;
        private int tallyHigh, tallyAward, tallyStep;
        private float tallyTime;
        private AudioSource tallyAudio;
        private Texture2D[] scoreIcons;
        private GUIStyle scoreStyle;
        private GUIStyle starCountStyle;
        private const float StarFadeIn = .5f, StarHold = 3f, StarFadeOut = .2f;
        internal int DebugStarCount => collectedStars;
        internal int DebugStarTotal => challengeStarCount;
        internal int DebugChallengeScore => challengeScore;
        internal bool DebugChallengeRunning => challengeActive;

        internal void SetDebugChallenge(int stars, int score)
        {
            if (stars != collectedStars)
            {
                collectedStars = stars;
                starCounterSince = Time.time;
                starCounterUntil = Time.time + StarFadeIn + StarHold + StarFadeOut;
            }
            challengeScore = score;
        }
        private float starCounterSince, starCounterUntil;

        internal bool ChallengeTallyInProgress => tallyPhase != TallyPhase.Idle;

        private TallyCheckpoint CaptureTally(Instance owner)
        {
            if (tallyPhase == TallyPhase.Idle || tallyOwner != owner) return null;
            return new TallyCheckpoint
            {
                phase = tallyPhase, cue = tallyCue, high = tallyHigh, award = tallyAward, step = tallyStep, time = tallyTime
            };
        }

        private void RestoreTally(Instance owner, TallyCheckpoint saved)
        {
            if (saved == null || challengeTallied || tallyPhase != TallyPhase.Idle || saved.phase == TallyPhase.Idle) return;
            tallyOwner = owner;
            tallyPhase = saved.phase;
            tallyCue = saved.cue;
            tallyHigh = saved.high;
            tallyAward = saved.award;
            tallyStep = saved.step;
            tallyTime = saved.time;
        }

        private void BeginTally(Instance owner, string cue, int best, bool masteredNow)
        {
            tallyOwner = owner;
            tallyCue = cue;
            tallyHigh = best;
            tallyAward = Math.Max(0, ScorePoints(challengeScore) - ScorePoints(best)) + (masteredNow ? 50 : 0);
            tallyStep = 0;
            tallyTime = 0;
            tallyPhase = challengeScore > best ? TallyPhase.Count : TallyPhase.HoldScore;
            if (skipDisplay) FinishTally();
        }

        private void FinishTally()
        {
            if (tallyPhase == TallyPhase.Idle) return;
            tallyAudio?.Stop();
            state.AwardGryffindorPoints(tallyAward);
            state.RecordChallenge(challengeLevel, challengeScore);
            Debug.Log($"Challenge {challengeLevel} tally score={challengeScore} best={state.ChallengeBest(challengeLevel)} award={tallyAward}");
            if (!string.IsNullOrEmpty(tallyCue)) tallyOwner.Cues.Add(tallyCue);
            challengeTallied = true;
            tallyPhase = TallyPhase.Idle;
            tallyOwner = null;
            tallyCue = null;
        }

        private void TickTally()
        {
            if (tallyPhase == TallyPhase.Idle) return;
            if (skipDisplay) { FinishTally(); return; }
            tallyTime += Time.deltaTime;
            switch (tallyPhase)
            {
                case TallyPhase.Count:
                    if (tallyStep == 0)
                    {
                        if (Time.deltaTime <= 0) return;
                        tallyStep = Math.Max(1, (int)((challengeScore - tallyHigh) * Time.deltaTime / 3f));
                    }
                    if (tallyHigh < challengeScore)
                    {
                        if (!tallyAudio) tallyAudio = gameObject.AddComponent<AudioSource>();
                        if (!tallyAudio.isPlaying) GetComponent<MapSoundEffects>()?.PlayAt(tallyAudio, "menu_sfx.score_tally_up");
                        tallyHigh = Math.Min(challengeScore, tallyHigh + tallyStep);
                        return;
                    }
                    tallyAudio?.Stop();
                    tallyPhase = TallyPhase.HoldScore;
                    tallyTime = 0;
                    break;
                case TallyPhase.HoldScore:
                    if (tallyTime >= 4) { tallyPhase = TallyPhase.HoldAwards; tallyTime = 0; }
                    break;
                case TallyPhase.HoldAwards:
                    if (tallyTime >= 5) FinishTally();
                    break;
            }
        }

        private void DrawChallenge()
        {
            if (Event.current.type == EventType.Repaint && tallyPhase == TallyPhase.Idle && captures == 0 &&
                !Hp2.Player.CampaignPauseMenu.BlocksGameplayInput && Time.time < starCounterUntil)
            {
                if (scoreIcons == null) LoadScoreIcons();
                float alpha = Mathf.Clamp01(Mathf.Min((Time.time - starCounterSince) / StarFadeIn,
                    (starCounterUntil - Time.time) / StarFadeOut));
                PickupBanner.DrawStatus(scoreIcons[4], PickupBanner.IconRect(PickupBanner.Kind.Star),
                    collectedStars + "/" + challengeStarCount, alpha, ref starCountStyle);
            }
            if (tallyPhase == TallyPhase.Idle && (!challengeActive || captures != 0)) return;
            if (scoreIcons == null) LoadScoreIcons();

            float scale = Screen.height / 480f;
            float center = Screen.width * .5f;
            scoreStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(13 * scale));

            void Icon(int index, float x, float y)
            {
                var texture = scoreIcons[index];
                var rect = new Rect(center + x * scale, y * scale, texture.width * scale, texture.height * scale);
                // Unreal stores the upper scanline first.
                GUI.DrawTextureWithTexCoords(rect, texture, new Rect(0, 1, 1, -1));
            }

            void Count(string text, float x, float y, bool shadow = false)
            {
                var rect = new Rect(center + (x - 36) * scale, (y - 12) * scale, 72 * scale, 24 * scale);
                scoreStyle.normal.textColor = Color.black;
                if (shadow)
                {
                    GUI.Label(new Rect(rect.x + scale, rect.y + scale, rect.width, rect.height), text, scoreStyle);
                    scoreStyle.normal.textColor = Color.white;
                }
                GUI.Label(rect, text, scoreStyle);
            }

            if (tallyPhase == TallyPhase.HoldAwards)
            {
                // The crest uses a 72x98 visible area of its 128x128 texture.
                const float crestX = -36, crestY = 2, beansX = crestX - 94, starsX = crestX + 102, sideY = 19;
                Icon(2, crestX, crestY);
                Icon(3, beansX, sideY);
                Icon(4, starsX, sideY);
                Count(tallyAward.ToString(), crestX + 60, crestY + 86, true);
                Count(state.BeanCount.ToString(), beansX + 50, sideY + 58, true);
                Count(collectedStars + "/" + challengeStarCount, starsX + 50, sideY + 58, true);
                return;
            }
            bool live = tallyPhase == TallyPhase.Idle;
            float top = live ? 4 : 2;
            float baseline = top + (live ? 65 : 115);
            Icon(live ? 0 : 1, -64, top);
            Count(challengeScore.ToString(), -64 + (live ? 32 : 30), baseline);
            Count((live ? state.ChallengeBest(challengeLevel) : tallyHigh).ToString(), 29, baseline);
        }

        private void LoadScoreIcons()
        {
            var menu = UnrealPackage.Open(Path.Combine(dataRoot, "Textures", "HP2_Menu.utx"));
            var decoder = new SurfaceTextures(menu);
            string[] names = { "HP2ChallengeScore", "HP2BigChallengeScore", "HP2GriffindorCrest", "HP2BeanCounter", "HP2StarCounter" };
            scoreIcons = new Texture2D[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int reference = Array.FindIndex(menu.Exports, entry => names[i].Equals(entry.Name, StringComparison.OrdinalIgnoreCase)) + 1;
                var image = decoder.Read(reference, true);
                var texture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false)
                    { name = image.Name, wrapMode = TextureWrapMode.Clamp };
                texture.SetPixelData(image.Rgba, 0);
                texture.Apply(false, true);
                scoreIcons[i] = texture;
            }
            scoreStyle = new GUIStyle(GUI.skin.label)
                { alignment = TextAnchor.MiddleCenter, padding = new RectOffset(), fontStyle = FontStyle.Bold };
        }

        // OnDestroy for scoreIcons moved to CutsceneDirector.cs — a same-named OnDestroy in both
        // files of this partial class was a duplicate-member compile error.

        private void LoadChallenge(UnrealPackage map, PackageExport actor)
        {
            challengeLevel = Path.GetFileNameWithoutExtension(map.Path);
            challenge = ActorProperties.Read(map, actor).Challenge;
            var game = UnrealPackage.Open(Path.Combine(dataRoot, "System", "hgame.u"));
            var cls = Array.Find(game.Exports, item => item.Name == "ChallengeScoreManager" && item.ClassIndex == 0);
            int Default(string property) => TaggedDefaults.TryInt(game, cls, property, out int value) ? value : 0;
            challenge.Max ??= Default("nMaxScore");
            challenge.Start ??= Default("nStartScore");
            challenge.Points ??= Default("nMaxHousePoints");
            challenge.WarnAt ??= Default("nWarnTimeAlmostUp");
            challenge.StarValue ??= Default("STAR_VALUE");
        }

        public void PickUpChallengeStar(bool final)
        {
            if (final)
            {
                challengeActive = false;
                starCounterUntil = 0;
                return;
            }
            collectedStars++;
            if (Time.time >= starCounterUntil) starCounterSince = Time.time;
            starCounterUntil = Mathf.Max(Time.time, starCounterSince + StarFadeIn) + StarHold + StarFadeOut;
            if (challengeActive) challengeScore += challenge.StarValue.Value;
        }

        private void TickChallenge()
        {
            TickTally();
            if (!challengeActive || captures > 0) return;
            scoreClock += Time.deltaTime;
            while (scoreClock >= 1f && challengeActive)
            {
                scoreClock -= 1f;
                challengeScore = Mathf.Max(0, challengeScore - 1);
                string signal = null;
                if (challengeScore == 0)
                {
                    signal = state.ChallengeBest(challengeLevel) == 0 ? challenge.Restart : challenge.TimeUp;
                    challengeActive = false;
                }
                else if (!warningSent && challengeScore <= challenge.WarnAt.Value)
                {
                    warningSent = true;
                    signal = challenge.Warning;
                }
                if (!string.IsNullOrEmpty(signal)) dispatchTrigger(signal);
            }
        }

        private int ScorePoints(int score)
        {
            int max = challenge.Max.Value, points = challenge.Points.Value;
            if (score <= 0 || max <= 0) return 0;
            if (score < max / 3) return points * score / (2 * max);
            if (score < 2 * max / 3) return points * score / max - points / 6;
            if (score < max) return 3 * points * score / (2 * max) - points / 2;
            return points;
        }

        private bool RunChallengeCommand(Instance instance, string command)
        {
            var words = command.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            int best = state.ChallengeBest(challengeLevel);
            bool mastered = challenge.Max > 0 && best >= challenge.Max;
            bool justMastered = !mastered && challenge.Max > 0 && challengeScore >= challenge.Max;
            if (words.Length == 4 && words[0].Equals("If", StringComparison.OrdinalIgnoreCase) &&
                words[2].Equals("Cue", StringComparison.OrdinalIgnoreCase))
            {
                bool answer;
                switch (words[1].ToLowerInvariant())
                {
                    case "challengeisfirsttime": answer = best == 0; break;
                    case "challengepreviouslybeaten": answer = best > 0 && !mastered; break;
                    case "challengepreviouslymastered": answer = mastered; break;
                    case "challengejustmastered": answer = justMastered; break;
                    case "challengejustwonfirsttime": answer = best == 0 && challengeScore > 0 && !justMastered; break;
                    case "challengeworsethanbefore": answer = challengeScore <= best && !mastered; break;
                    case "challengenewbestscore": answer = best > 0 && challengeScore > best && !justMastered && !mastered; break;
                    case "challengemissedstars": answer = collectedStars < challengeStarCount || challengeStarCount == 0; break;
                    default: return false;
                }
                if (answer) instance.Cues.Add(words[3]);
                return true;
            }
            if (words.Length == 2 && words[1].Equals("ChallengeScoreManager", StringComparison.OrdinalIgnoreCase))
                return words[0].Equals("Capture", StringComparison.OrdinalIgnoreCase) ||
                    words[0].Equals("ReCapture", StringComparison.OrdinalIgnoreCase) ||
                    words[0].Equals("Release", StringComparison.OrdinalIgnoreCase);
            if (words.Length < 2 || !words[0].Equals("ChallengeScoreManager", StringComparison.OrdinalIgnoreCase)) return false;
            switch (words[1].ToLowerInvariant())
            {
                case "beginchallenge":
                    challengeScore = challenge.Start.Value;
                    scoreClock = 0;
                    collectedStars = 0;
                    starCounterUntil = 0;
                    warningSent = challengeTallied = false;
                    challengeActive = true;
                    Debug.Log($"Challenge {challengeLevel} started at {challengeScore}, star value {challenge.StarValue}, maximum {challenge.Max}");
                    break;
                case "endchallenge": challengeActive = false; break;
                case "tallychallenge":
                    string cue = words.Length == 3 && words[2].StartsWith("*") ? words[2].Substring(1) : null;
                    if (!challengeTallied && tallyPhase == TallyPhase.Idle) BeginTally(instance, cue, best, justMastered);
                    else if (challengeTallied && !string.IsNullOrEmpty(cue)) instance.Cues.Add(cue);
                    return true;
                default: return false;
            }
            if (words.Length == 3 && words[2].StartsWith("*") && words[2].Length > 1) instance.Cues.Add(words[2].Substring(1));
            return true;
        }
    }
}
