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
        private enum Phase { Inactive, Showing, Hiding }

        // The three Skurge impact classes call SetRotation(DesiredRotation) in PreBeginPlay.
        // Engine.ParticleFX supplies their shared DesiredRotation pitch of 16464 rotator units.
        private static readonly Quaternion ImpactRotation = Quaternion.Euler(-16464f * (360f / 65536f), 0f, 0f);

        private ActorProperties spec;
        private CharacterModel art;
        private Vector3 unitScale;
        private float size, full, elapsed;
        private double nextDamage;
        private Phase phase;
        private bool changing, overlapping, touching, ambientAvailable;
        private Func<string, bool> send, sendWithoutInstigator;
        private CharacterController player;
        private PreviewMovement movement;
        private EctoplasmContactAudio contactAudio;
        private MapSavePoints health;
        private MapSoundEffects sounds;
        private MapParticleEffects particles;
        private AudioSource ambient, effects;
        private OriginalParticleEmitter hitEffect, reactEffect;
        private bool startsInactive, checkLegacyBoss, initialShrinkCue;

        internal static void Install(UnrealPackage package, Transform root, SpellInteraction spells,
            MapLightSettings settings, string stateAtLoad, Func<string, bool> send, Func<string, bool> sendWithoutInstigator)
        {
            var player = root.GetComponentInChildren<CharacterController>(true);
            var sounds = root.GetComponent<MapSoundEffects>();
            EctoplasmContactAudio contactAudio = null;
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
                if (player && !contactAudio)
                    contactAudio = EctoplasmContactAudio.GetOrAdd(player, sounds);
                var blob = placed.gameObject.AddComponent<EctoplasmTargets>();
                blob.spec = spec;
                blob.art = model;
                blob.send = send;
                blob.sendWithoutInstigator = sendWithoutInstigator;
                blob.player = player;
                blob.movement = player ? player.GetComponent<PreviewMovement>() : null;
                blob.contactAudio = contactAudio;
                blob.health = root.GetComponent<MapSavePoints>();
                blob.sounds = sounds;
                blob.particles = root.GetComponent<MapParticleEffects>();
                blob.ambient = blob.CreateSpeaker();
                blob.effects = blob.CreateSpeaker();
                blob.ambient.volume = Mathf.Clamp01(spec.SoundVolume / 128f);
                blob.ambient.pitch = spec.SoundPitch / 64f;
                float placedScale = placed.localScale.x;
                blob.full = spec.EctoDefaultScale > 0 ? spec.EctoDefaultScale : 1f;
                blob.unitScale = model.transform.localScale;
                placed.localScale = Vector3.one;
                bool startsHidden = spec.Hidden || string.Equals(spec.InitialState, "stateHiding", StringComparison.OrdinalIgnoreCase);
                bool startsInactive = string.Equals(spec.InitialState, "stateInactive", StringComparison.OrdinalIgnoreCase);
                blob.startsInactive = startsInactive;
                blob.phase = startsHidden ? Phase.Hiding : startsInactive ? Phase.Inactive : Phase.Showing;
                blob.SetSize(startsHidden ? 0 : placedScale);
                blob.ambientAvailable = spec.AmbientSound < 0 || !string.IsNullOrEmpty(spec.EctoAmbientSound);
                blob.initialShrinkCue = startsHidden;
                blob.changing = blob.phase == Phase.Showing && placedScale < blob.full;
                if (blob.phase == Phase.Showing) blob.StartVisibleLoop();
                spec.ProjTarget = spec.CollideActors = true;
                blob.UpdateVulnerability();
                blob.nextDamage = Time.timeAsDouble + spec.EctoInterval;
                spells.Register(actor, spec, blob.Hit, () => placed.position, () => blob.CanReceiveSkurge,
                    suppressProjectileHitFx: true);
            }
        }

        private void Start()
        {
            UpdateAmbient();
            if (initialShrinkCue)
            {
                initialShrinkCue = false;
                PlayShrinkSound();
            }
        }

        private void OnEnable() => UpdateAmbient();

        private AudioSource CreateSpeaker()
        {
            var speaker = gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.spatialBlend = 1;
            speaker.maxDistance = Mathf.Max(speaker.minDistance, spec.SoundRadius * spec.SoundRadiusMultiplier * .0254f);
            return speaker;
        }

        private void UpdateAmbient()
        {
            if (!ambient || !ambient.isActiveAndEnabled) return;
            if (!ambientAvailable)
            {
                ambient.Stop();
                ambient.clip = null;
                return;
            }
            if (!sounds || ambient.isPlaying) return;
            if (spec.AmbientSound < 0) sounds.PlayLoop(ambient, spec.AmbientSound);
            else sounds.PlayControlled(ambient, spec.EctoAmbientSound, ambient.volume, ambient.pitch, true);
        }

        private void PlayShrinkSound()
        {
            if (!string.IsNullOrEmpty(spec.EctoShrinkSound)) sounds?.PlayAt(effects, spec.EctoShrinkSound, .7f);
        }

        private bool CanReceiveSkurge => phase == Phase.Showing && !checkLegacyBoss;

        private void UpdateVulnerability() => spec.VulnerableToSpell = CanReceiveSkurge ? (byte)20 : (byte)0;

        private bool Hit(double now)
        {
            if (!CanReceiveSkurge) return false;
            // Ectoplasma.HandleSpellSkurge sends both actor arguments as None.
            if (!string.IsNullOrEmpty(spec.Event)) sendWithoutInstigator(spec.Event);
            SpawnImpact();
            Change(Phase.Hiding);
            Debug.Log("Skurge cleared " + name + ", event=" + spec.Event);
            return true;
        }

        private void SpawnImpact()
        {
            ShutdownEffects();
            hitEffect = SpawnEmitter(spec.EctoHitFx);
            reactEffect = SpawnEmitter(spec.EctoReactFx);
        }

        private OriginalParticleEmitter SpawnEmitter(string key)
        {
            if (!particles || string.IsNullOrEmpty(key)) return null;
            var emitter = particles.CreateEmitter(key, particles.transform, particles.transform.InverseTransformPoint(transform.position),
                placedEmitter: true, inheritRotation: true);
            if (!emitter) return null;
            emitter.rotation = ImpactRotation;
            var result = emitter.GetComponent<OriginalParticleEmitter>();
            result.SetEmissionOwner(transform);
            return result;
        }

        internal bool Trigger(string tag)
        {
            if (!tag.Equals(spec.Tag, StringComparison.OrdinalIgnoreCase)) return false;
            Change(spec.EctoGrowsOnTrigger ? Phase.Showing : Phase.Hiding);
            return true;
        }

        // Ectoplasma.PreBeginPlay enables actor contact, including while hidden or inactive.
        internal bool OverlapsSnail(Vector3 center, float radius, float halfHeight) =>
            isActiveAndEnabled && spec != null &&
            TriggerVolume.Overlaps(spec, transform.position, transform.rotation, center, radius, halfHeight);

        internal bool EctoContact(Ray ray, float radius, float halfHeight, float limit, out float distance)
        {
            distance = 0f;
            return isActiveAndEnabled && phase == Phase.Hiding &&
                ActorCollision.IntersectsCylinder(ray, transform.position, spec.CollisionRadius + radius,
                    spec.CollisionHeight + halfHeight, limit, out distance);
        }

        internal void ReceiveEcto()
        {
            if (phase != Phase.Hiding) return;
            Change(Phase.Showing);
            if (spec.SpellCausesTrigger && !string.IsNullOrEmpty(spec.Event) && spec.Event != "None") send(spec.Event);
            Debug.Log("Ecto reactivated " + name);
        }

        internal void RestoreBehindPeeves()
        {
            if (string.Equals(spec.Tag, "EctoBehindPeeves", StringComparison.OrdinalIgnoreCase)) Change(Phase.Showing);
        }

        private void Change(Phase next)
        {
            // Same-state GotoState restarts the label but does not run BeginState.
            if (phase == next)
            {
                if (next == Phase.Showing) StartVisibleLoop();
                return;
            }

            UpdateContact();
            phase = next;
            elapsed = 0;
            changing = phase == Phase.Showing ? size < full : size > 0;
            UpdateVulnerability();
            if (phase == Phase.Showing)
            {
                StartVisibleLoop();
                UpdateAmbient();
            }
            else
            {
                SetContact(false);
                PlayShrinkSound();
            }
        }

        private void StartVisibleLoop()
        {
            if (art.PlaySequence(spec.AnimSequence, true))
                art.SeekNormalizedPhase(UnityEngine.Random.Range(0f, .95f));
        }

        private void SetSize(float value)
        {
            size = Mathf.Max(0, value);
            art.transform.localScale = unitScale * size;
            art.gameObject.SetActive(size > 0);
        }

        private void SetContact(bool value)
        {
            if (value == touching) return;
            touching = value;
            if (movement) movement.EctoplasmContact(value);
            if (contactAudio) contactAudio.SetContact(value);
        }

        private void UpdateContact()
        {
            // Ectoplasma stays in Unreal's touching list in every state. A grow
            // while already touching is not a new Touch event.
            bool isOverlapping = player && player.enabled && TriggerVolume.Overlaps(spec,
                player.transform.TransformPoint(player.center), player.radius, player.height * .5f);
            if (isOverlapping == overlapping) return;
            overlapping = isOverlapping;
            SetContact(overlapping && phase == Phase.Showing);
        }

        private void UpdateEffects()
        {
            if (!hitEffect && !reactEffect) return;
            // UpdateFX rotates the authored collision dimensions and writes the
            // three source bases and emission rate at the current DrawScale.
            var authored = spec.Rotation * new Vector3(spec.CollisionRadius, spec.CollisionHeight, spec.CollisionRadius);
            var bounds = 2f * size * authored;
            if (hitEffect) SetEffectBounds(hitEffect, bounds);
            if (reactEffect) SetEffectBounds(reactEffect, bounds);
        }

        private void SetEffectBounds(OriginalParticleEmitter effect, Vector3 bounds)
        {
            // Original GetParams assigns OffsetXYZ = (SourceDepth, SourceWidth, SourceHeight).
            // Ectoplasma.UpdateFX assigns those bases from (Z, Y, X), respectively.
            effect.SetSourceSize(bounds.x, bounds.z, bounds.y);
            effect.SetEmissionRateBase(spec.EctoFxRate * size);
        }

        private void ShutdownEffects()
        {
            if (hitEffect) hitEffect.Shutdown();
            if (reactEffect) reactEffect.Shutdown();
            hitEffect = reactEffect = null;
        }

        private void LateUpdate()
        {
            if (checkLegacyBoss)
            {
                checkLegacyBoss = false;
                var boss = particles ? particles.GetComponentInChildren<PeevesEncounter>() : null;
                if (!boss || !boss.DefeatedRail)
                {
                    phase = Phase.Inactive;
                    changing = false;
                }
                UpdateVulnerability();
            }

            if (changing)
            {
                elapsed += Time.deltaTime;
                float duration = phase == Phase.Showing ? spec.EctoGrow : spec.EctoShrink;
                float delta = duration > 0 ? elapsed / duration : full;
                SetSize(phase == Phase.Showing ? Mathf.Min(full, delta) : Mathf.Max(0, full - delta));
                changing = delta < full;
                if (!changing && phase == Phase.Hiding)
                {
                    ShutdownEffects();
                    ambientAvailable = false;
                    UpdateAmbient();
                }
                else UpdateEffects();
            }

            UpdateContact();
            double now = Time.timeAsDouble;
            double interval = spec.EctoInterval;
            if (interval <= 0 || now < nextDamage) return;
            // The actor timer dispatches once per late frame and carries the
            // remainder instead of restarting its phase at the dispatch time.
            nextDamage += (Math.Floor((now - nextDamage) / interval) + 1) * interval;
            if (phase != Phase.Showing || !touching || !health) return;
            bool goyle = health.State.IsGoyle;
            int damage = health.Hurt(spec.EctoDamage);
            if (damage > 0 && contactAudio) contactAudio.DamageFeedback(damage, goyle);
        }

        private void OnDisable()
        {
            SetContact(false);
            overlapping = false;
            if (ambient) ambient.Stop();
            if (effects) effects.Stop();
            ShutdownEffects();
        }

        [Serializable]
        private sealed class Snapshot
        {
            public bool showing, changing;
            public float size, elapsed, delay;
            public int version;
            public Phase phase;
            public bool overlapping, touching, ambient, impact;
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot
        {
            version = 1, showing = phase == Phase.Showing, changing = changing, phase = phase,
            size = size, elapsed = elapsed, delay = (float)Math.Max(0, nextDamage - Time.timeAsDouble),
            overlapping = overlapping, touching = touching, ambient = ambientAvailable, impact = hitEffect || reactEffect
        });

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            initialShrinkCue = false;
            SetContact(false);
            if (hitEffect) Destroy(hitEffect.gameObject);
            if (reactEffect) Destroy(reactEffect.gameObject);
            hitEffect = reactEffect = null;
            checkLegacyBoss = saved.version == 0 && startsInactive;
            phase = saved.version == 0 ? (saved.showing ? Phase.Showing : Phase.Hiding) : saved.phase;
            changing = saved.changing;
            elapsed = saved.elapsed;
            nextDamage = Time.timeAsDouble + saved.delay;
            overlapping = saved.version != 0 && saved.overlapping;
            ambientAvailable = saved.version == 0 ? saved.showing || saved.size > 0 : saved.ambient;
            UpdateVulnerability();
            SetSize(saved.size);
            UpdateAmbient();
            if (phase == Phase.Showing)
            {
                StartVisibleLoop();
                if (overlapping && saved.touching) SetContact(true);
            }
            if (saved.impact && changing)
            {
                SpawnImpact();
                UpdateEffects();
            }
        }
    }

    [DefaultExecutionOrder(180)]
    internal sealed class EctoplasmContactAudio : MonoBehaviour, IMapCheckpoint
    {
        private static readonly bool TraceFeedback = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
        [Serializable]
        private sealed class FeedbackState
        {
            public int version;
            public bool flashed, playedHurtEmote;
            public int hurtCount;
            public Vector4 desired, current;
        }

        private MapSoundEffects sounds;
        private AudioSource loop;
        private int contacts;
        private readonly FeedbackState feedback = new FeedbackState { version = 1 };
        private FeedbackState restoredFeedback;

        internal static EctoplasmContactAudio GetOrAdd(CharacterController player, MapSoundEffects sounds)
        {
            var feedback = player.GetComponent<EctoplasmContactAudio>();
            if (!feedback) feedback = player.gameObject.AddComponent<EctoplasmContactAudio>();
            feedback.sounds = sounds;
            return feedback;
        }

        internal void SetContact(bool touching)
        {
            if (touching)
            {
                if (contacts++ == 0) StartLoop();
            }
            else if (contacts > 0 && --contacts == 0)
            {
                if (loop) loop.Stop();
                feedback.flashed = false;
                feedback.playedHurtEmote = false;
                feedback.hurtCount = 0;
            }
            if (TraceFeedback) Debug.Log($"ECTO CONTACT count={contacts}");
        }

        internal void DamageFeedback(int damage, bool goyle)
        {
            if (!isActiveAndEnabled || contacts == 0) return;
            TryFlash(damage, fromVenomPool: false);
            if (AllowHurtEmote()) PlayHurtEmote(goyle);
        }

        internal bool AllowHurtEmote()
        {
            ApplyRestoredFeedback();
            // All hits within an ectoplasm contact share the voice cadence.
            // Only surface damage sets the independent screen flash latch.
            bool play = !feedback.playedHurtEmote || ++feedback.hurtCount >= 6;
            feedback.playedHurtEmote = true;
            if (play) feedback.hurtCount = 0;
            return play;
        }

        internal void FlashOnVenomPoolDamage(int damage)
        {
            if (isActiveAndEnabled && damage > 0) TryFlash(damage, fromVenomPool: true);
        }

        private bool TryFlash(int damage, bool fromVenomPool)
        {
            ApplyRestoredFeedback();
            if (feedback.flashed) return false;
            feedback.flashed = true;
            float scale = Mathf.Clamp(damage, 20f, 60f);
            feedback.desired = scale * new Vector4(.00938f, .01406f, .00469f, -.03f);
            if (TraceFeedback)
                Debug.Log($"ECTO FLASH contacts={contacts} scale={feedback.desired.w:F3} source={(fromVenomPool ? "pool" : "blob")}");
            return true;
        }

        private void PlayHurtEmote(bool goyle)
        {
            if (!sounds) return;
            string key = PlayableHarryVisual.PickHurtEmote(goyle);
            if (sounds.PlayActorTalk(gameObject, key, 1f, this, spatial: false) && TraceFeedback)
                Debug.Log($"ECTO HURT EMOTE contacts={contacts} cue={key}");
        }

        private void ApplyRestoredFeedback()
        {
            if (restoredFeedback == null) return;
            // A venom pool can set this latch without creating an ectoplasm contact.
            feedback.flashed = restoredFeedback.flashed;
            feedback.playedHurtEmote = contacts > 0 &&
                (restoredFeedback.version == 0 ? restoredFeedback.flashed : restoredFeedback.playedHurtEmote);
            feedback.hurtCount = contacts > 0 ? restoredFeedback.hurtCount : 0;
            feedback.desired = restoredFeedback.desired;
            feedback.current = restoredFeedback.current;
            restoredFeedback = null;
        }

        private void LateUpdate()
        {
            ApplyRestoredFeedback();
            // PlayerPawn.ViewFlash updates both planes with a 0.1 s step cap.
            float delta = Mathf.Min(.1f, Time.deltaTime);
            feedback.current += (feedback.desired - feedback.current) * (10f * delta);
            feedback.desired *= 1f - 2f * delta;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            float opacity = Mathf.Clamp01(-feedback.current.w);
            if (opacity < .001f) return;
            // EndFlash adds the fog and retains the scene multiplied by FlashFog.W.
            Vector4 tint = feedback.current / opacity;
            Color previous = GUI.color;
            int depth = GUI.depth;
            GUI.depth = 100;
            GUI.color = new Color(tint.x, tint.y, tint.z, opacity);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = previous;
            GUI.depth = depth;
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(restoredFeedback ?? feedback);

        public void RestoreCheckpoint(string json) => restoredFeedback = JsonUtility.FromJson<FeedbackState>(json);

        private void StartLoop()
        {
            if (contacts == 0 || !isActiveAndEnabled || !sounds) return;
            if (!loop)
            {
                loop = gameObject.AddComponent<AudioSource>();
                loop.playOnAwake = false;
                loop.spatialBlend = 0f;
            }
            if (!loop.isPlaying) sounds.PlayControlled(loop, "Ch2Skurge.ecto_damage", 1f, 1f, true);
        }

        private void OnEnable() => StartLoop();

        private void OnDisable()
        {
            if (loop) loop.Stop();
            if (sounds) sounds.StopActorTalk(gameObject, this);
        }
    }
}
