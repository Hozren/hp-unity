using System;
using System.Collections;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class MapDispatchers : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private sealed class Dispatcher
        {
            public ActorProperties Data;
            public bool Busy;
            public int Index;
            public float Due;
        }

        private readonly List<Dispatcher> dispatchers = new List<Dispatcher>();
        private Func<string,bool> send;

        internal static MapDispatchers Install(UnrealPackage map,Transform root,string state,Func<string,bool> send)
        {
            MapDispatchers result = null;
            foreach (var e in LevelActors.InLevel(map))
            {
                if (map.ClassName(e) != "Dispatcher") continue;
                var data = ActorProperties.Read(map,e);
                if (!data.PresentIn(state)) continue;
                if (!result)
                {
                    result = root.gameObject.AddComponent<MapDispatchers>();
                    result.send = send;
                }
                result.dispatchers.Add(new Dispatcher {Data=data});
            }
            return result;
        }

        internal bool Receive(string tag)
        {
            bool handled = false;
            foreach (var dispatcher in dispatchers)
            {
                if (!string.Equals(tag,dispatcher.Data.Tag,StringComparison.OrdinalIgnoreCase)) continue;
                handled = true;
                if (!dispatcher.Busy) StartCoroutine(Dispatch(dispatcher, 0, -1));
            }
            return handled;
        }

        [Serializable] private sealed class Saved { public List<int> index=new List<int>(); public List<float> delay=new List<float>(); }
        public string CaptureCheckpoint()
        {
            var state=new Saved();
            foreach(var d in dispatchers)
            {state.index.Add(d.Busy?d.Index:-1);state.delay.Add(Mathf.Max(0,d.Due-Time.time));}
            return JsonUtility.ToJson(state);
        }
        public void RestoreCheckpoint(string json)
        {
            var state=JsonUtility.FromJson<Saved>(json);
            for(int i=0;i<dispatchers.Count && i<state.index.Count;i++)
                if(state.index[i]>=0) StartCoroutine(Dispatch(dispatchers[i],state.index[i],state.delay[i]));
        }

        private IEnumerator Dispatch(Dispatcher dispatcher,int first,float remaining)
        {
            dispatcher.Busy = true;
            var data = dispatcher.Data;
            for (int i=first; data.OutEvents!=null && i<8; i++)
            {
                string tag=data.OutEvents[i];
                if (string.IsNullOrEmpty(tag) || tag.Equals("None",StringComparison.OrdinalIgnoreCase)) continue;
                float seconds=i==first && remaining>=0 ? remaining : data.OutDelays==null ? 0 : data.OutDelays[i];
                dispatcher.Index=i; dispatcher.Due=Time.time+seconds;
                if (seconds>0) yield return new WaitForSeconds(seconds);
                else yield return null;
                send(tag);
            }
            dispatcher.Busy = false;
        }
    }
}
