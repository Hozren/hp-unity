using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Cutscenes
{
    internal sealed class CutsceneLeadActor : MonoBehaviour
    {
        internal sealed class Point
        {
            public string Name;
            public ActorProperties Properties;
        }

        [Serializable]
        internal sealed class Patrol
        {
            [NonSerialized] public CharacterModel Leader;
            [NonSerialized] public Transform Follower;
            [NonSerialized] public List<Point> Route;
            public string ActorName, FollowerName, WaitAnimation;
            public string[] RouteNames;
            public int Next, Id, Motion;
            public int LoopAt = -1;
            public bool FreePatrol;
            public bool Walking, Paused;
            public float PauseRemaining;
        }

        [Serializable]
        internal sealed class Snapshot
        {
            public List<Patrol> patrols;
            public int lastId;
        }

        private readonly List<Patrol> patrols = new List<Patrol>();
        private static readonly HashSet<string> loggedPathFailures =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, Point> names, cutNames;
        private CutsceneWalking walking;
        private int nextId;

        public bool SetPath(UnrealPackage map, CutActorRegistry actors, CutsceneWalking movement, string[] words)
        {
            if (words.Length != 3 && (words.Length != 4 || words[3] != "*"))
            {
                FailPath("SetOnPatrolPointPath invalid words: " + string.Join(" ", words));
                return false;
            }
            if (!actors || !actors.TryFind(words[0], out var actor))
            {
                FailPath("SetOnPatrolPointPath actor not found: " + words[0]);
                // The placed actor can be excluded by the current game state
                // (Percy0 is excluded in Entryhall_hub GState030 while
                // PinkLadyCut0 still references him). The original cut acts
                // on a missing actor as a no-op and continues its thread;
                // blocking here hangs the whole scene forever.
                return true;
            }
            if (names == null) ReadPoints(map);
            if (!cutNames.TryGetValue(words[2], out var point))
            {
                FailPath("SetOnPatrolPointPath point not found: " + words[2] + " for " + words[0]);
                return false;
            }
            return StartFreePatrol(words[0], actor, point, movement);
        }

        public void StartWatchers(UnrealPackage map, CutActorRegistry actors, CutsceneWalking movement)
        {
            var bumps = GetComponent<Hp2.Dialogue.PawnBumpLines>();
            if (!bumps) return;
            foreach (var start in actors.PatrolStarts)
                if (actors.TryFind(start.Key, out var actor) && actor && bumps.Watches(actor))
                    ResumeWatcher(map, start.Key, actor, start.Value, movement);
        }

        internal void ResumeWatcher(UnrealPackage map, string key, CharacterModel actor, string first, CutsceneWalking movement)
        {
            if (names == null) ReadPoints(map);
            if (names.TryGetValue(first, out var point)) StartFreePatrol(key, actor, point, movement);
        }

        public void RestartPatrols(UnrealPackage map, CutActorRegistry actors, CutsceneWalking movement)
        {
            if (names == null) ReadPoints(map);
            foreach (var start in actors.PatrolStarts)
            {
                if (!actors.TryFind(start.Key, out var actor) || !actor ||
                    !names.TryGetValue(start.Value, out var point)) continue;
                // HPawn.RestartPatrol teleports, clears bPlayRunAnim and follows the saved path.
                StopPatrol(actor);
                actor.SetNpcGroundMark(point.Properties.Position, true);
                StartFreePatrol(start.Key, actor, point, movement);
            }
        }

        private bool StartFreePatrol(string actorName, CharacterModel actor, Point point, CutsceneWalking movement)
        {
            var route = PatrolRoute.Follow(point, names, p => p.Properties.NextPatrolName, out int loopAt);
            walking = movement;
            var patrol = new Patrol { Route = route, Leader = actor, ActorName = actorName, FreePatrol = true, LoopAt = loopAt };
            if (!StartSegment(patrol))
            {
                FailPath("Patrol walk start failed: " + actorName + " -> " + route[0].Name);
                return false;
            }
            patrols.RemoveAll(p => p.Leader == actor);
            patrols.Add(patrol);
            return true;
        }

        private static void FailPath(string message)
        {
            if (loggedPathFailures.Add(message)) Debug.LogWarning(message);
        }

        public bool StartPatrol(UnrealPackage map, CutActorRegistry actors, CutsceneWalking movement, string[] words, out int id)
        {
            id = 0;
        if ((words.Length != 6 && words.Length != 7) ||
            !words[1].Equals("LeadActor", StringComparison.OrdinalIgnoreCase))
            return false;
        // Original scripts write the cue marker before or after the optional
        // anim= argument: "... * anim=Wave" (CutScene29) and
        // "... anim=Wave *" (the form the old parser expected).
        string animation = null;
        bool star = false;
        for (int i = 5; i < words.Length; i++)
        {
            if (words[i].StartsWith("*", StringComparison.Ordinal))
            {
                if (star) return false;
                star = true;
            }
            else if (animation == null &&
                words[i].StartsWith("anim=", StringComparison.OrdinalIgnoreCase) &&
                words[i].Length > 5)
            {
                animation = words[i].Substring(5);
            }
            else return false;
        }
        if (!star) return false;
            if (!actors || !actors.TryFind(words[0], out var leader)) return false;
            if (animation != null && !leader.HasSequence(animation)) return false;
            Transform follower = FindFollower(actors, words[2]);
            if (!follower) return false;

            if (names == null) ReadPoints(map);
            if (!cutNames.TryGetValue(words[3], out var start) || !cutNames.TryGetValue(words[4], out var end)) return false;
            var route = new List<Point>();
            var visited = new HashSet<Point>();
            var point = start;
            while (visited.Add(point))
            {
                route.Add(point);
                if (point == end) break;
                if (string.IsNullOrEmpty(point.Properties.NextPatrolName) ||
                    !names.TryGetValue(point.Properties.NextPatrolName, out point)) break;
            }
            // HPawn starts at firstPatrolPointObjectName even when its linked chain ends elsewhere.
            bool reachesDestination = route[route.Count - 1] == end;
            int loopAt = reachesDestination || point == null ? -1 : route.IndexOf(point);
            if (loopAt == route.Count - 1 && string.IsNullOrEmpty(point.Properties.NextPatrolName)) loopAt = -1;
            walking = movement;
            var patrol = new Patrol { Route = route, Leader = leader, Follower = follower,
                ActorName = words[0], FollowerName = words[2], WaitAnimation = animation, LoopAt = loopAt };
            if (!StartSegment(patrol)) return false;
            if (reachesDestination) patrol.Id = id = ++nextId;
            patrols.RemoveAll(p => p.Leader == leader);
            patrols.Add(patrol);
            return true;
        }

        private Transform FindFollower(CutActorRegistry actors, string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (actors.IsPlayer(name))
            {
                var player = GetComponentInChildren<CharacterController>(true);
                return player ? player.transform : null;
            }
            return actors.TryFind(name, out var other) && other ? other.transform.parent : null;
        }

        internal bool IsActive(int id) => patrols.Exists(patrol =>
            patrol.Id == id && (patrol.Walking || patrol.Next < patrol.Route.Count));

        internal Snapshot Capture()
        {
            foreach (var patrol in patrols) patrol.RouteNames = patrol.Route.ConvertAll(point => point.Name).ToArray();
            return new Snapshot { patrols = new List<Patrol>(patrols), lastId = nextId };
        }

        internal void Restore(Snapshot saved, UnrealPackage map, CutActorRegistry actors, CutsceneWalking movement)
        {
            patrols.Clear();
            walking = movement;
            if (saved?.patrols == null || !actors) return;
            nextId = Math.Max(nextId, saved.lastId);
            if (saved.patrols.Count == 0) return;
            if (names == null) ReadPoints(map);
            foreach (var patrol in saved.patrols)
            {
                if (patrol?.RouteNames == null || string.IsNullOrEmpty(patrol.ActorName) ||
                    !actors.TryFind(patrol.ActorName, out var leader) || !leader) continue;
                patrol.Route = new List<Point>(patrol.RouteNames.Length);
                foreach (string name in patrol.RouteNames)
                    if (!string.IsNullOrEmpty(name) && names.TryGetValue(name, out var point)) patrol.Route.Add(point);
                if (patrol.Route.Count != patrol.RouteNames.Length || patrol.Route.Count == 0 ||
                    (uint)patrol.Next > patrol.Route.Count || patrol.LoopAt >= patrol.Route.Count ||
                    (patrol.Walking && patrol.Next == patrol.Route.Count)) continue;
                patrol.Leader = leader;
                if (!patrol.FreePatrol) patrol.Follower = FindFollower(actors, patrol.FollowerName);
                if (patrol.FreePatrol || patrol.Follower) patrols.Add(patrol);
            }
        }

        internal void LeavePatrol(string actor, bool stopWalking)
        {
            for (int i = patrols.Count - 1; i >= 0; i--)
            {
                if (!patrols[i].ActorName.Equals(actor, StringComparison.OrdinalIgnoreCase)) continue;
                if (stopWalking) walking?.Stop(patrols[i].Leader);
                patrols.RemoveAt(i);
            }
        }

        public void StopPatrol(CharacterModel leader)
        {
            patrols.RemoveAll(p => p.Leader == leader);
            walking?.Stop(leader);
        }

        private void ReadPoints(UnrealPackage map)
        {
            names = new Dictionary<string, Point>(StringComparer.OrdinalIgnoreCase);
            cutNames = new Dictionary<string, Point>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in LevelActors.InLevel(map))
            {
                if (map.ClassName(item) != "PatrolPoint") continue;
                var point = new Point { Name = item.Name, Properties = ActorProperties.Read(map, item) };
                names.Add(item.Name, point);
                string cutName = point.Properties.CutName;
                if (!string.IsNullOrEmpty(cutName) && !cutNames.ContainsKey(cutName)) cutNames.Add(cutName, point);
            }
        }

        private bool StartSegment(Patrol patrol)
        {
            var point = patrol.Route[patrol.Next];
            if (!walking.Start(new[] { patrol.ActorName, "WalkTo", point.Name }, out patrol.Motion)) return false;
            patrol.Walking = true;
            patrol.Paused = false;
            return true;
        }

        internal void AdvanceCompleted()
        {
            foreach (var patrol in patrols)
            {
                if (!patrol.Walking || walking.IsActive(patrol.Motion)) continue;
                var point = patrol.Route[patrol.Next++];
                if (patrol.Next == patrol.Route.Count && patrol.LoopAt >= 0) patrol.Next = patrol.LoopAt;
                patrol.Walking = false;
                if (patrol.FreePatrol && patrol.Leader)
                {
                    var data = point.Properties;
                    if (data.PatrolUseLookDir) patrol.Leader.transform.parent.rotation = data.Rotation;
                    patrol.PauseRemaining = Mathf.Max(0, data.PatrolPause);
                    if (patrol.PauseRemaining > 0 && !string.IsNullOrEmpty(data.PatrolPauseAnim))
                        patrol.Leader.PlaySequence(data.PatrolPauseAnim, true, tween: .15f);
                }
                patrol.Paused = !patrol.FreePatrol && patrol.Follower &&
                    (patrol.Next == patrol.Route.Count || (point.Properties.LeadWait && !FollowerNear(patrol)));
                if (patrol.Paused && patrol.WaitAnimation != null && patrol.Leader)
                    patrol.Leader.PlaySequence(patrol.WaitAnimation);
            }
        }

        // HPawn.LeadActor_ShouldMoveToNextPatrolPoint accepts the leader or any remaining patrol point.
        private static bool FollowerNear(Patrol patrol)
        {
            const float distance = 300f * .0254f;
            Vector3 pos = patrol.Follower.position;
            if ((pos - patrol.Leader.transform.parent.position).sqrMagnitude < distance * distance) return true;
            for (int i = patrol.Next; i < patrol.Route.Count; i++)
                if ((pos - patrol.Route[i].Properties.Position).sqrMagnitude < distance * distance) return true;
            return false;
        }

        private void LateUpdate()
        {
            for (int i = patrols.Count - 1; i >= 0; i--)
            {
                var patrol = patrols[i];
                if (!patrol.Leader || (!patrol.FreePatrol && !patrol.Follower)) { patrols.RemoveAt(i); continue; }
                if (patrol.Walking) continue;
                if (patrol.FreePatrol)
                {
                    if (patrol.PauseRemaining > 0)
                    {
                        patrol.PauseRemaining -= Time.deltaTime;
                        if (patrol.PauseRemaining > 0) continue;
                        patrol.Leader.ResumeIdle();
                    }
                    if (patrol.Next == patrol.Route.Count) patrol.Next = patrol.LoopAt;
                    if (patrol.Next < 0 || !StartSegment(patrol)) patrols.RemoveAt(i);
                    continue;
                }
                if (patrol.Paused)
                {
                    var actor = patrol.Leader.transform.parent;
                    Vector3 facing = Vector3.ProjectOnPlane(patrol.Follower.position - actor.position, Vector3.up);
                    if (facing.sqrMagnitude > .000001f) actor.rotation = Quaternion.LookRotation(facing);
                    if (patrol.Next == patrol.Route.Count || !FollowerNear(patrol)) continue;
                }
                if (!StartSegment(patrol)) patrols.RemoveAt(i);
            }
        }
    }
}
