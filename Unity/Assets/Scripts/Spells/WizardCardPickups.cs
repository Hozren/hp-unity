using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class WizardCardPickups : MonoBehaviour
    {
        private struct Card
        {
            public Transform Actor;
            public ActorProperties Data;
            public Transform Platform;
            public Vector3 PlatformOffset;
            public Quaternion PlatformRotation;
            public PickupFlight Flight;
            public bool KeepOwnedAtSpawn;
        }

        private readonly List<Card> available = new List<Card>();
        private CampaignState state;
        private CharacterController harry;
        private Transform mapRoot;
        private Func<string, bool> send;
        private MapSoundEffects sounds;
        private AudioSource pickupAudio;

        internal static WizardCardPickups Install(UnrealPackage map, Transform root, CampaignState state,
            MapLightSettings settings, string stateAtLoad, Func<string, bool> dispatch)
        {
            var cards = root.gameObject.AddComponent<WizardCardPickups>();
            cards.state = state;
            cards.mapRoot = root;
            cards.harry = root.GetComponentInChildren<CharacterController>(true);
            cards.sounds = root.GetComponent<MapSoundEffects>();
            cards.send = dispatch;
            var attachments = root.GetComponent<MapMoverAttachments>();
            var actors = LevelActors.InLevel(map);
            foreach (var actor in actors)
            {
                if (!settings.Resolve(map, actor.ClassIndex).WizardCard) continue;
                var data = settings.Read(actor);
                if (!data.PresentIn(stateAtLoad)) continue;
                var placed = root.Find(actor.Name);
                if (!placed) continue;
                var platform = attachments ? attachments.GetParent(actor) : null;
                if (platform) attachments.DisableTransformFollow(actor);
                cards.Add(placed, data, platform);
            }
            return cards;
        }

        internal bool Owns(int id) => state.HasWizardCard(id);

        internal void Add(Transform actor, ActorProperties data, Transform platform = null, bool keepOwnedAtSpawn = false)
        {
            if (!keepOwnedAtSpawn && Owns(data.WizardCardId)) actor.gameObject.SetActive(false);
            else available.Add(new Card { Actor = actor, Data = data, Platform = platform, KeepOwnedAtSpawn = keepOwnedAtSpawn,
                PlatformOffset = platform ? platform.InverseTransformPoint(actor.position) : Vector3.zero,
                PlatformRotation = platform ? Quaternion.Inverse(platform.rotation) * actor.rotation : Quaternion.identity,
                Flight = PickupFlight.Attach(actor, mapRoot, data, PickupBanner.Kind.Card, () => Collect(actor, data))
            });
        }

        private void Update()
        {
            if (Hp2.Player.CampaignPauseMenu.DebugOpen) return;
            bool canCollect = harry && harry.enabled;
            var center = canCollect ? harry.transform.TransformPoint(harry.center) : Vector3.zero;
            for (int i = available.Count - 1; i >= 0; i--)
            {
                var card = available[i];
                if (!card.Actor || (card.KeepOwnedAtSpawn && !card.Actor.gameObject.activeSelf)) { available.RemoveAt(i); continue; }
                var data = card.Data;
                if (!card.KeepOwnedAtSpawn && Owns(data.WizardCardId))
                {
                    card.Actor.gameObject.SetActive(false);
                    available.RemoveAt(i);
                    continue;
                }
                if (!card.Actor.gameObject.activeInHierarchy || (card.Flight && card.Flight.Busy)) continue;
                var spin = Quaternion.AngleAxis(50000f * (360f / 65536f) * Time.deltaTime, Vector3.up);
                if (card.Platform)
                {
                    card.PlatformRotation = spin * card.PlatformRotation;
                    card.Actor.SetPositionAndRotation(card.Platform.TransformPoint(card.PlatformOffset),
                        card.Platform.rotation * card.PlatformRotation);
                    available[i] = card;
                }
                else card.Actor.rotation = spin * card.Actor.rotation;
                if (!canCollect || !data.PickupOnTouch) continue;
                var delta = card.Actor.position - center;
                float radius = harry.radius + data.CollisionRadius;
                if (Mathf.Abs(delta.y) > harry.height * .5f + data.CollisionHeight ||
                    delta.x * delta.x + delta.z * delta.z > radius * radius) continue;
                bool flying = card.Flight && card.Flight.Begin();
                if (data.PickupSendsEvent && !string.IsNullOrEmpty(data.Event) && data.Event != "None") send?.Invoke(data.Event);
                if (!flying)
                {
                    Collect(card.Actor, data);
                    available.RemoveAt(i);
                }
            }
        }

        private void Collect(Transform actor, ActorProperties data)
        {
            actor.gameObject.SetActive(false);
            bool newCard = state.PickUpWizardCard(data.WizardCardId);
            foreach (var card in available)
                if (card.Actor && card.Actor != actor && card.Data.WizardCardId == data.WizardCardId)
                    card.Actor.gameObject.SetActive(false);
            if (!newCard) return;
            PickupBanner.Current?.Show(PickupBanner.Kind.Card, state.WizardCards.Length);
            if (sounds && !string.IsNullOrEmpty(data.PickupSound))
            {
                if (!pickupAudio) pickupAudio = harry.gameObject.AddComponent<AudioSource>();
                sounds.PlayAt(pickupAudio, data.PickupSound);
            }
            Debug.Log($"Collected wizard card {actor.name} #{data.WizardCardId}");
        }
    }
}
