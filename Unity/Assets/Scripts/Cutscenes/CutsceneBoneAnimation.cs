using System;
using System.Collections.Generic;
using Hp2.Models;
using UnityEngine;

namespace Hp2.Models
{
    public sealed partial class CharacterModel
    {
        public bool PlayBoneSequence(string bone, string name, bool loop, float rate, float tween, Action done,
            bool saveWithActor = false)
        {
            return StartBoneSequence(bone, name, loop, rate, tween, done, saveWithActor, null);
        }

        private bool StartBoneSequence(string bone, string name, bool loop, float rate, float tween, Action done,
            bool saveWithActor, CutsceneBoneAnimation.SavedChannel saved)
        {
            var root = Array.Find(Bones, b => b.name.Equals(bone, StringComparison.OrdinalIgnoreCase));
            name = ResolveSequence(name);
            if (!root || name == null || !(rate > 0) || float.IsInfinity(rate) ||
                !(tween >= 0) || float.IsInfinity(tween)) return false;
            var sequence = asset.Animations.Sequences[name];
            if (!sequence.CanSample) return false;
            var tracks = new List<CutsceneBoneAnimation.PoseTrack>();
            foreach (var track in sequence.Tracks)
            {
                int index = asset.AnimationBones[track.Bone];
                if (index < 0 || track.Count == 0) continue;
                var target = Bones[index];
                if (target == root || target.IsChildOf(root))
                    tracks.Add(new CutsceneBoneAnimation.PoseTrack(target, track));
            }
            if (tracks.Count == 0) return false;
            var channels = GetComponent<CutsceneBoneAnimation>();
            if (!channels) channels = gameObject.AddComponent<CutsceneBoneAnimation>();
            channels.Play(root, asset.Animations, sequence, tracks, loop, rate, tween, done, saveWithActor, saved);
            return true;
        }

        private void RestoreBoneSequences(CutsceneBoneAnimation.SavedChannel[] saved)
        {
            var channels = GetComponent<CutsceneBoneAnimation>();
            if (channels) channels.ClearSavedChannels();
            if (saved == null) return;
            foreach (var row in saved)
                if (row != null)
                    StartBoneSequence(row.root, row.sequence, row.loop, row.rate, row.tween, null, true, row);
        }

        internal bool RestoreOwnedBoneSequence(CutsceneBoneAnimation.SavedChannel saved, Action done) =>
            StartBoneSequence(saved.root, saved.sequence, saved.loop, saved.rate, saved.tween, done, false, saved);
    }

    // Apply subtree tracks after the actor's full-body pose has been sampled.
    [DefaultExecutionOrder(100)]
    internal sealed class CutsceneBoneAnimation : MonoBehaviour
    {
        internal readonly struct PoseTrack
        {
            public readonly Transform Target;
            public readonly MeshTrack Keys;
            public readonly Vector3 From;
            public readonly Quaternion FromRotation;

            public PoseTrack(Transform target, MeshTrack keys)
                : this(target, keys, target.localPosition, target.localRotation) { }

            public PoseTrack(Transform target, MeshTrack keys, Vector3 from, Quaternion fromRotation)
            {
                Target = target;
                Keys = keys;
                From = from;
                FromRotation = fromRotation;
            }
        }

        private sealed class Channel
        {
            public Transform Root;
            public ModelAnimations Bank;
            public MeshSequence Sequence;
            public List<PoseTrack> Tracks;
            public float Rate, Tween, Time;
            public bool Loop, SaveWithActor;
            public Action Done;
        }

        [Serializable]
        internal sealed class SavedChannel
        {
            public string root, sequence;
            public float rate, tween, time;
            public bool loop;
            public Vector3[] positions;
            public Quaternion[] rotations;
        }

        private readonly List<Channel> channels = new List<Channel>();
        private readonly List<Channel> completedChannels = new List<Channel>();

        internal void Play(Transform root, ModelAnimations bank, MeshSequence sequence, List<PoseTrack> tracks,
            bool loop, float rate, float tween, Action done, bool saveWithActor, SavedChannel saved)
        {
            float time = 0f;
            if (saved != null)
            {
                time = saved.time >= 0f && !float.IsInfinity(saved.time) ? saved.time : 0f;
                if (time < tween && saved.positions?.Length == tracks.Count && saved.rotations?.Length == tracks.Count)
                    for (int i = 0; i < tracks.Count; i++)
                        tracks[i] = new PoseTrack(tracks[i].Target, tracks[i].Keys, saved.positions[i], saved.rotations[i]);
            }
            channels.RemoveAll(c => c.Root == root);
            var channel = new Channel { Root = root, Bank = bank, Sequence = sequence, Tracks = tracks,
                Loop = loop, Rate = rate, Tween = tween, Time = time, Done = done, SaveWithActor = saveWithActor };
            channels.Add(channel);
            if (Sample(channel)) Complete(channel);
        }

