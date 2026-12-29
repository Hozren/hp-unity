using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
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
        private enum CardKind { Bronze, Silver, Gold }

        private readonly List<Card> available = new List<Card>();
        private readonly Dictionary<int, CardKind> cardKinds = new Dictionary<int, CardKind>();
        private static WizardCardPickups current;
        private CampaignState state;
        private CharacterController harry;
        private Transform mapRoot;
        private Func<string, bool> send;
        private MapSoundEffects sounds;
        private MapParticleEffects effects;
        private AudioSource pickupAudio;
        private bool celebrating;
        private bool celebrateBronze, celebrateHealthSoundPlayed, celebrateAnimationDone, celebrateReturning;
        private float celebrateStarted, celebrateEndAt;
        private PlayableHarryVisual celebrateVisual;
        private StandardFollowCamera celebrateCamera;
        private const float BronzeHealthSoundDelay = 1.5f;
        private const float CelebrationCameraReturn = .35f;
        // WizardCardIcon.Touch passes rotPickupFX.Pitch = 16464 to FancySpawn.
        private static readonly Quaternion PickupRotation =
                    Quaternion.Euler(-16464f * 360f / 65536f, 0f, 0f);

        internal static bool Celebrating => current && current.celebrating;

        internal static WizardCardPickups Install(UnrealPackage map, Transform root, CampaignState state,
            MapLightSettings settings, string stateAtLoad, Func<string, bool> dispatch)
        {
            var cards = root.gameObject.AddComponent<WizardCardPickups>();
            current = cards;
            cards.state = state;
            cards.mapRoot = root;
            cards.harry = root.GetComponentInChildren<CharacterController>(true);
            cards.sounds = root.GetComponent<MapSoundEffects>();
            cards.effects = root.GetComponent<MapParticleEffects>() ??
                root.GetComponentInParent<MapParticleEffects>();
            cards.send = dispatch;
            cards.LoadCardKinds(map);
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

        private void LoadCardKinds(UnrealPackage map)
        {
            try
            {
                string gameRoot = Path.GetDirectoryName(Path.GetDirectoryName(map.Path));
                var game = UnrealPackage.Open(Path.Combine(gameRoot, "System", "hgame.u"));
                foreach (var cls in game.Exports)
                {
                    if (cls.ClassIndex != 0 || cls.SuperIndex == 0) continue;
                    CardKind kind;
                    switch (game.ObjectName(cls.SuperIndex))
                    {
                        case "BronzeCards": kind = CardKind.Bronze; break;
                        case "SilverCards": kind = CardKind.Silver; break;
                        case "Goldcards": kind = CardKind.Gold; break;
                        default: continue;
                    }
                    if (TaggedDefaults.TryInt(game, cls, "Id", out int id)) cardKinds[id] = kind;
                }
            }
            catch (Exception error) { Debug.LogWarning("Wizard card kinds: " + error.Message); }
        }

        private CardKind KindOf(ActorProperties data)
        {
            if (cardKinds.TryGetValue(data.WizardCardId, out var kind)) return kind;
            if (data.PickupStatusItem == "StatusItemGoldCards") return CardKind.Gold;
            if (data.PickupStatusItem == "StatusItemSilverCards") return CardKind.Silver;
            return CardKind.Bronze;
        }

        private int OwnedOfKind(CardKind kind)
        {
            int count = 0;
            foreach (int id in state.WizardCards)
                if (cardKinds.TryGetValue(id, out var owned) && owned == kind) count++;
            return count;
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
            if (celebrating)
            {
                UpdateCelebration();
                return;
            }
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
                bool newCard = !state.HasWizardCard(data.WizardCardId);
                var pickupPosition = card.Actor.position;
                if (newCard)
                {
                    var kind = KindOf(data);
                    bool special = kind != CardKind.Gold && (OwnedOfKind(kind) + 1) % 10 == 0;
                    string effect = kind == CardKind.Gold ? "GoldPickup" :
                        kind == CardKind.Silver ? (special ? "SilverUnlock" : "SilverPickup") :
                        (special ? "BronzeStamina" : "BronzePickup");
                    SpawnPickupEffect(pickupPosition, effect);
                    PlayPickupSound(data);
                    if (special) BeginCelebration(kind == CardKind.Bronze);
                }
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
            Debug.Log($"Collected wizard card {actor.name} #{data.WizardCardId}");
        }

        private void SpawnPickupEffect(Vector3 position, string key)
        {
            if (!effects) return;
            Transform node = effects.CreateEmitter(key, effects.transform,
                effects.transform.InverseTransformPoint(position), false);
            if (!node) return;
            node.rotation = PickupRotation;
            Debug.Log($"Wizard card pickup particles {key}");
        }

        private void PlayPickupSound(ActorProperties data)
        {
            if (!sounds || string.IsNullOrEmpty(data.PickupSound)) return;
            string key = data.PickupSound;
            if (key.IndexOf('.') < 0) key = "Magic_sfx." + key;
            if (!pickupAudio) pickupAudio = harry.gameObject.AddComponent<AudioSource>();
            bool played = sounds.PlayAt(pickupAudio, key);
            Debug.Log($"Wizard card pickup sound {key} played={played}");
        }

        private void BeginCelebration(bool bronze)
        {
            if (celebrating) return;
            celebrateVisual = harry ? harry.GetComponent<PlayableHarryVisual>() : null;
            if (!celebrateVisual)
            {
                Debug.LogWarning("Wizard card celebration skipped: PlayableHarryVisual is missing");
                return;
            }
            if (!celebrateVisual.Celebrate(() => celebrateAnimationDone = true))
            {
                Debug.LogWarning("Wizard card celebration skipped: Harry celebrate animation is missing");
                return;
            }
            celebrating = true;
            celebrateBronze = bronze;
            celebrateStarted = Time.time;
            celebrateHealthSoundPlayed = false;
            celebrateAnimationDone = false;
            celebrateReturning = false;
            celebrateEndAt = float.PositiveInfinity;
            celebrateCamera = mapRoot.GetComponentInChildren<StandardFollowCamera>(true);
            celebrateCamera?.BeginCelebration();
            float duration = celebrateVisual.Model ? celebrateVisual.Model.SequenceDuration("celebrate") : 0f;
            Debug.Log("Wizard card set celebration " + (bronze ? "bronze" : "silver") +
                " duration=" + duration.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
        }

        private void UpdateCelebration()
        {
            float elapsed = Time.time - celebrateStarted;
            if (celebrateBronze && !celebrateHealthSoundPlayed && elapsed >= BronzeHealthSoundDelay)
            {
                celebrateHealthSoundPlayed = true;
                PlayHealthSound();
            }
            float minimumEnd = celebrateBronze ? celebrateStarted + BronzeHealthSoundDelay : celebrateStarted;
            if (!celebrateReturning && celebrateAnimationDone && Time.time >= minimumEnd)
            {
                celebrateReturning = true;
                celebrateEndAt = Time.time + CelebrationCameraReturn;
                celebrateCamera?.EndCelebration();
            }
            if (celebrateReturning && Time.time >= celebrateEndAt)
            {
                celebrating = false;
                celebrateVisual = null;
                celebrateCamera = null;
                Debug.Log("Wizard card set celebration ended");
            }
        }

        private void PlayHealthSound()
        {
            if (!sounds || !harry) return;
            if (!pickupAudio) pickupAudio = harry.gameObject.AddComponent<AudioSource>();
            bool played = sounds.PlayAt(pickupAudio, "Magic_sfx.health_boost1");
            Debug.Log($"Wizard card bronze health boost sound Magic_sfx.health_boost1 played={played}");
        }

        private void OnDisable()
        {
            if (celebrateCamera) celebrateCamera.EndCelebration();
            celebrating = false;
            celebrateVisual = null;
            celebrateCamera = null;
            if (ReferenceEquals(current, this)) current = null;
        }
    }
}
