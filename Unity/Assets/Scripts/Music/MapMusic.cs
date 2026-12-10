using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Packages;
using Hp2.Cutscenes;
using UnityEngine;
using UnityEngine.Networking;

namespace Hp2.Music
{
    public sealed class MapMusic : MonoBehaviour
    {
        private sealed class Trigger
        {
            public ActorProperties Settings;
            public bool CancelOnRepeat;
            public int Generation;
            public bool Active;
            public AudioSource Source;
        }

        private readonly Dictionary<string, List<Trigger>> triggers =
            new Dictionary<string, List<Trigger>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> files =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<AudioClip> clips = new HashSet<AudioClip>();
        private Action<string> send;
        private readonly Trigger scripted = new Trigger();

        public bool PlayScriptTrack(string song, float fade)
        {
            bool stop = song.Equals("StopMusic", StringComparison.OrdinalIgnoreCase);
            string file = null;
            if (!stop && !files.TryGetValue(Path.GetFileNameWithoutExtension(song), out file)) return false;
            if (scripted.Active) Stop(scripted, fade);
            foreach (var group in triggers.Values)
                foreach (var other in group)
                    if (other.Active) Stop(other, fade);
            if (!stop)
            {
                scripted.Settings = new ActorProperties { Song = song, FadeInTime = fade };
                scripted.Active = true;
                StartCoroutine(Play(scripted, file, ++scripted.Generation));
            }
            return true;
        }

        public static MapMusic Install(UnrealPackage map, Transform parent, Action<string> sendEvent, string stateAtLoad)
        {
            var music = parent.gameObject.AddComponent<MapMusic>();
            music.send = sendEvent;
            string data = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
            foreach (var path in Directory.GetFiles(Path.Combine(data, "Music"), "*.ogg"))
                music.files[Path.GetFileNameWithoutExtension(path)] = path;
            foreach (var actor in LevelActors.InLevel(map))
            {
                string type = map.ClassName(actor);
                if (type != "MusicTrigger" && type != "NewMusicTrigger") continue;
                var properties = ActorProperties.Read(map, actor);
                if (string.IsNullOrEmpty(properties.Tag) || !properties.PresentIn(stateAtLoad)) continue;
                if (!music.triggers.TryGetValue(properties.Tag, out var targets))
                    music.triggers[properties.Tag] = targets = new List<Trigger>();
                // NewMusicTrigger overrides its parent's bCancelOnRetrigger default.
                targets.Add(new Trigger { Settings = properties,
                    CancelOnRepeat = properties.CancelSongOnRetrigger ?? (type == "MusicTrigger") });
            }
            return music;
        }

        public bool SendTrigger(string tag)
        {
            if (!triggers.TryGetValue(tag, out var targets)) return false;
            foreach (var target in targets)
            {
                var spec = target.Settings;
                if (target.Active)
                {
                    if (target.CancelOnRepeat) Stop(target, spec.FadeOutTime);
                    continue;
                }
                bool hasSong = !string.IsNullOrWhiteSpace(spec.Song);
                if (spec.FadeOutAllSongs || (hasSong && (spec.AllowOnlyOneTrack ?? true)))
                {
                    if (scripted.Active) Stop(scripted, spec.FadeOutTime);
                    foreach (var group in triggers.Values)
                        foreach (var other in group)
                            if (other.Active) Stop(other, spec.FadeOutTime);
                }
                if (!hasSong) continue;
                if (!files.TryGetValue(Path.GetFileNameWithoutExtension(spec.Song), out var file))
                {
                    Debug.LogWarning("Missing music file " + spec.Song);
                    continue;
                }
                target.Active = true;
                StartCoroutine(Play(target, file, ++target.Generation));
            }
            return true;
        }

        private IEnumerator Play(Trigger target, string file, int generation)
        {
            AudioClip clip;
            using (var request = UnityWebRequestMultimedia.GetAudioClip(Hp2.Player.CampaignPlayer.MusicUrl(file), AudioType.OGGVORBIS))
            {
                yield return request.SendWebRequest();
                if (target.Generation != generation) yield break;
                if (request.result != UnityWebRequest.Result.Success)
                {
                    target.Active = false;
                    Debug.LogWarning("Music load failed: " + request.error);
                    yield break;
                }
                clip = DownloadHandlerAudioClip.GetContent(request);
            }
            clips.Add(clip);
            var spec = target.Settings;
            var source = gameObject.AddComponent<AudioSource>();
            target.Source = source;
            source.playOnAwake = false;
            source.ignoreListenerVolume = true;
            source.clip = clip;
            source.loop = !spec.SongOnceOnly;
            if (spec.SongTimestamp > 0 && spec.SongTimestamp < clip.length) source.time = spec.SongTimestamp;
            source.volume = spec.FadeInTime > 0 ? 0 : Hp2.Player.CampaignFrontEnd.MusicGain;
            source.Play();
            Debug.Log($"Music playing {spec.Song} (loop={source.loop}, volume={source.volume:F2}, isPlaying={source.isPlaying})");
            int lastSample = source.timeSamples;
            while (generation == target.Generation && (source.isPlaying || AudioListener.pause))
            {
                if (!AudioListener.pause)
                {
                    source.volume = Mathf.MoveTowards(source.volume, Hp2.Player.CampaignFrontEnd.MusicGain,
                        spec.FadeInTime > 0 ? Time.unscaledDeltaTime / spec.FadeInTime : 1f);
                    int sample = source.timeSamples;
                    if (sample < lastSample && spec.EventOnMusicLoop) send(spec.Event);
                    lastSample = sample;
                }
                yield return null;
            }
            if (generation != target.Generation) yield break;
            target.Active = false;
            target.Source = null;
            Release(source);
            if (spec.EventOnMusicLoop && spec.SongOnceOnly) send(spec.Event);
        }

        private void Stop(Trigger target, float fade)
        {
            target.Generation++;
            target.Active = false;
            if (target.Source)
            {
                if (fade > 0) StartCoroutine(FadeOut(target.Source, fade));
                else Release(target.Source);
                target.Source = null;
            }
        }

        private IEnumerator FadeOut(AudioSource source, float seconds)
        {
            float initial = source.volume;
            while (source && source.volume > 0)
            {
                source.volume = Mathf.MoveTowards(source.volume, 0, initial * Time.unscaledDeltaTime / seconds);
                yield return null;
            }
            if (source) Release(source);
        }

        private void Release(AudioSource source)
        {
            source.Stop();
            if (clips.Remove(source.clip)) Destroy(source.clip);
            Destroy(source);
        }

        private void OnDestroy()
        {
            foreach (var clip in clips) if (clip) Destroy(clip);
        }
    }
}
