using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class SnailTrailPool
    {
        private const float Unit = .0254f;
        private const int SaveVersion = 1;

        internal sealed class Assets
        {
            internal UnrealPackage Package;
            internal PackageExport Mesh;
            internal PlacedModelDefaults.Settings Model;
            internal ActorProperties Lighting;
            internal WorldCharacterModels Characters;
            internal WorldLights Lights;
            internal Quaternion Rotation;
            internal float Scale, Radius, HalfHeight, Duration, ShrinkAfter, SpacingSquared;
            internal int Capacity, Damage;

            internal static Assets Load(UnrealPackage map, Transform root)
            {
                string system = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(map.Path), "../System"));
                var game = UnrealPackage.Open(Path.Combine(system, "hgame.u"));
                var props = UnrealPackage.Open(Path.Combine(system, "HProps.u"));
                if (!new ClassModelCatalog(game, props).TryFind("SnailTrail", out var mesh)) return null;
                PackageExport snail = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name.Equals("orangesnail", StringComparison.OrdinalIgnoreCase));
                PackageExport trail = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name.Equals("SnailTrail", StringComparison.OrdinalIgnoreCase));
                if (snail == null || trail == null ||
                    !TaggedDefaults.TryInt(game, snail, "nMaxTrailSegments", out int capacity) ||
                    !TaggedDefaults.TryInt(game, snail, "nTrailDamage", out int damage) ||
                    !TaggedDefaults.TryFloat(game, snail, "fTrailDuration", out float duration) ||
                    !TaggedDefaults.TryFloat(game, snail, "fTrailShrinkAfter", out float shrink) ||
                    !TaggedDefaults.TryFloat(game, trail, "fStartDrawScale", out float scale) ||
                    !TaggedDefaults.TryFloat(game, trail, "CollisionRadius", out float radius) ||
                    !TaggedDefaults.TryFloat(game, trail, "CollisionHeight", out float height) ||
                    capacity <= 0 || duration <= 0f || scale <= 0f) return null;

                TaggedDefaults.TryRotator(game, trail, "Rotation", out int pitch, out int yaw, out int roll);
                TaggedDefaults.TryBool(game, trail, "bUnlit", out bool unlit);
                const float degrees = 360f / 65536f;
                float spacing = (int)radius * Unit * .8f;
                var engine = UnrealPackage.Open(Path.Combine(system, "Engine.u"));
                return new Assets {
                    Package = props, Mesh = mesh, Model = new PlacedModelDefaults(game, engine).Get("hgame", "SnailTrail"),
                    Lighting = new ActorProperties { Unlit = unlit }, Characters = root.GetComponent<WorldCharacterModels>(),
                    Lights = root.GetComponent<WorldLights>(), Rotation = Quaternion.Euler(-pitch * degrees, yaw * degrees, -roll * degrees),
                    Capacity = Mathf.Min(50, capacity), Damage = damage, Duration = duration, ShrinkAfter = shrink,
                    Scale = scale, Radius = radius * Unit, HalfHeight = height * Unit, SpacingSquared = spacing * spacing
                };
            }
        }

        [Serializable] internal sealed class SavedState
        {
            public int version;
            public bool emitting;
            public int next;
            public Vector3 last;
            public SavedSegment[] segments;
        }

        [Serializable] internal struct SavedSegment
        {
            public int index;
            public Vector3 position;
            public float remaining;
            public bool touching;
        }

        private sealed class Segment
        {
            public Transform Root;
            public Renderer Renderer;
            public float Remaining;
            public bool Touching;
        }

        private readonly Assets assets;
        private readonly Transform map;
        private readonly string owner;
        private readonly Action onTouch;
        private readonly Segment[] pool;
        private bool emitting;
        private Vector3 lastPosition;
        private int next, live, generation;
        private static readonly bool Verify = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;

        internal SnailTrailPool(Assets assets, Transform map, string owner, Action onTouch)
        {
            this.assets = assets;
            this.map = map;
            this.owner = owner;
            this.onTouch = onTouch;
            pool = new Segment[assets.Capacity];
        }

        internal int Damage => assets.Damage;
        internal void Begin() => emitting = true;

        internal void End(string cause = "disabled")
        {
            if (Verify && live > 0) Debug.Log($"Snail {owner} trail disabled; cause={cause} cleared={live}");
            emitting = false;
            generation++;
            foreach (var part in pool)
                if (part != null && part.Remaining > 0f) Hide(part);
        }

        internal void Dispose()
        {
            End("dispose");
            foreach (var part in pool)
            {
                if (part == null) continue;
                if (assets.Lights && part.Renderer) assets.Lights.UnregisterRenderer(part.Renderer);
                if (part.Root) UnityEngine.Object.Destroy(part.Root.gameObject);
            }
        }

        private void Hide(Segment part)
        {
            part.Remaining = 0f;
            part.Touching = false;
            live--;
            if (part.Renderer) part.Renderer.enabled = false;
            if (part.Root) part.Root.gameObject.SetActive(false);
        }

        private Segment GetOrCreate(int index)
        {
            if (pool[index] != null) return pool[index];
            var root = new GameObject($"{owner} SnailTrail {index}").transform;
            root.SetParent(map, false);
            root.rotation = assets.Rotation;
            // Build before applying the class DrawScale, so the cached bind pose does not use a hidden slot.
            var model = CharacterModel.Create(assets.Package, assets.Mesh, root);
            assets.Characters?.DressModel(model, assets.Model, assets.Lighting);
            assets.Lights?.RegisterModel(model, root, assets.Lighting);
            return pool[index] = new Segment { Root = root, Renderer = model.Renderer };
        }

        private void Show(int index, Vector3 position, float remaining, bool touching)
        {
            var part = GetOrCreate(index);
            if (part.Remaining <= 0f) live++;
            part.Remaining = remaining;
            part.Touching = touching;
            part.Root.position = position;
            Present(part);
            part.Root.gameObject.SetActive(true);
            if (part.Renderer) part.Renderer.enabled = true;
        }

        private void Present(Segment part)
        {
            float scale = assets.Scale;
            if (assets.ShrinkAfter < assets.Duration && assets.Duration - part.Remaining >= assets.ShrinkAfter)
                scale *= part.Remaining / (assets.Duration - assets.ShrinkAfter);
            part.Root.localScale = Vector3.one * scale;
        }

        internal void Tick(Vector3 position, float ownerHalfHeight, CharacterController player, bool canDamage)
        {
            float delta = Time.deltaTime;
            if (delta <= 0f) return;

            foreach (var part in pool)
            {
                if (part == null || part.Remaining <= 0f) continue;
                if (part.Remaining <= delta) Hide(part);
                else
                {
                    part.Remaining -= delta;
                    Present(part);
                }
            }

            if (emitting && (position - lastPosition).sqrMagnitude > assets.SpacingSquared)
            {
                if (Verify && live == 0) Debug.Log($"Snail {owner} trail started");
                Show(next, position - Vector3.up * ownerHalfHeight, assets.Duration, pool[next]?.Touching == true);
                lastPosition = position;
                next = (next + 1) % pool.Length;
            }

            bool playerContact = player && player.enabled;
            Vector3 center = playerContact ? player.transform.TransformPoint(player.center) : Vector3.zero;
            float radius = playerContact ? player.radius + assets.Radius : 0f;
            float halfHeight = playerContact ? player.height * .5f + assets.HalfHeight : 0f;
            int started = generation;
            foreach (var part in pool)
            {
                if (part == null || part.Remaining <= 0f) continue;
                var offset = center - part.Root.position;
                bool touching = playerContact && Mathf.Abs(offset.y) <= halfHeight &&
                    offset.x * offset.x + offset.z * offset.z <= radius * radius;
                bool entered = touching && !part.Touching;
                part.Touching = touching;
                if (!entered) continue;
                if (canDamage) onTouch();
                if (generation != started) return;
            }
        }

        internal SavedState Capture()
        {
            var segments = new List<SavedSegment>(live);
            for (int i = 0; i < pool.Length; i++)
            {
                var part = pool[i];
                if (part != null && part.Remaining > 0f)
                    segments.Add(new SavedSegment { index = i, position = part.Root.position, remaining = part.Remaining, touching = part.Touching });
            }
            return new SavedState {
                version = SaveVersion, emitting = emitting, next = next, last = lastPosition, segments = segments.ToArray()
            };
        }

        internal void Restore(SavedState state, bool allowEmission)
        {
            End("restore");
            // A missing inline checkpoint field can deserialize as an empty object.
            if (state?.version != SaveVersion) state = null;
            emitting = allowEmission && (state == null || state.emitting);
            lastPosition = state?.last ?? Vector3.zero;
            next = state == null ? 0 : Mathf.Clamp(state.next, 0, pool.Length - 1);
            if (!allowEmission || state?.segments == null) return;
            foreach (var part in state.segments)
                if ((uint)part.index < (uint)pool.Length && part.remaining > 0f)
                    Show(part.index, part.position, Mathf.Min(assets.Duration, part.remaining), part.touching);
        }
    }
}
