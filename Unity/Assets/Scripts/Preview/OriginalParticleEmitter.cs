using System;
using Hp2.Packages;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Preview
{
    public sealed class OriginalParticleEmitter : MonoBehaviour
    {
        private const float Unit = .0254f;
        private ParticleSystem systemFx;
        private Vector2 rate, width, height, depth, life, speed, size, spin, spreadX, spreadY;
        private Vector2 endScale;
        private int remaining;
        private float credit;
        private Color32 colorBase, colorRange;

        public void Configure(UnrealPackage p, PackageExport cls, int limit, Material material, UnrealPackage engine = null, PackageExport defaults = null)
        {
            Vector2 Param(string name, float inherited = 0)
            {
                byte[] b = null;
                for (var type = cls; type != null; type = type.SuperIndex > 0 ? p.Exports[type.SuperIndex - 1] : null)
                    if (TaggedDefaults.TryStruct(p, type, name, "FloatParams", 0, out b)) break;
                if (b == null && (defaults == null || !TaggedDefaults.TryStruct(engine, defaults, name, "FloatParams", 0, out b)))
                    return new Vector2(inherited, 0);
                return new Vector2(BitConverter.ToSingle(b, 0), BitConverter.ToSingle(b, 4));
            }
            Color32 ColorPart(byte[] b, int offset) => new Color32(b[offset], b[offset + 1], b[offset + 2], 255);
            byte[] ColorParameters(string name)
            {
                for (var type = cls; type != null; type = type.SuperIndex > 0 ? p.Exports[type.SuperIndex - 1] : null)
                    if (TaggedDefaults.TryStruct(p, type, name, "ColorParams", 0, out var value) && value.Length >= 8)
                        return value;
                if (defaults != null && TaggedDefaults.TryStruct(engine, defaults, name, "ColorParams", 0, out var inherited) &&
                    inherited.Length >= 8) return inherited;
                return new byte[8];
            }
            rate = Param("ParticlesPerSec");
            width = Param("SourceWidth");
            height = Param("SourceHeight");
            depth = Param("SourceDepth");
            life = Param("Lifetime");
            speed = Param("Speed");
            size = Param("SizeWidth");
            endScale = Param("SizeEndScale", 1);
            spin = Param("SpinRate");
            spreadX = Param("AngularSpreadWidth", 5);
            spreadY = Param("AngularSpreadHeight", 5);
            remaining = limit > 0 ? limit : -1;
            var start = ColorParameters("ColorStart");
            colorBase = ColorPart(start, 0);
            colorRange = ColorPart(start, 4);
            systemFx = gameObject.AddComponent<ParticleSystem>();
            systemFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = systemFx.main;
            main.playOnAwake = false;
            if (limit > 0) main.maxParticles = limit;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = systemFx.emission;
            emission.enabled = false;
            var shape = systemFx.shape;
            shape.enabled = false;
            var renderer = GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            var color = systemFx.colorOverLifetime;
            color.enabled = true;
            var end = ColorParameters("ColorEnd");
            Color endColor = ColorPart(end, 0);
            Color startColor = colorBase;
            var relative = new Color(startColor.r > 0 ? endColor.r / startColor.r : 0,
                startColor.g > 0 ? endColor.g / startColor.g : 0,
                startColor.b > 0 ? endColor.b / startColor.b : 0);
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(relative, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            color.color = gradient;
            var sizes = systemFx.sizeOverLifetime;
            sizes.enabled = true;
            sizes.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, endScale.x),
                AnimationCurve.Linear(0, 1, 1, endScale.x + endScale.y));
            if (TaggedDefaults.TryFloat(p, cls, "Damping", out var damping))
            {
                var drag = systemFx.limitVelocityOverLifetime;
                drag.enabled = true;
                drag.drag = damping;
            }
            if (TaggedDefaults.TryFloat(p, cls, "GravityModifier", out var gravity))
                main.gravityModifier = gravity;
            if (TaggedDefaults.TryStruct(p, cls, "Rotation", "Rotator", 0, out var rot))
                transform.localRotation = Quaternion.Euler(-BitConverter.ToInt32(rot, 0) * 360f / 65536f,
                    BitConverter.ToInt32(rot, 4) * 360f / 65536f, 0);
            systemFx.Play();
        }

        internal void SetSourceSize(float sourceWidth, float sourceHeight, float sourceDepth)
        {
            width.x=sourceWidth/Unit;
            height.x=sourceHeight/Unit;
            depth.x=sourceDepth/Unit;
        }

        internal void Shutdown() { remaining=0; }

        private static float Sample(Vector2 value) => value.x + Random.value * value.y;

        private void Update()
        {
            if (remaining == 0)
            {
                if (systemFx.particleCount == 0) Destroy(gameObject);
                return;
            }
            credit += Mathf.Max(0, Sample(rate)) * Time.deltaTime;
            int count = Mathf.FloorToInt(credit);
            if (remaining > 0) { count = Mathf.Min(remaining,count); remaining -= count; }
            credit -= count;
            for (int i = 0; i < count; i++)
            {
                var offset = new Vector3(Random.Range(-.5f, .5f) * Sample(width),
                    Random.Range(-.5f, .5f) * Sample(height), Random.Range(-.5f, .5f) * Sample(depth));
                var rotation = Quaternion.Euler(Random.Range(-1f, 1f) * Sample(spreadY),
                    Random.Range(-1f, 1f) * Sample(spreadX), 0);
                var settings = new ParticleSystem.EmitParams {
                    position = transform.TransformPoint(offset * Unit),
                    velocity = transform.TransformDirection(rotation * Vector3.forward) * (Sample(speed) * Unit),
                    startLifetime = Sample(life), startSize = Sample(size) * Unit,
                    angularVelocity = Sample(spin) * Mathf.Rad2Deg,
                    startColor = new Color32((byte)Mathf.Min(255, colorBase.r + Random.value * colorRange.r),
                        (byte)Mathf.Min(255, colorBase.g + Random.value * colorRange.g),
                        (byte)Mathf.Min(255, colorBase.b + Random.value * colorRange.b), 255)
                };
                systemFx.Emit(settings, 1);
            }
        }
    }
}
