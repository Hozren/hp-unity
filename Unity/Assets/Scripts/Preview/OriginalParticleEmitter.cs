using System;
using System.Collections.Generic;
using Hp2.Packages;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Preview
{
    [DefaultExecutionOrder(150)]
    public sealed class OriginalParticleEmitter : MonoBehaviour
    {
        private const float Unit = .0254f;
        private ParticleSystem systemFx;
        private LiquidParticleEffect liquid;
        private ParticleMotion motion;
        private Dictionary<uint, float> chaosTimers;
        private Vector2 rate, width, height, depth, life, speed, size, spin, spreadX, spreadY;
        private Vector2 endScale, length, dripTime;
        private (float rate, float width, float height, float depth, float size, float length,
            float spreadX, float spreadY, float spin)? swordBases;
        private int remaining;
        private float credit;
        private Color32 colorBase, colorRange;
        private Transform pawn, emissionOwner;
        private Func<Vector3?> wandTip;
        private Rigidbody ownerBody;
        private CharacterController ownerController;
        private Vector3 pawnOffset;
        private bool followsPawn, clearWhenHidden, pawnWasActive;
        private bool placed, emitting = true, systemRelative, velocityRelative;
        private Vector3 angles, rotationRate;
        private float alphaDelay, colorDelay, sizeDelay, alphaGrow, sizeGrow;
        private Vector2 alphaFrom, alphaTo;
        private Color32 colorEndBase, colorEndRange;
        private bool timedColor, timedSize, campaignSpell, manualSimulation;
        private System.Random campaignRandom;
        private uint nextParticleSeed;
        private ParticleSystem.Particle[] particleBuffer;
        internal bool ToggleOnTrigger { get; private set; }

        internal Transform Pawn => pawn;
        internal Transform EmissionOwner => emissionOwner;
        internal Vector3 EmissionOwnerVelocity
        {
            get
            {
                if (ownerBody && !ownerBody.isKinematic && ownerBody.gameObject.activeInHierarchy) return ownerBody.linearVelocity;
                if (ownerController && ownerController.enabled && ownerController.gameObject.activeInHierarchy)
                    return ownerController.velocity;
                return Vector3.zero;
            }
        }
        internal int LiveCount => liquid ? liquid.Count : systemFx.particleCount;
        internal bool Placed => placed;
        internal LiquidParticleEffect Liquid => liquid;
        internal ParticleMotion Motion => motion;
        internal bool Emitting => enabled && emitting && remaining != 0;

        public void Configure(UnrealPackage p, PackageExport cls, int limit, Material material, UnrealPackage engine = null,
            PackageExport defaults = null, bool inheritRotation = false, UnrealPackage map = null, PackageExport actor = null,
            bool proceduralTexture = false, bool campaignSpell = false, bool bitmapCutout = false)
        {
            placed = actor != null;
            this.campaignSpell = campaignSpell;
            IEnumerable<(UnrealPackage package, PackageExport entry)> Sources()
            {
                if (placed) yield return (map, actor);
                for (var type = cls; type != null; type = type.SuperIndex > 0 ? p.Exports[type.SuperIndex - 1] : null)
                    yield return (p, type);
                if (defaults != null && defaults != cls) yield return (engine, defaults);
            }

            byte[] Struct(string property, string type, int bytes)
            {
                foreach (var source in Sources())
                    if (TaggedDefaults.TryStruct(source.package, source.entry, property, type, 0, out var value) &&
                        value.Length >= bytes) return value;
                return null;
            }

            bool Flag(string name, bool fallback = false)
            {
                foreach (var source in Sources())
                    if (TaggedDefaults.TryBool(source.package, source.entry, name, out var value)) return value;
                return fallback;
            }

            float Number(string name)
            {
                foreach (var source in Sources())
                    if (TaggedDefaults.TryFloat(source.package, source.entry, name, out var value)) return value;
                return 0f;
            }

            Vector3 Vector(string name)
            {
                foreach (var source in Sources())
                    if (TaggedDefaults.TryVector(source.package, source.entry, name, out float x, out float y, out float z))
                        return new Vector3(y, z, x);
                return Vector3.zero;
            }

            int Integer(string name, int fallback)
            {
                foreach (var source in Sources())
                    if (TaggedDefaults.TryInt(source.package, source.entry, name, out var value)) return value;
                return fallback;
            }

            byte Option(string name, byte fallback)
            {
                foreach (var source in Sources())
                    if (TaggedDefaults.TryByte(source.package, source.entry, name, ref fallback)) return fallback;
                return fallback;
            }

            Vector2 Param(string name, float inherited = 0)
            {
                byte[] b = Struct(name, "FloatParams", 8);
                if (b == null) return new Vector2(inherited, 0);
                return new Vector2(BitConverter.ToSingle(b, 0), BitConverter.ToSingle(b, 4));
            }
            Color32 ColorPart(byte[] b, int offset) => new Color32(b[offset], b[offset + 1], b[offset + 2], 255);
            rate = Param("ParticlesPerSec");
            width = Param("SourceWidth");
            height = Param("SourceHeight");
            depth = Param("SourceDepth");
            life = Param("Lifetime");
            speed = Param("Speed");
            size = Param("SizeWidth");
            byte primitive = Option("RenderPrimitive", 1);
            length = placed || campaignSpell || primitive == 2 || cls.Name == "SwordFireball" || cls.Name == "SwordBlade2FX"
                ? Param("SizeLength", size.x) : size;
            endScale = Param("SizeEndScale", 1);
            spin = Param("SpinRate");
            spreadX = Param("AngularSpreadWidth", 5);
            spreadY = Param("AngularSpreadHeight", 5);
            systemRelative = Flag("bSystemRelative");
            velocityRelative = Flag("bVelocityRelative");
            if (placed)
            {
                limit = Integer("ParticlesMax", 0);
                emitting = Flag("bEmit", true) && !Flag("bStartDisabled");
                ToggleOnTrigger = Flag("bEnableTrigger");
            }
            if (campaignSpell)
            {
                credit = Number("EmissionResidue");
                campaignRandom = new System.Random(GetInstanceID());
                nextParticleSeed = unchecked((uint)GetInstanceID());
            }
            if (placed || campaignSpell)
            {
                alphaDelay = Mathf.Max(0, Number("AlphaDelay"));
                colorDelay = Mathf.Max(0, Number("ColorDelay"));
                sizeDelay = Mathf.Max(0, Number("SizeDelay"));
                alphaGrow = Mathf.Clamp01(Number("AlphaGrowPeriod"));
                sizeGrow = Mathf.Clamp01(Number("SizeGrowPeriod"));
                timedColor = campaignSpell || alphaDelay > 0 || colorDelay > 0 || alphaGrow > 0;
                timedSize = campaignSpell || sizeDelay > 0 || sizeGrow > 0;
            }
            remaining = limit > 0 ? limit : -1;
            var start = Struct("ColorStart", "ColorParams", 8);
            var end = Struct("ColorEnd", "ColorParams", 8);
            var uncolored = new Color32(0, 0, 0, 255);
            colorBase = start == null ? uncolored : ColorPart(start, 0);
            colorRange = start == null ? default : ColorPart(start, 4);
            colorEndBase = end == null ? uncolored : ColorPart(end, 0);
            colorEndRange = end == null ? default : ColorPart(end, 4);
            bool authoredAlpha = placed || proceduralTexture || campaignSpell || bitmapCutout;
            alphaFrom = authoredAlpha ? Param("AlphaStart", 1f) : new Vector2(1f, 0f);
            alphaTo = authoredAlpha ? Param("AlphaEnd") : Vector2.zero;
            timedColor |= proceduralTexture || bitmapCutout;
            int alive = Integer("ParticlesAlive", 0);
            bool readFullRotation = placed || inheritRotation || campaignSpell;
            angles = Rotation("Rotation", readFullRotation, readFullRotation);
            transform.localRotation = Quaternion.Euler(angles);
            if ((placed || campaignSpell) && Option("Physics", 0) == 5 && Flag("bFixedRotationDir"))
                rotationRate = Rotation("RotationRate", true, true);
            var world = GetComponentInParent<MapParticleEffects>(true).MotionWorld;
            motion = new ParticleMotion(world, Vector("Gravity") * Unit, Vector("Attraction"), Number("GravityModifier"),
                Number("Damping"), Number("Elasticity"), Number("Chaos"), Number("ChaosDelay"), Number("ChaosTargetFPS"),
                unchecked((uint)(actor?.SerialOffset ?? GetInstanceID())));
            if (!motion.HasForces && primitive != 2) motion = null;
            manualSimulation = campaignSpell || motion != null;
            motion?.BeginStep(transform.position);
            if (primitive == 2)
            {
                dripTime = Param("DripTime");
                liquid = gameObject.AddComponent<LiquidParticleEffect>();
                liquid.Configure(material, AppearanceColor, alive, motion);
                return;
            }
            systemFx = gameObject.AddComponent<ParticleSystem>();
            systemFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = systemFx.main;
            main.playOnAwake = false;
            main.startSize3D = placed || campaignSpell;
            if (manualSimulation)
            {
                // Unity renders these particles while the emitter advances their motion and lifetimes.
                main.simulationSpeed = 0;
                if (motion != null && motion.Chaos != 0 && motion.ChaosDelay > 0) chaosTimers = new Dictionary<uint, float>();
                float peakRate = Mathf.Max(rate.x, rate.x + rate.y);
                float longestLife = Mathf.Max(life.x, life.x + life.y);
                main.maxParticles = Mathf.Max(main.maxParticles, Mathf.CeilToInt(peakRate * longestLife) + 8);
            }
            if (limit > 0) main.maxParticles = limit;
            if (alive > 0) main.maxParticles = alive;
            main.simulationSpace = systemRelative ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            var emission = systemFx.emission;
            emission.enabled = false;
            var shape = systemFx.shape;
            shape.enabled = false;
            var renderer = GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            if (primitive == 0)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = 1f;
            }
            var color = systemFx.colorOverLifetime;
            color.enabled = !timedColor;
            Color endColor = colorEndBase;
            Color startColor = colorBase;
            var relative = new Color(startColor.r > 0 ? endColor.r / startColor.r : 0,
                startColor.g > 0 ? endColor.g / startColor.g : 0,
                startColor.b > 0 ? endColor.b / startColor.b : 0);
            Gradient Gradient(float startAlpha, float endAlpha)
            {
                var gradient = new Gradient();
                gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(relative, 1) },
                    new[] { new GradientAlphaKey(Mathf.Clamp01(startAlpha), 0), new GradientAlphaKey(Mathf.Clamp01(endAlpha), 1) });
                return gradient;
            }
            var startGradient = Gradient(alphaFrom.x, alphaTo.x);
            color.color = alphaFrom.y == 0f && alphaTo.y == 0f ? new ParticleSystem.MinMaxGradient(startGradient) :
                new ParticleSystem.MinMaxGradient(startGradient, Gradient(alphaFrom.x + alphaFrom.y, alphaTo.x + alphaTo.y));
            var sizes = systemFx.sizeOverLifetime;
            sizes.enabled = !timedSize;
            sizes.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, endScale.x),
                AnimationCurve.Linear(0, 1, 1, endScale.x + endScale.y));
            Vector3 Rotation(string name, bool inherit, bool full)
            {
                const float degrees = 360f / 65536f;
                foreach (var source in Sources())
                {
                    if (TaggedDefaults.TryRotator(source.package, source.entry, name, out int pitch, out int yaw, out int roll))
                        return new Vector3(-pitch * degrees, yaw * degrees, full ? -roll * degrees : 0f);
                    if (!inherit) break;
                }
                return Vector3.zero;
            }
            systemFx.Play();
        }

        internal void SetSourceSize(float sourceWidth, float sourceHeight, float sourceDepth)
        {
            width.x=sourceWidth/Unit;
            height.x=sourceHeight/Unit;
            depth.x=sourceDepth/Unit;
        }

        internal void ScaleEmissionRateBase(float factor) => rate.x *= factor;

        internal void SetEmissionRateBase(float value) => rate.x = value;

        private (float rate, float width, float height, float depth, float size, float length)? eyeGlowBases;

        internal void SetBasiliskEyeGlow(float scale)
        {
            eyeGlowBases ??= (rate.x, width.x, height.x, depth.x, size.x, length.x);
            var authored = eyeGlowBases.Value;
            rate.x = authored.rate * scale / 10f;
            width.x = authored.width * scale / 4f;
            height.x = authored.height * scale / 4f;
            depth.x = authored.depth * scale / 4f;
            size.x = authored.size * scale;
            length.x = authored.length * scale;
        }

        internal void SetDuelImpact(float lifetime, float scale)
        {
            life.x = lifetime;
            if (scale != 1f) ScaleParticleBases(scale, affectMotion: true);
        }

        internal void SetSwordScale(float scale, bool charge) => ScaleParticleBases(scale, charge);

        private void ScaleParticleBases(float scale, bool affectMotion)
        {
            swordBases ??= (rate.x, width.x, height.x, depth.x, size.x, length.x, spreadX.x, spreadY.x, spin.x);
            var authored = swordBases.Value;
            rate.x = authored.rate * scale;
            width.x = authored.width * scale;
            height.x = authored.height * scale;
            depth.x = authored.depth * scale;
            size.x = authored.size * scale;
            length.x = authored.length * scale;
            if (systemFx)
            {
                var main = systemFx.main;
                main.startSize3D = true;
            }
            if (!affectMotion) return;
            spreadX.x = authored.spreadX * scale;
            spreadY.x = authored.spreadY * scale;
            spin.x = authored.spin * scale;
        }

        internal void Shutdown() { remaining=0; }

        // bSteadyState emitters keep emitting while live particles are capped by
        // ParticlesMax. The finite remaining counter is for one-shot spawns.
        internal void SetContinuous() { remaining = -1; }

        internal void SetEmission(bool value)
        {
            if (value && !emitting) credit = 0f;
            emitting = value;
        }

        [Serializable]
        internal sealed class PlacedState
        {
            public Vector3 position, angles;
            public Quaternion rotation;
            public bool emitting;
            public int remaining;
            public float credit;
        }

        internal PlacedState CapturePlaced() => new PlacedState
        {
            position = transform.localPosition, rotation = transform.localRotation, angles = angles,
            emitting = emitting, remaining = remaining, credit = credit
        };

        internal void RestorePlaced(PlacedState state)
        {
            transform.SetLocalPositionAndRotation(state.position, state.rotation);
            angles = state.angles;
            emitting = state.emitting;
            remaining = state.remaining;
            credit = state.credit;
        }

        internal void FollowWandTip(Func<Vector3?> endpoint)
        {
            // Override the base dimensions only, as BaseWand does for its default charge effect.
            size.x = length.x = 8f;
            wandTip = endpoint;
        }

        internal void FollowPawn(Transform owner, Vector3 offset, bool clearOnHide)
        {
            pawn = owner;
            pawnOffset = offset;
            followsPawn = true;
            clearWhenHidden = clearOnHide;
            SetEmissionOwner(owner);
        }

        internal void SetEmissionOwner(Transform owner)
        {
            if (!velocityRelative) return;
            emissionOwner = owner;
            // Scripted SetLocation and bone animation do not write the original Actor.Velocity.
            ownerBody = owner ? owner.GetComponent<Rigidbody>() : null;
            ownerController = owner ? owner.GetComponent<CharacterController>() : null;
        }

        private float Sample(Vector2 value) =>
            value.x + (campaignRandom == null ? Random.value : (float)campaignRandom.NextDouble()) * value.y;

        private float Range(float minimum, float maximum) => campaignRandom == null
            ? Random.Range(minimum, maximum)
            : Mathf.Lerp(minimum, maximum, (float)campaignRandom.NextDouble());

        private static float SeedSample(uint seed, uint channel)
        {
            unchecked
            {
                uint value = seed + channel * 0x9e3779b9u;
                value = (value ^ (value >> 16)) * 0x7feb352du;
                value = (value ^ (value >> 15)) * 0x846ca68bu;
                return ((value ^ (value >> 16)) >> 8) * (1f / 16777216f);
            }
        }

        private static float Sample(Vector2 range, uint seed, uint channel) => range.x + SeedSample(seed, channel) * range.y;

        private static float Transition(float age, float start, float duration) =>
            duration > 0 ? Mathf.Clamp01((age - start) / duration) : 0;

        private static float Growth(float age, float lifetime, float growFraction) =>
            growFraction > 0 ? Mathf.Clamp01(age / (lifetime * growFraction)) : 1;

        private static Color SampleColor(Color32 basis, Color32 range, uint seed, uint channel)
        {
            float fraction = SeedSample(seed, channel);
            return new Color(
                Mathf.Min(255, basis.r + Mathf.RoundToInt(fraction * range.r)) / 255f,
                Mathf.Min(255, basis.g + Mathf.RoundToInt(fraction * range.g)) / 255f,
                Mathf.Min(255, basis.b + Mathf.RoundToInt(fraction * range.b)) / 255f);
        }

        private Color32 AppearanceColor(uint seed, float age, float lifetime)
        {
            var color = Color.Lerp(SampleColor(colorBase, colorRange, seed, 1),
                SampleColor(colorEndBase, colorEndRange, seed, 4), Transition(age, colorDelay, lifetime - colorDelay));
            // The original alpha slope is computed from the delay before the growth phase is applied.
            float alphaDuration = lifetime - alphaDelay;
            float progress = alphaDuration > .001f
                ? Transition(age, Mathf.Max(alphaDelay, lifetime * alphaGrow), alphaDuration) : 0;
            float alpha = Mathf.Lerp(Sample(alphaFrom, seed, 7), Sample(alphaTo, seed, 8),
                progress);
            color.a = Mathf.Clamp01(alpha * Growth(age, lifetime, alphaGrow));
            return color;
        }

        private Vector3 AppearanceSize(uint seed, float age, float lifetime)
        {
            float progress = campaignSpell ? Transition(age, sizeDelay, lifetime - sizeDelay) :
                lifetime > .01f ? Transition(age, Mathf.Max(sizeDelay, lifetime * sizeGrow), lifetime) : 0;
            float scale = Mathf.Lerp(1, Sample(endScale, seed, 11), progress);
            return new Vector3(Sample(size, seed, 9), Sample(length, seed, 9), size.x) *
                (Unit * scale * Growth(age, lifetime, sizeGrow));
        }

        private void UpdateParticles(float elapsed = 0)
        {
            if (!(timedColor || timedSize || manualSimulation) || systemFx.particleCount == 0) return;
            if (particleBuffer == null || particleBuffer.Length < systemFx.particleCount)
                particleBuffer = new ParticleSystem.Particle[Mathf.NextPowerOfTwo(systemFx.particleCount)];
            int count = systemFx.GetParticles(particleBuffer);
            int live = 0;
            motion?.BeginStep(transform.position);
            for (int i = 0; i < count; i++)
            {
                var particle = particleBuffer[i];
                if (manualSimulation)
                {
                    particle.remainingLifetime -= elapsed;
                    if (particle.remainingLifetime <= 0)
                    {
                        chaosTimers?.Remove(particle.randomSeed);
                        continue;
                    }
                    if (motion == null) particle.position += particle.velocity * elapsed;
                    else
                    {
                        float timer = 0;
                        chaosTimers?.TryGetValue(particle.randomSeed, out timer);
                        Vector3 position = systemRelative ? transform.TransformPoint(particle.position) : particle.position;
                        Vector3 velocity = systemRelative ? transform.TransformDirection(particle.velocity) : particle.velocity;
                        motion.Step(ref position, ref velocity, ref timer, elapsed, Time.unscaledDeltaTime);
                        if (chaosTimers != null) chaosTimers[particle.randomSeed] = timer;
                        particle.position = systemRelative ? transform.InverseTransformPoint(position) : position;
                        particle.velocity = systemRelative ? transform.InverseTransformDirection(velocity) : velocity;
                    }
                    if (!campaignSpell) particle.rotation += particle.angularVelocity * elapsed;
                }
                float lifetime = particle.startLifetime;
                float age = lifetime - particle.remainingLifetime;
                if (timedColor) particle.startColor = AppearanceColor(particle.randomSeed, age, lifetime);
                if (timedSize)
                {
                    var dimensions = AppearanceSize(particle.randomSeed, age, lifetime);
                    if (campaignSpell)
                    {
                        // A shared negative scale flips both native billboard axes.
                        bool inverted = dimensions.x < 0f;
                        if (inverted) dimensions = -dimensions;
                        particle.rotation = particle.angularVelocity * age + (inverted ? 180f : 0f);
                    }
                    particle.startSize3D = dimensions;
                }
                particleBuffer[live++] = particle;
            }
            systemFx.SetParticles(particleBuffer, live);
        }

        internal int ReadParticles(ParticleSystem.Particle[] buffer) =>
            liquid ? liquid.ReadParticles(buffer) : systemFx.GetParticles(buffer);

        private void Update()
        {
            if (rotationRate != Vector3.zero)
            {
                angles += rotationRate * Time.deltaTime;
                angles = new Vector3(angles.x % 360f, angles.y % 360f, angles.z % 360f);
                transform.localRotation = Quaternion.Euler(angles);
            }
        }

        private void LateUpdate()
        {
            if (wandTip != null && Emitting)
            {
                // The wand's animated socket has been updated by CutsceneBoneAnimation.
                if (wandTip() is Vector3 endpoint) transform.position = endpoint;
                else Shutdown();
            }
            bool canEmit = true;
            if (followsPawn)
            {
                if (!pawn) Shutdown();
                else if (!pawn.gameObject.activeInHierarchy)
                {
                    if (clearWhenHidden && pawnWasActive)
                    {
                        if (liquid) liquid.Clear();
                        else systemFx.Clear();
                        chaosTimers?.Clear();
                    }
                    pawnWasActive = false;
                    canEmit = false;
                }
                else
                {
                    pawnWasActive = true;
                    // PHYS_Trailer follows translation and keeps the emitter's authored direction.
                    transform.position = pawn.position + pawnOffset;
                }
            }
            if (liquid) liquid.Step(Time.deltaTime, Time.unscaledDeltaTime);
            else if (!manualSimulation) UpdateParticles();
            else if (Time.deltaTime > 0) UpdateParticles(Time.deltaTime);
            if (canEmit) Emit();
        }

        private void Emit()
        {
            if (remaining == 0)
            {
                if (!placed && LiveCount == 0) Destroy(gameObject);
                return;
            }
            if (!emitting) return;
            credit += Mathf.Max(0, Sample(rate)) * Time.deltaTime;
            int count = Mathf.FloorToInt(credit);
            if (remaining > 0) { count = Mathf.Min(remaining,count); remaining -= count; }
            credit -= count;
            Vector3 inherited = count > 0 && velocityRelative ? EmissionOwnerVelocity : Vector3.zero;
            Vector3 inheritedInSpace = systemRelative ? transform.InverseTransformDirection(inherited) : inherited;
            for (int i = 0; i < count; i++)
            {
                var offset = new Vector3(Range(-.5f, .5f) * Sample(width),
                    Range(-.5f, .5f) * Sample(height), Range(-.5f, .5f) * Sample(depth));
                var rotation = Quaternion.Euler(Range(-1f, 1f) * Sample(spreadY),
                    Range(-1f, 1f) * Sample(spreadX), 0);
                if (liquid)
                {
                    uint seed = NextSeed();
                    Vector3 velocity = transform.TransformDirection(rotation * Vector3.forward) * (Sample(speed) * Unit) + inherited;
                    Vector2 dimensions = new Vector2(Sample(size, seed, 9), Sample(length, seed, 9)) * Unit;
                    liquid.Emit(transform.TransformPoint(offset * Unit), velocity, Sample(life), dimensions, Sample(dripTime, seed, 12), seed);
                    continue;
                }
                var settings = new ParticleSystem.EmitParams {
                    position = systemRelative ? offset * Unit : transform.TransformPoint(offset * Unit),
                    velocity = (systemRelative ? rotation * Vector3.forward : transform.TransformDirection(rotation * Vector3.forward)) *
                        (Sample(speed) * Unit) + inheritedInSpace,
                    startLifetime = Sample(life),
                    angularVelocity = Sample(spin) * Mathf.Rad2Deg
                };
                if (!campaignSpell)
                    settings.startColor = new Color32((byte)Mathf.Min(255, colorBase.r + Random.value * colorRange.r),
                        (byte)Mathf.Min(255, colorBase.g + Random.value * colorRange.g),
                        (byte)Mathf.Min(255, colorBase.b + Random.value * colorRange.b), 255);
                if (timedColor || timedSize || motion != null)
                {
                    settings.randomSeed = NextSeed();
                    if (timedColor) settings.startColor = AppearanceColor(nextParticleSeed, 0, settings.startLifetime);
                }
                if (timedSize) settings.startSize3D = AppearanceSize(nextParticleSeed, 0, settings.startLifetime);
                else if (placed || swordBases.HasValue) settings.startSize3D = new Vector3(Sample(size), Sample(length), size.x) * Unit;
                else settings.startSize = Sample(size) * Unit;
                systemFx.Emit(settings, 1);
            }
        }

        private uint NextSeed()
        {
            if (++nextParticleSeed == 0) nextParticleSeed = 1;
            return nextParticleSeed;
        }
    }
}
