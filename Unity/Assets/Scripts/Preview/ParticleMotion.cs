using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class ParticleMotion
    {
        internal const float Unit = .0254f;
        private const float CollisionStep = .06667f;

        internal sealed class World
        {
            private readonly UnrealPackage map;
            private readonly MapSceneContents scene;
            private readonly MapLightSettings settings;
            private readonly PackageExport levelInfo;
            private readonly Dictionary<int, Vector3> gravity = new Dictionary<int, Vector3>();
            internal Collider Geometry { get; }

            internal World(UnrealPackage map, MapSceneContents scene, MapLightSettings settings)
            {
                this.map = map;
                this.scene = scene;
                this.settings = settings;
                levelInfo = Array.Find(map.Exports, e => map.ClassName(e) == "LevelInfo");
                Geometry = scene.transform.Find("Map geometry")?.GetComponent<Collider>();
            }

            internal Vector3 GravityAt(Vector3 position)
            {
                Vector3 origin = scene.transform.InverseTransformPoint(position) / Unit;
                var bsp = scene.Bsp;
                int zone = bsp.FindZone(origin.z, origin.x, origin.y);
                int reference = (uint)zone < bsp.ZoneActors.Length ? bsp.ZoneActors[zone] : 0;
                if (!gravity.TryGetValue(reference, out var value))
                {
                    var actor = reference > 0 && reference <= map.Exports.Length ? map.Exports[reference - 1] : levelInfo;
                    value = actor != null ? settings.Read(actor).ZoneGravity : Vector3.down * (512 * Unit);
                    gravity.Add(reference, value);
                }
                return scene.transform.TransformDirection(value);
            }
        }

        private readonly World world;
        private readonly Vector3 authoredAcceleration;
        private readonly float gravityFactor, elasticity, chaosFps;
        private Vector3 origin;
        private uint random;

        internal Vector3 Acceleration { get; private set; }
        internal Vector3 Attraction { get; }
        internal float Damping { get; }
        internal float Chaos { get; }
        internal float ChaosDelay { get; }
        internal bool HasForces =>
            authoredAcceleration != Vector3.zero || Attraction != Vector3.zero ||
            gravityFactor != 0 || Damping > 0 || elasticity > 0 || Chaos != 0;

        internal ParticleMotion(World world, Vector3 acceleration, Vector3 attraction, float gravity,
            float damping, float elasticity, float chaos, float chaosDelay, float chaosFps, uint seed)
        {
            this.world = world;
            this.elasticity = elasticity;
            this.chaosFps = chaosFps;
            authoredAcceleration = acceleration;
            Acceleration = acceleration;
            Attraction = attraction;
            gravityFactor = gravity;
            Damping = damping;
            Chaos = chaos;
            ChaosDelay = chaosDelay;
            random = seed == 0 ? 1u : seed;
        }

        internal void BeginStep(Vector3 emitter)
        {
            origin = emitter;
            Acceleration = authoredAcceleration;
            if (gravityFactor != 0) Acceleration += world.GravityAt(emitter) * gravityFactor;
        }

        internal void Step(ref Vector3 position, ref Vector3 velocity, ref float chaosTimer, float elapsed, float realElapsed)
        {
            if (elapsed <= 0) return;
            // Original updates only collision/attraction in substeps during a long frame.
            while (elapsed > 0)
            {
                float dt = Attraction != Vector3.zero || elasticity > .0001f ? Mathf.Min(elapsed, CollisionStep) : elapsed;
                Advance(ref position, ref velocity, ref chaosTimer, dt, realElapsed);
                elapsed -= dt;
                realElapsed = 0; // The original frame's chaos scale is consumed by the first substep.
            }
        }

        private void Advance(ref Vector3 position, ref Vector3 velocity, ref float timer, float dt, float realElapsed)
        {
            Vector3 start = position;
            if (Damping > 0)
            {
                float falloff = Mathf.Exp(-Damping * dt);
                Vector3 terminal = Acceleration / Damping;
                Vector3 difference = velocity - terminal;
                position += terminal * dt + difference * ((1 - falloff) / Damping);
                velocity = terminal + difference * falloff;
            }
            else
            {
                position += (velocity + Acceleration * (.5f * dt)) * dt;
                velocity += Acceleration * dt;
            }

            velocity += Vector3.Scale(Attraction, origin - position) * dt;
            timer = Mathf.Max(0, timer - dt);
            if (Chaos != 0 && timer == 0 && realElapsed > 0)
            {
                var direction = new Vector3(SignedSample(), SignedSample(), SignedSample());
                if (direction.sqrMagnitude >= 1e-8f) direction.Normalize();
                velocity += direction * (Chaos * Unit * (chaosFps > 0 ? chaosFps * realElapsed : 1));
                timer = ChaosDelay;
            }

            if (elasticity <= 0 || !world.Geometry) return;
            Vector3 movement = position - start;
            float distance = movement.magnitude;
            if (distance > 0 && world.Geometry.Raycast(new Ray(start, movement / distance), out var hit, distance))
            {
                position = hit.point;
                velocity = Vector3.Reflect(velocity, hit.normal) * elasticity;
            }
        }

        private float SignedSample()
        {
            random ^= random << 13;
            random ^= random >> 17;
            random ^= random << 5;
            return (random >> 8) * (2f / 16777216f) - 1;
        }
    }
}
