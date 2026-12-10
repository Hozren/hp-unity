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
        private struct Bean
        {
            public string Key, LooseId, Event;
            public Transform Actor;
            public PickupFlight Flight;
            public float Radius, Height;
            public int Value;
        }

        private static readonly HashSet<string> classes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "Jellybean", "BlueJellyBean", "GreenJellyBean", "GreenPurpleCheckerBean", "RedBlackStripeBean", "SpottedJellyBean"
        };
        internal static MapBeanPickups Current { get; private set; }
        private readonly List<Bean> beans = new List<Bean>();
        private readonly HashSet<string> creatureClaims = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private Transform root;
        private CampaignState state;
        private CharacterController player;
        private PreviewMovement movement;
        private MapSoundEffects sounds;
        private AudioSource audioSource;
        private float showUntil;
        private string mapName;
        private Func<string, bool> dispatch;
        private ContainerDrops drops;

        internal static bool IsBean(string type) => classes.Contains(type);
        internal bool Collected(string item)
        {
            string key = mapName + "/" + item;
            return state.HasBean(key) || creatureClaims.Contains(key);
        }

        internal static MapBeanPickups Install(UnrealPackage map, Transform root, CampaignState state,
            MapLightSettings settings, string stateAtLoad, Func<string, bool> dispatch)
        {
            var result = root.gameObject.AddComponent<MapBeanPickups>();
            Current = result;
            result.root = root;
            result.state = state;
            result.dispatch = dispatch;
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
                if (placed) result.Add(actor.Name, placed, p.CollisionRadius, p.CollisionHeight, data: p);
            }
            return result;
        }

        internal void UseDropFactory(ContainerDrops factory) => drops = factory;

        internal void AnimateRewardItem(string type, Vector3 position, PickupBanner.Kind icon, float? flightTime = null) =>
            drops?.AnimateRewardItem(type, position, icon, flightTime);

        internal void Add(string id, Transform actor, float radius, float height, bool loose = false,
            ActorProperties data = null)
        {
            if (Collected(id)) { actor.gameObject.SetActive(false); return; }
            var bean = new Bean { Key = mapName + "/" + id, Actor = actor, Radius = radius, Height = height,
                LooseId = loose ? id : null, Event = data?.EventToSendOnPickup,
                Value = Mathf.Max(1, data?.PickupIncrement ?? 1) };
            if (data != null) bean.Flight = PickupFlight.Attach(actor, root, data, PickupBanner.Kind.Beans, () => Collect(bean));
            beans.Add(bean);
        }

        internal bool TryFindNearest(Vector3 position, float radius, out Transform actor, float verticalReach = float.PositiveInfinity)
        {
            actor = null;
            float best = radius * radius;
            foreach (var bean in beans)
            {
                if (!bean.Actor || !bean.Actor.gameObject.activeInHierarchy || (bean.Flight && bean.Flight.Busy)) continue;
                var offset = bean.Actor.position - position;
                if (Mathf.Abs(offset.y) > verticalReach) continue;
                float distance = offset.sqrMagnitude;
                if (distance > best) continue;
                best = distance;
                actor = bean.Actor;
            }
            return actor;
        }

        internal bool TryClaim(Transform actor)
        {
            if (!actor || !actor.gameObject.activeInHierarchy) return false;
            int index = beans.FindIndex(bean => bean.Actor == actor);
            if (index < 0 || (beans[index].Flight && beans[index].Flight.Busy)) return false;
            creatureClaims.Add(beans[index].Key);
            beans.RemoveAt(index);
            actor.gameObject.SetActive(false);
            return true;
        }

        internal void Drop(Vector3 position, int count, Vector3 preferredDirection = default)
        {
            if (root == null) return;
            for (int i = 0; i < count; i++)
            {
                string id = "dropped_" + Guid.NewGuid().ToString("N");
                if (drops == null)
                {
                    CreateLoose(id, position);
                    continue;
                }
                var rotation = Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), Vector3.up);
                var body = drops.Spawn("Jellybean", id, position, rotation, false, out _,
                    sourcePosition: position);
                if (body)
                {
                    Vector3 horizontal;
                    do
                    {
                        horizontal = Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), Vector3.up) * Vector3.forward;
                    } while (preferredDirection != Vector3.zero && Vector3.Dot(horizontal, preferredDirection) <= 0f);
                    body.linearVelocity = (horizontal * UnityEngine.Random.Range(50f, 100f) +
                        Vector3.up * UnityEngine.Random.Range(100f, 200f)) * .0254f;
                }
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
        [Serializable] private sealed class Snapshot
        {
            public List<LooseBean> loose = new List<LooseBean>();
            public List<string> creatureClaims = new List<string>();
        }

        public string CaptureCheckpoint()
        {
            var saved = new Snapshot();
            saved.creatureClaims.AddRange(creatureClaims);
            foreach (var bean in beans)
                if (bean.LooseId != null && bean.Actor && bean.Actor.gameObject.activeSelf)
                    saved.loose.Add(new LooseBean { id = bean.LooseId, position = bean.Actor.position });
            return JsonUtility.ToJson(saved);
        }

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            if (saved == null) return;
            creatureClaims.Clear();
            if (saved.creatureClaims != null) creatureClaims.UnionWith(saved.creatureClaims);
            for (int i = beans.Count - 1; i >= 0; i--)
            {
                var bean = beans[i];
                if (bean.LooseId != null)
                {
                    if (bean.Actor) Destroy(bean.Actor.gameObject);
                }
                else if (creatureClaims.Contains(bean.Key))
                {
                    if (bean.Actor) bean.Actor.gameObject.SetActive(false);
                }
                else continue;
                beans.RemoveAt(i);
            }
            if (saved.loose == null) return;
            foreach (var bean in saved.loose)
                if (!string.IsNullOrEmpty(bean.id)) CreateLoose(bean.id, bean.position);
        }

        private void Update()
        {
            if (Hp2.Player.CampaignPauseMenu.DebugOpen) return;
            if (!player || !player.enabled || (movement && !movement.enabled)) return;
            Vector3 harry = player.transform.TransformPoint(player.center);
            for (int i = beans.Count - 1; i >= 0; i--)
            {
                var bean = beans[i];
                if (!bean.Actor) { beans.RemoveAt(i); continue; }
                if (!bean.Actor.gameObject.activeInHierarchy || (bean.Flight && bean.Flight.Busy)) continue;
                var offset = bean.Actor.position - harry;
                if (Mathf.Abs(offset.y) > player.height * .5f + bean.Height) continue;
                float radius = player.radius + bean.Radius;
                if (offset.x * offset.x + offset.z * offset.z > radius * radius) continue;
                if (!audioSource)
                {
                    audioSource = player.gameObject.AddComponent<AudioSource>();
                    audioSource.playOnAwake = false;
                }
                if (sounds) sounds.PlayAt(audioSource, "Magic_sfx.pickup11");
                if (!bean.Flight || !bean.Flight.Begin()) Collect(bean);
            }
        }

        private void Collect(Bean bean)
        {
            beans.Remove(bean);
            bean.Actor.gameObject.SetActive(false);
            if (!state.PickUpBean(bean.Key)) return;
            state.AddBeans(bean.Value - 1);
            PickupBanner.Current?.Show(PickupBanner.Kind.Beans, state.BeanCount);
            if (!string.IsNullOrEmpty(bean.Event) && !bean.Event.Equals("None", StringComparison.OrdinalIgnoreCase))
                dispatch?.Invoke(bean.Event);
            Debug.Log($"Collected {bean.Key}, beans={state.BeanCount}");
        }
    }
}
