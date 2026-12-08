using System;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class EctoplasmTargets : MonoBehaviour, IMapCheckpoint
    {
        private ActorProperties spec;
        private CharacterModel art;
        private Vector3 unitScale;
        private float size, full, elapsed, nextDamage;
        private bool showing, changing, touching;
        private Func<string, bool> send;
        private CharacterController player;
        private PreviewMovement movement;
        private MapSavePoints health;
        private MapSoundEffects sounds;
        private MapParticleEffects particles;
        private AudioSource audioSource;

        internal static void Install(UnrealPackage package, Transform root, SpellInteraction spells,
            MapLightSettings settings, string stateAtLoad, Func<string,bool> send)
        {
            foreach (var actor in LevelActors.InLevel(package))
            {
                string type = package.ClassName(actor);
                if (type != "Ectoplasma" && type != "EctoplasmaBIG" && type != "Ectoblob") continue;
                var spec = settings.Read(actor).CloneLighting();
                if (!spec.PresentIn(stateAtLoad)) continue;
                var placed = root.Find(actor.Name);
                if (!placed) continue;
                var model = placed.GetComponentInChildren<CharacterModel>(true);
                if (!model) continue;
                var blob = placed.gameObject.AddComponent<EctoplasmTargets>();
                blob.spec = spec;
                blob.art = model;
                blob.send = send;
                blob.player = root.GetComponentInChildren<CharacterController>(true);
                blob.movement = root.GetComponentInChildren<PreviewMovement>(true);
                blob.health = root.GetComponent<MapSavePoints>();
                blob.sounds = root.GetComponent<MapSoundEffects>();
                blob.particles = root.GetComponent<MapParticleEffects>();
                blob.audioSource = placed.gameObject.AddComponent<AudioSource>();
                blob.audioSource.playOnAwake = false;
                blob.audioSource.spatialBlend = 1;
                float placedScale = placed.localScale.x;
                blob.full = spec.EctoDefaultScale > 0 ? spec.EctoDefaultScale : 1f;
                blob.unitScale = model.transform.localScale;
                placed.localScale = Vector3.one;
                blob.showing = !spec.Hidden && !string.Equals(spec.InitialState, "stateHiding", StringComparison.OrdinalIgnoreCase);
                blob.SetSize(blob.showing ? placedScale : 0);
                if (blob.showing)
                {
                    blob.changing = placedScale < blob.full;
                    blob.StartVisibleLoop();
                }
                spec.ProjTarget = spec.CollideActors = true;
                spec.VulnerableToSpell = blob.showing ? (byte)20 : (byte)0;
                blob.nextDamage = Time.time + spec.EctoInterval;
                spells.Register(actor,spec,blob.Hit,() => placed.position,() => blob.showing);
            }
        }

        private bool Hit(double now)
        {
            if (!showing) return false;
            if (!string.IsNullOrEmpty(spec.EctoHitFx)) particles?.SpawnAt(spec.EctoHitFx, transform.position);
            if (!string.IsNullOrEmpty(spec.EctoReactFx)) particles?.SpawnAt(spec.EctoReactFx, transform.position);
            if (!string.IsNullOrEmpty(spec.Event)) send(spec.Event);
            Change(false);
            Debug.Log("Skurge cleared " + name + ", event=" + spec.Event);
            return true;
        }

        internal bool Trigger(string tag)
        {
            if (!tag.Equals(spec.Tag, StringComparison.OrdinalIgnoreCase)) return false;
            Change(spec.EctoGrowsOnTrigger);
            return true;
        }

        internal void RestoreBehindPeeves()
        {
            if (string.Equals(spec.Tag,"EctoBehindPeeves",StringComparison.OrdinalIgnoreCase)) Change(true);
        }

        private void Change(bool grow)
        {
            if (showing == grow) return;
            showing = grow;
            changing = true;
            elapsed = 0;
            spec.VulnerableToSpell = grow ? (byte)20 : (byte)0;
            if (grow) StartVisibleLoop();
            else
            {
                SetContact(false);
                if (!string.IsNullOrEmpty(spec.EctoShrinkSound)) sounds?.PlayAt(audioSource,spec.EctoShrinkSound,.7f);
            }
        }

        private void StartVisibleLoop()
        {
            if (art.PlaySequence(spec.AnimSequence, true))
                art.SeekNormalizedPhase(UnityEngine.Random.Range(0f, .95f));
        }

        private void SetSize(float value)
        {
            size = Mathf.Max(0,value);
            art.transform.localScale = unitScale * size;
            art.gameObject.SetActive(size > 0);
        }

        private void SetContact(bool value)
        {
            if (value == touching) return;
            touching = value;
            if (movement) movement.EctoplasmContact(value);
            if (value) sounds?.PlayAt(audioSource,"Ch2Skurge.ecto_damage");
        }

        private void Update()
        {
            if (changing)
            {
                elapsed += Time.deltaTime;
                float duration = showing ? spec.EctoGrow : spec.EctoShrink;
                float delta = duration > 0 ? elapsed / duration : full;
                SetSize(showing ? Mathf.Min(full, delta) : Mathf.Max(0,full-delta));
                changing = delta < full;
            }
            SetContact(showing && player && player.enabled && TriggerVolume.Overlaps(spec,
                player.transform.TransformPoint(player.center), player.radius, player.height * .5f));
            if (spec.EctoInterval <= 0 || Time.time < nextDamage) return;
            nextDamage = Time.time + spec.EctoInterval;
            if (touching && health) health.Hurt(spec.EctoDamage);
        }

        private void OnDisable() => SetContact(false);

        [Serializable] private sealed class Snapshot { public bool showing, changing; public float size, elapsed, delay; }
        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot { showing = showing, changing = changing,
            size = size, elapsed = elapsed, delay = Mathf.Max(0,nextDamage-Time.time) });
        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            SetContact(false);
            showing = saved.showing;
            changing = saved.changing;
            elapsed = saved.elapsed;
            nextDamage = Time.time + saved.delay;
            spec.VulnerableToSpell = showing ? (byte)20 : (byte)0;
            SetSize(saved.size);
        }
    }
}
