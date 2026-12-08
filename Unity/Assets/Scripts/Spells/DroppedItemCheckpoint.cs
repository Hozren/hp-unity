using System;
using System.Collections.Generic;
using Hp2.Models;
using Hp2.Player;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class DroppedItemCheckpoint : MonoBehaviour, IMapCheckpoint
    {
        [Serializable]
        private sealed class Item
        {
            public string type, id;
            public string visual, motion, pickup;
            public Vector3 position, velocity, spin;
            public Quaternion rotation;
            [NonSerialized] public Rigidbody body;
            [NonSerialized] public CharacterModel model;
            [NonSerialized] public ChocolateFrogMotion frog;
        }

        [Serializable]
        private sealed class Snapshot { public List<Item> items = new List<Item>(); }

        private ContainerDrops drops;
        private readonly List<Item> items = new List<Item>();

        public void Initialize(ContainerDrops owner) => drops = owner;

        private Rigidbody FindItem(string id) =>
            items.Find(item => item.id == id && item.body && item.body.gameObject.activeSelf)?.body;

        internal Rigidbody SpawnVendorItem(string type, string id, Vector3 position, Quaternion direction) =>
            FindItem(id) ?? drops.Spawn(type, id, position, direction, false, out _);

        public void Register(string type, string id, Rigidbody body, CharacterModel model, ChocolateFrogMotion frog)
        {
            items.Add(new Item { type = type, id = id, body = body, model = model, frog = frog });
        }

        public string CaptureCheckpoint()
        {
            var snapshot = new Snapshot();
            foreach (var item in items)
            {
                if (!item.body || !item.body.gameObject.activeSelf) continue;
                item.position = item.body.position;
                item.rotation = item.body.rotation;
                item.velocity = item.body.linearVelocity;
                item.spin = item.body.angularVelocity;
                item.visual = item.model ? item.model.CaptureVisualState() : null;
                item.motion = item.frog ? item.frog.CaptureMotion() : null;
                item.pickup = item.body.GetComponent<PickupFlight>()?.CaptureMotion();
                snapshot.items.Add(item);
            }
            return JsonUtility.ToJson(snapshot);
        }

        public void RestoreCheckpoint(string json)
        {
            foreach (var item in JsonUtility.FromJson<Snapshot>(json).items)
            {
                var body = SpawnVendorItem(item.type, item.id, item.position, item.rotation);
                if (!body) continue;
                body.position = item.position;
                body.rotation = item.rotation;
                body.linearVelocity = item.velocity;
                body.angularVelocity = item.spin;
                if (!string.IsNullOrEmpty(item.visual))
                    body.GetComponentInChildren<CharacterModel>(true)?.RestoreCheckpoint(item.visual);
                if (!string.IsNullOrEmpty(item.motion))
                    body.GetComponent<ChocolateFrogMotion>()?.RestoreCheckpoint(item.motion);
                if (!string.IsNullOrEmpty(item.pickup))
                    body.GetComponent<PickupFlight>()?.RestoreCheckpoint(item.pickup);
            }
        }
    }
}
