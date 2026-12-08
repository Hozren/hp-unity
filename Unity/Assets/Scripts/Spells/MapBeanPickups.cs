using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class MapBeanPickups : MonoBehaviour, IMapCheckpoint
    {
        private struct Bean { public string Key, LooseId; public Transform Actor; public float Radius, Height; }

        private static readonly HashSet<string> classes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "Jellybean", "BlueJellyBean", "GreenJellyBean", "GreenPurpleCheckerBean", "RedBlackStripeBean", "SpottedJellyBean"
        };
        internal static MapBeanPickups Current { get; private set; }
        private readonly List<Bean> beans = new List<Bean>();
        private Transform root;
        private CampaignState state;
        private CharacterController player;
        private PreviewMovement movement;
        private MapSoundEffects sounds;
        private AudioSource audioSource;
        private float showUntil;
        private string mapName;

        internal static bool IsBean(string type) => classes.Contains(type);
        internal bool Collected(string item) => state.HasBean(mapName + "/" + item);

        internal static MapBeanPickups Install(UnrealPackage map, Transform root, CampaignState state,
            MapLightSettings settings, string stateAtLoad)
        {
            var result = root.gameObject.AddComponent<MapBeanPickups>();
            Current = result;
            result.root = root;
            result.state = state;
            result.player = root.GetComponentInChildren<CharacterController>(true);
            result.movement = root.GetComponentInChildren<PreviewMovement>(true);
            result.sounds = root.GetComponent<MapSoundEffects>();
            result.mapName = System.IO.Path.GetFileNameWithoutExtension(map.Path);
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (!IsBean(map.ClassName(actor))) continue;
                var p = settings.Read(actor);
                if (!p.PresentIn(stateAtLoad)) continue;
                var placed = root.Find(actor.Name);
                if (placed) result.Add(actor.Name, placed, p.CollisionRadius, p.CollisionHeight);
            }
            return result;
        }

        internal void Add(string id, Transform actor, float radius, float height, bool loose = false)
        {
            if (Collected(id)) { actor.gameObject.SetActive(false); return; }
            beans.Add(new Bean { Key = mapName + "/" + id, Actor = actor, Radius = radius, Height = height,
                LooseId = loose ? id : null });
        }

        internal bool TryClaimNearest(Vector3 position, float radius, out Transform actor)
        {
            actor = null;
            float best = radius * radius;
            int index = -1;
            for (int i = 0; i < beans.Count; i++)
            {
                var bean = beans[i];
                if (!bean.Actor || !bean.Actor.gameObject.activeInHierarchy) continue;
                float distance = (bean.Actor.position - position).sqrMagnitude;
                if (distance > best) continue;
                best = distance;
                index = i;
                actor = bean.Actor;
            }
            if (index < 0) return false;
            beans.RemoveAt(index);
            return true;
        }

        internal void Drop(Vector3 position, int count)
        {
            if (root == null) return;
            for (int i = 0; i < count; i++)
            {
                var spot = position + new Vector3(UnityEngine.Random.Range(-.25f, .25f), .4f + i * .04f,
                    UnityEngine.Random.Range(-.25f, .25f));
                CreateLoose("dropped_" + Guid.NewGuid().ToString("N"), spot);
            }
        }

        private void CreateLoose(string id, Vector3 position)
        {
            if (Collected(id)) return;
            var item = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            item.name = "DroppedBean";
            item.transform.SetParent(root, false);
            item.transform.position = position;
            item.transform.localScale = Vector3.one * .13f;
            var collider = item.GetComponent<Collider>();
            if (collider) Destroy(collider);
            var renderer = item.GetComponent<Renderer>();
            if (renderer) renderer.material.color = new Color(.95f, .65f, .1f);
            Add(id, item.transform, .13f, .13f, loose: true);
        }

        [Serializable] private sealed class LooseBean { public string id; public Vector3 position; }
        [Serializable] private sealed class Snapshot { public List<LooseBean> loose = new List<LooseBean>(); }

        public string CaptureCheckpoint()
        {
            var saved = new Snapshot();
            foreach (var bean in beans)
                if (bean.LooseId != null && bean.Actor && bean.Actor.gameObject.activeSelf)
                    saved.loose.Add(new LooseBean { id = bean.LooseId, position = bean.Actor.position });
            return JsonUtility.ToJson(saved);
        }

        public void RestoreCheckpoint(string json)
        {
            for (int i = beans.Count - 1; i >= 0; i--)
            {
                if (beans[i].LooseId == null) continue;
                if (beans[i].Actor) Destroy(beans[i].Actor.gameObject);
                beans.RemoveAt(i);
            }
            var saved = JsonUtility.FromJson<Snapshot>(json);
            if (saved.loose == null) return;
            foreach (var bean in saved.loose)
                if (!string.IsNullOrEmpty(bean.id)) CreateLoose(bean.id, bean.position);
        }

        private void Update()
        {
            if (!player || !player.enabled || (movement && !movement.enabled)) return;
            Vector3 harry = player.transform.TransformPoint(player.center);
            for (int i = beans.Count - 1; i >= 0; i--)
            {
                var bean = beans[i];
                if (!bean.Actor) { beans.RemoveAt(i); continue; }
                if (!bean.Actor.gameObject.activeInHierarchy) continue;
                var offset = bean.Actor.position - harry;
                if (Mathf.Abs(offset.y) > player.height * .5f + bean.Height) continue;
                float radius = player.radius + bean.Radius;
                if (offset.x * offset.x + offset.z * offset.z > radius * radius) continue;
                beans.RemoveAt(i);
                bean.Actor.gameObject.SetActive(false);
                if (!state.PickUpBean(bean.Key)) continue;
                if (!audioSource)
                {
                    audioSource = player.gameObject.AddComponent<AudioSource>();
                    audioSource.playOnAwake = false;
                }
                if (sounds) sounds.PlayAt(audioSource, "Magic_sfx.pickup11");
                Hp2.Preview.PickupBanner.Current?.Show(Hp2.Preview.PickupBanner.Kind.Beans, state.BeanCount);
                Debug.Log($"Collected {bean.Key}, beans={state.BeanCount}");
            }
        }
    }
}
