using System;
using System.Collections;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Spells
{
    internal sealed class GenericSpellSpawner : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private GenericSpawnerData spec;
        private CharacterModel model;
        private ContainerDrops drops;
        private MapSoundEffects sounds;
        private AudioSource audioSource;
        private Func<string, bool> dispatch;
        private int lives, serial;
        private bool busy;
        private string[] pending = Array.Empty<string>();
        private int nextItem;
        private float due;
        private enum Phase { Idle, Opening, Ejecting, Closing }
        private Phase phase;

        [Serializable]
        private sealed class Snapshot
        {
            public int lives, serial, nextItem;
            public Phase phase;
            public string[] pending;
            public float remaining;
            public bool visible;
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot {
            lives = lives, serial = serial, nextItem = nextItem, phase = phase,
            pending = pending, remaining = Mathf.Max(0, due - Time.time), visible = gameObject.activeSelf
        });

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            StopAllCoroutines();
            lives = saved.lives;
            serial = saved.serial;
            nextItem = saved.nextItem;
            pending = saved.pending ?? Array.Empty<string>();
            phase = saved.phase;
            busy = phase != Phase.Idle;
            gameObject.SetActive(saved.visible);
            if (busy && saved.visible)
            {
                due = Time.time + saved.remaining;
                StartCoroutine(ResumeOpening());
            }
            else model?.SetIdle(lives > 0 ? spec.Start : spec.End);
        }

        private IEnumerator ResumeOpening()
        {
            // The child model restores after the spawner. A due item must use the restored bone pose.
            yield return null;
            if (model)
            {
                if (phase == Phase.Ejecting && !model.IsPlayingSequence(spec.Opening))
                    model.ApplyPlacedAnimation(spec.Opening, false, 0f, 1f);
                else if (phase == Phase.Opening || (phase == Phase.Closing && lives > 0))
                    RestoreTimedPose(phase == Phase.Opening ? spec.Opening : spec.Closing, phase == Phase.Opening);
            }
            yield return ContinueOpening();
        }

        private void RestoreTimedPose(string clip, bool opening)
        {
            if (model.IsPlayingSequence(clip) || !model.PlaySequence(clip, holdAtEnd: true)) return;
            float clipTime = model.SequenceDuration(clip);
            float stageTime = opening ? Mathf.Max(spec.BaseDelay, clipTime) : clipTime;
            float elapsed = Mathf.Clamp(stageTime - (due - Time.time), 0f, clipTime);
            float cycle = model.SequenceDuration(clip, loop: true);
            if (cycle > 0f) model.SeekNormalizedPhase(elapsed / cycle);
        }

        internal static void Install(UnrealPackage map, Transform root, SpellInteraction spells, ContainerDrops drops,
            MapLightSettings settings, string stateAtLoad, Func<string, bool> dispatch)
        {
            foreach (var actor in LevelActors.InLevel(map))
            {
                // GenericSpawner's item classes (Knightspawn, PlantPotSpawn, ...)
                // inherit GoodieToSpawn, Limits and Lives as class defaults.
                if (!settings.IsSubclassOf(map, actor.ClassIndex, "GenericSpawner")) continue;
                var data = settings.Read(actor);
                if (!data.PresentIn(stateAtLoad) || data.Spawner == null || string.IsNullOrEmpty(data.Spawner.Classes[0])) continue;
                var placed = root.Find(actor.Name);
                if (!placed) continue;
                var spawner = placed.gameObject.AddComponent<GenericSpellSpawner>();
                spawner.spec = data.Spawner;
                spawner.lives = spawner.spec.Lives;
                spawner.model = placed.GetComponentInChildren<CharacterModel>(true);
                spawner.drops = drops;
                spawner.sounds = root.GetComponent<MapSoundEffects>();
                spawner.audioSource = placed.gameObject.AddComponent<AudioSource>();
                spawner.audioSource.playOnAwake = false;
                spawner.audioSource.spatialBlend = 1;
                spawner.dispatch = dispatch;
                spawner.model?.SetIdle(spawner.lives > 0 ? spawner.spec.Start : spawner.spec.End);
                spells.Register(actor, data, spawner.Hit, () => placed.position,
                    () => placed && placed.gameObject.activeInHierarchy && !spawner.busy && spawner.lives > 0);
            }
        }

        private bool Hit(double now)
        {
            if (busy || lives <= 0) return false;
            lives--;
            busy = true;
            pending = PlanItems();
            nextItem = 0;
            phase = Phase.Opening;
            due = Time.time;
            if (!string.IsNullOrEmpty(spec.Opening) && spec.Opening != "None")
            {
                sounds?.PlayAt(audioSource, spec.OpeningSound);
                model?.PlaySequence(spec.Opening, holdAtEnd: true);
                due += Mathf.Max(spec.BaseDelay, model ? model.SequenceDuration(spec.Opening) : 0f);
            }
            StartCoroutine(ContinueOpening());
            return true;
        }

        private string[] PlanItems()
        {
            var items = new List<string>();
            if (Array.Exists(spec.Counts, count => count > 0))
            {
                for (int i = 0; i < spec.Classes.Length; i++)
                    for (int j = 0; j < spec.Counts[i]; j++) items.Add(spec.Classes[i]);
            }
            else
            {
                int minimum = Mathf.Max(0, spec.Minimum);
                int maximum = Mathf.Max(minimum, spec.Maximum);
                int count = Random.Range(minimum, maximum + 1);
                int classes = Array.FindIndex(spec.Classes, type => string.IsNullOrEmpty(type) || type == "None");
                if (classes < 0) classes = spec.Classes.Length;
                for (int i = 0; classes > 0 && i < count; i++) items.Add(spec.Classes[Random.Range(0, classes)]);
            }
            return items.ToArray();
        }

        private IEnumerator ContinueOpening()
        {
            if (phase == Phase.Opening)
            {
                while (Time.time < due) yield return null;
                phase = Phase.Ejecting;
                due = Time.time + spec.Delay;
            }
            if (phase == Phase.Ejecting)
            {
                while (nextItem < pending.Length)
                {
                    while (Time.time < due) yield return null;
                    Spawn(pending[nextItem++]);
                    due = Time.time + spec.Delay;
                }
                sounds?.PlayAt(audioSource, spec.SpawnSound);
                phase = Phase.Closing;
                due = Time.time;
                if (lives > 0)
                {
                    sounds?.PlayAt(audioSource, spec.ClosingSound);
                    if (model && model.PlaySequence(spec.Closing, holdAtEnd: true)) due += model.SequenceDuration(spec.Closing);
                }
                else if (!string.IsNullOrEmpty(spec.Event) && spec.Event != "None") dispatch(spec.Event);
            }
            while (Time.time < due) yield return null;
            model?.SetIdle(lives > 0 ? spec.Start : spec.End);
            busy = false;
            phase = Phase.Idle;
            if (lives <= 0 && spec.DestroyOnEnd) gameObject.SetActive(false);
        }

        private void Spawn(string type)
        {
            if (string.IsNullOrEmpty(type) || type == "None") return;
            Vector3 origin = transform.position + transform.rotation * spec.StartPoint;
            if (model && !string.IsNullOrEmpty(spec.Bone))
                foreach (var bone in model.Bones)
                    if (string.Equals(bone.name, spec.Bone, StringComparison.OrdinalIgnoreCase)) { origin = bone.position; break; }
            var body = drops.Spawn(type, name + "/" + serial++, origin, transform.rotation, false, out _);
            if (!body) return;
            Vector3 front = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 horizontal = Quaternion.AngleAxis(Random.Range(-45.57f, 45.57f), Vector3.up) * front;
            body.linearVelocity = spec.Velocity != Vector3.zero ? spec.Velocity :
                (horizontal * Random.Range(50f,100f) + Vector3.up * Random.Range(100f,200f)) * .0254f;
            sounds?.PlayAt(audioSource, "Magic_sfx.spawn_bean0" + Random.Range(1, 4));
        }
    }
}
