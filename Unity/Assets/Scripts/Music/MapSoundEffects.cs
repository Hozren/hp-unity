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
        private readonly Dictionary<AudioSource, float> mixedSourceGains = new Dictionary<AudioSource, float>();
        private static event Action<float> ListenerVolumeChanged;
        private static readonly bool TraceMoverGain =
            Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
        private UnrealPackage map, sounds, dialogueSounds;
        private readonly Dictionary<Transform, AudioSource> actorLoops = new Dictionary<Transform, AudioSource>();
        private sealed class ActorTalkSlot
        {
            internal AudioSource Source;
            internal MonoBehaviour Owner;
            internal double EndTime;
        }
        private readonly Dictionary<GameObject, ActorTalkSlot> actorTalk = new Dictionary<GameObject, ActorTalkSlot>();
        private static readonly bool TraceActorTalk = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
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

        internal void PlayAt(AudioSource source, int reference, float gain = 1f)
        {
            if (reference >= 0) return;
            var clip = GetClip(reference, source.name);
            if (clip) source.PlayOneShot(clip, gain);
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

        internal bool PlayLoop(AudioSource source, string key)
        {
            var clip = NamedClip(key);
            if (!clip) return false;
            source.loop = true;
            source.clip = clip;
            source.Play();
            return true;
        }


        internal bool PlayAt(AudioSource source, string key, float gain = 1f, float pitch = 1f)
        {
            var clip = NamedClip(key);
            if (!clip) return false;
            source.pitch = pitch;
            source.PlayOneShot(clip, gain);
            return true;
        }

        internal AudioSource PlayActorOneShotAt(Vector3 position, string key, float radius = 1600f * .0254f)
        {
            var clip = NamedClip(key);
            if (!clip) return null;
            var voice = new GameObject(clip.name);
            voice.transform.SetParent(transform, false);
            voice.transform.position = position;
            var source = CreateActorSoundSource(voice, radius);
            source.clip = clip;
            source.Play();
            Destroy(voice, clip.length);
            return source;
        }

        internal void PlayAt(Vector3 position, string key, float distance) =>
            PlaySpatial(position, key, distance, 1f, AudioRolloffMode.Logarithmic);

        internal float PlaySpatial(Vector3 position, string key, float distance, float gain = 1f,
            AudioRolloffMode rolloff = AudioRolloffMode.Linear, float pitch = 1f)
        {
            var clip = NamedClip(key);
            if (!clip) return 0f;
            var source = new GameObject(clip.name).AddComponent<AudioSource>();
            source.transform.SetParent(transform, false);
            source.transform.position = position;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.maxDistance = distance;
            source.rolloffMode = rolloff;
            source.pitch = pitch;
            source.PlayOneShot(clip, gain);
            Destroy(source.gameObject, clip.length / Mathf.Max(.01f, Mathf.Abs(pitch)));
            return clip.length;
        }

        internal bool PlayControlled(AudioSource source, string key, float gain, float pitch, bool loop,
            float? spatialBlend = null, float? radius = null, bool mixBeforeClamp = false)
        {
            var clip = NamedClip(key);
            if (!clip) return false;
            if (spatialBlend.HasValue) source.spatialBlend = spatialBlend.Value;
            if (radius.HasValue)
            {
                source.minDistance = radius.Value * .25f;
                source.maxDistance = radius.Value;
            }
            source.clip = clip;
            if (mixBeforeClamp) ConfigureMixedSource(source, gain);
            else
            {
                if (mixedSourceGains.Remove(source)) source.ignoreListenerVolume = false;
                source.volume = gain;
            }
            source.pitch = pitch;
            source.loop = loop;
            source.Play();
            return true;
        }

        internal static void SetListenerVolume(float volume)
        {
            AudioListener.volume = volume;
            ListenerVolumeChanged?.Invoke(AudioListener.volume);
        }

        internal bool PlayMixedOneShot(AudioSource source, string key, float gain)
        {
            var clip = NamedClip(key);
            if (!clip) return false;
            ConfigureMixedSource(source, gain);
            source.PlayOneShot(clip);
            return true;
        }

        internal bool PlayMoverSound(AudioSource source, string key, float gain, float pitch, float radius, bool loop)
        {
            var clip = NamedClip(key);
            if (!clip) return false;

            ConfigureMixedSource(source, gain);
            source.pitch = pitch;
            source.minDistance = radius * .25f;
            source.maxDistance = radius;
            if (loop)
            {
                source.loop = true;
                source.clip = clip;
                source.Play();
            }
            else source.PlayOneShot(clip);

            if (TraceMoverGain)
                Debug.Log(FormattableString.Invariant(
                    $"MOVER VOICE {source.name} cue={key} loop={loop} authored={gain:F5} listener={AudioListener.volume:F5} voice={source.volume:F5}"));
            return true;
        }

        private void ConfigureMixedSource(AudioSource source, float gain)
        {
            mixedSourceGains[source] = gain;
            // ALAudio applies its volume setting before saturating each voice.
            source.ignoreListenerVolume = true;
            SetMixedSourceVolume(source, gain, AudioListener.volume);
        }

        private static void SetMixedSourceVolume(AudioSource source, float gain, float listenerVolume)
        {
            source.volume = Mathf.Clamp01(gain * listenerVolume);
        }

        private void RefreshMixedSourceVolumes(float listenerVolume)
        {
            foreach (var voice in mixedSourceGains)
                if (voice.Key) SetMixedSourceVolume(voice.Key, voice.Value, listenerVolume);
        }

        internal static AudioSource CreateActorSoundSource(GameObject actor, float radius = 1600f * .0254f)
        {
            var source = actor.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            // OpenAL uses one quarter of the requested radius as the reference distance.
            source.minDistance = radius * .25f;
            source.maxDistance = radius;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            return source;
        }

        internal bool PlayActorTalk(GameObject actor, string key, float gain, MonoBehaviour owner, bool spatial,
            bool noOverride = false, float pitch = 1f, float radius = 1600f * .0254f, bool mixBeforeClamp = false)
        {
            if (!actor) return false;
            if (!actorTalk.TryGetValue(actor, out var slot) || !slot.Source)
            {
                slot = new ActorTalkSlot { Source = CreateActorSoundSource(actor) };
                actorTalk[actor] = slot;
            }
            var source = slot.Source;
            bool replacing = source.isPlaying || (AudioListener.pause && AudioSettings.dspTime < slot.EndTime);
            if (noOverride && replacing)
            {
                if (TraceActorTalk)
                    Debug.Log($"ACTOR TALK source={source.GetInstanceID()} cue={key} suppressed active={source.clip.name}");
                return false;
            }
            if (!PlayControlled(source, key, gain, pitch, false, spatial ? 1f : 0f, radius, mixBeforeClamp)) return false;
            slot.Owner = owner;
            slot.EndTime = AudioSettings.dspTime + source.clip.length / Mathf.Max(.01f, Mathf.Abs(pitch));
            if (TraceActorTalk)
                Debug.Log($"ACTOR TALK source={source.GetInstanceID()} cue={key} played replacing={replacing} spatial={spatial}");
            return true;
        }

        internal void StopActorTalk(GameObject actor, MonoBehaviour owner)
        {
            if (actorTalk.TryGetValue(actor, out var slot) && slot.Owner == owner && slot.Source)
            {
                slot.Source.Stop();
                slot.Owner = null;
                slot.EndTime = 0;
            }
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
            ListenerVolumeChanged += result.RefreshMixedSourceVolumes;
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
            string key = ImportedSoundKey(map, reference);
            return key == null ? null : LoadSound(key);
        }

        internal static string ImportedSoundKey(UnrealPackage sourcePackage, int reference)
        {
            if (reference >= 0 || reference < -sourcePackage.Imports.Length) return null;
            var import = sourcePackage.Imports[-reference - 1];
            if (import.ClassName != "Sound") return null;
            string key = import.Name;
            for (int outer = import.OuterIndex; outer < 0 && outer >= -sourcePackage.Imports.Length;)
            {
                var owner = sourcePackage.Imports[-outer - 1];
                if (owner.OuterIndex == 0)
                    return owner.Name.Equals("HPSounds", StringComparison.OrdinalIgnoreCase) ? key : null;
                key = owner.Name + "." + key;
                outer = owner.OuterIndex;
            }
            return null;
        }

        private AudioClip LoadSound(string key)
        {
            var root = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
            const string dialoguePrefix = "AllDialog.";
            UnrealPackage package;
            bool dialogue = key.StartsWith(dialoguePrefix, StringComparison.OrdinalIgnoreCase);
            if (dialogue)
            {
                dialogueSounds ??= UnrealPackage.Open(Path.Combine(root, "Sounds", "AllDialog.uax"));
                package = dialogueSounds;
                key = key.Substring(dialoguePrefix.Length);
            }
            else
            {
                sounds ??= UnrealPackage.Open(Path.Combine(root, "System", "HPSounds.u"));
                package = sounds;
            }
            foreach (var sound in package.Exports)
            {
                if (package.ClassName(sound) != "Sound") continue;
                string full = sound.Name;
                for (int i = dialogue ? 0 : sound.OuterIndex; i > 0; i = package.Exports[i - 1].OuterIndex)
                    full = package.ObjectName(i) + "." + full;
                if (!full.Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
                var audio = DialogueAudio.Read(package, sound);
                var samples = Array.ConvertAll(audio.Samples, value => value / 32768f);
                var clip = AudioClip.Create(sound.Name, samples.Length / audio.Channels, audio.Channels, audio.SampleRate, false);
                clip.SetData(samples, 0);
                return clip;
            }
            return null;
        }

        private void OnDestroy()
        {
            ListenerVolumeChanged -= RefreshMixedSourceVolumes;
            foreach (var clip in clips.Values) if (clip) Destroy(clip);
            foreach (var clip in namedClips.Values) if (clip) Destroy(clip);
        }
    }
}
