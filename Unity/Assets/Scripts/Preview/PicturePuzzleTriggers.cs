using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Actors
{
    internal sealed class PicturePuzzleData
    {
        internal readonly string[] Tags = new string[8];
        internal readonly int[] Keys = new int[8];
        internal bool Open;
        internal float? Interval;
    }
}

namespace Hp2.Preview
{
    internal sealed class PicturePuzzleTriggers : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private sealed class Puzzle
        {
            internal ActorProperties Data;
            internal readonly List<string> DoorEvents = new List<string>();
            internal int Pieces;
            internal float Elapsed;
        }

        private readonly List<Puzzle> puzzles = new List<Puzzle>();
        private MapElevators elevators;
        private Func<string,bool> send;
        [Serializable] private sealed class Saved { public List<bool> open=new List<bool>(); public List<float> elapsed=new List<float>(); }
        public string CaptureCheckpoint()
        {
            var result=new Saved();
            foreach(var p in puzzles) {result.open.Add(p.Data.PicturePuzzle.Open);result.elapsed.Add(p.Elapsed);}
            return JsonUtility.ToJson(result);
        }
        public void RestoreCheckpoint(string data)
        {
            var result=JsonUtility.FromJson<Saved>(data);
            for(int i=0;i<puzzles.Count && i<result.open.Count;i++)
            {puzzles[i].Data.PicturePuzzle.Open=result.open[i];puzzles[i].Elapsed=result.elapsed[i];}
        }

        internal static void Install(UnrealPackage map,Transform root,string state,MapElevators elevators,Func<string,bool> send)
        {
            if (!elevators) return;
            PicturePuzzleTriggers handler = null;
            var settings=new MapLightSettings(map);
            var actors=new List<ActorProperties>();
            foreach (var e in LevelActors.InLevel(map))
            {
                var actor=settings.Read(e);
                if (!actor.PresentIn(state)) continue;
                actors.Add(actor);
                if (actor.PicturePuzzle==null || string.IsNullOrEmpty(actor.PuzzleName) || actor.PuzzleName=="None") continue;
                int count=elevators.CountPieces(actor.PuzzleName);
                if (count==0 || count>actor.PicturePuzzle.Keys.Length) continue;
                if (!handler)
                {
                    handler=root.gameObject.AddComponent<PicturePuzzleTriggers>();
                    handler.elevators=elevators;
                    handler.send=send;
                }
                handler.puzzles.Add(new Puzzle {Data=actor,Pieces=count});
            }
            if (!handler) return;
            var game=UnrealPackage.Open(Path.Combine(Path.GetDirectoryName(map.Path),"../System/hgame.u"));
            var cls=Array.Find(game.Exports,e=>e.ClassIndex==0 && e.Name=="PuzzleTrigger");
            TaggedDefaults.TryFloat(game,cls,"fWaitTime",out float interval);
            foreach (var puzzle in handler.puzzles)
            {
                puzzle.Data.PicturePuzzle.Interval ??= interval;
                foreach (var trigger in actors)
                {
                    if (!trigger.TriggerClass || !EqualsTag(trigger.Tag,puzzle.Data.Event) || string.IsNullOrEmpty(trigger.Event) || trigger.Event=="None") continue;
                    foreach (var mover in actors)
                        if (mover.MoverClass && EqualsTag(mover.Tag,trigger.Event)) puzzle.DoorEvents.Add(trigger.Event);
                }
            }
        }

        private static bool EqualsTag(string a,string b) => string.Equals(a,b,StringComparison.OrdinalIgnoreCase);

        private void Update()
        {
            foreach (var puzzle in puzzles)
            {
                var config=puzzle.Data.PicturePuzzle;
                puzzle.Elapsed+=Time.deltaTime;
                if (puzzle.Elapsed<config.Interval.Value) continue;
                puzzle.Elapsed=0;
                bool match=true;
                for (int i=0;i<puzzle.Pieces;i++)
                    if (!elevators.HasKey(puzzle.Data.PuzzleName,config.Tags[i],config.Keys[i])) { match=false; break; }
                if (match==config.Open) continue;
                config.Open=match;
                foreach (string tag in puzzle.DoorEvents) send(tag);
            }
        }
    }
}
