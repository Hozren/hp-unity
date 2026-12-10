using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Dialogue;
using Hp2.Packages;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Spells
{
    internal sealed class DuelCommentary
    {
        internal enum Moment { Intro=1, Lose, Win, HarryHitOpponent, OpponentHitHarry }
        private sealed class Phrase { public string id; public float last = float.NegativeInfinity; }
        private readonly Dictionary<string,List<Phrase>> groups = new Dictionary<string,List<Phrase>>(StringComparer.OrdinalIgnoreCase);
        private readonly string[] keys=new string[6];
        private readonly DialoguePlayback speech;
        private float next;

        // The native NoGap inquiry adds its 0.1 s interval twice; next already includes one.
        internal bool BlocksPlayerCast => Time.time < next + .1f;

        internal DuelCommentary(UnrealPackage game, PackageExport opponent, byte house, GameObject root, string gameData)
        {
            speech=DialoguePlayback.GetOrCreate(root,gameData);
            if (!TaggedDefaults.TryString(game,opponent,"DuelCommentHouseNames",out var prefix,house)) return;
            for(int i=1;i<keys.Length;i++)
            {
                if (!TaggedDefaults.TryString(game,opponent,"DuelCommentNames",out var name,i)) continue;
                keys[i]=prefix+"_"+name;
                groups[keys[i]]=new List<Phrase>();
            }
            List<Phrase> lines=null;
            foreach(string raw in File.ReadLines(Path.Combine(gameData,"System","Duelset.int")))
            {
                string text=raw.Trim();
                if(text.StartsWith("[") && text.EndsWith("]"))
                    groups.TryGetValue(text.Substring(1,text.Length-2),out lines);
                else if(lines!=null && text.StartsWith("Line",StringComparison.OrdinalIgnoreCase))
                {
                    int separator=text.IndexOf('=');
                    if(separator>0) lines.Add(new Phrase {id=text.Substring(separator+1).Trim()});
                }
            }
        }

        internal void Say(Moment moment)
        {
            bool hit=moment==Moment.HarryHitOpponent || moment==Moment.OpponentHitHarry;
            if(Time.time<next || (hit && Random.Range(0,2)==0)) return;
            string group=keys[(int)moment];
            if(group==null || !groups.TryGetValue(group,out var lines)) return;
            Phrase oldest=null;
            int ties=0;
            foreach(var line in lines)
            {
                if(oldest==null || line.last<oldest.last) {oldest=line;ties=1;}
                else if(line.last==oldest.last && Random.Range(0,++ties)==0) oldest=line;
            }
            if(oldest==null || Time.time-oldest.last<30) return;
            oldest.last=Time.time;
            if(speech.TryStart(oldest.id,out var audio)) next=Time.time+audio.clip.length+.1f;
        }
    }
}
