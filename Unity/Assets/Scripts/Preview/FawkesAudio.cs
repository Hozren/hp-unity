using System;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class FawkesAudio : MonoBehaviour
    {
        private CharacterModel model;
        private MapSoundEffects sounds;
        private AudioSource wings, ambient;
        private int ambientSound, loggedPlayback = -1;

        internal static void Install(UnrealPackage map, Transform root, MapLightSettings settings, string state)
        {
            if (!Array.Exists(map.Imports, item => item.ClassName == "Class" &&
                item.Name.Equals("Fawkes", StringComparison.OrdinalIgnoreCase))) return;
            var sounds = root.GetComponent<MapSoundEffects>();
            if (!sounds) return;
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (!map.ClassName(actor).Equals("Fawkes", StringComparison.OrdinalIgnoreCase)) continue;
                var data = settings.Read(actor);
                var placement = root.Find(actor.Name);
                if (!placement || !data.PresentIn(state)) continue;
                var model = placement.GetComponentInChildren<CharacterModel>(true);
                if (!model) continue;
                var audio = placement.gameObject.AddComponent<FawkesAudio>();
                audio.model = model;
                audio.sounds = sounds;
                audio.wings = AddSource(placement, data);
                if (data.AmbientSound < 0)
                {
                    audio.ambientSound = data.AmbientSound;
                    audio.ambient = AddSource(placement, data);
                    audio.ambient.volume = Mathf.Clamp01(data.SoundVolume / 128f);
                    audio.ambient.pitch = data.SoundPitch / 64f;
                }
                model.AnimationNotify += audio.OnAnimationNotify;
            }
        }

        private static AudioSource AddSource(Transform actor, ActorProperties data)
        {
            var source = actor.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.maxDistance = Mathf.Max(source.minDistance, data.SoundRadius * data.SoundRadiusMultiplier * .0254f);
            return source;
        }

        private void Start()
        {
            if (!ambient) return;
            sounds.PlayLoop(ambient, ambientSound);
            if (ambient.clip) Debug.Log($"Fawkes {name} loop: {ambient.clip.name}");
        }

        private void OnAnimationNotify(string function)
        {
            if (!isActiveAndEnabled || !function.Equals("PlayWingFlap", StringComparison.OrdinalIgnoreCase)) return;
            bool played = sounds.PlayAt(wings, "Critters_sfx.Fawkes_wing_flap", 1f, UnityEngine.Random.Range(.8f, 1f));
            if (model.PlaybackVersion == loggedPlayback) return;
            loggedPlayback = model.PlaybackVersion;
            Debug.Log($"Fawkes {name} animation notify {function}: Fawkes_wing_flap audio={played}");
        }

        private void OnDestroy()
        {
            if (model) model.AnimationNotify -= OnAnimationNotify;
        }
    }
}
