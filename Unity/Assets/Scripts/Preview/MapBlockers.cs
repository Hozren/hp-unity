using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class PlayerOnlyBlocker : MonoBehaviour { }

    internal sealed class MapBlockers
    {
        private static Mesh cylinderMesh;
        private readonly Dictionary<string, Collider> byName = new Dictionary<string, Collider>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<Collider>> toggles = new Dictionary<string, List<Collider>>(StringComparer.OrdinalIgnoreCase);

        internal static Mesh CylinderMesh
        {
            get
            {
                if (!cylinderMesh)
                {
                    var primitive = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    primitive.SetActive(false);
                    cylinderMesh = primitive.GetComponent<MeshFilter>().sharedMesh;
                    UnityEngine.Object.Destroy(primitive);
                }
                return cylinderMesh;
            }
        }

        internal MapBlockers(UnrealPackage map, Transform root, string state)
        {
            var settings = new MapLightSettings(map);
            foreach (var actor in LevelActors.InLevel(map))
            {
                string type = map.ClassName(actor);
                if (type != "BlockAll" && type != "BlockPlayer") continue;
                var p = settings.Read(actor);
                if (!p.PresentIn(state)) continue;
                var collision = Create(root, actor.Name, p, type == "BlockPlayer");
                collision.enabled = p.CollideActors && p.BlocksPlayers;
                byName.Add(actor.Name, collision);
                if (type != "BlockPlayer" || !p.CollideActors || !p.TriggerTogglesCollision || string.IsNullOrEmpty(p.Tag)) continue;
                if (!toggles.TryGetValue(p.Tag, out var list)) toggles.Add(p.Tag, list = new List<Collider>());
                list.Add(collision);
            }
        }

        internal static Collider Create(Transform root, string name, ActorProperties data, bool playersOnly)
        {
            var node = new GameObject(name);
            var placement = node.transform;
            placement.SetParent(root, false);
            placement.localPosition = data.Position;
            placement.localRotation = data.CollideType == 0 || data.CollideType == 4 ? Quaternion.identity : data.Rotation;
            if (playersOnly)
            {
                node.layer = LayerMask.NameToLayer("Ignore Raycast");
                node.AddComponent<PlayerOnlyBlocker>();
            }
            if (data.CollideType == 2 || data.CollideType == 3)
            {
                var box = node.AddComponent<BoxCollider>();
                box.size = 2f * new Vector3(data.CollisionWidth, data.CollisionHeight, data.CollisionRadius);
                return box;
            }

            var cylinder = node.AddComponent<MeshCollider>();
            cylinder.sharedMesh = CylinderMesh;
            bool oval = data.CollideType >= 4 && data.CollisionWidth > 0;
            float xRadius = oval ? data.CollisionWidth : data.CollisionRadius;
            placement.localScale = new Vector3(2f * xRadius, data.CollisionHeight, 2f * data.CollisionRadius);
            if (data.CollideType == 0) placement.localPosition += Vector3.up * data.CollisionWidth;
            return cylinder;
        }

        internal bool TryGet(string name, out Collider blocker) => byName.TryGetValue(name, out blocker);

        [Serializable] private sealed class Saved { public List<Row> rows = new List<Row>(); }
        [Serializable] private sealed class Row { public string name; public bool enabled; public Vector3 position; }
        internal string Capture()
        {
            var saved = new Saved();
            foreach (var pair in byName)
                saved.rows.Add(new Row { name = pair.Key, enabled = pair.Value.enabled, position = pair.Value.transform.position });
            return JsonUtility.ToJson(saved);
        }
        internal void Restore(string data)
        {
            if (string.IsNullOrEmpty(data)) return;
            foreach (var row in JsonUtility.FromJson<Saved>(data).rows)
                if (byName.TryGetValue(row.name, out var collider))
                {
                    collider.transform.position = row.position;
                    collider.enabled = row.enabled;
                }
        }

        internal bool Trigger(string tag)
        {
            if (!toggles.TryGetValue(tag, out var list)) return false;
            foreach (var collider in list) collider.enabled = !collider.enabled;
            return true;
        }
    }
}
