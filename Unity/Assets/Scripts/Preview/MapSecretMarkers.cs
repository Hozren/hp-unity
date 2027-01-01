using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class MapSecretMarkers : MonoBehaviour, IMapCheckpoint
    {
        private const string FoundSound = "Music_Events.Found_Secret_Music";
        private const float SoundRadius = 1600f * .0254f;
        private const float SoundGain = 2f;
        private static readonly float SoundRangeSquared = SoundRadius * SoundRadius / 1.3f;

        private sealed class Marker
        {
            internal string Name;
            internal ActorProperties Volume;
            internal bool TouchEnabled, Found;
        }

        [Serializable]
        private sealed class Saved
        {
            public string[] found;
        }

        private readonly List<Marker> markers = new List<Marker>();
        internal (int found, int total) Progress
        {
            get
            {
                int found = 0;
                foreach (var marker in markers)
                    if (marker.Found) found++;
                return (found, markers.Count);
            }
        }

        private CharacterController player;
        private AudioListener listener;
        private MapSoundEffects sounds;

        internal static void Install(UnrealPackage map, Transform root, string state,
            CharacterController player, MapSoundEffects sounds)
        {
            MapSecretMarkers result = null;
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (!map.ClassName(actor).Equals("SecretAreaMarker", StringComparison.OrdinalIgnoreCase)) continue;
                var volume = ActorProperties.Read(map, actor);
                if (!volume.PresentIn(state)) continue;
                // HiddenHPawn defaults to a two-unit cylinder when the instance omits its dimensions.
                if (!volume.HasCollisionRadiusOverride) volume.CollisionRadius = 2f * .0254f;
                if (!volume.HasCollisionHeightOverride) volume.CollisionHeight = 2f * .0254f;
                bool useCollision = !TaggedDefaults.TryBool(map, actor, "bUseCollision", out bool touch) || touch;
                if (!result)
                {
                    result = root.gameObject.AddComponent<MapSecretMarkers>();
                    result.player = player;
                    result.listener = root.GetComponentInChildren<AudioListener>(true);
                    result.sounds = sounds;
                }
                result.markers.Add(new Marker {
                    Name = actor.Name, Volume = volume, TouchEnabled = useCollision && volume.CollideActors
                });
            }
        }

        internal bool Receive(string tag)
        {
            bool handled = false;
            foreach (var marker in markers)
            {
                if (!string.Equals(tag, marker.Volume.Tag, StringComparison.OrdinalIgnoreCase)) continue;
                Discover(marker, "event");
                handled = true;
            }
            return handled;
        }

        private void LateUpdate()
        {
            if (!player || !player.enabled || CampaignPauseMenu.DebugOpen) return;
            Vector3 center = player.transform.TransformPoint(player.center);
            foreach (var marker in markers)
            {
                if (marker.Found || !marker.TouchEnabled) continue;
                if (TriggerVolume.Overlaps(marker.Volume, center, player.radius, player.height * .5f))
                    Discover(marker, "touch");
            }
        }

        private void Discover(Marker marker, string cause)
        {
            if (marker.Found) return;
            marker.Found = true;
            // Every authored marker inherits the same FoundSound and Pawn transient volume.
            Vector3 position = transform.TransformPoint(marker.Volume.Position);
            if (!listener || !listener.isActiveAndEnabled)
                listener = Array.Find(GetComponentsInChildren<AudioListener>(true), item => item.isActiveAndEnabled);
            Vector3 ear = listener ? listener.transform.position : player.transform.position;
            bool played = sounds && (position - ear).sqrMagnitude < SoundRangeSquared &&
                sounds.PlaySpatial(position, FoundSound, SoundRadius, SoundGain) > 0f;
            Debug.Log($"Secret area found {marker.Name} ({marker.Volume.Tag}) cause={cause} sound={FoundSound} played={played}");
        }

        public string CaptureCheckpoint()
        {
            var found = new List<string>();
            foreach (var marker in markers)
                if (marker.Found) found.Add(marker.Name);
            return JsonUtility.ToJson(new Saved { found = found.ToArray() });
        }

        public void RestoreCheckpoint(string data)
        {
            var found = JsonUtility.FromJson<Saved>(data)?.found;
            if (found == null) return;
            var set = new HashSet<string>(found, StringComparer.OrdinalIgnoreCase);
            foreach (var marker in markers) marker.Found = set.Contains(marker.Name);
        }
    }
}
