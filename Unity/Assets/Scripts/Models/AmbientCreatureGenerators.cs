using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Dialogue;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Models
{
    internal sealed class AmbientCreatureGenerators : MonoBehaviour
    {
        private sealed class Generator
        {
            public string Name, Tag;
            public CreatureGeneratorData Data;
            public ActorProperties First;
            public int Variants, Previous = -1, Serial;
            public float NextTick, NextTrigger;
            public bool Triggered;
            public readonly List<Creature> Creatures = new List<Creature>();
        }

        private sealed class Creature
        {
            public CharacterModel Model;
            public ActorProperties Next;
            public string Animation;
            public float Expiry, Speed, PauseUntil;
        }

        internal delegate CharacterModel SpawnCreature(string name, CreatureGeneratorData.Variant variant,
            Vector3 position, Quaternion rotation, out string animation, out float speed);

        private readonly Dictionary<string, ActorProperties> points =
            new Dictionary<string, ActorProperties>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Generator> generators = new List<Generator>();
        private CharacterController player;
        private Camera gameplay;
        private CutsceneCamera baseCamera;
        private PawnBumpLines bumps;
        private SpawnCreature spawn;

        internal static void Install(UnrealPackage map, Transform parent, CharacterController player, string gameState,
            MapLightSettings defaults, PawnBumpLines bumps, SpawnCreature spawn)
        {
            if (!player) return;
            AmbientCreatureGenerators result = null;
            var actors = LevelActors.InLevel(map);
            foreach (var actor in actors)
            {
                if (!map.ClassName(actor).Equals("CreatureGenerator", StringComparison.OrdinalIgnoreCase)) continue;
                var props = defaults.Read(actor);
                var data = props.CreatureGenerator;
                if (data == null || !props.PresentIn(gameState) || string.IsNullOrEmpty(data.FirstPoint) || data.Limit <= 0) continue;
                int variants = Array.FindIndex(data.Variants, variant => string.IsNullOrEmpty(variant.Class));
                if (variants == 0) continue;
                if (!result)
                {
                    result = parent.gameObject.AddComponent<AmbientCreatureGenerators>();
                    result.player = player;
                    result.gameplay = player.GetComponentInChildren<Camera>(true);
                    result.bumps = bumps;
                    result.spawn = spawn;
                    foreach (var item in actors)
                        if (map.ClassName(item).Equals("PatrolPoint", StringComparison.OrdinalIgnoreCase))
                            result.points[item.Name] = defaults.Read(item);
                }
                var first = result.Point(data.FirstPoint);
                if (first == null) continue;
                result.generators.Add(new Generator {
                    Name = actor.Name, Tag = props.Tag, Data = data, First = first,
                    Variants = variants < 0 ? data.Variants.Length : variants
                });
            }
        }

        private ActorProperties Point(string name)
        {
            return name != null && points.TryGetValue(name, out var point) ? point : null;
        }

        internal bool Receive(string tag)
        {
            bool handled = false;
            foreach (var generator in generators)
            {
                if (generator.Data.TriggerDelay <= 0f || !string.Equals(tag, generator.Tag, StringComparison.OrdinalIgnoreCase))
                    continue;
                handled = true;
                if (Time.time < generator.NextTrigger) continue;
                generator.Triggered = !generator.Triggered;
                generator.NextTrigger = Time.time + generator.Data.TriggerDelay;
            }
            return handled;
        }

        private void Start() => baseCamera = GetComponent<CutsceneCamera>();

        private void Update()
        {
            if (!player || !gameplay || Time.deltaTime <= 0f) return;
            foreach (var generator in generators)
            {
                foreach (var creature in generator.Creatures) Advance(creature);
                if (Time.time >= generator.NextTick) TickGenerator(generator);
            }
        }

        private bool CameraSees(Vector3 position, int tooFar)
        {
            // BaseCam.CameraCanSeeYou uses the forward half-space, with CreatureGenerator's distance cap.
            var view = baseCamera ? baseCamera.ActiveCamera : gameplay;
            if (!view) view = gameplay;
            float distance = Mathf.Max(0, tooFar) * .0254f;
            return (position - player.transform.position).sqrMagnitude <= distance * distance &&
                Vector3.Dot(position - view.transform.position, view.transform.forward) > 0f;
        }

        private void TickGenerator(Generator generator)
        {
            var data = generator.Data;
            float interval = UnityEngine.Random.Range((float)data.MinimumDelay, Mathf.Max(data.MinimumDelay, data.MaximumDelay));
            generator.NextTick = Time.time + interval;
            for (int i = generator.Creatures.Count - 1; i >= 0; i--)
            {
                var creature = generator.Creatures[i];
                if (creature.Model && (Time.time < creature.Expiry || bumps.IsSpeaking(creature.Model) ||
                    CameraSees(creature.Model.transform.parent.position, data.TooFar))) continue;
                if (creature.Model)
                {
                    bumps.Unregister(creature.Model);
                    GetComponent<WorldLights>()?.UnregisterRenderer(creature.Model.Renderer);
                    Destroy(creature.Model.transform.parent.gameObject);
                }
                generator.Creatures.RemoveAt(i);
            }
            if (generator.Creatures.Count >= Mathf.Min(data.Limit, 20) ||
                (data.TriggerDelay > 0f && !generator.Triggered) || CameraSees(generator.First.Position, data.TooFar)) return;
            if (generator.Creatures.Exists(creature =>
                (creature.Model.transform.parent.position - generator.First.Position).sqrMagnitude < 1f)) return;
            int index = generator.Variants == 1 || generator.Previous < 0 ? UnityEngine.Random.Range(0, generator.Variants) :
                (generator.Previous + UnityEngine.Random.Range(1, generator.Variants)) % generator.Variants;
            generator.Previous = index;
            var selected = data.Variants[index];
            var next = Point(generator.First.NextPatrolName);
            Quaternion rotation = next != null ? Face(generator.First.Position, next.Position, generator.First.Rotation) :
                generator.First.Rotation;
            string name = generator.Name + "_" + selected.Class + "_" + generator.Serial++;
            var model = spawn(name, selected, generator.First.Position, rotation, out var animation, out float speed);
            if (!model) return;
            generator.Creatures.Add(new Creature {
                Model = model, Next = next, Animation = animation, Speed = speed,
                Expiry = Time.time + selected.Lifetime
            });
            Debug.Log($"NPC spawn {generator.Name} {name} class={selected.Class} at={generator.First.Position:F3}");
        }

        private void Advance(Creature creature)
        {
            var model = creature.Model;
            if (!model || creature.Next == null || Time.time < creature.PauseUntil || bumps.IsSpeaking(model)) return;
            var actor = model.transform.parent;
            Vector3 destination = creature.Next.Position;
            Vector3 current = actor.position;
            if (model.UsesGroundMotion)
                model.AdvanceNpcOnGround(destination, creature.Speed * Time.deltaTime);
            else
            {
                actor.rotation = Face(current, destination, actor.rotation);
                actor.position = Vector3.MoveTowards(current, destination, creature.Speed * Time.deltaTime);
            }
            if (!model.IsLoopingSequence(creature.Animation)) model.PlaySequence(creature.Animation, true, tween: .25f);
            Vector3 gap = destination - actor.position;
            if (model.UsesGroundMotion) gap.y = 0f;
            if (gap.sqrMagnitude > .0001f || model.NpcFalling) return;
            float pause = creature.Next.PatrolPause;
            creature.PauseUntil = Time.time + pause;
            var next = Point(creature.Next.NextPatrolName);
            creature.Next = next;
            if (next == null || pause > 0f) model.ResumeIdle();
        }

        private static Quaternion Face(Vector3 from, Vector3 to, Quaternion fallback)
        {
            Vector3 direction = to - from;
            direction.y = 0f;
            return direction.sqrMagnitude > .0001f ? Quaternion.LookRotation(direction) : fallback;
        }
    }
}
