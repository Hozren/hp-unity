using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Packages;
using Hp2.Spells;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class MapPatrolTriggers : MonoBehaviour
    {
        private sealed class Switch
        {
            internal ActorProperties Data;
            internal bool Inside;
        }
        private readonly List<Switch> switches = new List<Switch>();
        private PlacedSpellTargets[] creatures;
        private CharacterController player;
        private Func<string,bool> send;

        internal static MapPatrolTriggers Install(UnrealPackage map, Transform root,string state,Func<string,bool> send)
        {
            MapPatrolTriggers result = null;
            var settings = new MapLightSettings(map);
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (map.ClassName(actor)!="TriggerSetBaseCharOnPatrolPath") continue;
                var data=settings.Read(actor);
                if (!data.PresentIn(state) || string.IsNullOrEmpty(data.PatrolDestination)) continue;
                if (!result)
                {
                    result=root.gameObject.AddComponent<MapPatrolTriggers>();
                    result.creatures=root.GetComponentsInChildren<PlacedSpellTargets>(true);
                    result.player=root.GetComponentInChildren<CharacterController>(true);
                    result.send=send;
                }
                result.switches.Add(new Switch { Data=data });
            }
            return result;
        }

        internal bool Receive(string tag)
        {
            bool handled=false;
            foreach (var item in switches)
                if (string.Equals(tag,item.Data.Tag,StringComparison.OrdinalIgnoreCase))
                    handled|=StartPath(item.Data);
            return handled;
        }

        private bool StartPath(ActorProperties data)
        {
            bool handled=false;
            foreach (var creature in creatures) handled|=creature.StartPatrol(data.Event,data.PatrolDestination);
            return handled;
        }

        private void Update()
        {
            if (!player || !player.enabled) return;
            foreach (var item in switches)
            {
                var data=item.Data;
                bool inside=data.CollideActors && TriggerVolume.Overlaps(data,player.transform.TransformPoint(player.center),
                    player.radius,player.height*.5f);
                if (inside && !item.Inside)
                {
                    if (data.AlsoTriggerPatrolActor && data.InitiallyActive &&
                        (data.TriggerType==0 || data.TriggerType==1 || data.TriggerType==3 ||
                         (data.TriggerType==2 && string.Equals(data.ClassProximityType,"Harry",StringComparison.OrdinalIgnoreCase))))
                        send(data.Event);
                    StartPath(data);
                }
                item.Inside=inside;
            }
        }
    }
}
