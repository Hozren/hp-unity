using System;
using System.Collections;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class MapDispatchers : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private sealed class Dispatcher
        {
            public ActorProperties Data;
            public bool Busy, ToggleParticles;
            public int Index;
            public float Due;
        }

        private sealed class VisibilityChange
        {
            public string Trigger, Tag;
            public Renderer Renderer;
            public bool Visible;
        }

        private readonly List<VisibilityChange> visibilityChanges = new List<VisibilityChange>();
        private static readonly bool Verify = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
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
            // Append the bridge's particle dispatcher after ordinary dispatchers so
            // older checkpoints keep the same positional indices.
            foreach (var e in LevelActors.InLevel(map))
            {
                if (map.ClassName(e) != "ParticleTrigger") continue;
                var data = ActorProperties.Read(map, e);
                if (!data.PresentIn(state) ||
                    !string.Equals(data.Tag, "ReleaseEctoDis", StringComparison.OrdinalIgnoreCase)) continue;
                if (!result)
                {
                    result = root.gameObject.AddComponent<MapDispatchers>();
                    result.send = send;
                }
                result.dispatchers.Add(new Dispatcher { Data = data, ToggleParticles = true });
            }
            foreach (var e in LevelActors.InLevel(map))
            {
                if (map.ClassName(e) != "hideTrigger") continue;
                var data = ActorProperties.Read(map, e);
                // NormalTrigger overrides the class Trigger handler. An actor without
                // that state runs hideTrigger.Trigger on the incoming event.
                if (!string.Equals(data.InitialState, "None", StringComparison.OrdinalIgnoreCase) ||
                    !data.PresentIn(state) || string.IsNullOrEmpty(data.Event)) continue;
                bool visible = TaggedDefaults.TryBool(map, e, "bUnHide", out bool unhide) && unhide;
                foreach (var target in LevelActors.InLevel(map))
                {
                    // SecretLightRays inherits noncolliding LightRay. Its native
                    // player-blocking flag change needs no Unity collider.
                    if (map.ClassName(target) != "SecretLightRays") continue;
                    var placed = ActorProperties.Read(map, target);
                    if (!placed.PresentIn(state) ||
                        !string.Equals(placed.Tag, data.Event, StringComparison.OrdinalIgnoreCase)) continue;
                    var model = root.Find(target.Name)?.GetComponentInChildren<CharacterModel>();
                    if (!model || !model.Renderer) continue;
                    if (!result)
                    {
                        result = root.gameObject.AddComponent<MapDispatchers>();
                        result.send = send;
                    }
                    result.visibilityChanges.Add(new VisibilityChange {
                        Trigger = e.Name, Tag = data.Tag, Renderer = model.Renderer, Visible = visible
                    });
                }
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
            foreach (var change in visibilityChanges)
            {
                if (!string.Equals(tag, change.Tag, StringComparison.OrdinalIgnoreCase) || !change.Renderer) continue;
                handled = true;
                if (change.Renderer.enabled == change.Visible) continue;
                // CharacterModel already checkpoints its renderer's visibility.
                change.Renderer.enabled = change.Visible;
                if (Verify)
                    Debug.Log($"Visibility trigger {change.Trigger} received {tag} target={change.Renderer.transform.parent.name} visible={change.Visible} time={Time.time:F3}");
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
            bool legacyBridgeSnapshot = dispatchers.Count == state.index.Count + 1 &&
                dispatchers[dispatchers.Count - 1].ToggleParticles;
            for (int i = 0; i < dispatchers.Count && i < state.index.Count; i++)
            {
                int next = state.index[i];
                if (next < 0) continue;
                var dispatcher = dispatchers[i];
                // Older saves omit the appended particle dispatcher. An older bridge
                // saved between the two pulses needs the missing first pulse restored.
                bool restoreBridgeStreams = legacyBridgeSnapshot && next > 3 &&
                    string.Equals(dispatcher.Data.Tag, "BridgeOpenDis", StringComparison.OrdinalIgnoreCase);
                StartCoroutine(Dispatch(dispatcher, next, state.delay[i], restoreBridgeStreams));
            }
        }

        private IEnumerator Dispatch(Dispatcher dispatcher, int first, float remaining, bool restoreBridgeStreams = false)
        {
            dispatcher.Busy = true;
            var data = dispatcher.Data;
            if (restoreBridgeStreams)
            {
                dispatcher.Index = first;
                dispatcher.Due = Time.time + remaining;
                // The particle checkpoint is restored after this component on the same object.
                yield return null;
                GetComponent<MapParticleEffects>()?.TogglePlacedEmission("Ecto_Streams");
                remaining = Mathf.Max(0, dispatcher.Due - Time.time);
            }
            for (int i=first; data.OutEvents!=null && i<8; i++)
            {
                string tag=data.OutEvents[i];
                if (string.IsNullOrEmpty(tag) || tag.Equals("None",StringComparison.OrdinalIgnoreCase)) continue;
                float seconds=i==first && remaining>=0 ? remaining : data.OutDelays==null ? 0 : data.OutDelays[i];
                dispatcher.Index=i; dispatcher.Due=Time.time+seconds;
                if (seconds>0) yield return new WaitForSeconds(seconds);
                else yield return null;
                if (Verify && visibilityChanges.Exists(change => string.Equals(change.Tag, tag, StringComparison.OrdinalIgnoreCase)))
                    Debug.Log($"Dispatcher {data.Tag} emits {tag} time={Time.time:F3} delay={seconds:F3}");
                if (dispatcher.ToggleParticles)
                    GetComponent<MapParticleEffects>()?.TogglePlacedEmission(tag);
                else send(tag);
            }
            dispatcher.Busy = false;
        }
    }
}
