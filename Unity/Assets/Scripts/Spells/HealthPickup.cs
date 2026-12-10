using System;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class HealthPickup : MonoBehaviour
    {
        private ActorProperties data;
        private CampaignState state;
        private CharacterController player;
        private MapSoundEffects sounds;
        private Func<string, bool> dispatch;
        private PickupFlight flight;
        private string id;

        internal static bool IsHealth(ActorProperties data) =>
            data.PickupOnTouch && data.PickupIncrement > 0 &&
            string.Equals(data.PickupStatusItem, "StatusItemHealth", StringComparison.OrdinalIgnoreCase);

        internal static void Install(UnrealPackage map, Transform root, MapLightSettings settings,
            string stateAtLoad, CampaignState state, Func<string, bool> dispatch)
        {
            string prefix = System.IO.Path.GetFileNameWithoutExtension(map.Path) + "/";
            foreach (var actor in LevelActors.InLevel(map))
            {
                var host = root.Find(actor.Name);
                if (!host) continue;
                var data = settings.Read(actor);
                if (data.PresentIn(stateAtLoad) && IsHealth(data))
                    Attach(host, root, prefix + actor.Name, data, state, dispatch);
            }
        }

        internal static void Attach(Transform actor, Transform root, string id, ActorProperties data,
            CampaignState state, Func<string, bool> dispatch)
        {
            if (state.HasHealthPickup(id))
            {
                actor.gameObject.SetActive(false);
                return;
            }
            var pickup = actor.gameObject.AddComponent<HealthPickup>();
            pickup.id = id;
            pickup.data = data;
            pickup.state = state;
            pickup.player = root.GetComponentInChildren<CharacterController>(true);
            pickup.sounds = root.GetComponent<MapSoundEffects>();
            pickup.dispatch = dispatch;
            pickup.flight = PickupFlight.Attach(actor, root, data, PickupBanner.Kind.Health, pickup.Collect);
        }

        private void Update()
        {
            if (Hp2.Player.CampaignPauseMenu.DebugOpen) return;
            if (!player || !player.enabled || (flight && flight.Busy)) return;
            Vector3 offset = player.transform.TransformPoint(player.center) - transform.position;
            float radius = player.radius + data.CollisionRadius;
            if (Mathf.Abs(offset.y) > player.height * .5f + data.CollisionHeight ||
                offset.x * offset.x + offset.z * offset.z > radius * radius) return;
            if (!flight || !flight.Begin()) Collect();
        }

        private void Collect()
        {
            bool collected = state.PickUpHealth(id, data.PickupIncrement);
            gameObject.SetActive(false);
            if (!collected) return;
            if (sounds && player && !string.IsNullOrEmpty(data.PickupSound))
            {
                var source = player.GetComponent<AudioSource>();
                if (!source) source = player.gameObject.AddComponent<AudioSource>();
                sounds.PlayAt(source, data.PickupSound);
            }
            if (!string.IsNullOrEmpty(data.EventToSendOnPickup) && data.EventToSendOnPickup != "None")
                dispatch?.Invoke(data.EventToSendOnPickup);
        }
    }
}
