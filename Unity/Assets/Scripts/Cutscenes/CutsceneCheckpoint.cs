using System;
using System.Collections.Generic;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Cutscenes
{
    public sealed partial class CutsceneDirector
    {
        [Serializable] private sealed class SavedThread { public int line; public double wait; public List<string> holds=new List<string>(); }
        [Serializable] private sealed class SavedActor
        {
            public bool played, inside, bump, holdsPlayer, holdsCamera, receivesSnitchCue;
            public CutsceneCamera.Pose cameraPose;
            public TallyCheckpoint challengeTally;
            public List<SavedThread> threads=new List<SavedThread>();
            public List<string> cues=new List<string>();
            public List<PendingAnimation> animations=new List<PendingAnimation>();
            public List<PendingMotion> motions=new List<PendingMotion>();
            public List<BeanReward> beanRewards=new List<BeanReward>();
        }
        [Serializable] private sealed class SavedScene
        {
            public List<SavedActor> actors=new List<SavedActor>();
            public List<BoneAttachment> attachments=new List<BoneAttachment>();
            public CutsceneActorPaths.Snapshot actorPaths;
            public CutsceneWalking.Snapshot walking;
            public CutsceneFacing.Snapshot facing;
            public CutsceneLeadActor.Snapshot patrols;
            public CutsceneCamera.FadeState fade;
            public List<bool> usedViews=new List<bool>();
            public int score, stars;
            public bool active, warned, tallied;
            public float clock;
        }
        public string CaptureCheckpoint()
        {
            var saved=new SavedScene{score=challengeScore,stars=collectedStars,active=challengeActive,warned=warningSent,tallied=challengeTallied,clock=scoreClock};
            saved.actorPaths = actorPaths?.Capture();
            saved.walking = walking?.Capture();
            saved.facing = facing?.Capture();
            saved.patrols = lead?.Capture();
            saved.fade = cameraRig?.CaptureFade();
            if (carriedActors.Count > 0)
            {
                var particles = GetComponent<MapParticleEffects>();
                foreach (var attachment in carriedActors.Values)
                {
                    if (attachment.particles) attachment.emitting = particles && particles.IsEmitting(attachment.item);
                    saved.attachments.Add(attachment);
                }
            }
            foreach (var group in byTag.Values) foreach (var actor in group)
            {
                var row=new SavedActor{played=actor.Played,inside=actor.Inside,bump=actor.Properties.CutBumpStarts};
                saved.actors.Add(row);
                var instance=actor.Running;
                if (instance==null) continue;
                row.challengeTally = CaptureTally(instance);
                row.holdsPlayer=instance.HoldsPlayer;
                row.holdsCamera=cameraOwner==instance;
                row.receivesSnitchCue = snitchLesson && snitchLesson.UsesCueSink(instance.Cues);
                if (row.holdsCamera) row.cameraPose=cameraRig.SavePose();
                row.cues.AddRange(instance.Cues);
                foreach (var cue in instance.PendingCues) row.cues.Add(cue.Value);
                foreach (var pending in instance.PendingAnimations)
                    row.animations.Add(new PendingAnimation {
                        actor=pending.actor, clip=pending.clip, cue=pending.cue, track=pending.track,
                        ready=pending.ready || (pending.Model && !pending.IsPlaying)
                    });
                row.motions.AddRange(instance.PendingMotions);
                foreach (var reward in instance.BeanRewards)
                    row.beanRewards.Add(new BeanReward { remaining = reward.remaining, perBean = reward.perBean,
                        cue = reward.cue, due = Math.Max(0, reward.due - Time.timeAsDouble - clockOffset) });
                foreach (var track in instance.Tracks)
                {
                    var thread=new SavedThread{line=track.Thread.Finished?-1:track.Thread.Line,wait=track.Thread.Remaining(Time.timeAsDouble)};
                    foreach (var c in capturedActors) if (c.Value==track) thread.holds.Add(c.Key);
                    row.threads.Add(thread);
                }
            }
            foreach (var group in viewTriggers.Values) foreach (var v in group) saved.usedViews.Add(usedViewTriggers.Contains(v));
            return JsonUtility.ToJson(saved);
        }
        public void RestoreCheckpoint(string data)
        {
            var saved=JsonUtility.FromJson<SavedScene>(data);
            levelStartTime=null;
            challengeScore=saved.score; collectedStars=saved.stars; challengeActive=saved.active; warningSent=saved.warned;
            challengeTallied=saved.tallied; scoreClock=saved.clock;
            int i=0;
            foreach (var group in byTag.Values) foreach (var actor in group)
            {
                if (i>=saved.actors.Count) break;
                var row=saved.actors[i++];
                actor.Inside=row.inside;
                actor.Properties.CutBumpStarts=row.bump;
                if (row.threads.Count>0 && Activate(actor) && actor.Running != null)
                {
                    var instance=actor.Running;
                    RestoreTally(instance, row.challengeTally);
                    if (row.receivesSnitchCue && snitchLesson) snitchLesson.RestoreCueSink(instance.Cues);
                    foreach (var cue in row.cues) instance.Cues.Add(cue);
                    for (int j=0;j<row.threads.Count && j<instance.Tracks.Count;j++)
                    {
                        var track=instance.Tracks[j];
                        var t=row.threads[j];
                        track.Thread.Resume(t.line,t.wait,Time.timeAsDouble);
                        foreach(string claim in t.holds) capturedActors[claim]=track;
                    }
                    if (row.animations != null)
                        foreach (var pending in row.animations)
                        {
                            instance.PendingAnimations.Add(pending);
                            if ((uint)pending.track < instance.Tracks.Count)
                            {
                                var track = instance.Tracks[pending.track];
                                track.WaitingOnAnimation = true;
                                track.AnimationComplete = false;
                            }
                        }
                    if (row.motions != null)
                        foreach (var pending in row.motions)
                        {
                            instance.PendingMotions.Add(pending);
                            if ((uint)pending.track < instance.Tracks.Count)
                                instance.Tracks[pending.track].WaitingOnAnimation = true;
                        }
                    if (row.beanRewards != null)
                        foreach (var reward in row.beanRewards)
                        {
                            if (reward == null) continue;
                            reward.remaining = Math.Max(0, reward.remaining);
                            reward.perBean = Math.Max(1, reward.perBean);
                            reward.due = Time.timeAsDouble + clockOffset + Math.Max(0, reward.due);
                            instance.BeanRewards.Add(reward);
                        }
                    if (row.holdsCamera && cameraRig.RestorePose(row.cameraPose, cameraMap, characters,
                        Time.timeAsDouble + clockOffset, (track, cue) => ReconnectCameraMotion(instance, track, cue)))
                        cameraOwner=instance;
                    if(row.holdsPlayer) SetCapture(instance,true);
                }
                actor.Played=row.played;
            }
            i=0;
            foreach (var group in viewTriggers.Values) foreach(var v in group)
                if (i<saved.usedViews.Count && saved.usedViews[i++]) usedViewTriggers.Add(v);
            // Restore these links before MapBookSnapshot walks the model children by path.
            if (saved.attachments != null)
                foreach (var attachment in saved.attachments)
                    AttachToBone(attachment,restoring:true);
            double now = Time.timeAsDouble + clockOffset;
            actorPaths?.Restore(saved.actorPaths, name =>
                characters && characters.TryFind(name, out var model) && model ? model.transform.parent : null,
                now);
            walking?.Restore(saved.walking, now);
            facing?.Restore(saved.facing, now);
            lead?.Restore(saved.patrols, cameraMap, characters, walking);
            cameraRig?.RestoreFade(saved.fade, now);
        }

        private static Action ReconnectCameraMotion(Instance instance, int index, string cue)
        {
            if ((uint)index < instance.Tracks.Count)
            {
                var track = instance.Tracks[index];
                track.WaitingOnCamera = true;
                track.CameraComplete = false;
                return () => track.CameraComplete = true;
            }
            return string.IsNullOrEmpty(cue) ? null : () => instance.Cues.Add(cue);
        }
    }
}
