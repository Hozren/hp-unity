using System;
using System.Collections.Generic;
using Hp2.Packages;
using Hp2.Cutscenes;
using UnityEngine;

namespace Hp2.Actors
{
    public sealed class MapTransition
    {
        public string Name, Tag, Destination;
        public ActorProperties TouchVolume;
        public Vector3 Position;
        public float Radius, Height;
        public bool DirectTouch;
        internal Action OnLoadFailed;
    }

    public sealed class MapTransitionRelay
    {
        public string Name, Tag, Event, InitialState;
        public ActorProperties TouchVolume;
        public Vector3 Position;
        public float Radius, Height, ReTriggerDelay, RepeatTriggerTime;
        public bool DirectTouch, OnceOnly, InitiallyActive, DoActionWhenTriggered, SendEventOnEvent;
        public byte TellOtherTrigger;
    }

    public static class MapTransitions
    {
        public static List<MapTransitionRelay> ReadRelays(UnrealPackage package, string stateAtLoad = null)
        {
            var relays = new List<MapTransitionRelay>();
            foreach (var actor in LevelActors.InLevel(package))
            {
                if (package.ClassName(actor) != "Trigger") continue;
                var p = ActorProperties.Read(package, actor);
                if (stateAtLoad != null && !p.PresentIn(stateAtLoad)) continue;
                if (String.IsNullOrEmpty(p.Event) || p.Event == "None") continue;
                bool harryIsRelevant = p.TriggerType == 0 || p.TriggerType == 1 || p.TriggerType == 3 ||
                    (p.TriggerType == 2 && p.ClassProximityType == "harry" && !p.MatchTag);
                relays.Add(new MapTransitionRelay {
                    TouchVolume = p, Name = actor.Name, Tag = p.Tag, Event = p.Event, InitialState = p.InitialState,
                    Position = p.Position, Radius = p.CollisionRadius, Height = p.CollisionHeight,
                    DirectTouch = p.CollideActors && harryIsRelevant, InitiallyActive = p.InitiallyActive,
                    OnceOnly = p.OnceOnly, ReTriggerDelay = p.ReTriggerDelay, RepeatTriggerTime = p.RepeatTriggerTime,
                    DoActionWhenTriggered = p.DoActionWhenTriggered, SendEventOnEvent = p.SendEventOnEvent,
                    TellOtherTrigger = p.TellOtherTrigger
                });
            }
            return relays;
        }

        internal static List<ActorProperties> ReadSpellBookBypasses(UnrealPackage package, string stateAtLoad)
        {
            var triggers = new List<ActorProperties>();
            foreach (var actor in LevelActors.InLevel(package))
            {
                if (package.ClassName(actor) != "TriggerTurnOnAllSpells") continue;
                var volume = ActorProperties.Read(package, actor);
                if (volume.PresentIn(stateAtLoad)) triggers.Add(volume);
            }
            return triggers;
        }

        public static List<MapTransition> Read(UnrealPackage package, string stateAtLoad = null)
        {
            var exits = new List<MapTransition>();
            foreach (var actor in LevelActors.InLevel(package))
            {
                if (package.ClassName(actor) != "TriggerChangeLevel") continue;
                var p = ActorProperties.Read(package, actor);
                if (stateAtLoad != null && !p.PresentIn(stateAtLoad)) continue;
                exits.Add(new MapTransition {
                    TouchVolume = p, Name = actor.Name, Tag = p.Tag, Destination = p.NewMapName, Position = p.Position,
                    Radius = p.CollisionRadius, Height = p.CollisionHeight, DirectTouch = p.CollideActors &&
                        (String.IsNullOrEmpty(p.InitialState) || p.InitialState == "None" || p.InitialState == "Waiting")
                });
            }
            return exits;
        }
    }
}