        internal SavedChannel[] CaptureSavedChannels()
        {
            List<SavedChannel> saved = null;
            foreach (var channel in channels)
            {
                if (!channel.SaveWithActor) continue;
                (saved ??= new List<SavedChannel>()).Add(Capture(channel));
            }
            return saved?.ToArray();
        }

        internal SavedChannel CaptureOwnedChannel(string rootName, string name)
        {
            var channel = channels.Find(c => MatchesOwnedChannel(c, rootName, name));
            return channel == null ? null : Capture(channel);
        }

        private static SavedChannel Capture(Channel channel)
        {
            var row = new SavedChannel { root = channel.Root.name, sequence = channel.Sequence.Name,
                loop = channel.Loop, rate = channel.Rate, tween = channel.Tween, time = channel.Time };
            if (channel.Time < channel.Tween)
            {
                row.positions = new Vector3[channel.Tracks.Count];
                row.rotations = new Quaternion[channel.Tracks.Count];
                for (int i = 0; i < channel.Tracks.Count; i++)
                {
                    row.positions[i] = channel.Tracks[i].From;
                    row.rotations[i] = channel.Tracks[i].FromRotation;
                }
            }
            return row;
        }

        internal void ClearSavedChannels() => channels.RemoveAll(c => c.SaveWithActor);

        private static bool MatchesOwnedChannel(Channel channel, string rootName, string name) =>
            !channel.SaveWithActor && string.Equals(channel.Root.name, rootName, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(channel.Sequence.Name, name, StringComparison.OrdinalIgnoreCase);

        internal void StopOwnedChannel(string rootName, string name) =>
            channels.RemoveAll(c => MatchesOwnedChannel(c, rootName, name));

        internal void Stop(string rootName)
        {
            channels.RemoveAll(c => c.Root.name.Equals(rootName, StringComparison.OrdinalIgnoreCase));
        }

        internal void Seek(string rootName, float seconds)
        {
            var channel = channels.Find(c => string.Equals(c.Root.name, rootName, StringComparison.OrdinalIgnoreCase));
            if (channel == null) return;
            channel.Time = Mathf.Max(0, seconds);
            if (Sample(channel)) Complete(channel);
        }

        internal void SetRate(string rootName, float rate)
        {
            var channel = channels.Find(c => string.Equals(c.Root.name, rootName, StringComparison.OrdinalIgnoreCase));
            if (channel == null || rate <= 0) return;
            if (channel.Time > channel.Tween)
                channel.Time = channel.Tween + (channel.Time-channel.Tween)*channel.Rate/rate;
            channel.Rate = rate;
        }

        private void LateUpdate()
        {
            completedChannels.Clear();
            foreach (Channel channel in channels)
            {
                channel.Time += UnityEngine.Time.deltaTime;
                if (Sample(channel) && channel.Done != null) completedChannels.Add(channel);
            }
            foreach (var channel in completedChannels)
                if (channels.Contains(channel)) Complete(channel);
        }

        private static bool Sample(Channel channel)
        {
            var seq = channel.Sequence;
            float blend = channel.Tween > 0 ? Mathf.Clamp01(channel.Time / channel.Tween) : 1f;
            float seconds = Mathf.Max(0, channel.Time - channel.Tween) * channel.Rate;
            float sampleTime = seq.TrackSeconds(seq.FrameAt(seconds, channel.Loop));
            foreach (var track in channel.Tracks)
            {
                channel.Bank.Keys(track.Keys, sampleTime, seq.TrackTime, out int lower, out int upper, out float alpha);
                var p0 = channel.Bank.Position(track.Keys, lower);
                var p1 = channel.Bank.Position(track.Keys, upper);
                Vector3 pose = Vector3.Lerp(CharacterModel.MeshVector(p0), CharacterModel.MeshVector(p1), alpha) * .0254f;
                Quaternion rotation = Quaternion.Slerp(ReadRotation(channel.Bank, track.Keys, lower),
                    ReadRotation(channel.Bank, track.Keys, upper), alpha);
                track.Target.localPosition = Vector3.Lerp(track.From, pose, blend);
                track.Target.localRotation = Quaternion.Slerp(track.FromRotation, rotation, blend);
            }
            return !channel.Loop && seconds >= seq.EndSeconds && blend >= 1f;
        }

        private static void Complete(Channel channel)
        {
            Action done = channel.Done;
            channel.Done = null;
            done?.Invoke();
        }

        private static Quaternion ReadRotation(ModelAnimations bank, MeshTrack track, int frame)
        {
            bank.Rotation(track, frame, out float x, out float y, out float z, out float w);
            return CharacterModel.MeshRotation(x, y, z, w);
        }
    }
}
