using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Music;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class VendorGearPickup : MonoBehaviour
    {
        private CharacterController player;
        private CampaignState state;
        private ActorProperties spec;
        private bool nimbus;

        internal static void Attach(GameObject item, Transform root, CampaignState state, bool nimbus, ActorProperties spec)
        {
            var pickup = item.AddComponent<VendorGearPickup>();
            pickup.player = root.GetComponentInChildren<CharacterController>(true);
            pickup.state = state;
            pickup.nimbus = nimbus;
            pickup.spec = spec;
        }

        private void Update()
        {
            if (Hp2.Player.CampaignPauseMenu.DebugOpen) return;
            if (!player || !player.enabled) return;
            Vector3 delta = player.transform.TransformPoint(player.center) - transform.position;
            float radius = spec.CollisionRadius + player.radius;
            if (Mathf.Abs(delta.y) > spec.CollisionHeight + player.height * .5f ||
                delta.x * delta.x + delta.z * delta.z > radius * radius) return;
            if (nimbus) state.HasNimbus = true;
            else state.HasArmor = true;
            var sounds = GetComponentInParent<MapSoundEffects>();
            if (sounds && !string.IsNullOrEmpty(spec.PickupSound))
            {
                var audio = player.GetComponent<AudioSource>() ?? player.gameObject.AddComponent<AudioSource>();
                sounds.PlayAt(audio, "Magic_sfx." + spec.PickupSound);
            }
            Debug.Log("Collected vendor gear " + name);
            gameObject.SetActive(false);
        }
    }
}
