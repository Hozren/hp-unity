using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using Hp2.Player;

namespace Hp2.Rendering
{
    // Enabled only by the isolated Windows route. Collect in memory to avoid I/O per frame.
    internal static class ShadowBenchmark
    {
        internal static string Mode { get; private set; }
        internal static int Faces, Draws;
        internal static double PrepareMs;
        static readonly List<(double time,double cpu,int faces,int draws,int field,int lamps)> samples = new();
        static double previous, start, warmup, seconds;
        static string path;
        static int index;
        static Transform travel;
        static Vector3 initial;
        static Quaternion heading;

        internal static void Begin(string[] args,Camera view)
        {
            string config=CampaignPlayer.Option("--config-dir");
            if (!view || string.IsNullOrEmpty(config) || !Directory.Exists(config))
                throw new InvalidOperationException("Benchmark requires hallview and a private config");
            // The QA camera normally renders in addition to the player camera.
            foreach (var camera in Camera.allCameras)
                if (camera!=view && camera.GetComponent<Hp2PostEffect>()) camera.enabled=false;
            Mode=args[1];
            travel=Mode=="climb" ? view.transform : null;
            initial=view.transform.position;
            heading=view.transform.rotation;
            index=int.Parse(args[2]);
            path=Path.Combine(config,index+".csv");
            QualitySettings.vSyncCount=Mode=="sync" ? 1 : 0;
            Application.targetFrameRate=-1;
            int level=Mode switch { "off"=>0,"low"=>1,"high"=>3,_=>2 };
            PlayerSettings.SetQuality(PlayerSettings.Effect.Shadow,level);
            samples.Clear();
            warmup=Time.realtimeSinceStartupAsDouble+int.Parse(args[3]);
            seconds=int.Parse(args[4]);
            start=0;
        }

        internal static void Tick()
        {
            double now=Time.realtimeSinceStartupAsDouble;
            if (now<warmup) return;
            if (start==0)
            {
                int views=0;
                foreach (var camera in Camera.allCameras)
                    if (camera.GetComponent<Hp2PostEffect>()) views++;
                Debug.Log($"BENCH {index} {Mode} {Screen.width}x{Screen.height} cameras={views} vsync={QualitySettings.vSyncCount} profile={Shader.GetGlobalFloat("_Hp2TrialProfile")}");
                start=now;
            }
            else samples.Add(((now-previous)*1000,PrepareMs,Faces,Draws,Shader.GetGlobalInt("_FieldShadows"),Shader.GetGlobalInt("_LampShadows")));
            previous=now;
            PrepareMs=Faces=Draws=0;
            if (travel)
            {
                float fraction=Mathf.Clamp01((float)((now-start)/seconds));
                travel.SetPositionAndRotation(initial+Vector3.up*(30*fraction),
                    Quaternion.AngleAxis(360*fraction,Vector3.up)*heading);
                if (fraction>=1) Debug.Log($"BENCH travel={travel.position.y-initial.y:F0}");
            }
            if (now-start<seconds) return;
            using var output=new StreamWriter(path);
            output.WriteLine("ms,prepare,faces,draws,field,lamps");
            foreach(var s in samples)
                output.WriteLine(FormattableString.Invariant($"{s.time:F5},{s.cpu:F5},{s.faces},{s.draws},{s.field},{s.lamps}"));
            Mode=null;
        }
    }
}
