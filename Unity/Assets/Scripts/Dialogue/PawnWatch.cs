using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using UnityEngine;

namespace Hp2.Dialogue
{
    internal sealed partial class PawnBumpLines
    {
        private sealed class Watcher
        {
            internal Speaker Speaker;
            internal string[] Lines, Animations;
            internal string Run;
            internal float Range, Hearing, Speed, NextCheck, NotifyAt, RunAt, LostAt;
            internal bool Following, Running, Notify;
            internal Vector3 LastSeen;
        }

        private readonly Dictionary<CharacterModel, Watcher> watchers = new Dictionary<CharacterModel, Watcher>();
        private readonly RaycastHit[] sightHits = new RaycastHit[16];
        internal bool Watches(CharacterModel actor) => watchers.ContainsKey(actor);

        private void RegisterWatcher(CharacterModel actor, Speaker speaker, ActorProperties props,
            PlacedModelDefaults.Settings settings)
        {
            watchers[actor] = new Watcher {
                Speaker = speaker, Lines = props.WatchLines, Animations = props.WatchAnimations,
                Range = (props.WatchDistance ?? settings.WatchDistance) * .0254f,
                Hearing = settings.NotifyDistance * .0254f,
                Speed = (props.GroundRunSpeed ?? settings.GroundRunSpeed) * .0254f,
                Run = props.RunAnimName ?? settings.RunAnimName,
                NextCheck = Time.time + 1f
            };
        }

        private bool ClearSight(Transform actor, Vector3 target)
        {
            var delta = target - actor.position;
            int hits = Physics.RaycastNonAlloc(actor.position, delta, sightHits, delta.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                var obstacle = sightHits[i].collider.transform;
                if (!obstacle.IsChildOf(actor) && !obstacle.IsChildOf(player.transform) &&
                    !bodies.ContainsKey(sightHits[i].collider)) return false;
            }
            return hits < sightHits.Length;
        }

        private bool SeesHarry(Transform actor, Watcher watcher, Vector3 center)
        {
            var delta = center - actor.position;
            var flat = Vector3.ProjectOnPlane(delta, Vector3.up);
            if (!watcher.Following && !PatrolRoute.CanSpot(preview.State.IsGoyle, delta.magnitude,
                watcher.Range, Vector3.Dot(flat.normalized, actor.forward))) return false;
            // HChar traces to both sides of Harry's cylinder.
            var side = Vector3.Cross(flat.normalized, Vector3.up) * (player.radius * .5f);
            return ClearSight(actor, center + side) && ClearSight(actor, center - side);
        }

        private void StartWatching(CharacterModel model, Watcher watcher, Vector3 center, bool heard)
        {
            GetComponent<CutsceneLeadActor>()?.StopPatrol(model);
            var actor = model.transform.parent;
            var direction = Vector3.ProjectOnPlane(center - actor.position, Vector3.up);
            if (direction.sqrMagnitude > .0001f) actor.rotation = Quaternion.LookRotation(direction);
            var line = PickAlarmOption(watcher.Lines);
            float duration = .01f;
            if (!heard && line != null && DialoguePlayback.GetOrCreate(gameObject, Directory.GetParent(system).FullName)
                .TryStart(line, out var voice)) duration = voice.clip.length;
            var animation = PickAlarmOption(watcher.Animations);
            if (animation == null || !model.PlaySequence(animation)) model.ResumeIdle();
            watcher.Following = true;
            watcher.LastSeen = center;
            watcher.Notify = !heard;
            watcher.NotifyAt = Time.time + duration / 1.5f * .2f;
            watcher.RunAt = Time.time + (heard ? Random.Range(1.5f, 3f) : duration / 1.5f);
            watcher.LostAt = watcher.RunAt + 4;
            Debug.Log($"NPC watch {actor.name} heard={heard} distance={direction.magnitude:F2} line={(heard ? null : line)}");
        }

        private static bool CanWatch(CharacterModel model) => model && model.isActiveAndEnabled &&
            model.Renderer && model.Renderer.enabled && model.Opacity > .001f && model.UsesGroundMotion;

        private void WatchHarry(Vector3 center)
        {
            foreach (var pair in watchers)
            {
                var model = pair.Key;
                var w = pair.Value;
                if (!CanWatch(model)) continue;
                var actor = model.transform.parent;
                if (preview.State.IsGoyle)
                {
                    if (w.Following) EndPursuit(model, w);
                    continue;
                }
                if (!w.Following)
                {
                    if (Time.time < w.NextCheck) continue;
                    w.NextCheck = Time.time + 1;
                    if (SeesHarry(actor, w, center)) StartWatching(model, w, center, false);
                    continue;
                }
                if (w.Notify && Time.time >= w.NotifyAt)
                {
                    w.Notify = false;
                    foreach (var other in watchers)
                        if (!other.Value.Following && CanWatch(other.Key) &&
                            (other.Key.transform.parent.position - actor.position).sqrMagnitude < w.Hearing * w.Hearing)
                            StartWatching(other.Key, other.Value, actor.position, true);
                }
                if (Time.time < w.RunAt) continue;
                if (!w.Running)
                {
                    w.Running = true;
                    model.PlaySequence(w.Run ?? "Run", true, tween: .15f);
                }
                if (SeesHarry(actor, w, center))
                {
                    w.LastSeen = center;
                    w.LostAt = Time.time + 4;
                }
                if (Time.time >= w.LostAt) EndPursuit(model, w);
                else model.AdvanceNpcOnGround(w.LastSeen, w.Speed * Time.deltaTime);
            }
        }

        private void EndPursuit(CharacterModel model, Watcher watcher, bool resume = true)
        {
            watcher.Following = watcher.Running = watcher.Notify = false;
            watcher.NextCheck = Time.time + 1;
            if (!model) return;
            model.ResumeIdle();
            if (resume) director.ResumeWatcher(watcher.Speaker.CutName, model);
        }

        internal void ClearPursuit()
        {
            foreach (var pair in watchers)
                if (pair.Value.Following) EndPursuit(pair.Key, pair.Value, resume: false);
        }
    }
}
