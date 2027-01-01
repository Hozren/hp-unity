using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    // POC for Grandstaircase_hub: Lumos toggles the physical flame fixtures.
    // The map's authored Torch_light actors and candle flame sprites stay the source of truth.
    internal sealed class LumosLightFixtures : MonoBehaviour, IMapCheckpoint
    {
        private const float Unit = .0254f;
        private const float CandleFlameReach = 100f * Unit;
        private const float TorchFlameReach = 100f * Unit;
        private const float FireplaceFlameReach = 100f * Unit;
        private const float TorchLightReach = 150f * Unit;
        private const float DuplicateReach = 2f * Unit;
        private const byte LumosSpell = 4;

        private static readonly HashSet<string> CandleClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CandlesFloorSingleCandle", "CandlesFloorTrippleCandle", "CandlesFloorTrippleCandle_Sepia",
            "CandlesTableSingleCandle", "CandlesTableDoubleCandle", "CandlesWallSingleCandle",
            "CandlesWallTripleCandle", "CandlesPlainCandle"
        };
        private static readonly HashSet<string> CandleFlameClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CandleF", "CandleF_Sepia", "candleflame"
        };
        private static readonly HashSet<string> TorchClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ArmTorch", "ArmTorchWithFire", "ArmTorch_Sepia", "NorrisTorch", "HogFrontTorch", "HogFrontTorch_WithFlame"
        };
        private static readonly HashSet<string> SconceClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "wallsconceCh"
        };
        private static readonly HashSet<string> ChandelierClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ChandalierSingleTier", "ChandalierThreeTier"
        };
        private static readonly HashSet<string> TorchSconceFlameClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "TorchFire01", "TorchFire02", "FireHP2", "DeathTorch"
        };
        private static readonly HashSet<string> FireplaceClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "WoodFireplaceLogs"
        };
        private static readonly HashSet<string> FireplaceFlameClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Fire01", "FireHP2_bigtorch1"
        };
        private static readonly HashSet<string> ExcludedMaps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Arena", "Duel01", "Duel02", "Duel03", "Duel04", "Duel05",
            "Duel06", "Duel07", "Duel08", "Duel09", "Duel10"
        };

        internal sealed class VirtualLight : IBspDynamicLight
        {
            public Vector3 Position { get; set; }
            public float Radius { get; set; } = 6f;
            public byte Brightness { get; set; }
            public byte FullBrightness { get; set; } = 96;
            public byte Hue { get; set; } = 32;
            public byte Saturation { get; set; } = 160;
            public float LightRadiusInner { get; set; }
        }

        private sealed class Flame
        {
            public string ActorName, ClassName;
            public Vector3 LocalOffset;
            public GameObject Object;
            public OriginalParticleEmitter Emitter;
            public bool Attached;
        }

        private sealed class Fixture
        {
            public PackageExport Actor;
            public ActorProperties Source, Target;
            public string Name, ClassName;
            public Transform Node;
            public Vector3 CenterLocal;
            public bool InitiallyLit, Lit;
            public readonly List<Flame> Visuals = new List<Flame>();
            public readonly List<Vector3> SpawnOffsets = new List<Vector3>();
            public readonly List<MapTriggerLights.Light> Lights = new List<MapTriggerLights.Light>();
            public VirtualLight Virtual;
            public bool SpawnBuilt;
            public bool SceneLamp;
            public bool Hanging;
        }

        [Serializable]
        private sealed class Saved
        {
            public string[] names;
            public bool[] lit;
        }

        private readonly List<Fixture> fixtures = new List<Fixture>();
        private readonly List<(PackageExport Actor, Fixture Fixture)> targetActors =
            new List<(PackageExport Actor, Fixture Fixture)>();
        private readonly List<VirtualLight> virtualLights = new List<VirtualLight>();
        private readonly Dictionary<string, Vector3[]> learnedOffsets = new Dictionary<string, Vector3[]>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Fixture> byName = new Dictionary<string, Fixture>(StringComparer.OrdinalIgnoreCase);
        private Transform root;
        private GameObject candleTemplate;
        private MapParticleEffects particles;
        private bool blueTorchMap;
        private static readonly bool Verify = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
        private static readonly bool Probe = Environment.GetEnvironmentVariable("HP2_LUMOS_PROBE") == "1";
        private static readonly bool ToggleProbe = Environment.GetEnvironmentVariable("HP2_LUMOS_TOGGLE_PROBE") == "1";
        internal IReadOnlyList<VirtualLight> VirtualLights => virtualLights;
        // These electric fixtures light the enhanced field, without creating
        // a flame sprite, a spell target or a legacy engine light.
        private readonly HashSet<string> masonryFires = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Vector3> fixedLamps = new List<Vector3>();
        internal int Count => fixtures.Count + fixedLamps.Count;
        private static bool FixedLamp(string type) =>
            type.Equals("LampWall",StringComparison.OrdinalIgnoreCase) ||
            type.Equals("tablelamp",StringComparison.OrdinalIgnoreCase);
        internal int LightingRevision { get; private set; }
        internal bool IsLit(string actor) => !byName.TryGetValue(actor,out var f) || f.Lit;

        internal Vector3 FixtureCenter(int index)
        {
            if (index>=fixtures.Count) return root.TransformPoint(fixedLamps[index-fixtures.Count]);
            var f = fixtures[index];
            return f.Node ? f.Node.TransformPoint(f.CenterLocal) :
                root.TransformPoint(f.Source.Position + f.Source.Rotation * f.CenterLocal);
        }

        internal bool TryFlame(int index, out Vector3 center, out float reach)
        {
            if (index>=fixtures.Count)
            {
                center=FixtureCenter(index);
                reach=9;
                return true;
            }
            var f = fixtures[index];
            center = default;
            reach = 0;
            if (f.SceneLamp || !f.Lit || (f.Node && !f.Node.gameObject.activeInHierarchy)) return false;
            center = FixtureCenter(index);
            if (f.Hanging)
            {
                // A bowl may have two sprites. Use one source above its rim.
                center += Vector3.up*.38f;
                reach = 14;
                return true;
            }
            reach = FireplaceClasses.Contains(f.ClassName) ? 16 :
                ChandelierClasses.Contains(f.ClassName) ? 19 :
                TorchClasses.Contains(f.ClassName) || SconceClasses.Contains(f.ClassName) ? 14 :
                f.SpawnOffsets.Count > 1 ? 13 : 11;
            return true;
        }

        private void Start()
        {
            if (Probe)
            {
                ReportForVerification();
                Application.Quit(0);
            }
            else if (ToggleProbe) RunToggleProbe();
        }

        private void RunToggleProbe()
        {
            var original = new bool[fixtures.Count];
            for (int i = 0; i < original.Length; i++) original[i] = fixtures[i].Lit;
            int failures = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < fixtures.Count; i++)
                    SetState(fixtures[i], pass == 0 ? !original[i] : original[i]);
                for (int i = 0; i < fixtures.Count; i++)
                {
                    var fixture = fixtures[i];
                    bool expected = pass == 0 ? !original[i] : original[i];
                    bool ok = fixture.Lit == expected;
                    int active = 0;
                    foreach (var visual in fixture.Visuals)
                        if (visual.Object && visual.Object.activeInHierarchy &&
                            (!visual.Emitter || visual.Emitter.Emitting)) active++;
                    // LampEntrance emits from the glass shader, without particles.
                    if (fixture.SceneLamp && fixture.Visuals.Count==0)
                        ok &= fixture.Node && fixture.Node.gameObject.activeInHierarchy && IsLit(fixture.Name)==expected;
                    else if (expected ? active == 0 : active != 0) ok = false;
                    foreach (var light in fixture.Lights)
                        if (light.Brightness != (expected ? light.Full : (byte)0)) ok = false;
                    if (fixture.Virtual != null &&
                        fixture.Virtual.Brightness != (expected ? fixture.Virtual.FullBrightness : (byte)0)) ok = false;
                    if (ok) continue;
                    failures++;
                    if (failures <= 8)
                        Debug.LogWarning($"LUMOSFIX TOGGLEPROBE FAIL name={fixture.Name} class={fixture.ClassName} " +
                            $"pass={pass} expected={(expected ? 1 : 0)} lit={(fixture.Lit ? 1 : 0)} active={active} " +
                            $"flames={fixture.Visuals.Count} lights={fixture.Lights.Count}");
                }
            }
            Debug.Log($"LUMOSFIX TOGGLEPROBE map={System.IO.Path.GetFileNameWithoutExtension(root.name)} " +
                $"fixtures={fixtures.Count} failures={failures}");
            Application.Quit(failures == 0 ? 0 : 1);
        }

        internal static bool CanInstall(UnrealPackage map)
        {
            // Duel maps also need a render-only registry.
            foreach (var actor in LevelActors.InLevel(map))
            {
                string type = map.ClassName(actor);
                if (CandleClasses.Contains(type) || TorchClasses.Contains(type) || SconceClasses.Contains(type) ||
                    ChandelierClasses.Contains(type) || FireplaceClasses.Contains(type) ||
                    type.Equals("LampEntrance",StringComparison.OrdinalIgnoreCase) ||
                    type.Equals("hanginglampGS",StringComparison.OrdinalIgnoreCase) || FixedLamp(type)) return true;
            }
            return false;
        }

        private static void AddAttachedFlames(Fixture fixture, ActorProperties source)
        {
            if (source.ParticleAttachments == null) return;
            foreach (var slot in source.ParticleAttachments)
            {
                if (string.IsNullOrEmpty(slot.Effect) ||
                    slot.Effect.IndexOf("fire", StringComparison.OrdinalIgnoreCase) < 0) continue;
                fixture.Visuals.Add(new Flame
                {
                    ClassName = slot.Effect, LocalOffset = slot.Offset, Attached = true
                });
                fixture.InitiallyLit = true;
            }
        }

        internal static LumosLightFixtures Prepare(UnrealPackage map, Transform root, MapTriggerLights triggerLights,
            string stateAtLoad)
        {
            string mapName = System.IO.Path.GetFileNameWithoutExtension(map.Path);
            
            bool Hanging(string type) => type.Equals("hanginglampGS",StringComparison.OrdinalIgnoreCase);
            var settings = new MapLightSettings(map);
            var actors = new List<(PackageExport Actor, string Class, ActorProperties Data)>();
            foreach (var actor in LevelActors.InLevel(map))
            {
                string type = map.ClassName(actor);
                if (!CandleClasses.Contains(type) && !TorchClasses.Contains(type) && !SconceClasses.Contains(type) &&
                    !ChandelierClasses.Contains(type) && !FireplaceClasses.Contains(type) &&
                    !CandleFlameClasses.Contains(type) && !TorchSconceFlameClasses.Contains(type) &&
                    !FireplaceFlameClasses.Contains(type) && type != "Torch_light" &&
                    !type.Equals("LampEntrance",StringComparison.OrdinalIgnoreCase) && !Hanging(type) && !FixedLamp(type) &&
                    !actor.Name.StartsWith("FireHP2_bigtorch",StringComparison.OrdinalIgnoreCase)) continue;
                actors.Add((actor, type, settings.Read(actor)));
            }
            if (!actors.Exists(row => CandleClasses.Contains(row.Class) || TorchClasses.Contains(row.Class) ||
                SconceClasses.Contains(row.Class) || ChandelierClasses.Contains(row.Class) ||
                FireplaceClasses.Contains(row.Class) || Hanging(row.Class) || FixedLamp(row.Class) || row.Class.Equals("LampEntrance",StringComparison.OrdinalIgnoreCase))) return null;

            var result = root.gameObject.AddComponent<LumosLightFixtures>();
            result.renderOnly = ExcludedMaps.Contains(mapName);
            result.root = root;
            if (!triggerLights) triggerLights = root.gameObject.AddComponent<MapTriggerLights>();
            result.sceneTriggerLights = triggerLights;
            var torchLights = new List<(PackageExport Actor, ActorProperties Data)>();
            foreach (var row in actors)
            {
                if (FixedLamp(row.Class))
                {
                    if (row.Data.PresentIn(stateAtLoad))
                        result.fixedLamps.Add(row.Data.Position+Vector3.up*.22f);
                    continue;
                }
                if (row.Class == "Torch_light")
                {
                    if (row.Data.LightType > 0 && row.Data.Brightness > 0 && row.Data.Radius > 0f &&
                        row.Data.PresentIn(stateAtLoad)) torchLights.Add((row.Actor, row.Data));
                    continue;
                }
                int kind = CandleClasses.Contains(row.Class) ? 0 : TorchClasses.Contains(row.Class) ? 1 :
                    FireplaceClasses.Contains(row.Class) ? 2 : SconceClasses.Contains(row.Class) ? 3 :
                    ChandelierClasses.Contains(row.Class) ? 4 : Hanging(row.Class) ? 5 : -1;
                if (kind < 0 || !row.Data.PresentIn(stateAtLoad)) continue;
                var fixture = new Fixture
                {
                    Actor = row.Actor, ClassName = row.Class, Name = row.Actor.Name, Source = row.Data,
                    InitiallyLit = false, Hanging = kind==5
                };
                AddAttachedFlames(fixture, row.Data);
                Fixture duplicate = null;
                foreach (var existing in result.fixtures)
                {
                    if (!existing.ClassName.Equals(fixture.ClassName, StringComparison.OrdinalIgnoreCase) ||
                        (existing.Source.Position - fixture.Source.Position).sqrMagnitude >
                        DuplicateReach * DuplicateReach) continue;
                    duplicate = existing;
                    break;
                }
                if (duplicate != null)
                {
                    // Two HProp actors occupy one fixture mesh. They are one physical
                    // source: both names and both sets of attached effects share a state.
                    AddAttachedFlames(duplicate, row.Data);
                    result.targetActors.Add((row.Actor, duplicate));
                    if (Verify) Debug.Log($"LUMOSFIX ALIAS {row.Actor.Name} -> {duplicate.Name}");
                    continue;
                }
                result.fixtures.Add(fixture);
                result.byName[fixture.Name] = fixture;
                result.targetActors.Add((row.Actor, fixture));
            }
            foreach (var row in actors)
            {
                if (CandleClasses.Contains(row.Class) || TorchClasses.Contains(row.Class) ||
                    SconceClasses.Contains(row.Class) || ChandelierClasses.Contains(row.Class) ||
                    FireplaceClasses.Contains(row.Class) || row.Class == "Torch_light" ||
                    !row.Data.PresentIn(stateAtLoad)) continue;
                int kind = CandleFlameClasses.Contains(row.Class) ? 0 :
                    TorchSconceFlameClasses.Contains(row.Class) ? 1 :
                    FireplaceFlameClasses.Contains(row.Class) ? 2 : -1;
                if (kind < 0) continue;
                float reach = kind == 0 ? CandleFlameReach : kind == 1 ? TorchFlameReach : FireplaceFlameReach;
                Fixture nearest = null;
                float best = reach * reach;
                foreach (var candidate in result.fixtures)
                {
                    if ((kind == 0 && !CandleClasses.Contains(candidate.ClassName) &&
                         !ChandelierClasses.Contains(candidate.ClassName)) ||
                        (kind == 1 && !TorchClasses.Contains(candidate.ClassName) &&
                         !SconceClasses.Contains(candidate.ClassName) && !candidate.Hanging) ||
                        (kind == 2 && !FireplaceClasses.Contains(candidate.ClassName))) continue;
                    float distance = (candidate.Source.Position - row.Data.Position).sqrMagnitude;
                    if (distance > best) continue;
                    best = distance;
                    nearest = candidate;
                }
                if (nearest == null)
                {
                    // A BSP bracket has no switchable sconce actor. Require a matching authored light.
                    if (row.Class == "FireHP2" && torchLights.Exists(l => (l.Data.Position-row.Data.Position).sqrMagnitude < .64f))
                    {
                        result.fixedLamps.Add(row.Data.Position + Vector3.up*.24f);
                        result.masonryFires.Add(row.Actor.Name);
                    }
                    continue;
                }
                nearest.Visuals.Add(new Flame
                {
                    ActorName = row.Actor.Name, ClassName = row.Class,
                    LocalOffset = Quaternion.Inverse(nearest.Source.Rotation) * (row.Data.Position - nearest.Source.Position)
                });
                nearest.InitiallyLit = true;
                if (row.Class.Equals("DeathTorch", StringComparison.OrdinalIgnoreCase)) result.blueTorchMap = true;
            }

            foreach (var fixture in result.fixtures)
            {
                if (!result.learnedOffsets.TryGetValue(fixture.ClassName, out var learned) ||
                    fixture.Visuals.Count > learned.Length)
                    if (fixture.Visuals.Count > 0)
                    {
                        learned = new Vector3[fixture.Visuals.Count];
                        for (int i = 0; i < learned.Length; i++) learned[i] = fixture.Visuals[i].LocalOffset;
                        result.learnedOffsets[fixture.ClassName] = learned;
                    }
            }
            foreach (var fixture in result.fixtures)
            {
                if (fixture.Visuals.Count > 0)
                {
                    foreach (var flame in fixture.Visuals) fixture.SpawnOffsets.Add(flame.LocalOffset);
                }
                else if (result.learnedOffsets.TryGetValue(fixture.ClassName, out var learned))
                    fixture.SpawnOffsets.AddRange(learned);
                else if (SconceClasses.Contains(fixture.ClassName) || TorchClasses.Contains(fixture.ClassName))
                    fixture.SpawnOffsets.Add(new Vector3(0f, .55f, 0f));
                else if (ChandelierClasses.Contains(fixture.ClassName))
                    fixture.SpawnOffsets.Add(new Vector3(0f, .50f, 0f));
                else if (fixture.ClassName.Equals("CandlesTableDoubleCandle", StringComparison.OrdinalIgnoreCase))
                {
                    fixture.SpawnOffsets.Add(new Vector3(-.12f, .69f, 0f));
                    fixture.SpawnOffsets.Add(new Vector3(.12f, .69f, 0f));
                }
                else if (fixture.ClassName.Equals("CandlesPlainCandle", StringComparison.OrdinalIgnoreCase))
                    fixture.SpawnOffsets.Add(new Vector3(0f, .50f, 0f));
                else fixture.SpawnOffsets.Add(new Vector3(0f, .80f, 0f));

                Vector3 average = Vector3.zero;
                foreach (var offset in fixture.SpawnOffsets) average += offset;
                fixture.CenterLocal = average / Mathf.Max(1, fixture.SpawnOffsets.Count);
                var target = fixture.Source.CloneLighting();
                target.ProjTarget = true;
                target.CollideActors = true;
                target.InitiallyActive = true;
                target.VulnerableToSpell = LumosSpell;
                target.HitJustFromFront = false;
                target.ReTriggerDelay = 0f;
                target.OnceOnly = false;
                target.Event = null;
                target.CollideType = 0;
                target.CollisionWidth = 0f;
                float horizontal = 0f, vertical = 0f;
                foreach (var offset in fixture.SpawnOffsets)
                {
                    horizontal = Mathf.Max(horizontal, new Vector2(offset.x, offset.z).magnitude);
                    vertical = Mathf.Max(vertical, Mathf.Abs(offset.y - fixture.CenterLocal.y));
                }
                target.CollisionRadius = Mathf.Max(fixture.Source.CollisionRadius, horizontal + .18f, .32f);
                target.CollisionHeight = Mathf.Max(fixture.Source.CollisionHeight, vertical + .25f, .36f);
                fixture.Target = target;
                fixture.Lit = fixture.InitiallyLit;
            }

            if (result.fixedLamps.Count>0) Debug.Log($"HALL fixed lamps={result.fixedLamps.Count}");
            if (!result.renderOnly)
            foreach (var lightRow in torchLights)
            {
                Fixture nearest = null;
                float best = TorchLightReach * TorchLightReach;
                foreach (var candidate in result.fixtures)
                {
                    // A light that was already on next to an unlit prop is ambient map
                    // lighting, not this fixture's fire. Leave its energy untouched.
                    if (!candidate.InitiallyLit || candidate.Hanging) continue;
                    float distance = (candidate.Source.Position - lightRow.Data.Position).sqrMagnitude;
                    if (distance >= best) continue;
                    best = distance;
                    nearest = candidate;
                }
                if (nearest == null || triggerLights.Find(lightRow.Actor) != null) continue;
                nearest.Lights.Add(triggerLights.Control(lightRow.Actor, lightRow.Data.Brightness,
                    nearest.InitiallyLit, lightRow.Data.LightRadiusInner));
            }

            // These are already rendered by SceneLamps. Register only the spell
            // target and checkpoint state, without duplicating legacy lights.
            foreach (var row in actors)
            {
                bool lamp = row.Class.Equals("LampEntrance",StringComparison.OrdinalIgnoreCase);
                if (!lamp && !row.Actor.Name.StartsWith("FireHP2_bigtorch",StringComparison.OrdinalIgnoreCase)) continue;
                if (!row.Data.PresentIn(stateAtLoad)) continue;
                if (result.fixtures.Exists(f => f.Visuals.Exists(v => v.ActorName==row.Actor.Name))) continue;
                var target = row.Data.CloneLighting();
                target.ProjTarget = target.CollideActors = target.InitiallyActive = true;
                target.VulnerableToSpell = LumosSpell;
                target.HitJustFromFront = target.OnceOnly = false;
                target.ReTriggerDelay = target.CollisionWidth = 0;
                target.Event = null;
                target.CollideType = 0;
                target.CollisionHeight = lamp ? .52f : .62f;
                target.CollisionRadius = lamp ? .48f : .65f;
                var fixture = new Fixture { Actor=row.Actor, Source=row.Data, Target=target,
                    Name=row.Actor.Name, ClassName=row.Class, InitiallyLit=true, Lit=true, SceneLamp=true,
                    CenterLocal=lamp ? Vector3.up*.47f : Vector3.zero };
                if (!lamp) fixture.Visuals.Add(new Flame { ActorName=row.Actor.Name, ClassName=row.Class });
                result.fixtures.Add(fixture);
                result.targetActors.Add((row.Actor,fixture));
                result.byName.Add(fixture.Name,fixture);
            }

            foreach (var fixture in result.fixtures)
            {
                if (result.renderOnly || fixture.SceneLamp || fixture.Hanging || fixture.Lights.Count > 0) continue;
                bool fireplace = FireplaceClasses.Contains(fixture.ClassName);
                bool torchOrSconce = TorchClasses.Contains(fixture.ClassName) || SconceClasses.Contains(fixture.ClassName);
                float radius = fireplace ? 8f : torchOrSconce ? 7f : 6f;
                byte fullBrightness = fireplace ? (byte)120 : (byte)96;
                fixture.Virtual = new VirtualLight
                {
                    Position = fixture.Source.Position + fixture.Source.Rotation * fixture.CenterLocal,
                    Radius = radius, FullBrightness = fullBrightness,
                    Hue = 32, Saturation = 160,
                    Brightness = fixture.InitiallyLit ? fullBrightness : (byte)0
                };
                result.virtualLights.Add(fixture.Virtual);
            }
            if (Verify)
            {
                int lit = 0, flames = 0, linked = 0;
                foreach (var fixture in result.fixtures)
                {
                    if (fixture.InitiallyLit) lit++;
                    flames += fixture.Visuals.Count;
                    if (fixture.Lights.Count > 0) linked++;
                }
                Debug.Log($"LUMOSFIX PREPARE map={mapName} fixtures={result.fixtures.Count} lit={lit} flames={flames} " +
                    $"engine_linked={linked} virtual={result.virtualLights.Count} targets={result.targetActors.Count}");
            }
            return result;
        }

        internal void BindVisuals(Transform root, MapParticleEffects particleEffects)
        {
            this.root = root;
            particles = particleEffects;
            var emitterPool = particleEffects
                ? root.GetComponentsInChildren<OriginalParticleEmitter>(true) : Array.Empty<OriginalParticleEmitter>();
            var usedEmitters = new HashSet<OriginalParticleEmitter>();
            foreach (var fixture in fixtures)
            {
                fixture.Node = root.Find(fixture.Name);
                if (fixture.SceneLamp && fixture.Visuals.Count>0 && fixture.Node)
                    fixture.CenterLocal = fixture.Node.InverseTransformVector(Vector3.up*.42f);
                foreach (var flame in fixture.Visuals)
                {
                    if (flame.Attached)
                    {
                        // Pawn torch effects are created by MapParticleEffects without an
                        // actor-owned object. Recover the emitter by effect and authored offset.
                        Vector3 expected = fixture.Source.Position + fixture.Source.Rotation * flame.LocalOffset;
                        OriginalParticleEmitter best = null;
                        float bestDistance = .10f * .10f;
                        foreach (var emitter in emitterPool)
                        {
                            if (!emitter || usedEmitters.Contains(emitter) ||
                                !emitter.name.Equals(flame.ClassName, StringComparison.OrdinalIgnoreCase)) continue;
                            float distance = (root.InverseTransformPoint(emitter.transform.position) - expected).sqrMagnitude;
                            if (distance >= bestDistance) continue;
                            bestDistance = distance;
                            best = emitter;
                        }
                        if (!best) continue;
                        usedEmitters.Add(best);
                        flame.Object = best.gameObject;
                        flame.Emitter = best;
                        continue;
                    }
                    var flameObject = root.Find(flame.ActorName);
                    if (flameObject == null) continue;
                    flame.Object = flameObject.gameObject;
                    flame.Emitter = flame.Object.GetComponent<OriginalParticleEmitter>();
                    if (candleTemplate == null &&
                        (flame.ClassName == "CandleF" || flame.ClassName == "CandleF_Sepia" || flame.ClassName == "candleflame"))
                        candleTemplate = flame.Object;
                }
            }
            // Include the freestanding hearth in the common room and the
            // individual flames attached to switchable fireplace logs.
            foreach (var fire in emitterPool)
            {
                if (!fire) continue;
                if (masonryFires.Contains(fire.name) || fixtures.Exists(f => (TorchClasses.Contains(f.ClassName) || SconceClasses.Contains(f.ClassName) || f.Hanging) &&
                    f.Visuals.Exists(v => v.Emitter==fire && v.ClassName!="DeathTorch")))
                    Hp2.Rendering.SceneLamps.WarmFlame(fire);
                bool hearth = fixtures.Exists(f => FireplaceClasses.Contains(f.ClassName) &&
                    f.Visuals.Exists(v => v.Emitter == fire));
                // Entryhall's common-room grate has one placed emitter and no log actors.
                if (fire.name=="Fire8" && root.GetComponent<Hp2.Rendering.HallSources>()?.EntryHall == true) hearth=true;
                if (hearth || fire.name.StartsWith("FireHP2_bigtorch", StringComparison.OrdinalIgnoreCase))
                    Hp2.Rendering.SceneLamps.For(root).AddFire(fire,hearth);
            }
            if (Verify && fixtures.Count > 0)
            {
                var missing = 0;
                foreach (var fixture in fixtures)
                {
                    if (!fixture.Node) missing++;
                    foreach (var flame in fixture.Visuals) if (!flame.Object) missing++;
                }
                Debug.Log($"LUMOSFIX BIND fixtures={fixtures.Count} missing={missing} candle_template={(candleTemplate ? candleTemplate.name : "none")} " +
                    $"attached_emitters={usedEmitters.Count} fireplace_fx=FireHP2_bigtorch1");
            }
        }

        // Duel fixtures illuminate the arena without becoming spell targets.
        private bool renderOnly;
        internal void RegisterTargets(SpellInteraction spells)
        {
            if (renderOnly) return;
            foreach (var row in targetActors)
            {
                var fixture = row.Fixture;
                if (Verify && fixture.SceneLamp && fixture.Node)
                    Debug.Log($"LUMOSFIX SOURCE {fixture.Name}");
                spells.Register(row.Actor, fixture.Target, now => Toggle(fixture),
                    getPosition: () => fixture.Node ? fixture.Node.TransformPoint(fixture.CenterLocal) :
                        fixture.Source.Position + fixture.Source.Rotation * fixture.CenterLocal,
                    isActive: () => fixture.Node && fixture.Node.gameObject.activeInHierarchy);
            }
        }

        private bool Toggle(Fixture fixture)
        {
            SetState(fixture, !fixture.Lit);
            return true;
        }

        private void SetState(Fixture fixture, bool lit)
        {
            if (fixture.Lit == lit) return;
            if (lit && fixture.SpawnOffsets.Count > 0) EnsureSpawnedFlames(fixture);
            fixture.Lit = lit;
            LightingRevision++;
            foreach (var visual in fixture.Visuals)
            {
                if (!visual.Object) continue;
                if (visual.Emitter)
                {
                    if (!visual.Object.activeSelf) visual.Object.SetActive(true);
                    visual.Emitter.SetEmission(lit);
                }
                else visual.Object.SetActive(lit);
            }
            foreach (var light in fixture.Lights) sceneTriggerLights.SetControlled(light, lit);
            if (fixture.Virtual != null) fixture.Virtual.Brightness = lit ? fixture.Virtual.FullBrightness : (byte)0;
            sceneTriggerLights.NotifyChanged();
            if (Verify)
                Debug.Log($"LUMOSFIX TOGGLE name={fixture.Name} lit={(lit ? 1 : 0)} engine_lights={fixture.Lights.Count} " +
                    $"virtual={(fixture.Virtual != null ? 1 : 0)} flames={fixture.Visuals.Count}");
        }

        private MapTriggerLights sceneTriggerLights;
        private void EnsureSpawnedFlames(Fixture fixture)
        {
            if (fixture.SpawnBuilt) return;
            fixture.SpawnBuilt = true;
            if (fixture.Visuals.Count > 0) return;
            if (!fixture.Node) return;
            bool candleLike = CandleClasses.Contains(fixture.ClassName) || ChandelierClasses.Contains(fixture.ClassName);
            if (!candleLike)
            {
                if (!particles)
                {
                    Debug.LogWarning($"LUMOSFIX no particle factory for {fixture.Name} ({fixture.ClassName})");
                    return;
                }
                string effectName = FireplaceClasses.Contains(fixture.ClassName) ||
                    fixture.ClassName.IndexOf("HogFrontTorch", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "FireHP2_bigtorch1" : "FireHP2";
                if (blueTorchMap && TorchClasses.Contains(fixture.ClassName) &&
                    fixture.ClassName.IndexOf("HogFrontTorch", StringComparison.OrdinalIgnoreCase) < 0)
                    effectName = "DeathTorch";
                for (int i = 0; i < fixture.SpawnOffsets.Count; i++)
                {
                    Vector3 local = root.InverseTransformPoint(fixture.Node.TransformPoint(fixture.SpawnOffsets[i]));
                    var effect = particles.CreateEmitter(effectName, root, local, true);
                    if (!effect) continue;
                    effect.name = "LumosFlame_" + fixture.Name + "_" + i;
                    var particle = effect.GetComponent<OriginalParticleEmitter>();
                    if (particle) particle.SetEmission(true);
                    if (particle && FireplaceClasses.Contains(fixture.ClassName))
                        Hp2.Rendering.SceneLamps.For(root).AddFire(particle,true);
                    if (particle && effectName!="DeathTorch" && (TorchClasses.Contains(fixture.ClassName) || SconceClasses.Contains(fixture.ClassName)))
                        Hp2.Rendering.SceneLamps.WarmFlame(particle);
                    fixture.Visuals.Add(new Flame
                    {
                        ActorName = effect.name, ClassName = effectName, LocalOffset = fixture.SpawnOffsets[i],
                        Object = effect.gameObject, Emitter = particle
                    });
                }
                return;
            }
            if (!candleTemplate)
            {
                Debug.LogWarning($"LUMOSFIX no candle flame template for {fixture.Name} ({fixture.ClassName})");
                return;
            }
            for (int i = 0; i < fixture.SpawnOffsets.Count; i++)
            {
                var template = candleTemplate;
                var clone = Instantiate(template, fixture.Node, false);
                clone.name = "LumosFlame_" + fixture.Name + "_" + i;
                clone.transform.localPosition = fixture.SpawnOffsets[i];
                clone.transform.localRotation = template.transform.localRotation;
                clone.transform.localScale = template.transform.localScale;
                var emitter = clone.GetComponent<OriginalParticleEmitter>();
                if (emitter) emitter.SetEmission(true);
                clone.SetActive(true);
                fixture.Visuals.Add(new Flame
                {
                    ActorName = clone.name, ClassName = template.name, LocalOffset = fixture.SpawnOffsets[i],
                    Object = clone, Emitter = emitter
                });
            }
        }

        internal void ReportForVerification(string prefix = null)
        {
            foreach (var fixture in fixtures)
            {
                if (!string.IsNullOrEmpty(prefix) &&
                    !fixture.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                Vector3 center = fixture.Node ? fixture.Node.TransformPoint(fixture.CenterLocal) :
                    fixture.Source.Position + fixture.Source.Rotation * fixture.CenterLocal;
                int visible = 0;
                foreach (var visual in fixture.Visuals)
                    if (visual.Object && visual.Object.activeInHierarchy &&
                        (!visual.Emitter || visual.Emitter.Emitting)) visible++;
                Debug.Log($"LUMOSFIX STATE name={fixture.Name} class={fixture.ClassName} lit={(fixture.Lit ? 1 : 0)} " +
                    $"initial={(fixture.InitiallyLit ? 1 : 0)} active_flames={visible} flames={fixture.Visuals.Count} " +
                    $"engine_lights={fixture.Lights.Count} virtual={(fixture.Virtual != null ? fixture.Virtual.Brightness : -1)} " +
                    $"center={center.x.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)},{center.y.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)},{center.z.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)}");
            }
        }

        public string CaptureCheckpoint()
        {
            if (fixtures.Count == 0) return null;
            var saved = new Saved { names = new string[fixtures.Count], lit = new bool[fixtures.Count] };
            for (int i = 0; i < fixtures.Count; i++)
            {
                saved.names[i] = fixtures[i].Name;
                saved.lit[i] = fixtures[i].Lit;
            }
            return JsonUtility.ToJson(saved);
        }

        public void RestoreCheckpoint(string data)
        {
            var saved = JsonUtility.FromJson<Saved>(data);
            if (saved?.names == null || saved.lit == null) return;
            for (int i = 0; i < saved.names.Length && i < saved.lit.Length; i++)
                if (byName.TryGetValue(saved.names[i], out var fixture))
                    SetState(fixture, saved.lit[i]);
        }
    }
}
