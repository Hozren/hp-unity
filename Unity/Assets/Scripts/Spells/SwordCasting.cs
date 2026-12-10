using System;
using System.Collections;
using System.IO;
using Hp2.Music;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Spells
{
    public interface ISwordTarget
    {
        bool TrySwordHit(Ray ray, float maxDistance, float radius, int damage, out float distance);
    }

    public sealed partial class SpellInteraction
    {
        internal const byte SwordEffect = 254;
        private UnrealPackage swordMap;
        private float chargeSeconds, bladeLength, normalDamage, fullDamage, normalScale, fullScale, shotSpeed;
        private float projectileRadius;
        private float chargeStart = -1;
        private Transform chargeParticles;
        private AudioSource swordSound;

        private void LoadSwordSettings()
        {
            var game = UnrealPackage.Open(Path.Combine(Path.GetDirectoryName(swordMap.Path), "../System/hgame.u"));
            var wand = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name.Equals("baseWand", StringComparison.OrdinalIgnoreCase));
            var spell = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name.Equals("spellSwordFire", StringComparison.OrdinalIgnoreCase));
            TaggedDefaults.TryFloat(game, wand, "fSwordFXTimeSpan", out chargeSeconds);
            TaggedDefaults.TryFloat(game, wand, "fSwordLength", out bladeLength);
            TaggedDefaults.TryFloat(game, spell, "fNormalDamage", out normalDamage);
            TaggedDefaults.TryFloat(game, spell, "fFullDamage", out fullDamage);
            TaggedDefaults.TryFloat(game, spell, "fNormalScale", out normalScale);
            TaggedDefaults.TryFloat(game, spell, "fFullScale", out fullScale);
            if (!TaggedDefaults.TryFloat(game, spell, "CollisionRadius", out float radius) || radius <= 0)
                throw new InvalidDataException("Missing sword projectile radius");
            projectileRadius = radius * .0254f;
            for (var type = spell; type != null; type = type.SuperIndex > 0 ? game.Exports[type.SuperIndex - 1] : null)
                if (TaggedDefaults.TryFloat(game, type, "Speed", out shotSpeed)) break;
            if (chargeSeconds <= 0 || shotSpeed <= 0) throw new InvalidDataException("Missing sword charge or flight speed");
            swordSound = movement.gameObject.AddComponent<AudioSource>();
            swordSound.playOnAwake = false;
        }

        private void ApplySwordInput(bool press, bool release)
        {
            if (!state.CanPlayerCast(SwordEffect, true)) return;
            if (press)
            {
                if (!swordSound) LoadSwordSettings();
                CancelSwordCharge();
                chargeStart = Time.time;
                chargeParticles = visuals.SwordCharge(playable.SwordTip(0));
            }
            if (chargeStart < 0) return;
            float charge = Mathf.Clamp01((Time.time - chargeStart) / chargeSeconds);
            Vector3 tip = playable.SwordTip(bladeLength * .0254f * charge);
            if (chargeParticles) chargeParticles.position = tip;
            if (!release) return;
            CancelSwordCharge();
            if (charge < .5f) return;
            var sight = eyes.ViewportPointToRay(new Vector3(.5f, .5f));
            float distance = shotSpeed * .0254f * SpellLifetime;
            LimitAtWall(sight, 0, ref distance, out _);
            var ray = new Ray(tip, (sight.GetPoint(distance) - tip).normalized);
            Debug.Log($"Sword spell fired with charge {charge:F2} and damage {(int)Mathf.Lerp(normalDamage, fullDamage, charge)}");
            GetComponent<MapSoundEffects>()?.PlayAt(swordSound, charge < .667f ? "sword_shoot_big" : "sword_shoot_biggest");
            StartCoroutine(FlySwordSpell(ray, charge));
        }

        private void CancelSwordCharge()
        {
            chargeStart = -1;
            if (chargeParticles) visuals.Finish(chargeParticles, SwordEffect, chargeParticles.position, false);
            chargeParticles = null;
        }

        private IEnumerator FlySwordSpell(Ray ray, float charge)
        {
            var effect = visuals.CreateProjectile(SwordEffect, ray.origin);
            if (effect) effect.localScale = Vector3.one * Mathf.Lerp(normalScale, fullScale, charge);
            var target = GetComponent<ISwordTarget>();
            int damage = (int)Mathf.Lerp(normalDamage, fullDamage, charge);
            float end = Time.time + SpellLifetime;
            while (Time.time < end)
            {
                float step = shotSpeed * .0254f * Time.deltaTime;
                bool hitWall = LimitAtWall(ray, projectileRadius, ref step, out _);
                float targetDistance = step;
                bool hitTarget = target != null && target.TrySwordHit(ray, step, projectileRadius, damage, out targetDistance);
                if (hitTarget) step = targetDistance;
                ray.origin = ray.GetPoint(step);
                if (effect) effect.position = ray.origin;
                if (hitWall || hitTarget)
                {
                    visuals.Finish(effect, SwordEffect, ray.origin, true);
                    yield break;
                }
                yield return null;
            }
            visuals.Finish(effect, SwordEffect, ray.origin, false);
        }
    }
}
