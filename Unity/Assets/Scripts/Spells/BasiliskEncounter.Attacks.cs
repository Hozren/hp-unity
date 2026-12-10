using System;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Preview;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Spells
{
    internal sealed partial class BasiliskEncounter
    {
        private const float BasilSoundDistance = 1000000f * Unit;
        private const float SniffInterval = .25f;
        private const float SniffRange = 350f * Unit;
        private const float HeardTrackingTime = .7f;
        private static readonly bool TraceAttacks = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HP2_MECH_QA_FILE"));
        private CharacterController harryBody;
        private PlayableHarryVisual harryVisual;
        private int harryMotionVersion = -1;
        private float harryMotionPhase;
        private bool harryWasGrounded;
        private Collider holeBlocker;
        private OriginalParticleEmitter holeSmoke;
        private Vector3 ForwardHeadPosition => head.position + head.forward * (60f * Unit);

        private void TraceAttack(string detail)
        {
            if (TraceAttacks) Debug.Log($"BASILATTACK phase={(state.blind ? 2 : 1)} {detail}");
        }

        private void BeginPhaseOneWait(bool opening)
        {
            if (TryBeginEyeSpell()) return;
            state.move = Move.Watch;
            state.time = 0f;
            state.watchTurn = 0;
            model.PlaySequence("Idle", loop: true, playbackRate: Random.Range(.5f, .7f), tween: .7f);
            float repeatWait = 1f + .75f * state.health / 100f;
            state.duration = opening ? 3.5f : Random.Range(2f * repeatWait / 3f, 4f * repeatWait / 3f);
            TraceAttack($"wait opening={opening} duration={state.duration:F3}");
        }

        private void TickPhaseOneWait(float delta)
        {
            Vector3 direction = ToHarry();
            if (state.watchTurn == 0)
            {
                state.watchFacing = direction.sqrMagnitude > .001f ? Quaternion.LookRotation(direction) : boss.rotation;
                state.watchTurn = 1;
            }
            boss.rotation = Quaternion.RotateTowards(boss.rotation, state.watchFacing, delta * (state.watchTurn == 2 ? 120f : 40f));
            if (Quaternion.Angle(boss.rotation, state.watchFacing) > .1f) return;
            if (state.watchTurn == 1)
            {
                state.watchTurn = state.time >= state.duration ? 2 : 0;
                if (state.watchTurn == 2 && direction.sqrMagnitude > .001f)
                    state.watchFacing = Quaternion.LookRotation(direction);
                return;
            }

            float range = direction.magnitude / Unit;
            if (range >= 532f)
            {
                TraceAttack($"branch=spit range={range:F2}");
                BeginVenomSpray("spit");
                return;
            }

            state.struckDuringWarning = false;
            Animate(Move.Warn, "Taunt", tween: 2f);
        }

        private void BeginBlindWarning(string reason)
        {
            state.struckDuringWarning = false;
            Animate(Move.Warn, "Hiss", tween: .2f);
            state.duration += .2f;
            follow?.ShakeBasiliskHit(1.5f, 50f);
            PlayHeadCue("Basilisk_scream_blinded", .9f, 1.1f);
            TraceAttack($"warn clip=Hiss reason={reason}");
        }

        private void BeginMeleeLunge(float range)
        {
            FaceHarry();
            Vector3 velocity = harryBody ? harryBody.velocity / Unit : Vector3.zero;
            float sidestepYaw = -Vector3.Cross((harry.position - boss.position).normalized, velocity).y * .05f;
            if (state.struckDuringWarning)
                boss.Rotate(0f, sidestepYaw + (Random.value < .5f ? -23f : 23f), 0f, Space.World);
            else if (state.blind && velocity.magnitude > 20f)
                boss.Rotate(0f, -sidestepYaw, 0f, Space.World);
            state.struckDuringLunge = false;
            int index = state.blind
                ? Mathf.Clamp((int)((range - 128f) / 64f + .75f), 0, 3) + 1
                : Mathf.Clamp((int)((range - 192f) / 64f + .8f), 0, 5) + 1;
            string clip = (state.blind ? "snap" : "lunge_") + index;
            Animate(Move.Lunge, clip, .7f, .2f);
            state.duration += .2f;
            follow?.ShakeBasiliskHit(.5f, state.blind ? 100f : 50f);
            PlayHeadCue("Basilisk_attack" + Random.Range(1, 7), .8f, 1.2f);
            TraceAttack($"lunge clip={clip} range={range:F2}");
        }

        private void PlayHeadCue(string clip, float lowPitch, float highPitch, float gain = .7f) =>
            sounds?.PlaySpatial(head ? head.position : boss.position, "Critters_sfx." + clip, BasilSoundDistance,
                gain, pitch: Random.Range(lowPitch, highPitch));

        private bool InBlindMelee => state.blind && (state.move == Move.Lunge || state.move == Move.LungeRetreat);

        private void TickBiteContact()
        {
            if (!Exposed || !model.Renderer.enabled || !head || state.biteCooldown > 0f ||
                !harryBody || !harryBody.enabled) return;

            Vector3 center = harry.TransformPoint(harryBody.center);
            float horizontal = radius + harryBody.radius;
            float vertical = height + harryBody.height * .5f;
            bool Touches(Vector3 point)
            {
                Vector3 separation = center - point;
                return Mathf.Abs(separation.y) < vertical &&
                    separation.x * separation.x + separation.z * separation.z < horizontal * horizontal;
            }

            bool primary = Touches(head.position);
            if (!primary && !Touches(ForwardHeadPosition)) return;

            var current = state;
            current.biteCooldown = .333f;
            sounds?.PlaySpatial(boss.position, "Critters_sfx.PIX_bite" + Random.Range(1, 6), BasilSoundDistance,
                .7f, pitch: Random.Range(.6f, .8f));
            TraceAttack($"bite proxy={(primary ? "head" : "forward")} move={state.move} raw=80");
            playerHealth?.Hurt(80);
            if (state == current && InBlindMelee && state.struckDuringLunge)
            {
                state.struckDuringLunge = false;
                TraceAttack($"bite retaliation phase={state.move}");
                StartSwordHurt();
            }
        }

        private void BeginSniff()
        {
            Animate(Move.Sniff, "sniff", tween: .2f);
            state.duration += .2f;
            PlayHeadCue("Basilisk_sniff" + Random.Range(1, 4), .8f, 1f, 1f);
            TraceAttack("sniff begin");
        }

        private void BeginBlindRetreat(float tween, bool afterLunge = false)
        {
            // Native stateAttack_2_ retains its hit and bite handlers through GoBack.
            Animate(afterLunge ? Move.LungeRetreat : Move.Retreat, "GoBack", tween: tween);
            state.duration += tween;
        }

        private void TickBlindHearing(float delta)
        {
            if (!state.blind || !harryBody || !harryBody.enabled) return;

            bool heard = SampleHarryNoise(out string noise);
            state.heardTimeRemaining = Mathf.Max(0f, state.heardTimeRemaining - delta);
            if (heard && (state.move == Move.Hearing || state.move == Move.Rattle ||
                state.move == Move.Emerge || state.move == Move.Sniff || state.move == Move.Warn))
            {
                state.heardPosition = harry.position;
                state.heardTimeRemaining = HeardTrackingTime;
            }
            if (state.heardTimeRemaining > 0f && (state.move == Move.Emerge || state.move == Move.Sniff || state.move == Move.Warn))
            {
                Vector3 direction = state.heardPosition - boss.position;
                if (direction.x * direction.x + direction.z * direction.z > .0001f)
                {
                    float target = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                    float yaw = ActorProperties.StepYaw(boss.eulerAngles.y, target, 50000f * (360f / 65536f), delta);
                    boss.rotation = Quaternion.Euler(0f, yaw, 0f);
                }
            }
            if (state.move == Move.Emerge)
            {
                if (heard)
                {
                    state.heardDuringEmerge = true;
                    TraceAttack($"emerge heard={noise} time={state.time:F3}");
                }
                return;
            }
            if (state.move != Move.Sniff) return;
            if (heard)
            {
                BeginBlindWarning(noise);
                return;
            }

            // The native timer samples the primary animated head on each quarter-second boundary.
            if (Mathf.FloorToInt((state.time - delta) / SniffInterval) >= Mathf.FloorToInt(state.time / SniffInterval) || !head)
                return;
            Vector3 offset = harry.position - head.position;
            offset.y = 0f;
            if (offset.sqrMagnitude < SniffRange * SniffRange)
                BeginBlindWarning("head proximity");
        }

        private bool SampleHarryNoise(out string noise)
        {
            noise = null;
            bool grounded = harryBody.isGrounded;
            if (harryMotionVersion >= 0 && grounded && !harryWasGrounded)
                noise = "landing";
            harryWasGrounded = grounded;

            var visual = harryVisual ? harryVisual.Model : null;
            if (!visual) return noise != null;
            float phase = visual.PlayingNormalizedPhase;
            int version = visual.PlaybackVersion;
            string sequence = visual.PlayingSequence;
            if (grounded && version == harryMotionVersion)
            {
                bool Passed(float threshold) => harryMotionPhase < threshold && phase >= threshold;
                bool wrapped = phase < harryMotionPhase;
                switch (sequence?.ToLowerInvariant())
                {
                    case "run":
                        if (wrapped || Passed(.25f) || Passed(.5f) || Passed(.75f)) noise = "footstep";
                        break;
                    case "walk":
                    case "runback":
                    case "strafeleft":
                    case "straferight":
                    case "swordrun":
                    case "swordrunback":
                    case "swordstrafeleft":
                    case "swordstraferight":
                        if (wrapped || Passed(.5f)) noise = "footstep";
                        break;
                }
            }
            harryMotionVersion = version;
            harryMotionPhase = phase;
            return noise != null;
        }

        private void SyncHoleObjects(bool emitSmoke = false)
        {
            if (!Active || !state.blind || state.hole < 0 || state.hole >= holes.Length)
            {
                if (holeBlocker) holeBlocker.enabled = false;
                if (holeSmoke) holeSmoke.SetEmission(false);
                return;
            }

            Vector3 center = holes[state.hole];
            Vector3 solidPosition = transform.InverseTransformPoint(center + Vector3.up * (100f * Unit));
            if (!holeBlocker)
            {
                holeBlocker = MapBlockers.Create(transform, "Basilisk hole blocker", new ActorProperties
                {
                    Position = solidPosition, CollisionRadius = 40f * Unit, CollisionHeight = 50f * Unit
                }, playersOnly: true);
            }
            holeBlocker.transform.localPosition = solidPosition;
            holeBlocker.enabled = true;

            if (!particles) return;
            Vector3 smokePosition = transform.InverseTransformPoint(center + Vector3.up * (10f * Unit));
            if (!holeSmoke)
            {
                Transform effect = particles.CreateEmitter("BasilEyeSmoke", transform, smokePosition, true);
                if (effect) holeSmoke = effect.GetComponent<OriginalParticleEmitter>();
            }
            if (!holeSmoke) return;
            holeSmoke.transform.localPosition = smokePosition;
            holeSmoke.SetEmission(emitSmoke);
        }
    }
}
