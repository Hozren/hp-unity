using System;
using System.Collections;
using System.IO;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    public interface ISwordTarget
    {
        bool TrySwordHit(Ray ray, float maxDistance, float radius, float damage, int shot, out float distance);
    }

    public sealed partial class SpellInteraction
    {
        internal const byte SwordEffect = 254;
        private const float SwordUnit = .0254f;
        private const float SwordTurn = 360f / 65536f;
        private enum SwordPhase { Idle, Aiming, Pending, Recovering }
        private SwordPhase swordPhase;
        private UnrealPackage swordMap;
        private float chargeSeconds, bladeLength, normalDamage, fullDamage, normalScale, fullScale, shotSpeed;
        private float projectileRadius, chargeGlowMin, chargeGlowMax;
        private float chargeStart;
        private bool swordLoopPlayed;
        private int lastSwordShot;
        private int basiliskSwordPhase;
        private OriginalParticleEmitter chargeParticles;
        private AudioSource swordSound;

        private bool SwordCharging => swordPhase == SwordPhase.Aiming || swordPhase == SwordPhase.Pending;
        private float SwordCharge => SwordCharging ? Mathf.Clamp01((Time.time - chargeStart) / chargeSeconds) : 0f;
        internal float SwordGroundMultiplier => 1f - .9f * SwordCharge;
        private bool SwordSightVisible => playable && playable.UsingSword &&
            (basiliskSwordPhase != 0 || swordPhase == SwordPhase.Aiming || swordPhase == SwordPhase.Pending);

        internal void SetBasiliskSwordPhase(int phase)
        {
            basiliskSwordPhase = phase;
            if (follow) follow.SetBasiliskView(phase);
        }

        internal void ReportSwordForVerification() =>
            Debug.Log($"MECH SWORD phase={swordPhase} charge={SwordCharge:F3} launches={lastSwordShot} bossPhase={basiliskSwordPhase} walk={SwordGroundMultiplier:F3}");

        private void LoadSwordSettings()
        {
            var game = UnrealPackage.Open(Path.Combine(Path.GetDirectoryName(swordMap.Path), "../System/hgame.u"));
            var wand = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name.Equals("baseWand", StringComparison.OrdinalIgnoreCase));
            var spell = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name.Equals("spellSwordFire", StringComparison.OrdinalIgnoreCase));
            TaggedDefaults.TryFloat(game, wand, "fSwordFXTimeSpan", out chargeSeconds);
            TaggedDefaults.TryFloat(game, wand, "fSwordLength", out bladeLength);
            TaggedDefaults.TryFloat(game, wand, "fSwordFXStartScale", out chargeGlowMin);
            TaggedDefaults.TryFloat(game, wand, "fSwordFXEndScale", out chargeGlowMax);
            TaggedDefaults.TryFloat(game, spell, "fNormalDamage", out normalDamage);
            TaggedDefaults.TryFloat(game, spell, "fFullDamage", out fullDamage);
            TaggedDefaults.TryFloat(game, spell, "fNormalScale", out normalScale);
            TaggedDefaults.TryFloat(game, spell, "fFullScale", out fullScale);
            if (!TaggedDefaults.TryFloat(game, spell, "CollisionRadius", out float radius) || radius <= 0)
                throw new InvalidDataException("Missing sword projectile radius");
            projectileRadius = radius * SwordUnit;
            for (var type = spell; type != null; type = type.SuperIndex > 0 ? game.Exports[type.SuperIndex - 1] : null)
                if (TaggedDefaults.TryFloat(game, type, "Speed", out shotSpeed)) break;
            if (chargeSeconds <= 0 || shotSpeed <= 0) throw new InvalidDataException("Missing sword charge or flight speed");
            swordSound = movement.gameObject.AddComponent<AudioSource>();
            swordSound.playOnAwake = false;
            swordSound.spatialBlend = 1f;
            swordSound.maxDistance = 1600f * SwordUnit;
        }

        private void ApplySwordInput(bool press, bool release)
        {
            if (!state.CanPlayerCast(SwordEffect, true))
            {
                CancelSwordCharge();
                return;
            }

            if (press && swordPhase == SwordPhase.Idle)
            {
                if (!swordSound) LoadSwordSettings();
                swordPhase = SwordPhase.Aiming;
                chargeStart = Time.time;
                swordLoopPlayed = false;
                PrepareSwordChargeParticles();
                playable.Model.PlayBoneSequence(WandAnimationBone, "SwordAim", true, 1f, .2f, null);
            }

            if (!release || swordPhase != SwordPhase.Aiming) return;
            if (SwordCharge < .5f)
            {
                CancelSwordCharge();
                return;
            }

            swordPhase = SwordPhase.Pending;
            if (!playable.Model.PlayBoneSequence(WandAnimationBone, "SwordCast", false, 1.5f, .1f,
                FinishSwordCast, notify: OnSwordCastNotify))
                FinishSwordCast();
        }

        private void PrepareSwordChargeParticles()
        {
            if (!chargeParticles)
                chargeParticles = CreateSwordEmitter("SwordBlade2FX", playable.SwordTip(0));
            if (chargeParticles)
            {
                chargeParticles.SetSwordScale(chargeGlowMin, true);
                chargeParticles.SetEmission(true);
            }
        }

        private OriginalParticleEmitter CreateSwordEmitter(string effect, Vector3 position)
        {
            var mapEffects = GetComponent<MapParticleEffects>();
            if (!mapEffects) return null;
            var body = mapEffects.CreateEmitter(effect, transform, transform.InverseTransformPoint(position), true);
            return body ? body.GetComponent<OriginalParticleEmitter>() : null;
        }

        private void TickSwordCharge()
        {
            if (swordPhase == SwordPhase.Idle) return;
            if (!CanUseWand || !playable.UsingSword)
            {
                CancelSwordCharge();
                return;
            }
            var channel = WandAnimationChannel();
            if (swordPhase != SwordPhase.Aiming && (!channel || !channel.HasOwnedChannel(WandAnimationBone, "SwordCast")))
            {
                FinishSwordCast();
                return;
            }
            if (!SwordCharging) return;

            float charge = SwordCharge;
            if (chargeParticles)
            {
                chargeParticles.transform.position = playable.SwordTip(bladeLength * SwordUnit * charge);
                chargeParticles.SetSwordScale(Mathf.Lerp(chargeGlowMin, chargeGlowMax, charge), true);
            }
            if (!swordLoopPlayed && Time.time - chargeStart >= 1.9f)
            {
                swordLoopPlayed = true;
                GetComponent<MapSoundEffects>()?.PlayControlled(swordSound, "Magic_sfx.sword_loop", 1f, 1f, false);
            }
        }

        private bool DrawSwordSight()
        {
            if (!SwordSightVisible || !eyes) return false;
            Vector3 spot = GetSwordSight(out bool contact);
            cursor.SetSword(spot, contact, SwordCharging);
            return true;
        }

        private Vector3 GetSwordSight(out bool contact)
        {
            Camera camera = eyes;
            Vector3 direction = basiliskSwordPhase == 1
                ? Quaternion.AngleAxis(-3500f * SwordTurn, camera.transform.right) * camera.transform.forward
                : camera.transform.forward;
            var sight = new Ray(camera.transform.position, direction);
            // SpellCursor adds Cam.CurrentSet.fLookAtDistance to the authored 512 UU range.
            float distance = SightDistance + (follow ? follow.StandardDistance : 0f);
            // The original computes this direction from CamTarget before the camera trace.
            Vector3 cursorDir = follow ? (sight.GetPoint(distance) - follow.LookAt).normalized : direction;
            contact = LimitAtWall(sight, 0, ref distance, out _);
            var end = sight.GetPoint(distance);
            if (contact) end += cursorDir * (5f * SwordUnit);
            return end - cursorDir * (8f * SwordUnit);
        }

        private void OnSwordCastNotify(string cue)
        {
            if (string.Equals(cue, "cast", StringComparison.OrdinalIgnoreCase))
                DispatchSwordCast(false);
        }

        private void FinishSwordCast()
        {
            DispatchSwordCast(false);
            CancelSwordCharge();
        }

        internal void InterruptSwordCharge()
        {
            if (!playable || !playable.UsingSword || !SwordCharging) return;
            // Leaving a pending stateCast runs EndState before stateKnockBack looks
            // for charge. Only an uncommitted aim still has charge for WeaponRot.
            DispatchSwordCast(swordPhase == SwordPhase.Aiming);
            CancelSwordCharge();
        }

        private void DispatchSwordCast(bool interrupted)
        {
            if (!CanUseWand || !playable.UsingSword || !SwordCharging ||
                (!interrupted && swordPhase != SwordPhase.Pending)) return;
            float charge = SwordCharge;
            swordPhase = SwordPhase.Recovering;
            StopSwordChargeEffects();
            if (charge < .5f) return;

            Vector3 tip = playable.SwordTip(bladeLength * SwordUnit * charge);
            Vector3 direction = interrupted ? playable.SwordForward : (GetSwordSight(out _) - tip).normalized;
            if (direction.sqrMagnitude < 1e-6f) direction = eyes.transform.forward;
            float damage = Mathf.Lerp(normalDamage, fullDamage, charge);
            Debug.Log($"Sword spell fired with charge {charge:F3}, damage {damage:F3}, interrupt={interrupted}");
            StartCoroutine(FlySwordSpell(new Ray(tip, direction), charge, damage, ++lastSwordShot));
        }

        private void StopSwordChargeEffects()
        {
            // StopChargingSpell disables the emitter and leaves the one-shot cue playing.
            if (chargeParticles) chargeParticles.SetEmission(false);
        }

        private void CancelSwordCharge()
        {
            if (swordPhase == SwordPhase.Idle) return;
            swordPhase = SwordPhase.Idle;
            StopSwordChargeEffects();
            var channel = WandAnimationChannel();
            if (channel)
            {
                channel.StopOwnedChannel(WandAnimationBone, "SwordAim");
                channel.StopOwnedChannel(WandAnimationBone, "SwordCast");
            }
        }

        internal void ReplaySwordShot(Vector3 target)
        {
            if (!ReplayInput || basiliskSwordPhase == 0) return;
            if (!swordSound) LoadSwordSettings();
            var start = movement.transform.position + Vector3.up * .4f;
            Debug.Log($"MECH SWORD projectile origin={start:F3} target={target:F3} damage={fullDamage}");
            StartCoroutine(FlySwordSpell(new Ray(start, target - start), 1f, fullDamage, ++lastSwordShot));
        }

        private IEnumerator FlySwordSpell(Ray ray, float charge, float damage, int shot)
        {
            var effect = CreateSwordEmitter("SwordFireball", ray.origin);
            if (effect)
            {
                effect.SetSwordScale(Mathf.Lerp(normalScale, fullScale, charge), false);
                effect.transform.rotation = Quaternion.LookRotation(ray.direction);
            }

            // Keep the launch cue on the spell actor as it travels. The detached audio
            // source may finish after a wall or actor has already stopped the projectile.
            var audio = new GameObject("SwordFire audio").AddComponent<AudioSource>();
            audio.transform.SetParent(transform, true);
            audio.transform.position = ray.origin;
            audio.playOnAwake = false;
            audio.spatialBlend = 1f;
            audio.maxDistance = 1600f * SwordUnit;
            var sounds = GetComponent<MapSoundEffects>();
            sounds?.PlayControlled(audio, charge < .667f ? "Magic_sfx.sword_shoot_big" : "Magic_sfx.sword_shoot_biggest", 1f, 1f, false);
            var target = GetComponent<ISwordTarget>();
            float remaining = SpellLifetime;
            while (remaining >= 0f)
            {
                yield return null;
                float delta = Time.deltaTime;
                remaining -= delta;
                if (remaining < 0f) break;
                if (delta <= 0f) continue;
                float step = shotSpeed * SwordUnit * delta;
                bool hitWall = LimitAtWall(ray, projectileRadius, ref step, out _);
                float targetDistance = step;
                bool hitTarget = target != null && target.TrySwordHit(ray, step, projectileRadius, damage,
                    shot == lastSwordShot ? shot : 0, out targetDistance);
                if (hitTarget) step = targetDistance;
                ray.origin = ray.GetPoint(step);
                if (effect) effect.transform.position = ray.origin;
                audio.transform.position = ray.origin;
                if (hitTarget)
                {
                    visuals.Finish(null, SwordEffect, ray.origin, true);
                    sounds?.PlaySpatial(ray.origin, "Magic_sfx.spell_hit", 2000f * SwordUnit);
                    break;
                }
                if (hitWall)
                {
                    if (!CreateSwordEmitter("DustCloud02_small", ray.origin))
                        visuals.SpawnWallImpact(SwordEffect, ray.origin);
                    break;
                }
            }
            if (effect) effect.Shutdown();
            Destroy(audio.gameObject, audio.clip ? audio.clip.length : 0f);
        }
    }
}
