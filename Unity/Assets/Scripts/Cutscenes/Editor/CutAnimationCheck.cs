using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Models;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Cutscenes.Editor
{
    public static class CutAnimationCheck
    {
        // Called in Play mode against the actual actors placed from PrivetDr.
        public static void Verify(CutsceneDirector director,string dataRoot)
        {
            var registry=director.GetComponent<CutActorRegistry>();
            if (!registry || !registry.TryFind("Harry",out var harry))
                throw new InvalidDataException("Original Harry CutName is ambiguous or absent");
            var original=CutsceneScript.Load(Path.Combine(dataRoot,"System","cutscenes","00001PrivetIntro.int"));
            var lines=new SortedDictionary<int,string> {
                {0,original.Threads[1][7]},   // blocking one-shot
                {1,original.Threads[1][10]},  // asynchronous one-shot with a named cue
                {2,original.Threads[1][13]}   // wait for its completion
            };
            var script=new CutsceneScript();
            script.Threads.Add(0,lines);
            int before=director.ActiveScripts;
            director.Play(script);
            director.Advance(0);
            if (director.ActiveScripts!=before+1) throw new InvalidDataException("Blocking animation completed early");
            var poses=Array.ConvertAll(harry.Bones, b=>b.localRotation);
            harry.AdvancePlayback(1.25f);
            bool changed=false;
            for(int i=0;i<poses.Length;i++) changed |= Quaternion.Angle(poses[i],harry.Bones[i].localRotation)>1f;
            if (!changed) throw new InvalidDataException("Cutscene did not animate original placed skeleton");
            harry.AdvancePlayback(120f);
            director.Advance(1);
            if(director.ActiveScripts!=before+1) throw new InvalidDataException("Named cue delivered before animation completion");
            harry.AdvancePlayback(120f);
            director.Advance(2);
            if(director.ActiveScripts!=before) throw new InvalidDataException("Named completion cue did not unblock thread");
            Debug.Log("PrivetDr cutscene Animate: original Harry, blocking LeanOnWindow, asynchronous Look_Mirror and HarryDone1 wait passed.");
        }
    }
}
