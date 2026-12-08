using System;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Spells
{
    internal sealed class PigBehavior : MonoBehaviour
    {
        private enum Reaction { None, Turning, Squealing, Stunned }

        private const float Unit = .0254f;
        private const string Critters = "Critters_sfx.";
        private ActorProperties data;
        private CharacterController player;
        private CharacterModel model;
        private CutsceneDirector director;
        private MapSoundEffects sounds;
        private AudioSource snorts, squeals;
        private SleepingGoyle goyle;
        private Reaction reaction;
        private float sightElapsed, fidgetDelay;
        private bool fidgets, snortLogged;
        private int reactionPlayback;
        private Vector3 turnTarget;
        private readonly RaycastHit[] sightHits = new RaycastHit[16];

        internal static void Install(UnrealPackage map, Transform root, SpellInteraction spells,
            MapLightSettings settings, CutsceneDirector director, string state)
        {
            var player = root.GetComponentInChildren<CharacterController>(true);
            if (!player) return;
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (!string.Equals(map.ClassName(actor), "Pig", StringComparison.OrdinalIgnoreCase)) continue;
                var data = settings.Read(actor);
                var placed = root.Find(actor.Name);
                if (!placed || !data.PresentIn(state)) continue;
                var model = placed.GetComponentInChildren<CharacterModel>(true);
                if (!model) continue;
                var pig = placed.gameObject.AddComponent<PigBehavior>();
                pig.data = data;
                pig.player = player;
                pig.director = director;
                pig.model = model;
                pig.sounds = root.GetComponent<MapSoundEffects>();
                pig.goyle = root.GetComponentInChildren<SleepingGoyle>(true);
                pig.snorts = pig.NewVoice();
                pig.squeals = pig.NewVoice();
                pig.fidgets = string.Equals(data.InitialState, "stateIdle", StringComparison.OrdinalIgnoreCase);
                pig.fidgetDelay = pig.fidgets ? Random.Range(5f, 10f) : 0f;
                spells.Register(actor, data, _ => pig.OnRictusempra(), () => placed.position,
                    () => pig.isActiveAndEnabled && !pig.HeldByCutscene);
            }
        }

        private AudioSource NewVoice()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            // Pig inherits Pawn's SoundRadius (9, in multiples of 32 world units).
            source.maxDistance = 9f * 32f * Unit;
            return source;
        }

        private void Start()
        {
            if (fidgets && !HeldByCutscene) model.PlaySequence("idle_1", true, Random.Range(.8f, 1.2f), .5f);
        }

        private bool HeldByCutscene => director && (director.HoldsActor(data.CutName) || director.HoldsActor(name));

        private void Update()
        {
            if (!player || Time.deltaTime <= 0f) return;
            if (HeldByCutscene)
            {
                // Cutscene playback owns the model and can replace an in-flight reaction.
                reaction = Reaction.None;
                return;
            }
            if (reaction == Reaction.Turning)
            {
                TurnToHarry();
                return;
            }
            if (reaction != Reaction.None)
            {
                if (model.PlaybackVersion != reactionPlayback) reaction = Reaction.None;
                return;
            }

            // Preserve the original Rand(30) per Tick cadence at 30 Hz independently of render FPS.
            float snortChance = 1f - Mathf.Pow(29f / 30f, Time.deltaTime * 30f);
            if (sounds && !snorts.isPlaying && Random.value < snortChance)
            {
                string key = Critters + "Pig_snort" + Random.Range(1, 11).ToString("D2");
                if (sounds.PlayAt(snorts, key) && !snortLogged)
                {
                    Debug.Log($"Pig {name} played {key}");
                    snortLogged = true;
                }
            }
            if (fidgets) AdvanceFidget();

            sightElapsed += Time.deltaTime;
            if (sightElapsed < 1f) return;
            sightElapsed = 0f;
            if (!CanSeeHarry() || (data.PigLessFrequentSquealing && Random.Range(0, 7) != 0)) return;
            reaction = Reaction.Turning;
            turnTarget = HarryPosition;
            model.ResumeIdle();
            TurnToHarry();
        }

        private Vector3 HarryPosition => player.transform.TransformPoint(player.center);

        private bool CanSeeHarry()
        {
            var toHarry = HarryPosition - transform.position;
            float sight = data.PigSightRadius * Unit;
            if (toHarry.sqrMagnitude >= sight * sight) return false;
            int hits = Physics.RaycastNonAlloc(transform.position, toHarry.normalized, sightHits, toHarry.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
                if (sightHits[i].collider is MeshCollider && !sightHits[i].transform.IsChildOf(transform)) return false;
            return true;
        }

        private void TurnToHarry()
        {
            var offset = turnTarget - transform.position;
            offset.y = 0f;
            if (offset.sqrMagnitude > .0001f)
            {
                var rotation = Quaternion.LookRotation(offset, Vector3.up);
                transform.rotation = data.YawRate > 0f
                    ? Quaternion.RotateTowards(transform.rotation, rotation, data.YawRate * Time.deltaTime)
                    : rotation;
                if (Quaternion.Angle(transform.rotation, rotation) > .1f) return;
            }
            PlayReaction(Reaction.Squealing, "Squeal");
        }

        private bool OnRictusempra()
        {
            if (reaction != Reaction.Stunned) PlayReaction(Reaction.Stunned, "React");
            return true;
        }

        private void PlayReaction(Reaction kind, string animation)
        {
            reaction = kind;
            bool played = sounds && sounds.PlayAt(squeals, Critters + "pig_squeal1", 1f, Random.Range(.8f, 1.1f));
            Debug.Log($"Pig {name} {animation}: pig_squeal1 audio={played}");
            if (!model.PlaySequence(animation, onFinished: FinishReaction))
            {
                FinishReaction();
                return;
            }
            reactionPlayback = model.PlaybackVersion;
        }

        private void FinishReaction()
        {
            if (reaction == Reaction.None) return;
            reaction = Reaction.None;
            fidgets = false;
            if (!HeldByCutscene) model.ResumeIdle();
            if (goyle) goyle.PigWakeGoyle();
        }

        private void AdvanceFidget()
        {
            fidgetDelay -= Time.deltaTime;
            if (fidgetDelay > 0f) return;
            fidgetDelay = Random.Range(5f, 10f) + model.SequenceDuration("fidget_1");
            model.PlaySequence("fidget_1", false, Random.Range(.8f, 1.2f), .2f, () =>
            {
                if (reaction == Reaction.None && !HeldByCutscene)
                    model.PlaySequence("idle_1", true, Random.Range(.8f, 1.2f), .5f);
            });
        }
    }
}
