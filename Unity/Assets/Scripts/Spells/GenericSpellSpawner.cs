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
        private static readonly string[] ReleaseEffects = { "Spawn_flash_1", "Spawn_flash_2", "Spawn_flash_3" };
        private static readonly bool VerifyEffects = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
        private GenericSpawnerData spec;
        private ActorProperties properties;
        private CharacterModel model;
        private ContainerDrops drops;
        private MapSoundEffects sounds;
        private AudioSource audioSource;
        private AudioSource batchAudioSource;
        private Func<string, bool> dispatch;
        private string spawnId;
        private Action unregister;
        private int lives, serial;
        private bool pendingHit;
        private string[] pending = Array.Empty<string>();
        private int nextItem;
        private float due;
        private enum Phase { Idle, Opening, Ejecting, Closing, FinishingPreviousAnimation }
        private Phase phase;

        [Serializable]
        private sealed class Snapshot
        {
            public int lives, serial, nextItem;
            public Phase phase;
            public string[] pending;
            public float remaining;
            public bool visible, pendingHit;
            // Older checkpoints can hold one pending Ecto contact.
            public bool pendingEcto;
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot {
            lives = lives, serial = serial, nextItem = nextItem, phase = phase,
            pending = pending, remaining = Mathf.Max(0, due - Time.time), visible = gameObject.activeSelf,
            pendingHit = pendingHit
        });

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            if (saved == null) return;
            StopAllCoroutines();
            lives = Mathf.Max(0, saved.lives);
            serial = Mathf.Max(0, saved.serial);
            pending = saved.pending ?? Array.Empty<string>();
            nextItem = Mathf.Clamp(saved.nextItem, 0, pending.Length);
            phase = saved.phase;
            pendingHit = (saved.pendingHit || saved.pendingEcto) && saved.visible;
            gameObject.SetActive(saved.visible);
            if (pendingHit) return;
            if (phase != Phase.Idle && saved.visible)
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
                if (!data.PresentIn(stateAtLoad) || !HasOutput(data)) continue;
                var placed = root.Find(actor.Name);
                if (!placed)
                {
                    placed = new GameObject(actor.Name).transform;
                    placed.SetParent(root, false);
                    placed.SetPositionAndRotation(data.Position, data.Rotation);
                }
                var spawner = Attach(placed, drops, data, dispatch, actor.Name);
                spawner.unregister = spells.RegisterSpawner(actor.Name, data, spawner);
            }
        }

        internal static void InstallSpawned(Transform host, SpellInteraction spells, ContainerDrops drops,
            ActorProperties data, Func<string, bool> dispatch, string id)
        {
            if (!HasOutput(data)) return;
            var spawner = Attach(host, drops, data, dispatch, id);
            spawner.unregister = spells.RegisterSpawner(host.name, data, spawner);
        }

        private static bool HasOutput(ActorProperties data) => data.Spawner != null &&
            !string.IsNullOrEmpty(data.Spawner.Classes[0]) && !data.Spawner.Classes[0].Equals("None", StringComparison.OrdinalIgnoreCase);

        private static GenericSpellSpawner Attach(Transform host, ContainerDrops drops, ActorProperties properties,
            Func<string, bool> dispatch, string id)
        {
            var spawner = host.gameObject.AddComponent<GenericSpellSpawner>();
            spawner.properties = properties;
            var spec = spawner.spec = properties.Spawner;
            spawner.lives = spec.Lives;
            spawner.model = host.GetComponentInChildren<CharacterModel>(true);
            spawner.drops = drops;
            spawner.sounds = host.GetComponentInParent<MapSoundEffects>(true);
            spawner.audioSource = host.gameObject.AddComponent<AudioSource>();
            spawner.audioSource.playOnAwake = false;
            spawner.audioSource.spatialBlend = 1;
            spawner.dispatch = dispatch;
            spawner.spawnId = id;
            spawner.model?.SetIdle(spawner.lives > 0 ? spec.Start : spec.End);
            return spawner;
        }

        // GotoState only schedules Begin; the original clears vulnerability when Begin executes.
        internal byte VulnerableSpell =>
            phase == Phase.Idle && lives > 0 ? properties.VulnerableToSpell : (byte)0;

        internal bool EctoContact(Ray ray, float radius, float halfHeight, float limit, out float distance)
        {
            distance = 0f;
            return isActiveAndEnabled && properties.CollideActors &&
                ActorCollision.IntersectsCylinder(ray, transform.position, properties.CollisionRadius + radius,
                    properties.CollisionHeight + halfHeight, limit, out distance);
        }

        internal void ReceiveEcto() => QueueHit();

        internal bool ReceiveSpell(byte spell)
        {
            if (!isActiveAndEnabled || spell is not (1 or 4 or 13 or 19 or 20 or 21 or 22)) return false;
            QueueHit();
            return true;
        }

        private void QueueHit()
        {
            // Re-entering stateHitBySpell cancels the old wait. Contacts before the state
            // executes share one Begin, while previously ejected items keep their serials.
            StopAllCoroutines();
            pendingHit = true;
            if (properties.SpellCausesTrigger && !string.IsNullOrEmpty(properties.Event) && properties.Event != "None")
                dispatch(properties.Event);
        }

        private void Update()
        {
            if (!pendingHit) return;
            pendingHit = false;
            if (lives > 0) lives--;
            pending = PlanItems();
            nextItem = 0;
            phase = Phase.FinishingPreviousAnimation;
            // The original Begin calls FinishAnim before starting an opening, including on re-entry.
            if (model) model.FinishSpeechLoop(model.PlaybackVersion);
            StartCoroutine(ContinueOpening());
        }

        private void OnDestroy() => unregister?.Invoke();

        private string[] PlanItems()
        {
            var items = new List<string>();
            int classes = Array.FindIndex(spec.Classes, type => string.IsNullOrEmpty(type) ||
                type.Equals("None", StringComparison.OrdinalIgnoreCase));
            if (classes < 0) classes = spec.Classes.Length;
            if (Array.FindIndex(spec.Counts, 0, classes, count => count > 0) >= 0)
            {
                for (int i = 0; i < classes; i++)
                    for (int j = 0; j < spec.Counts[i]; j++) items.Add(spec.Classes[i]);
            }
            else
            {
                int minimum = Mathf.Max(0, spec.Minimum);
                int maximum = Mathf.Max(minimum, spec.Maximum);
                // Native RandRange returns a float before the reward count is truncated.
                int count = minimum < maximum ? (int)(minimum + (maximum - minimum) * Random.value) : minimum;
                for (int i = 0; classes > 0 && i < count; i++) items.Add(spec.Classes[Random.Range(0, classes)]);
            }
            return items.ToArray();
        }

        private IEnumerator ContinueOpening()
        {
            if (phase == Phase.FinishingPreviousAnimation)
            {
                while (model && model.ActiveOneShot != null) yield return null;
                phase = Phase.Opening;
                due = Time.time;
                if (!string.IsNullOrEmpty(spec.Opening) && spec.Opening != "None")
                {
                    PlaySound(spec.OpeningSound, "opening");
                    model?.PlaySequence(spec.Opening, holdAtEnd: true);
                    due += Mathf.Max(spec.BaseDelay, model ? model.SequenceDuration(spec.Opening) : 0f);
                    if (due <= Time.time) yield return null;
                }
            }
            if (phase == Phase.Opening)
            {
                while (Time.time < due) yield return null;
                if (!string.IsNullOrEmpty(spec.BaseParticles) && spec.BaseParticles != "None")
                    PlayEffect(spec.BaseParticles, OutputOrigin(), "base");
                phase = Phase.Ejecting;
                due = Time.time + spec.Delay;
                // Sleep(0) in the original still defers each scheduled release to another state tick.
                if (nextItem < pending.Length && spec.Delay <= 0f) yield return null;
            }
            if (phase == Phase.Ejecting)
            {
                while (nextItem < pending.Length)
                {
                    while (Time.time < due) yield return null;
                    Spawn(pending[nextItem++]);
                    due = Time.time + spec.Delay;
                    if (nextItem < pending.Length && spec.Delay <= 0f) yield return null;
                }
                PlaySound(spec.SpawnSound, "spawning", detached: lives <= 0 && spec.DestroyOnEnd);
                phase = Phase.Closing;
                due = Time.time;
                if (lives > 0)
                {
                    if (!string.IsNullOrEmpty(spec.Closing) && spec.Closing != "None")
                        PlaySound(spec.ClosingSound, "closing");
                    if (model && model.PlaySequence(spec.Closing, holdAtEnd: true)) due += model.SequenceDuration(spec.Closing);
                }
                else if (!string.IsNullOrEmpty(spec.Event) && spec.Event != "None")
                {
                    dispatch(spec.Event);
                    if (pendingHit) yield break;
                }
            }
            while (Time.time < due) yield return null;
            model?.SetIdle(lives > 0 ? spec.Start : spec.End);
            phase = Phase.Idle;
            if (lives <= 0 && spec.DestroyOnEnd) gameObject.SetActive(false);
        }

        private Vector3 OutputOrigin()
        {
            if (model && model.Bones != null && !string.IsNullOrEmpty(spec.Bone))
                foreach (var bone in model.Bones)
                    if (bone && string.Equals(bone.name, spec.Bone, StringComparison.OrdinalIgnoreCase))
                        return bone.position;
            return transform.position + transform.rotation * spec.StartPoint;
        }

        private void PlaySound(string key, string stage, bool detached = false)
        {
            if (key == null || !sounds) return;

            // Native NoteDestroy keeps a regular one-shot at its last world position.
            AudioSource voice;
            if (detached)
                voice = sounds.PlayActorOneShotAt(transform.position, key);
            else
            {
                if (!batchAudioSource) batchAudioSource = MapSoundEffects.CreateActorSoundSource(gameObject);
                voice = sounds.PlayAt(batchAudioSource, key) ? batchAudioSource : null;
            }
            if (voice && VerifyEffects)
                Debug.Log($"GenericSpawner sound {spawnId} {stage} {key} frame={Time.frameCount} detached={detached} " +
                    $"origin={voice.transform.position.ToString("F3")} range={voice.maxDistance:F3}");
        }

        private void PlayEffect(string name, Vector3 origin, string cue)
        {
            // Native Spawn uses this actor's rotation when the script omits that argument.
            var effect = drops.SpawnEffect(name, origin, transform.rotation);
            if (effect && VerifyEffects)
                Debug.Log($"GenericSpawner FX {spawnId} {cue} {name} origin={effect.position.ToString("F3")} time={Time.time:F3} frame={Time.frameCount} forward={effect.forward.ToString("F3")}");
        }

        private void Spawn(string type)
        {
            if (string.IsNullOrEmpty(type) || type == "None") return;
            Vector3 origin = OutputOrigin();
            string id = spawnId + "/" + serial++;
            var body = drops.Spawn(type, id, origin, transform.rotation, false, out _,
                sourcePosition: transform.position);
            if (!body) return;
            Vector3 front = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 horizontal = front.sqrMagnitude > 0f
                ? Quaternion.AngleAxis(Random.Range(-45.57f, 45.57f), Vector3.up) * front
                : Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up) * Vector3.forward;
            if (!body.isKinematic)
                body.linearVelocity = spec.Velocity != Vector3.zero ? spec.Velocity :
                    (horizontal * Random.Range(50f,100f) + Vector3.up * Random.Range(100f,200f)) * .0254f;
            PlayEffect(ReleaseEffects[Random.Range(0, ReleaseEffects.Length)], origin, id);
            sounds?.PlayAt(audioSource, "Magic_sfx.spawn_bean0" + Random.Range(1, 4));
        }
    }
}
