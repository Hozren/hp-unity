using System;
using System.Collections;
using System.IO;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed partial class BasiliskEncounter
    {
        private const float EyeWarningTime = 2.5f;
        private const float EyeTurnRate = 40f;
        private const float EyeMaxHeadYaw = 85f;
        private const string EyeAnimationRoot = "ani_Bone08";
        private const float EyeBeamGrowTime = .5f;
        private const float EyeBeamLength = 340f * Unit;
        private const float EyeInterval = .5f;
        private const float EyeSoundDistance = 1000000f * Unit;

        [Serializable]
        private struct EyeAttack
        {
            public bool enabled, chasing;
            public int attempts;
            public Vector3 chaser, velocity, direction;
            public float glowTime, scale, attackTimer, damageTimer, poseTime;
            public float startYaw, yaw, desiredYaw, turnTime, turnDuration;
        }

        private bool eyeBeamOptIn;
        private UnrealPackage eyeModels;
        private PackageExport eyeBeamMesh;
        private PlacedModelDefaults.Settings eyeBeamDefaults;
        private Transform eyeLeft, eyeRight;
        private OriginalParticleEmitter eyeLeftGlow, eyeRightGlow;
        private CharacterModel eyeLeftBeam, eyeRightBeam;
        private AudioSource eyeLoop;
        private AudioSource fadingEyeLoop;
        private Coroutine eyeLoopFade;
        private int eyeDamageReports;
        private static readonly ActorProperties eyeAppearance = new ActorProperties { AmbientGlow = 200, RenderStyle = 3 };

        private void ResetEyeChaser()
        {
            if (state.blind || !state.eye.enabled) return;
            state.eye.chaser = harry.position;
            state.eye.velocity = Vector3.zero;
            state.eye.chasing = true;
        }

        private bool FindEyeAssets()
        {
            if (eyeLeft && eyeRight) return eyeBeamMesh != null;
            foreach (var bone in model.Bones)
            {
                if (bone.name.Equals("Bone144", StringComparison.OrdinalIgnoreCase)) eyeLeft = bone;
                if (bone.name.Equals("Bone118", StringComparison.OrdinalIgnoreCase)) eyeRight = bone;
            }
            if (!eyeLeft || !eyeRight) return false;
            string system = Path.Combine(gameData, "System");
            eyeModels = UnrealPackage.Open(Path.Combine(system, "HProps.u"));
            var game = UnrealPackage.Open(Path.Combine(system, "hgame.u"));
            if (!new ClassModelCatalog(game, eyeModels).TryFind("SnakeBeam", out eyeBeamMesh)) return false;
            var engine = UnrealPackage.Open(Path.Combine(system, "Engine.u"));
            eyeBeamDefaults = new PlacedModelDefaults(game, engine).Get("hgame", "SnakeBeam");
            return true;
        }

        private bool TryBeginEyeSpell()
        {
            if (state.blind || !state.eye.enabled || !FindEyeAssets()) return false;
            state.eye.attempts = 0;
            BeginEyeWarning();
            return true;
        }

        private void BeginEyeWarning()
        {
            ClearEyeSpell();
            state.move = Move.EyeWarning;
            state.time = state.eye.glowTime = 0f;
            state.eye.attempts++;
            state.eye.poseTime = 0f;
            AimEyeChaser();
            ApplyEyePose("stare", true, 1f);
            sounds?.PlaySpatial(head ? head.position : boss.position,
                "Critters_sfx.Basilisk_eyes_powerup" + UnityEngine.Random.Range(1, 4), EyeSoundDistance, .7f);
        }

        private bool TickEyeSpell(float delta)
        {
            if (state.blind || !state.eye.enabled) return false;
            if (!state.eye.chasing) ResetEyeChaser();
            var eye = state.eye;
            eye.velocity += ((harry.position - eye.chaser).normalized * (150f * Unit) - eye.velocity * .5f) * delta;
            eye.velocity = Vector3.ClampMagnitude(eye.velocity, 90f * Unit);
            eye.chaser += eye.velocity * delta;
            state.eye = eye;

            if (state.move != Move.EyeWarning && state.move != Move.EyeFire && state.move != Move.EyePain)
                return false;
            if (!model.Renderer.enabled) return true;
            if (!FindEyeAssets()) return false;

            state.eye.poseTime += delta;
            AdvanceEyeTurn(delta);
            if (state.move == Move.EyePain)
            {
                ApplyEyePose("InPain", false, .75f);
                state.eye.scale = Mathf.Max(0f, state.eye.scale - .666f * delta);
                if (state.eye.scale > 0f) PoseEyeBeams(head ? head.rotation : boss.rotation);
                else RemoveEyeBeams();
                if (state.time >= state.duration)
                {
                    if (!TryEndEyeSpell()) BeginEyeWarning();
                }
                return true;
            }

            bool facing = state.eye.yaw == state.eye.desiredYaw;
            ApplyEyePose("stare", true, 1f);
            state.eye.glowTime = Mathf.Min(EyeWarningTime, state.eye.glowTime + delta);
            PoseEyeGlow();

            if (state.move == Move.EyeWarning)
            {
                if (state.time >= EyeWarningTime / 2f && facing)
                {
                    state.move = Move.EyeFire;
                    state.time = 0f;
                    state.eye.scale = 0f;
                    state.eye.attackTimer = NextEyeAttackTimer();
                    AimEyeChaser();
                    UpdateEyeDirection();
                    PoseEyeBeams(Quaternion.LookRotation(state.eye.direction));
                    StartEyeLoop();
                    state.eye.damageTimer = 10000f;
                }
                else if (facing) AimEyeChaser();
                return true;
            }

            if (state.eye.scale == 0f) state.eye.scale = 2f * .01f / EyeBeamGrowTime;
            state.eye.scale = Mathf.Min(2f, state.eye.scale + 2f * delta / EyeBeamGrowTime);
            state.eye.damageTimer += delta;
            state.eye.attackTimer -= delta;
            UpdateEyeDirection();
            PoseEyeBeams(Quaternion.LookRotation(state.eye.direction));
            StartEyeLoop();

            var active = state;
            if (state.eye.damageTimer > EyeInterval &&
                EyeBeamTouches(harry.position, eyeLeft.position, eyeRight.position, state.eye.direction, state.eye.scale))
            {
                state.eye.damageTimer = 0f;
                eyeDamageReports++;
                playerHealth?.Hurt(10);
                if (state != active) return true;
            }

            if (facing)
            {
                if (state.eye.attackTimer <= 0f)
                {
                    if (TryEndEyeSpell()) return true;
                    state.eye.attackTimer = NextEyeAttackTimer();
                }
                AimEyeChaser();
            }
            return true;
        }

        private void AimEyeChaser()
        {
            var offset = state.eye.chaser - (boss.position + boss.forward * (36f * Unit));
            float worldYaw = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
            var eye = state.eye;
            eye.startYaw = eye.yaw;
            eye.desiredYaw = Mathf.Clamp(Mathf.DeltaAngle(boss.eulerAngles.y, worldYaw), -EyeMaxHeadYaw, EyeMaxHeadYaw);
            eye.turnTime = 0f;
            eye.turnDuration = Mathf.Abs(eye.desiredYaw - eye.startYaw) / EyeTurnRate;
            state.eye = eye;
        }

        private void AdvanceEyeTurn(float delta)
        {
            var eye = state.eye;
            eye.turnTime = Mathf.Min(eye.turnTime + delta, eye.turnDuration);
            float phase = eye.turnDuration > 0f ? eye.turnTime / eye.turnDuration : 1f;
            float eased = phase < .5f ? 2f * phase * phase : 1f - 2f * (1f - phase) * (1f - phase);
            eye.yaw = phase >= 1f ? eye.desiredYaw : Mathf.Lerp(eye.startYaw, eye.desiredYaw, eased);
            state.eye = eye;
        }

        private void ApplyEyePose(string sequence, bool loop, float rate)
        {
            var channel = model.GetComponent<CutsceneBoneAnimation>();
            if (!channel || !channel.HasOwnedChannel(EyeAnimationRoot, sequence))
            {
                model.PlayBoneSequence(EyeAnimationRoot, sequence, loop, rate, 1f, null);
                channel = model.GetComponent<CutsceneBoneAnimation>();
            }
            float phase = Mathf.Clamp((state.eye.yaw + 90f) / 180f * .967f, 0f, .967f);
            if (model.IsPlayingSequence("orient")) model.SeekNormalizedPhase(phase);
            else model.ApplyPlacedAnimation("orient", false, 0f, phase);
            if (channel) channel.Seek(EyeAnimationRoot, state.eye.poseTime);
        }

        private void UpdateEyeDirection()
        {
            var direction = (state.eye.chaser - eyeLeft.position).normalized;
            if (direction.sqrMagnitude > 0f) state.eye.direction = direction;
            else if (state.eye.direction.sqrMagnitude == 0f) state.eye.direction = boss.forward;
        }

        private float NextEyeAttackTimer()
        {
            float duration = 1f + (1f - .25f) * state.health / 100f;
            return duration + UnityEngine.Random.Range(-duration / 3f, duration / 3f);
        }

        private bool TryEndEyeSpell()
        {
            float range = ToHarry().magnitude / Unit;
            if (range >= 512f + 20f) return false;
            ClearEyeSpell(fadeLoop: true);
            state.eye.attempts = 0;
            state.struckDuringWarning = false;
            FaceHarry();
            Animate(Move.Warn, "Taunt", tween: 2f);
            return true;
        }

        // This is the installed UnrealScript test, including the absolute origin
        // of the projection cap and the same left-eye width for both beams.
        internal static bool EyeBeamTouches(Vector3 harryPoint, Vector3 left, Vector3 right,
            Vector3 direction, float drawScale)
        {
            if (Vector3.Dot(direction, harryPoint - direction * (EyeBeamLength * drawScale)) >= 0f)
                return false;
            var leftOffset = harryPoint - left;
            float width = leftOffset.magnitude / EyeBeamLength * (15f * Unit);
            return Vector3.Cross(leftOffset, direction).magnitude < width ||
                Vector3.Cross(harryPoint - right, direction).magnitude < width;
        }

        private bool ReactToEyeSpellHit()
        {
            if (state.move != Move.EyeWarning && state.move != Move.EyeFire && state.move != Move.EyePain)
                return false;
            PlaySwordOuch();
            if (state.move == Move.EyePain || state.eye.attempts >= 3) return true;
            StopEyeLoop(fade: true);
            SetEyeGlowEmission(false);
            state.move = Move.EyePain;
            state.time = state.eye.poseTime = 0f;
            state.duration = 1f + model.SequenceDuration("InPain") / .75f;
            ApplyEyePose("InPain", false, .75f);
            follow?.ShakeBasiliskHit(1.5f, 100f);
            sounds?.PlaySpatial(head ? head.position : boss.position, "Critters_sfx.Basilisk_scream_death",
                EyeSoundDistance, .7f, pitch: UnityEngine.Random.Range(.9f, 1.1f));
            return true;
        }

        private void PoseEyeGlow()
        {
            if (!particles) return;
            if (!eyeLeftGlow) eyeLeftGlow = CreateEyeGlow(eyeLeft);
            if (!eyeRightGlow) eyeRightGlow = CreateEyeGlow(eyeRight);
            float scale = 1f + 50f * state.eye.glowTime / EyeWarningTime;
            eyeLeftGlow?.SetBasiliskEyeGlow(scale);
            eyeRightGlow?.SetBasiliskEyeGlow(scale);
            SetEyeGlowEmission(true);
        }

        private OriginalParticleEmitter CreateEyeGlow(Transform eye)
        {
            var node = particles.CreateEmitter("BasilEyeGlow", eye, Vector3.zero, true, inheritRotation: true);
            return node ? node.GetComponent<OriginalParticleEmitter>() : null;
        }

        private void SetEyeGlowEmission(bool enabled)
        {
            if (eyeLeftGlow) eyeLeftGlow.SetEmission(enabled);
            if (eyeRightGlow) eyeRightGlow.SetEmission(enabled);
        }

        private void PoseEyeBeams(Quaternion rotation)
        {
            if (!eyeLeftBeam) eyeLeftBeam = CreateEyeBeam();
            if (!eyeRightBeam) eyeRightBeam = CreateEyeBeam();
            Pose(eyeLeftBeam, eyeLeft);
            Pose(eyeRightBeam, eyeRight);

            void Pose(CharacterModel beam, Transform socket)
            {
                var node = beam.transform.parent;
                node.SetPositionAndRotation(socket.position, rotation);
                node.localScale = Vector3.one * state.eye.scale;
            }
        }

        private CharacterModel CreateEyeBeam()
        {
            var node = new GameObject("SnakeBeam").transform;
            node.SetParent(transform, false);
            var visual = CharacterModel.Create(eyeModels, eyeBeamMesh, node);
            GetComponent<WorldCharacterModels>()?.DressModel(visual, eyeBeamDefaults, eyeAppearance);
            GetComponent<WorldLights>()?.RegisterModel(visual, node, eyeAppearance);
            return visual;
        }

        private void RemoveEyeBeams()
        {
            var lights = GetComponent<WorldLights>();
            Remove(ref eyeLeftBeam);
            Remove(ref eyeRightBeam);
            void Remove(ref CharacterModel beam)
            {
                if (!beam) return;
                lights?.UnregisterRenderer(beam.Renderer);
                var node = beam.transform.parent.gameObject;
                node.SetActive(false);
                Destroy(node);
                beam = null;
            }
        }

        private void StartEyeLoop()
        {
            if (eyeLoop || !sounds) return;
            eyeLoop = (head ? head : boss).gameObject.AddComponent<AudioSource>();
            eyeLoop.playOnAwake = false;
            eyeLoop.spatialBlend = 1f;
            eyeLoop.rolloffMode = AudioRolloffMode.Linear;
            eyeLoop.maxDistance = EyeSoundDistance;
            sounds.PlayControlled(eyeLoop, "Critters_sfx.BAS_eye_beam_loop", .7f, 1f, true);
        }

        private void StopEyeLoop(bool fade = false)
        {
            if (!fade)
            {
                if (eyeLoopFade != null) StopCoroutine(eyeLoopFade);
                eyeLoopFade = null;
                ReleaseEyeLoop(fadingEyeLoop);
                fadingEyeLoop = null;
            }

            if (!eyeLoop) return;
            if (fade && eyeLoop.isPlaying && isActiveAndEnabled)
            {
                if (eyeLoopFade != null) StopCoroutine(eyeLoopFade);
                ReleaseEyeLoop(fadingEyeLoop);
                fadingEyeLoop = eyeLoop;
                eyeLoopFade = StartCoroutine(FadeEyeLoop());
            }
            else ReleaseEyeLoop(eyeLoop);
            eyeLoop = null;
        }

        private IEnumerator FadeEyeLoop()
        {
            float gain = fadingEyeLoop.volume;
            for (float elapsed = 0f; elapsed < 1f && fadingEyeLoop; elapsed += Time.deltaTime)
            {
                fadingEyeLoop.volume = gain * (1f - elapsed);
                yield return null;
            }
            ReleaseEyeLoop(fadingEyeLoop);
            fadingEyeLoop = null;
            eyeLoopFade = null;
        }

        private void ReleaseEyeLoop(AudioSource source)
        {
            if (!source) return;
            source.Stop();
            Destroy(source);
        }

        private void ClearEyeSpell(bool fadeLoop = false)
        {
            if (!state.eye.enabled) return;
            RemoveEyeBeams();
            SetEyeGlowEmission(false);
            StopEyeLoop(fadeLoop);
            if (model && model.TryGetComponent<CutsceneBoneAnimation>(out var channel))
            {
                channel.StopOwnedChannel(EyeAnimationRoot, "stare");
                channel.StopOwnedChannel(EyeAnimationRoot, "InPain");
            }
            state.eye.scale = 0f;
        }

        internal void ReportEyeSpellForVerification()
        {
            Debug.Log($"MECH EYEBEAM enabled={state.eye.enabled} move={state.move} attempts={state.eye.attempts} " +
                $"scale={state.eye.scale:F3} beams={(eyeLeftBeam ? 1 : 0) + (eyeRightBeam ? 1 : 0)} " +
                $"glow={state.eye.glowTime:F3} yaw={state.eye.yaw:F3} damageRequests={eyeDamageReports} chaser={state.eye.chaser:F3} " +
                $"left={(eyeLeft ? eyeLeft.position : Vector3.zero):F3} right={(eyeRight ? eyeRight.position : Vector3.zero):F3}");
        }
    }
}
