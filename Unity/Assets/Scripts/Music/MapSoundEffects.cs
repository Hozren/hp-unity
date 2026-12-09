using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Dialogue;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Music
{
    public sealed class MapSoundEffects : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private sealed class AmbientTrigger
        {
            internal AudioSource Source;
            internal int Sound, InitialSound;
            internal bool Triggered;
        }

        private readonly Dictionary<string, List<AudioSource>> sources =
            new Dictionary<string, List<AudioSource>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<AmbientTrigger>> ambientTriggers =
            new Dictionary<string, List<AmbientTrigger>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, AudioClip> clips = new Dictionary<int, AudioClip>();
        private readonly Dictionary<AudioSource, int> references = new Dictionary<AudioSource, int>();
        private readonly Dictionary<AudioSource, float> gains = new Dictionary<AudioSource, float>();
        private UnrealPackage map, sounds;
        private readonly Dictionary<Transform, AudioSource> actorLoops = new Dictionary<Transform, AudioSource>();
        private readonly Dictionary<string, Transform> hiddenEmitters = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        internal bool TryFindHiddenEmitter(string name, out Transform emitter) => hiddenEmitters.TryGetValue(name, out emitter);
        private readonly Dictionary<string, AudioClip> namedClips = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);

        public bool SetAmbientSound(Transform actor, string path)
        {
            if (!namedClips.TryGetValue(path, out var clip))
            {
                const string prefix = "HPSounds.";
                if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
                clip = LoadSound(path.Substring(prefix.Length));
                if (!clip) return false;
                namedClips.Add(path, clip);
            }
            if (!actorLoops.TryGetValue(actor, out var source))
            {
                source = actor.gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 1;
                source.loop = true;
                actorLoops.Add(actor, source);
            }
            source.clip = clip;
            source.Play();
            return true;
        }

        internal void PlayAt(AudioSource source, int reference)
        {
            if (reference >= 0) return;
            var clip = GetClip(reference, source.name);
            if (clip) source.PlayOneShot(clip);
        }

        internal void PlayLoop(AudioSource source, int reference)
        {
            if (reference >= 0) return;
            var clip = GetClip(reference, source.name);
            if (!clip) return;
            source.loop = true;
            source.clip = clip;
            source.Play();
        }

        internal bool PlayAt(AudioSource source, string key, float gain = 1f, float pitch = 1f)
        {
            var clip = NamedClip(key);
            if (!clip) return false;
            source.pitch = pitch;
            source.PlayOneShot(clip, gain);
            return true;
        }

        internal void PlayAt(Vector3 position, string key, float distance)
        {
            var clip = NamedClip(key);
            if (!clip) return;
            var source = new GameObject(clip.name).AddComponent<AudioSource>();
            source.transform.SetParent(transform, false);
            source.transform.position = position;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.maxDistance = distance;
            source.clip = clip;
            source.Play();
            Destroy(source.gameObject, clip.length);
        }

        private AudioClip NamedClip(string key)
        {
            if (!namedClips.TryGetValue(key, out var clip))
            {
                clip = LoadSound(key);
                namedClips.Add(key, clip);
            }
            return clip;
        }

        public static MapSoundEffects Install(UnrealPackage map, Transform parent, string state)
        {
            var result = parent.gameObject.AddComponent<MapSoundEffects>();
            result.map = map;
            foreach (var actor in LevelActors.InLevel(map))
            {
                var type = map.ClassName(actor);
                bool hiddenPawn = type.Equals("HiddenHPawn", StringComparison.OrdinalIgnoreCase);
                if (type != "Sound_FX" && type != "SpecialEvent" && type != "AmbientSound" && !hiddenPawn) continue;
                var spec = ActorProperties.Read(map, actor);
                if (!spec.PresentIn(state) || (hiddenPawn && spec.AmbientSound >= 0)) continue;
                bool playerSound = spec.InitialState == "PlayersPlaySoundEffect";
                bool ambientTrigger = spec.InitialState == "PlayAmbientSoundEffect" &&
                    (type == "Sound_FX" || type == "SpecialEvent");
                if (type == "SpecialEvent" && !playerSound && !ambientTrigger && spec.InitialState != "PlaySoundEffect") continue;
                if (type == "Sound_FX" && !playerSound && !ambientTrigger &&
                    !string.IsNullOrEmpty(spec.InitialState) && spec.InitialState != "PlaySoundEffect") continue;
                var source = new GameObject(actor.Name).AddComponent<AudioSource>();
                source.transform.SetParent(parent, false);
                source.transform.localPosition = spec.Position;
                source.playOnAwake = false;
                source.spatialBlend = 1;
                result.gains.Add(source, spec.UseSoundParameters ? spec.SoundVolume / 128f : 1f);
                source.pitch = spec.UseSoundParameters ? spec.SoundPitch / 64f : 1f;
                if (spec.UseSoundParameters && spec.SoundRadius > 0)
                    source.maxDistance = spec.SoundRadius * spec.SoundRadiusMultiplier * .0254f;
                if (spec.AmbientSound < 0)
                {
                    source.clip = result.GetClip(spec.AmbientSound, actor.Name);
                    source.volume = result.gains[source];
                    source.loop = true;
                    source.playOnAwake = source.clip != null;
                }
                if (hiddenPawn)
                {
                    if (!string.IsNullOrEmpty(spec.CutName)) result.hiddenEmitters[spec.CutName] = source.transform;
                    source.pitch = spec.SoundPitch / 64f;
                    source.maxDistance = Mathf.Max(source.minDistance, spec.SoundRadius * spec.SoundRadiusMultiplier * .0254f);
                    if (source.clip) source.Play();
                    continue;
                }
                if (ambientTrigger)
                {
                    if (!result.ambientTriggers.TryGetValue(spec.Tag, out var ambientGroup))
                        result.ambientTriggers.Add(spec.Tag, ambientGroup = new List<AmbientTrigger>());
                    ambientGroup.Add(new AmbientTrigger { Source = source, Sound = spec.SoundReference,
                        InitialSound = spec.AmbientSound });
                    continue;
                }
                if (type == "AmbientSound") continue;
                if (playerSound && spec.SoundReference < 0) source.spatialBlend = 0f;
                if (!result.sources.TryGetValue(spec.Tag, out var group))
                    result.sources.Add(spec.Tag, group = new List<AudioSource>());
                group.Add(source);
                result.references.Add(source, spec.SoundReference);
            }
            return result;
        }

        public bool SendTrigger(string tag)
        {
            bool played = false;
            if (ambientTriggers.TryGetValue(tag, out var ambient))
            {
                foreach (var trigger in ambient) ApplyAmbientTrigger(trigger, true);
                played = true;
            }
            if (!sources.TryGetValue(tag, out var group)) return played;
            foreach (var source in group)
            {
                int reference = references[source];
                if (reference == 0) { played |= source.clip && source.isPlaying; continue; }
                if (reference > 0) continue;
                var clip = GetClip(reference, tag);
                if (!clip) continue;
                source.PlayOneShot(clip, gains[source]);
                Debug.Log("Played map sound " + tag + " (" + clip.name + ")");
                played = true;
            }
            return played;
        }

        private void ApplyAmbientTrigger(AmbientTrigger trigger, bool triggered)
        {
            // SpecialEvent.PlayAmbientSoundEffect assigns Sound to AmbientSound, including None.
            if (trigger.Triggered == triggered) return;
            trigger.Triggered = triggered;
            var source = trigger.Source;
            int reference = triggered ? trigger.Sound : trigger.InitialSound;
            source.Stop();
            source.clip = reference < 0 ? GetClip(reference, source.name) : null;
            source.volume = gains[source];
            source.loop = true;
            source.playOnAwake = source.clip;
            if (source.clip && source.isActiveAndEnabled) source.Play();
        }

        [Serializable] private sealed class SavedAmbient { public List<string> changed = new List<string>(); }

        public string CaptureCheckpoint()
        {
            if (ambientTriggers.Count == 0) return null;
            var saved = new SavedAmbient();
            foreach (var group in ambientTriggers.Values)
                foreach (var trigger in group)
                    if (trigger.Triggered) saved.changed.Add(trigger.Source.name);
            return JsonUtility.ToJson(saved);
        }

        public void RestoreCheckpoint(string data)
        {
            var changed = new HashSet<string>(JsonUtility.FromJson<SavedAmbient>(data).changed, StringComparer.OrdinalIgnoreCase);
            foreach (var group in ambientTriggers.Values)
                foreach (var trigger in group)
                    ApplyAmbientTrigger(trigger, changed.Contains(trigger.Source.name));
        }

        private AudioClip GetClip(int reference, string tag)
        {
            if (clips.TryGetValue(reference, out var clip)) return clip;
            try { clip = Load(reference); }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is NotSupportedException)
            {
                Debug.LogWarning("Unable to play map sound " + tag + ": " + ex.Message);
            }
            clips.Add(reference, clip);
            return clip;
        }

        private AudioClip Load(int reference)
        {
            var import = map.Imports[-reference - 1];
            if (import.ClassName != "Sound") return null;
            string key = import.Name;
            int outer = import.OuterIndex;
            while (outer < 0)
            {
                var owner = map.Imports[-outer - 1];
                if (owner.OuterIndex == 0)
                {
                    if (!owner.Name.Equals("HPSounds", StringComparison.OrdinalIgnoreCase)) return null;
                    break;
                }
                key = owner.Name + "." + key;
                outer = owner.OuterIndex;
            }
            if (outer >= 0) return null;
            return LoadSound(key);
        }

        private AudioClip LoadSound(string key)
        {
            if (sounds == null)
            {
                var root = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
                sounds = UnrealPackage.Open(Path.Combine(root, "System", "HPSounds.u"));
            }
            foreach (var sound in sounds.Exports)
            {
                if (sounds.ClassName(sound) != "Sound") continue;
                string full = sound.Name;
                for (int i = sound.OuterIndex; i > 0; i = sounds.Exports[i - 1].OuterIndex)
                    full = sounds.ObjectName(i) + "." + full;
                if (!full.Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
                var audio = DialogueAudio.Read(sounds, sound);
                var samples = Array.ConvertAll(audio.Samples, value => value / 32768f);
                var clip = AudioClip.Create(sound.Name, samples.Length / audio.Channels, audio.Channels, audio.SampleRate, false);
                clip.SetData(samples, 0);
                return clip;
            }
            return null;
        }

        private void OnDestroy()
        {
            foreach (var clip in clips.Values) if (clip) Destroy(clip);
            foreach (var clip in namedClips.Values) if (clip) Destroy(clip);
        }
    }
}
