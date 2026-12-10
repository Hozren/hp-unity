using System;
using System.IO;
using Hp2.Geometry;
using Hp2.Packages;
using Hp2.Music;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class SpellCursorFx : MonoBehaviour
    {
        private ParticleSystem particles;
        private Material material;
        private Texture2D texture;
        private bool active;
        private string logged;
        private const float Unit = ParticleMotion.Unit;
        private const float WandLife = 2f;
        private const int LockLimit = 30;
        private static readonly Vector3 SeekingSource = Vector3.one * (10f * Unit);
        private static readonly Quaternion DefaultWandRotation = Quaternion.Euler(-16640f * (360f / 65536f), 0f, 0f);

        private struct Spark
        {
            internal Vector3 Position, Velocity;
            internal float Size;
            internal Color Start, End;
            internal float Age, Spin;
        }

        private readonly Spark[] sparks = new Spark[LockLimit];
        private readonly ParticleSystem.Particle[] billboards = new ParticleSystem.Particle[LockLimit];
        private readonly System.Random wandRandom = new System.Random();
        private readonly ParticleMotion wandMotion = new ParticleMotion(null, Vector3.zero,
            new Vector3(10f, 0f, 10f), 0, 0, 0, 0, 0, 0, 1);
        private ParticleSystem wandParticles;
        private Material wandMaterial;
        private Vector3 lastWandEmission, wandSourceSize;
        private Quaternion wandRotation = DefaultWandRotation;
        private int liveSparks;
        private float emissionResidue, elapsedSinceEmission;
        private bool wandEmitting, wandLocked;
        private Color wandStart, wandEnd;
        private MapSoundEffects sounds;
        private AudioSource aimCue, aimLoop, lockCue, lockLoop;

        internal static SpellCursorFx Create(Transform parent, string gameData, MapSoundEffects sounds, Transform caster)
        {
            var host = new GameObject("Spell cursor");
            host.transform.SetParent(parent, false);
            var fx = host.AddComponent<SpellCursorFx>();
            fx.Build(gameData);
            fx.sounds = sounds;
            if (caster) fx.lastWandEmission = host.transform.position = caster.position;
            if (sounds && caster)
            {
                fx.aimCue = NewVoice(caster);
                fx.aimLoop = NewVoice(caster);
                fx.lockCue = NewVoice(host.transform);
                fx.lockLoop = NewVoice(host.transform);
            }
            return fx;
        }

        private void Build(string gameData)
        {
            try
            {
                var package = UnrealPackage.Open(Path.Combine(gameData, "Textures", "HP_FX.utx"));
                var images = new SurfaceTextures(package);
                int index = Array.FindIndex(package.Exports, e => string.Equals(e.Name, "Sparkle_1", StringComparison.OrdinalIgnoreCase));
                var image = images.Read(index + 1, true);
                texture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false) { name = "SpellCursor Sparkle_1" };
                texture.LoadRawTextureData(image.Rgba);
                texture.Apply(false, true);
                material = new Material(Resources.Load<Shader>("Hp2Particle")) { mainTexture = texture };
            }
            catch (Exception error) { Debug.LogWarning("Spell cursor texture: " + error.Message); return; }

            var sword = new GameObject("Sword sight sparkles");
            sword.transform.SetParent(transform, false);
            particles = sword.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 30;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.2f, .4f);
            main.startSize = new ParticleSystem.MinMaxCurve(.10f, .36f);
            main.startSpeed = 0f;
            main.startColor = new Color(1f, .85f, .2f, 1f);
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .03f;
            var emission = particles.emission;
            emission.rateOverTime = 20f;
            var colors = particles.colorOverLifetime;
            colors.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(new Color(1f, .85f, .2f), 0f), new GradientColorKey(new Color(1f, .85f, .2f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            colors.color = gradient;
            var view = particles.GetComponent<ParticleSystemRenderer>();
            if (material) view.sharedMaterial = material;
            view.renderMode = ParticleSystemRenderMode.Billboard;
            BuildWandParticles();
        }

        private void BuildWandParticles()
        {
            var host = new GameObject("Wand sight sparkles");
            host.transform.SetParent(transform, false);
            wandMaterial = new Material(material);
            wandMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            wandMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcColor);
            wandMaterial.SetFloat("_PremultiplyRgb", 1f);
            wandParticles = host.AddComponent<ParticleSystem>();
            wandParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = wandParticles.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.simulationSpeed = 0;
            main.maxParticles = LockLimit;
            main.startSize3D = true;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = wandParticles.emission;
            emission.enabled = false;
            var shape = wandParticles.shape;
            shape.enabled = false;
            var renderer = wandParticles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = wandMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            wandParticles.Play();
        }

        private static AudioSource NewVoice(Transform anchor)
        {
            var source = anchor.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.maxDistance = 1600f * Unit;
            return source;
        }

        internal void StartAimAudio()
        {
            if (!sounds || !aimCue) return;
            sounds.PlayControlled(aimCue, "Magic_sfx.Spell_aim", 1f, 1f, false);
            sounds.PlayLoop(aimLoop, "Magic_sfx.spell_loop_nl");
        }

        internal void StopAimAudio()
        {
            if (aimLoop) aimLoop.Stop();
        }

        internal void Seek(Vector3 position, bool surface)
        {
            bool changed = !wandEmitting || wandLocked;
            if (wandLocked && lockLoop) lockLoop.Stop();
            SetWand(position, SeekingSource, surface ? Color.yellow : Color.red, Color.yellow, false, changed);
        }

        internal void Lock(Vector3 position, Quaternion rotation, Vector3 sourceSize, bool acquisition, bool changed)
        {
            if (changed) wandRotation = rotation;
            SetWand(position, sourceSize, acquisition ? Color.magenta : Color.yellow, Color.magenta, true, changed);
            if (!changed || !sounds || !lockCue) return;
            sounds.PlayControlled(lockCue, "Magic_sfx.spell_target_nl3", 1f, 1f, false);
            sounds.PlayLoop(lockLoop, "Magic_sfx.spell_targetloop");
        }

        private void SetWand(Vector3 position, Vector3 sourceSize, Color start, Color end, bool locked, bool changed)
        {
            // Native EnableEmission resets elapsed time without clearing the particle bank.
            if (!wandEmitting) elapsedSinceEmission = 0f;
            transform.position = position;
            wandSourceSize = sourceSize;
            wandStart = start;
            wandEnd = end;
            wandEmitting = true;
            wandLocked = locked;
            if (changed) Debug.Log($"CURSORFX {(locked ? "lock" : "seek")} at {position.ToString("F2")} rate={(locked ? 60 : 20)}");
        }

        internal void StopWand()
        {
            if (!wandEmitting) return;
            Debug.Log("CURSORFX hidden");
            wandEmitting = wandLocked = false;
            if (lockLoop) lockLoop.Stop();
        }

        internal void StopSword()
        {
            if (!active) return;
            Debug.Log("CURSORFX hidden");
            active = false;
            logged = null;
            particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        internal void ReportWandForVerification()
        {
            string mode = wandEmitting ? (wandLocked ? "lock" : "seek") : "idle";
            Debug.Log($"MECH CURSOR mode={mode} live={liveSparks} origin={transform.position.ToString("F3")} " +
                $"start={ColorUtility.ToHtmlStringRGB(wandStart)} end={ColorUtility.ToHtmlStringRGB(wandEnd)} " +
                $"aimLoop={(aimLoop && aimLoop.isPlaying)} lockLoop={(lockLoop && lockLoop.isPlaying)}");
        }

        private float Sample() => (float)wandRandom.NextDouble();

        private float SignedSample() => Sample() * 2f - 1f;

        private void LateUpdate()
        {
            if (!wandParticles || (!wandEmitting && liveSparks == 0)) return;
            float dt = Time.deltaTime;
            wandMotion.BeginStep(transform.position);

            int survivors = 0;
            for (int i = 0; i < liveSparks; i++)
            {
                var spark = sparks[i];
                if (spark.Age + dt >= WandLife) continue;
                Advance(ref spark, dt);
                sparks[survivors++] = spark;
            }
            liveSparks = survivors;
            if (wandEmitting && dt > 0f) EmitWandSparkles(dt);

            for (int i = 0; i < liveSparks; i++)
            {
                var spark = sparks[i];
                float fraction = spark.Age / WandLife;
                float scale = Mathf.Lerp(1f, -.5f, fraction);
                Color tint = Color.Lerp(spark.Start, spark.End, fraction);
                tint.a = 1f - fraction;
                billboards[i] = new ParticleSystem.Particle
                {
                    position = spark.Position,
                    startSize3D = new Vector3(spark.Size * Mathf.Abs(scale), spark.Size * Mathf.Abs(scale), 1f),
                    rotation = spark.Spin * spark.Age + (scale < 0f ? 180f : 0f),
                    startColor = tint,
                    startLifetime = WandLife,
                    remainingLifetime = WandLife - spark.Age
                };
            }
            wandParticles.SetParticles(billboards, liveSparks);
        }

        private void Advance(ref Spark spark, float elapsed)
        {
            float unusedChaosTimer = 0f;
            wandMotion.Step(ref spark.Position, ref spark.Velocity, ref unusedChaosTimer, elapsed, 0f);
            spark.Age += elapsed;
        }

        private void EmitWandSparkles(float elapsed)
        {
            elapsedSinceEmission += elapsed;
            // Engine.dll random distribution clamps ParticleFX.LOD * 3 to [0.1, 1].
            // The native constructor's LOD of one uses the full authored rate.
            emissionResidue += elapsed * (wandLocked ? 60f : 20f);
            int births = Mathf.FloorToInt(emissionResidue);
            if (births == 0) return;
            emissionResidue -= births;
            int limit = wandLocked ? LockLimit : 10;
            births = Mathf.Min(births, limit);
            int removed = Mathf.Max(0, liveSparks + births - limit);
            if (removed != 0)
            {
                liveSparks -= removed;
                Array.Copy(sparks, removed, sparks, 0, liveSparks);
            }

            for (int i = 0; i < births; i++)
            {
                float travel = Sample();
                var offset = Vector3.Scale(wandSourceSize, new Vector3(SignedSample(), SignedSample(), SignedSample())) * .5f;
                var spread = Quaternion.Euler(2f * SignedSample(), 2f * SignedSample(), 0f);
                float size = ((wandLocked ? 2f : 8f) + Sample() * 10f) * Unit;
                var spark = new Spark
                {
                    Position = Vector3.Lerp(lastWandEmission, transform.position, travel) + wandRotation * offset,
                    Velocity = wandRotation * (spread * Vector3.forward) * (5f * Unit),
                    Size = size,
                    Spin = (1f + Sample() * 20f) * Mathf.Rad2Deg,
                    Start = wandStart,
                    End = wandEnd
                };
                float age = (1f - travel) * elapsedSinceEmission;
                if (age >= WandLife) continue;
                Advance(ref spark, age);
                sparks[liveSparks++] = spark;
            }
            lastWandEmission = transform.position;
            elapsedSinceEmission = 0f;
        }

        internal void SetSword(Vector3 position, bool surface, bool seeking)
        {
            if (!particles) return;
            particles.transform.position = position;
            string mode = seeking ? (surface ? "sword seek contact" : "sword seek air") : (surface ? "sword idle contact" : "sword idle air");
            if (!active || logged != mode)
            {
                logged = mode;
                Debug.Log($"CURSORFX {mode} at {position.ToString("F2")} rate=20");
                var main = particles.main;
                main.maxParticles = 10;
                main.startLifetime = seeking ? 2f : .30f;
                main.startSize = seeking
                    ? new ParticleSystem.MinMaxCurve(8f * .0254f, 18f * .0254f)
                    : 4f * .0254f;
                main.startSpeed = seeking ? 5f * .0254f : 0f;
                main.startColor = surface ? Color.yellow : Color.red;
                var shape = particles.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = Vector3.one * ((seeking ? 10f : 3f) * .0254f);
                var emission = particles.emission;
                emission.rateOverTime = 20f;
                var colors = particles.colorOverLifetime;
                var gradient = new Gradient();
                gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(seeking ? Color.yellow : Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                colors.color = gradient;
            }
            active = true;
            if (!particles.isPlaying) particles.Play(false);
        }

        private void OnDestroy()
        {
            // These two voices are attached to Harry, outside the cursor object's hierarchy.
            if (aimCue) Destroy(aimCue);
            if (aimLoop) Destroy(aimLoop);
            if (wandMaterial) Destroy(wandMaterial);
            if (material) Destroy(material);
            if (texture) Destroy(texture);
        }
    }
}
