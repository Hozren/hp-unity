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
            public string visual, motion, pickup, gnome;
            public Vector3 position, velocity, spin;
            public Quaternion rotation;
            public bool hasDrawScale, chest;
            public string cardMotion;
            public float drawScale;
            public int jellybeanSkin; // One-based original index; zero preserves legacy colours.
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

        internal Rigidbody SpawnVendorItem(string type, string id, Vector3 position, Quaternion direction)
        {
            var body = FindItem(id);
            return body ? body : drops.Spawn(type, id, position, direction, false, out _);
        }

        public void Register(string type, string id, Rigidbody body, CharacterModel model, ChocolateFrogMotion frog,
            float? drawScale, bool chest, int jellybeanSkin)
        {
            items.Add(new Item {
                type = type, id = id, body = body, model = model, frog = frog, chest = chest, jellybeanSkin = jellybeanSkin,
                hasDrawScale = drawScale.HasValue, drawScale = drawScale.GetValueOrDefault()
            });
        }

        public string CaptureCheckpoint()
        {
            var snapshot = new Snapshot();
            // The whole-level save includes live items. The native bPersistent flag belongs to the travel cache.
            foreach (var item in items)
            {
                if (!item.body || !item.body.gameObject.activeSelf) continue;
                item.position = item.body.position;
                item.rotation = item.body.rotation;
                item.velocity = item.body.isKinematic ? Vector3.zero : item.body.linearVelocity;
                item.spin = item.body.isKinematic ? Vector3.zero : item.body.angularVelocity;
                item.visual = item.model ? item.model.CaptureVisualState() : null;
                item.motion = item.frog ? item.frog.CaptureMotion() : null;
                item.pickup = item.body.GetComponent<PickupFlight>()?.CaptureMotion();
                item.gnome = item.body.GetComponent<GnomeAI>()?.CaptureCheckpoint();
                item.cardMotion = item.body.GetComponent<DroppedWizardCardMotion>()?.CaptureMotion();
                snapshot.items.Add(item);
            }
            return JsonUtility.ToJson(snapshot);
        }

        public void RestoreCheckpoint(string json)
        {
            var snapshot = JsonUtility.FromJson<Snapshot>(json);
            if (snapshot?.items == null) return;
            foreach (var item in snapshot.items)
            {
                if (item == null || string.IsNullOrEmpty(item.id) || string.IsNullOrEmpty(item.type)) continue;
                var body = FindItem(item.id);
                if (!body)
                {
                    var chestLoot = drops.ChestLootForDrop(item.id);
                    body = drops.Spawn(item.type, item.id, item.position, item.rotation, item.chest || chestLoot != null,
                        out _, resolvePlacement: false, drawScale: item.hasDrawScale ? item.drawScale : (float?)null,
                        jellybeanSkin: item.jellybeanSkin);
                }
                if (!body) continue;
                body.position = item.position;
                body.rotation = item.rotation;
                if (!body.isKinematic)
                {
                    body.linearVelocity = item.velocity;
                    body.angularVelocity = item.spin;
                }
                if (!string.IsNullOrEmpty(item.visual))
                    body.GetComponentInChildren<CharacterModel>(true)?.RestoreCheckpoint(item.visual);
                if (!string.IsNullOrEmpty(item.motion))
                    body.GetComponent<ChocolateFrogMotion>()?.RestoreCheckpoint(item.motion);
                if (!string.IsNullOrEmpty(item.pickup))
                    body.GetComponent<PickupFlight>()?.RestoreCheckpoint(item.pickup);
                if (!string.IsNullOrEmpty(item.gnome))
                    body.GetComponent<GnomeAI>()?.RestoreCheckpoint(item.gnome);
                if (!string.IsNullOrEmpty(item.cardMotion))
                    body.GetComponent<DroppedWizardCardMotion>()?.RestoreMotion(item.cardMotion);
            }
        }
    }
}
