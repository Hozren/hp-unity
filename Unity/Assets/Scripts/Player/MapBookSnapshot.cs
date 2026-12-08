using System;
using System.Collections.Generic;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Player
{
    [Serializable]
    public sealed class MapBookSnapshot
    {
        [Serializable]
        private sealed class Entry { public string path, data; }
        [SerializeField] private List<Entry> entries = new List<Entry>();
        public Vector3 position;
        public Quaternion rotation;

        internal static MapBookSnapshot Take(MapPreview map, Transform root, CharacterController player)
        {
            var result = new MapBookSnapshot { position = player.transform.position, rotation = player.transform.rotation };
            void Capture(string key, IMapCheckpoint item)
            {
                string data = item.CaptureCheckpoint();
                if (data != null) result.entries.Add(new Entry {path = key, data = data});
            }
            Capture("map", map);
            Visit(root, "", Capture);
            return result;
        }

        internal void Apply(MapPreview map, Transform root, CharacterController player)
        {
            // Unity can deserialize an absent inline world as an empty object in legacy and map-entry saves.
            if (entries == null || entries.Count == 0) return;
            bool enabled = player.enabled;
            player.enabled = false;
            player.transform.SetPositionAndRotation(position, rotation);
            player.enabled = enabled;
            var previous = new Dictionary<string,string>(StringComparer.Ordinal);
            foreach (var entry in entries) previous[entry.path] = entry.data;
            void Restore(string key, IMapCheckpoint item)
            {
                if (previous.TryGetValue(key, out var data)) item.RestoreCheckpoint(data);
            }
            var attachments = root.GetComponent<MapMoverAttachments>();
            attachments?.BeginRestore();
            Restore("map", map);
            Visit(root, "", Restore);
            attachments?.FinishRestore();
            Physics.SyncTransforms();
        }

        private static void Visit(Transform node, string path, Action<string,IMapCheckpoint> action)
        {
            var components = node.GetComponents<MonoBehaviour>();
            var ordinal = new Dictionary<Type,int>();
            foreach (var component in components)
            {
                if (!(component is IMapCheckpoint saved)) continue;
                var type = component.GetType();
                ordinal.TryGetValue(type, out int index);
                ordinal[type] = index + 1;
                action(path + ":" + type.FullName + "#" + index, saved);
            }
            var names = new Dictionary<string,int>(StringComparer.Ordinal);
            for (int i = 0; i < node.childCount; i++)
            {
                var child = node.GetChild(i);
                names.TryGetValue(child.name, out int index);
                names[child.name] = index + 1;
                Visit(child, path + "/" + child.name + "#" + index, action);
            }
        }
    }
}
