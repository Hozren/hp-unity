using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Packages;
using Hp2.Player;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class HarryTransformation : MonoBehaviour, IMapCheckpoint
    {
        private readonly List<ActorProperties> triggers = new List<ActorProperties>();
        private PlayableHarryVisual player;
        private CutActorRegistry actors;
        private CampaignState campaign;
        private MapParticleEffects particles;
        private float changeAt;
        private bool waiting;

        internal static HarryTransformation Install(UnrealPackage map, Transform root, CampaignState state, MapParticleEffects particles)
        {
            var player = root.GetComponentInChildren<PlayableHarryVisual>(true);
            if (!player) return null;
            if (state.IsGoyle) player.SetGoyle(true);
            var settings = new MapLightSettings(map);
            HarryTransformation result = null;
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (map.ClassName(actor) != "HarryToGoyleTrigger") continue;
                var properties = settings.Read(actor);
                if (!properties.PresentIn(state.Current)) continue;
                if (!result)
                {
                    result = root.gameObject.AddComponent<HarryTransformation>();
                    result.player = player;
                    result.campaign = state;
                    result.particles = particles;
                    result.actors = root.GetComponent<CutActorRegistry>();
                }
                result.triggers.Add(properties);
            }
            return result;
        }

        internal bool Receive(string tag)
        {
            bool handled = false;
            foreach (var trigger in triggers)
            {
                if (!string.Equals(trigger.Tag, tag, StringComparison.OrdinalIgnoreCase)) continue;
                handled = true;
                if (!string.IsNullOrEmpty(trigger.TransformationParticles) &&
                    !trigger.TransformationParticles.Equals("None", StringComparison.OrdinalIgnoreCase))
                {
                    var position = actors && actors.Player && actors.Player.Renderer.enabled
                        ? actors.Player.transform.parent.position : player.transform.position;
                    particles.SpawnAt(trigger.TransformationParticles, position);
                }
                campaign.IsGoyle = !trigger.ChangeToHarry;
                waiting = trigger.TransformationWait > 0f;
                if (waiting) changeAt = Time.time + trigger.TransformationWait;
                else Apply();
            }
            return handled;
        }

        private void Update()
        {
            if (waiting && Time.time >= changeAt) Apply();
        }

        private void Apply()
        {
            waiting = false;
            player.SetGoyle(campaign.IsGoyle);
            Debug.Log("HarryToGoyleTrigger changed player mesh to " + player.Model.Renderer.sharedMesh.name);
        }

        [Serializable] private sealed class Snapshot
        {
            public bool shown, target, waiting;
            public float remaining;
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot {
            shown = player.GoyleAppearance, target = campaign.IsGoyle,
            waiting = waiting, remaining = Mathf.Max(0f, changeAt - Time.time)
        });

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            campaign.IsGoyle = saved.target;
            player.SetGoyle(saved.shown);
            waiting = saved.waiting;
            changeAt = Time.time + saved.remaining;
        }
    }
}
