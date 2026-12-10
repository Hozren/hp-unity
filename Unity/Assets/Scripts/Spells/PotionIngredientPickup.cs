using System;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class PotionIngredientPickup : MonoBehaviour
    {
        private CharacterController player;
        private CampaignState state;
        private ActorProperties properties;
        private string key;
        private bool bark, bicorn, boomslang;
        private Func<string, bool> dispatch;
        private MapSoundEffects sounds;
        private PickupFlight flight;
        private float idleYawRate;
        private PickupBanner.Kind Icon => bicorn ? PickupBanner.Kind.Bicorn : boomslang ? PickupBanner.Kind.Boomslang :
            bark ? PickupBanner.Kind.Bark : PickupBanner.Kind.Mucus;

        internal static bool IsIngredient(string type) =>
            type.Equals("Bicorn", StringComparison.OrdinalIgnoreCase) ||
            type.Equals("Boomslang", StringComparison.OrdinalIgnoreCase) ||
            type.StartsWith("WiggentreeBark", StringComparison.OrdinalIgnoreCase) ||
            type.StartsWith("FlobberwormMucus", StringComparison.OrdinalIgnoreCase);

        internal static void Install(UnrealPackage map, Transform root, MapLightSettings settings, string stateAtLoad, CampaignState state, Func<string, bool> dispatch)
        {
            string prefix = Path.GetFileNameWithoutExtension(map.Path) + "/";
            foreach (var actor in LevelActors.InLevel(map))
            {
                var type = map.ClassName(actor);
                if (!IsIngredient(type)) continue;
                var spec = settings.Read(actor);
                var host = root.Find(actor.Name);
                if (host && spec.PresentIn(stateAtLoad))
                    Attach(host.gameObject, prefix + actor.Name, type, spec, state, root, dispatch, placed: true);
            }
        }

        internal static void Attach(GameObject host, string key, string type, ActorProperties spec, CampaignState state,
            Transform root, Func<string, bool> dispatch = null, bool placed = false)
        {
            if (state.HasPotionIngredientPickup(key)) { host.SetActive(false); return; }
            if (!spec.PickupOnTouch) return;
            var item = host.AddComponent<PotionIngredientPickup>();
            item.key = key;
            item.bicorn = type.Equals("Bicorn", StringComparison.OrdinalIgnoreCase);
            item.boomslang = type.Equals("Boomslang", StringComparison.OrdinalIgnoreCase);
            item.dispatch = dispatch;
            item.bark = type.StartsWith("WiggentreeBark", StringComparison.OrdinalIgnoreCase);
            // Spawners switch released ingredients to falling physics.
            if (placed && item.bark && (spec.PhysicsMode == null || spec.PhysicsMode == 5))
                item.idleYawRate = spec.YawRate;
            item.properties = spec;
            item.state = state;
            item.player = root.GetComponentInChildren<CharacterController>(true);
            item.sounds = root.GetComponent<MapSoundEffects>();
            item.flight = PickupFlight.Attach(host.transform, root, spec, item.Icon, item.Collect);
        }

        private void Start()
        {
            if (state.HasPotionIngredientPickup(key)) gameObject.SetActive(false);
        }

        private void Update()
        {
            if (Hp2.Player.CampaignPauseMenu.DebugOpen) return;
            if (flight && flight.Busy) return;
            if (idleYawRate != 0f) transform.Rotate(Vector3.up, idleYawRate * Time.deltaTime, Space.World);
            if (!player || !player.enabled) return;
            var delta = player.transform.TransformPoint(player.center) - transform.position;
            float radius = properties.CollisionRadius + player.radius;
            if (Mathf.Abs(delta.y) > properties.CollisionHeight + player.height * .5f ||
                delta.x * delta.x + delta.z * delta.z > radius * radius) return;
            if (flight && flight.Begin()) return;
            Collect();
        }

        private void Collect()
        {
            bool collected = (bicorn || boomslang) ? state.CollectPolyjuiceIngredient(key, boomslang) : state.PickUpPotionIngredient(key, bark);
            if (collected && sounds && !string.IsNullOrEmpty(properties.PickupSound))
            {
                var audio = player.GetComponent<AudioSource>();
                if (!audio) audio = player.gameObject.AddComponent<AudioSource>();
                sounds.PlayAt(audio, "Magic_sfx." + properties.PickupSound);
            }
            if ((bicorn || boomslang) && collected && !string.IsNullOrEmpty(properties.Event)) dispatch?.Invoke(properties.Event);
            if (collected && PickupBanner.Current != null)
            {
                int count = bicorn ? state.BicornHorns : boomslang ? state.BoomslangSkins :
                    bark ? state.WiggenBark : state.FlobberMucus;
                PickupBanner.Current.Show(Icon, count);
            }
            Debug.Log($"Potion ingredient {key} bark={state.WiggenBark} mucus={state.FlobberMucus}");
            gameObject.SetActive(false);
        }
    }
}
