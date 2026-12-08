using System;
using System.IO;
using Hp2.Geometry;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class SpellCursorFx : MonoBehaviour
    {
        private ParticleSystem particles;
        private ParticleSystemRenderer view;
        private Material material;
        private Texture2D texture;
        private bool active;
        private bool locked;
        private string logged;

        internal static SpellCursorFx Create(Transform parent, string gameData)
        {
            var host = new GameObject("Spell cursor");
            host.transform.SetParent(parent, false);
            var fx = host.AddComponent<SpellCursorFx>();
            fx.Build(gameData);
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

            particles = gameObject.AddComponent<ParticleSystem>();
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
            view = particles.GetComponent<ParticleSystemRenderer>();
            if (material) view.sharedMaterial = material;
            view.renderMode = ParticleSystemRenderMode.Billboard;
            gameObject.SetActive(false);
        }

        internal void Set(bool aiming, bool isLocked, Vector3 position)
        {
            if (!particles) return;
            if (!aiming)
            {
                if (active) Debug.Log("CURSORFX hidden");
                active = false; locked = false; logged = null;
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            transform.position = position;
            string state = isLocked ? "lock" : "seek";
            if (logged != state)
            {
                logged = state;
                Debug.Log($"CURSORFX {state} at {position.ToString("F2")} rate={(isLocked ? 60 : 20)}");
            }
            bool change = !active || isLocked != locked;
            active = true;
            locked = isLocked;
            if (change)
            {
                var main = particles.main;
                main.maxParticles = locked ? 30 : 10;
                main.startSize = locked ? new ParticleSystem.MinMaxCurve(.05f, .30f) : new ParticleSystem.MinMaxCurve(.10f, .36f);
                var emission = particles.emission;
                emission.rateOverTime = locked ? 60f : 20f;
                var colors = particles.colorOverLifetime;
                var gradient = new Gradient();
                Color color = locked ? new Color(1f, .35f, .95f) : new Color(1f, .85f, .2f);
                gradient.SetKeys(new[] { new GradientColorKey(new Color(1f, .85f, .2f), 0f), new GradientColorKey(color, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                colors.color = gradient;
            }
            if (!particles.isPlaying) particles.Play();
        }

        private void OnDestroy()
        {
            if (material) Destroy(material);
            if (texture) Destroy(texture);
        }
    }
}
