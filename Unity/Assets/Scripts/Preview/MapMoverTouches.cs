using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class MapMoverTouches
    {
        private sealed class Brush
        {
            internal string Name, Type, Event;
            internal MeshCollider Collider;
            internal Vector3[] Vertices;
            internal int[] Triangles;
        }

        private sealed class Contact
        {
            internal Brush Brush;
            internal bool Inside;
            internal bool Tested, Enabled;
            internal Matrix4x4 Transform;
        }

        private sealed class Sensor
        {
            internal List<Contact> Contacts = new List<Contact>();
            internal Bounds Bounds;
            internal Quaternion WorldToBox;
        }

        private readonly Dictionary<MapTransitionRelay,Sensor> sensors = new Dictionary<MapTransitionRelay,Sensor>();

        internal MapMoverTouches(UnrealPackage map, Transform root, List<MapTransitionRelay> relays)
        {
            var brushes = new List<Brush>();
            foreach (var relay in relays)
            {
                var v = relay.TouchVolume;
                if (v.TriggerType != 2 || !v.CollideActors || !MoverClass(v.ClassProximityType)) continue;
                if (brushes.Count == 0)
                    foreach (var actor in LevelActors.InLevel(map))
                    {
                        var type = map.ClassName(actor);
                        if (!MoverClass(type)) continue;
                        var placed = root.Find(actor.Name);
                        var col = placed ? placed.GetComponentInChildren<MeshCollider>(true) : null;
                        if (!col || !col.sharedMesh) continue;
                        brushes.Add(new Brush {Name=actor.Name,Type=type,Event=ActorProperties.Read(map,actor).Event,
                            Collider=col,Vertices=col.sharedMesh.vertices,Triangles=col.sharedMesh.triangles});
                    }
                var sensor = new Sensor();
                foreach (var brush in brushes)
                    if ((v.ClassProximityType.Equals("Mover",StringComparison.OrdinalIgnoreCase) || v.ClassProximityType.Equals(brush.Type,StringComparison.OrdinalIgnoreCase)) &&
                        (!v.MatchTag || string.Equals(v.Tag,brush.Event,StringComparison.OrdinalIgnoreCase)))
                        sensor.Contacts.Add(new Contact{Brush=brush});
                if (sensor.Contacts.Count == 0) continue;
                if (v.CollideType == 2)
                {
                    sensor.WorldToBox = Quaternion.Inverse(v.Rotation);
                    var size = 2f * new Vector3(v.CollisionWidth,v.CollisionHeight,v.CollisionRadius);
                    Vector3 ext = Vector3.zero;
                    for (int i=0;i<3;i++)
                    {
                        Vector3 axis=Vector3.zero;
                        axis[i]=size[i];
                        var rotated=v.Rotation*axis;
                        ext+=new Vector3(Mathf.Abs(rotated.x),Mathf.Abs(rotated.y),Mathf.Abs(rotated.z));
                    }
                    sensor.Bounds=new Bounds(v.Position,ext);
                }
                else sensor.Bounds = new Bounds(v.Position,2f*new Vector3(v.CollisionRadius,v.CollisionHeight,v.CollisionRadius));
                sensors.Add(relay,sensor);
            }
        }

        internal static bool MoverClass(string type) => string.Equals(type,"Mover",StringComparison.OrdinalIgnoreCase) ||
            string.Equals(type,"LoopMover",StringComparison.OrdinalIgnoreCase) || string.Equals(type,"GridMover",StringComparison.OrdinalIgnoreCase) ||
            string.Equals(type,"ElevatorMover",StringComparison.OrdinalIgnoreCase);

        internal void Check(MapTransitionRelay relay,ref bool entered,ref bool touching)
        {
            if (!sensors.TryGetValue(relay,out var sensor)) return;
            var v=relay.TouchVolume;
            foreach (var contact in sensor.Contacts)
            {
                var b=contact.Brush;
                var t=b.Collider.transform;
                var matrix=t.localToWorldMatrix;
                bool enabled=b.Collider.enabled && b.Collider.gameObject.activeInHierarchy;
                if (contact.Tested && enabled==contact.Enabled && matrix==contact.Transform)
                {
                    touching|=contact.Inside;
                    continue;
                }
                contact.Tested=true;
                contact.Enabled=enabled;
                contact.Transform=matrix;
                bool inside=false;
                if (enabled && b.Collider.bounds.Intersects(sensor.Bounds))
                {
                    for (int i=0;i<b.Triangles.Length && !inside;i+=3)
                    {
                        Vector3 a=t.TransformPoint(b.Vertices[b.Triangles[i]]);
                        Vector3 c=t.TransformPoint(b.Vertices[b.Triangles[i+1]]);
                        Vector3 d=t.TransformPoint(b.Vertices[b.Triangles[i+2]]);
                        inside=v.CollideType==2 ? TriggerVolume.TriangleInBox(v,sensor.WorldToBox,a,c,d)
                            : TriggerVolume.TriangleInCylinder(v,a,c,d);
                    }
                }
                if (inside && !contact.Inside)
                {
                    entered=true;
                    Debug.Log($"Mover {b.Name} entered {relay.Name} ({relay.Event})");
                }
                contact.Inside=inside;
                touching|=inside;
            }
        }

        internal List<string> Capture(MapTransitionRelay relay)
        {
            if (!sensors.TryGetValue(relay,out var sensor)) return null;
            var names = new List<string>();
            foreach (var contact in sensor.Contacts) if (contact.Inside) names.Add(contact.Brush.Name);
            return names;
        }

        internal void Restore(MapTransitionRelay relay,List<string> names)
        {
            if (!sensors.TryGetValue(relay,out var sensor)) return;
            foreach (var contact in sensor.Contacts)
            {
                contact.Inside=names!=null && names.Contains(contact.Brush.Name);
                contact.Tested=false;
            }
        }
    }
}
