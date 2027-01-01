using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Geometry;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Models
{
    public sealed class WorldCharacterModels : MonoBehaviour
    {
        private static readonly bool propSolidProbe =
            System.Environment.GetEnvironmentVariable("HP2_PROP_SOLID_PROBE") != null;
        private static readonly string[] beanSkinNames = {
            "skBeanBlueSpotTex0", "skJellybeanTex0", "skBeanBlackTex0", "skBeanPurpleTex0",
            "skBeanRedTex0", "skBeanDarkGreenTex0", "skBeanBogieTex0", "skBlueJellyBeanTex0",
            "skGreenJellyBeanTex0", "skGreenPurpleCheckerBeanTex0", "skSpottedJellyBeanTex0",
            "skRedBlackStripeBeanTex0", "skBeanBrownTex0", "skBeanDkBlueTex0", "skBeanMauveTex0",
            "skBeanOrngeTex0", "skBeanYellowyTex0"
        };
        private readonly Dictionary<UnrealPackage, WorldMaterials> skins = new Dictionary<UnrealPackage, WorldMaterials>();
        private PlacedModelDefaults.SkinReference[] beanSkins;
        internal static int JellybeanSkinCount => beanSkinNames.Length;
        private readonly Dictionary<PlacedModelDefaults.SkinReference, CandleFlameSprites> candleFlames =
            new Dictionary<PlacedModelDefaults.SkinReference, CandleFlameSprites>();
        private readonly List<Material> boardMaterials = new List<Material>();
        private readonly List<Texture2D> boardTextures = new List<Texture2D>();

        private Material SkinMaterial(PlacedModelDefaults.SkinReference skin, uint flags)
        {
            if (!skins.TryGetValue(skin.Package, out var materials))
                skins.Add(skin.Package, materials = new WorldMaterials(skin.Package));
            return materials.MaterialFor(skin.Index, flags);
        }

        internal void DressModel(CharacterModel model, PlacedModelDefaults.Settings settings, ActorProperties properties,
            string beanId = null, int jellybeanSkin = 0)
        {
            var resolved = settings.ResolveSkins(properties);
            // Jellybean's mesh has an empty texture slot. PreBeginPlay applies a colour from HProps.
            if (beanId != null && beanSkins.Length > 0 && !resolved.ContainsKey(-1) && !resolved.ContainsKey(0))
            {
                if (jellybeanSkin > 0 && jellybeanSkin <= beanSkins.Length && beanSkins.Length == JellybeanSkinCount)
                    resolved[-1] = beanSkins[jellybeanSkin - 1];
                else
                {
                    // Existing placements and saves without a sampled colour keep their original skin.
                    uint hash = 2166136261u;
                    foreach (char ch in beanId) hash = unchecked((hash ^ ch) * 16777619u);
                    resolved[-1] = beanSkins[hash % (uint)beanSkins.Length];
                }
            }
            model.ApplySkins(resolved, SkinMaterial, properties.RenderStyle ?? settings.RenderStyle);
            model.DressStudent(resolved);
        }

        private void LoadBeanSkins(UnrealPackage props)
        {
            var references = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < props.Exports.Length; i++)
                if (props.ClassName(props.Exports[i]) == "Texture") references[props.Exports[i].Name] = i + 1;
            var available = new List<PlacedModelDefaults.SkinReference>(beanSkinNames.Length);
            foreach (string skin in beanSkinNames)
                if (references.TryGetValue(skin, out int index))
                    available.Add(new PlacedModelDefaults.SkinReference(props, index));
            beanSkins = available.ToArray();
        }

        private void OnDestroy()
        {
            foreach (var materials in skins.Values) materials.Dispose();
            foreach (var flame in candleFlames.Values) flame.Dispose();
            foreach (var material in boardMaterials) if (material) Destroy(material);
            foreach (var texture in boardTextures) if (texture) Destroy(texture);
            boardMaterials.Clear();
            boardTextures.Clear();
        }

        private static int BlackboardVariant(UnrealPackage map, string actorName)
        {
            string mapName = Path.GetFileNameWithoutExtension(map.Path);
            int actor = 0;
            const string prefix = "Blackboard";
            if (actorName != null && actorName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                int.TryParse(actorName.Substring(prefix.Length), out actor);
            if (mapName.Equals("Grandstaircase_hub", StringComparison.OrdinalIgnoreCase))
                return 1 + (Mathf.Abs(actor) % 4);
            if (mapName.Equals("Adv3DungeonQuest", StringComparison.OrdinalIgnoreCase))
                return 5;
            return 0;
        }

        private void ApplyBlackboardVariant(UnrealPackage map, CharacterModel model, string actorName)
        {
            if (!model || !model.Renderer) return;
            var shared = model.Renderer.sharedMaterials;
            if (shared == null) return;
            bool hasBoardMaterial = false;
            for (int i = 0; i < shared.Length; i++)
            {
                var material = shared[i];
                if (material && material.mainTexture &&
                    material.mainTexture.name.Equals("skBlackboard1Tex0", StringComparison.OrdinalIgnoreCase))
                {
                    hasBoardMaterial = true;
                    break;
                }
            }
            if (!hasBoardMaterial) return;
            int variant = BlackboardVariant(map, actorName);
            if (!BoardTextureOverrides.TryLoad(variant, out var texture)) return;
            for (int i = 0; i < shared.Length; i++)
            {
                var source = shared[i];
                if (!source || !source.mainTexture ||
                    !source.mainTexture.name.Equals("skBlackboard1Tex0", StringComparison.OrdinalIgnoreCase)) continue;
                var material = new Material(source);
                material.mainTexture = texture;
                material.name = source.name + "_board_" + variant;
                shared[i] = material;
                boardMaterials.Add(material);
            }
            model.ShadowSlotsChanged();
            model.Renderer.sharedMaterials=shared;
            boardTextures.Add(texture);
            Debug.Log($"BLACKBOARD {Path.GetFileNameWithoutExtension(map.Path)}/{actorName} variant={variant} " +
                      $"pos={model.Renderer.bounds.center.ToString("F2")} size={model.Renderer.bounds.size.ToString("F2")} " +
                      $"rot={model.transform.eulerAngles.ToString("F1")} fwd={model.transform.forward.ToString("F2")} " +
                      $"right={model.transform.right.ToString("F2")}");
        }

        public static IEnumerator Create(UnrealPackage map, Transform parent, CharacterController player = null,
            string stateAtLoad = null, Action<float> progress = null)
        {
            var system = Path.Combine(Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName, "System");
            var classes = UnrealPackage.Open(Path.Combine(system, "hgame.u"));
            var models = UnrealPackage.Open(Path.Combine(system, "HPModels.u"));
            var props = UnrealPackage.Open(Path.Combine(system, "HProps.u"));
            var engine = UnrealPackage.Open(Path.Combine(system, "Engine.u"));
            var packages = new[] { models, props };
            var defaults = new PlacedModelDefaults(classes, props, models, engine);
            var gameCatalogs = new[] { new ClassModelCatalog(classes, models), new ClassModelCatalog(classes, props) };
            var propCatalogs = new[] { new ClassModelCatalog(props, models), new ClassModelCatalog(props, props) };
            var meshes = new Dictionary<string, PackageExport>(StringComparer.OrdinalIgnoreCase);
            foreach (var package in packages)
                foreach (var export in package.Exports)
                    if (package.ClassName(export) == "SkeletalMesh")
                        meshes[Path.GetFileNameWithoutExtension(package.Path) + "." + export.Name] = export;

            var propertiesByClass = new MapLightSettings(map);
            if (System.Environment.GetEnvironmentVariable("HP2_ACTOR_PROBE") != null)
                foreach (var export in map.Exports)
                    if (export.Name.IndexOf("pnt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        export.Name.IndexOf("housepoint", StringComparison.OrdinalIgnoreCase) >= 0)
                        Debug.Log($"EXPORTPROBE {export.Name} class={map.ClassName(export)} index={export.SerialOffset}");
            var follow = player ? player.GetComponentInChildren<Hp2.Preview.StandardFollowCamera>(true) : null;
            var bindings = parent.gameObject.AddComponent<CutActorRegistry>();
            var sceneModels = parent.gameObject.AddComponent<WorldCharacterModels>();
            sceneModels.LoadBeanSkins(props);
            var bumps = parent.gameObject.AddComponent<Hp2.Dialogue.PawnBumpLines>();
            bumps.Initialize(system, player);
            var sliceClock = System.Diagnostics.Stopwatch.StartNew();
            var levelActors = new List<PackageExport>(LevelActors.InLevel(map));
            bool privet = Path.GetFileNameWithoutExtension(map.Path).Equals("PrivetDr", StringComparison.OrdinalIgnoreCase);
            for (int actorIndex = 0; actorIndex < levelActors.Count; actorIndex++)
            {
                var actor = levelActors[actorIndex];
                if (sliceClock.ElapsedMilliseconds >= 18)
                {
                    progress?.Invoke(actorIndex / (float)Mathf.Max(1, levelActors.Count));
                    yield return null;
                    sliceClock.Restart();
                }
                if (System.Environment.GetEnvironmentVariable("HP2_ACTOR_PROBE") != null &&
                    (actor.Name.IndexOf("pnt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     actor.Name.IndexOf("housepoint", StringComparison.OrdinalIgnoreCase) >= 0))
                    Debug.Log($"LEVELACTOR {actor.Name} classIndex={actor.ClassIndex} class={map.ClassName(actor)}");
                if (actor.ClassIndex >= 0) continue;
            var type = map.Imports[-actor.ClassIndex - 1];
            string origin = map.ObjectName(type.OuterIndex);
                if (System.Environment.GetEnvironmentVariable("HP2_ACTOR_PROBE") != null &&
                    (actor.Name.IndexOf("pnt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     actor.Name.IndexOf("point", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     type.Name.IndexOf("point", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    var probe = ActorProperties.Read(map, actor);
                    Debug.Log($"ACTORPROBE {actor.Name} type={type.Name} outer={origin} " +
                              $"pos={probe.Position.ToString("F2")} rot={probe.Rotation.eulerAngles.ToString("F1")} " +
                              $"mesh={probe.MeshOverride} scale={probe.DrawScale}");
                }
                var catalogs = origin.Equals("HGame", StringComparison.OrdinalIgnoreCase) ? gameCatalogs :
                    origin.Equals("HProps", StringComparison.OrdinalIgnoreCase) ? propCatalogs : null;
                bool candleSprite = type.Name is "CandleF" or "CandleF_Sepia" or "candleflame";
            if (catalogs == null && !candleSprite) continue;
            var properties = ActorProperties.Read(map, actor);
                if (Hp2.Spells.MapBeanPickups.IsBean(type.Name) &&
                    (!float.IsFinite(properties.Position.sqrMagnitude) ||
                     properties.Position.sqrMagnitude > 25_400f * 25_400f ||
                     (properties.InCurrentGameState == false && properties.HasDrawScaleOverride && properties.DrawScale < .001f)))
                {
                    Debug.LogWarning($"Ignoring invalid pickup position for {actor.Name}: {properties.Position}");
                    continue;
                }
            var settings = defaults.Get(origin, type.Name);
            float scale = properties.HasDrawScaleOverride ? properties.DrawScale : settings.DrawScale;
                if (candleSprite)
                {
                    if (scale != 0f && !(properties.HasHiddenOverride ? properties.Hidden : settings.Hidden) &&
                        settings.TrySpriteTexture(properties, out var texture))
                    {
                        if (!sceneModels.candleFlames.TryGetValue(texture, out var flame))
                            sceneModels.candleFlames.Add(texture, flame = new CandleFlameSprites(texture.Package, texture.Index));
                        flame.Place(parent, actor.Name, properties.Position, properties.Rotation, scale);
                    }
                    continue;
                }
            if (settings.PawnStateGate && stateAtLoad != null && !properties.PresentIn(stateAtLoad)) continue;
                // The street doubles as a staging area for the later station sequence.
                if (privet && actor.Name == "Hagrid0") continue;
                string cutName=catalogs[0].CutName(type.Name, actor.Name, properties.CutName);
                // The campaign scripts address the playable pawn as Harry on maps with no placed CutName.
                if (type.Name.Equals("harry", StringComparison.OrdinalIgnoreCase) &&
                    string.IsNullOrEmpty(properties.CutName) &&
                    (string.IsNullOrEmpty(cutName) || cutName.Equals(actor.Name, StringComparison.OrdinalIgnoreCase)))
                    cutName = "Harry";
                bindings.Declare(cutName);
                bool lessonDisplay = type.Name == "SpellLessonShape" || type.Name == "SpellLessonInterpolationPoint";
                bool ectoplasm = type.Name == "Ectoplasma" || type.Name == "EctoplasmaBIG" || type.Name == "Ectoblob";
            if (!ectoplasm && ((!lessonDisplay && (properties.HasHiddenOverride ? properties.Hidden : settings.Hidden)) || scale == 0f)) continue;
                UnrealPackage source = null;
                PackageExport mesh = null;
                if (properties.MeshOverride.HasValue)
                {
                    int reference = properties.MeshOverride.Value;
                    if (reference >= 0) continue;
                    var imported = map.Imports[-reference - 1];
                    string owner = map.ObjectName(imported.OuterIndex);
                    if (!meshes.TryGetValue(owner + "." + imported.Name, out mesh)) continue;
                    source = owner.Equals("HProps", StringComparison.OrdinalIgnoreCase) ? props : models;
                }
                else
                {
                    for (int index = 0; index < catalogs.Length; index++)
                        if (catalogs[index].TryFind(type.Name, out mesh))
                        {
                            source = packages[index];
                            break;
                        }
                }
            if (source == null || mesh == null) continue;
                var placement = new GameObject(actor.Name).transform;
                placement.SetParent(parent, false);
                placement.localPosition = properties.Position;
                placement.localRotation = properties.Rotation;
                placement.localScale = Vector3.one * scale;
                var model = CharacterModel.Create(source, mesh, placement);
                model.AuthoredPlacement = true;
                if (privet && actor.Name == "ron0") model.Renderer.forceRenderingOff = true;
                if (System.Environment.GetEnvironmentVariable("HP2_CREST_PROBE") != null && model.Renderer)
                    foreach (var material in model.Renderer.sharedMaterials)
                        if (material && material.mainTexture &&
                            (material.mainTexture.name.IndexOf("stex", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             material.mainTexture.name.IndexOf("gryff", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             material.mainTexture.name.IndexOf("slyth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             material.mainTexture.name.IndexOf("huff", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             material.mainTexture.name.IndexOf("rave", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             material.name.IndexOf("gryff", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             material.name.IndexOf("slyth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             material.name.IndexOf("huff", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             material.name.IndexOf("rave", StringComparison.OrdinalIgnoreCase) >= 0))
                            Debug.Log($"CREST {actor.Name} mat={material.name} tex={material.mainTexture.name} " +
                                      $"pos={placement.position.ToString("F2")} bounds={model.Renderer.bounds.center.ToString("F2")}/{model.Renderer.bounds.size.ToString("F2")}");
                if (follow) follow.RegisterActor(placement, propertiesByClass.Read(actor));
                sceneModels.DressModel(model, settings, properties,
                    type.Name.Equals("Jellybean", StringComparison.OrdinalIgnoreCase) ? actor.Name : null);
                if (type.Name.Equals("Blackboard1", StringComparison.OrdinalIgnoreCase))
                    sceneModels.ApplyBlackboardVariant(map, model, actor.Name);
                // Bottom-align only where the original engine does (the bAlignBottom rule).
                // Statically placed props and hoverers (ghosts, ectoplasm) keep the map pivot,
                // which is where the map data puts their mesh sole: on the floor or at authored
                // hover height. Forcing alignment for every Pawn lifted lamps off the stairs and
                // sank the hoverers (Verification/StairObjectsAudit).
                bool align = settings.ResolveAlignment(properties, out float halfHeight, out var prePivot);
                // Cauldron collision cylinders define interaction reach. The meshes use the map pivot.
                bool walkingPawn = !settings.UseAuthoredMeshPivot && settings.IsWalkingPawn(properties);
                model.SetPlacement(align && !settings.UseAuthoredMeshPivot, halfHeight, prePivot, walkingPawn);
                if (type.Name.Equals("LampEntrance", StringComparison.OrdinalIgnoreCase))
                    Hp2.Rendering.SceneLamps.For(parent).AddLamp(placement);
                bool ordinaryCharacter = propertiesByClass.IsSubclassOf(map, actor.ClassIndex, "Characters");
                // LightRay, LightRayBig, ChLightRay and SecretLightRays are translucent
                // light-shaft effects, not furniture. An invisible support volume around
                // their meshes stops the player at the lit patch in open corridors.
                bool lightRay = type.Name.IndexOf("LightRay", StringComparison.OrdinalIgnoreCase) >= 0;
                bool hProp = !ordinaryCharacter && !lessonDisplay && !ectoplasm && !lightRay &&
                    propertiesByClass.IsSubclassOf(map, actor.ClassIndex, "HProp");
                // A spinning card can intersect a WalkTo ray and then fly off
                // on collection, leaving the player standing on empty space.
                if (hProp && !settings.WizardCard) model.AddPropSupportSurface(player);
                bool blocksPlayers = properties.BumpBlocksPlayer ?? settings.BumpBlocksPlayer;
                bool collidesActors = properties.BumpCollides ?? settings.BumpCollides;
                float solidRadius = properties.HasCollisionRadiusOverride
                    ? properties.CollisionRadius : settings.CollisionRadius;
                float solidHalfHeight = properties.HasCollisionHeightOverride
                    ? properties.CollisionHeight : settings.CollisionHeight;
                byte solidCollideType = properties.HasCollideTypeOverride
                    ? properties.CollideType : settings.CollideType;
                bool solidProp = hProp && blocksPlayers && collidesActors &&
                    solidRadius > .01f && solidHalfHeight > .01f;
                if (propSolidProbe && propertiesByClass.IsSubclassOf(map, actor.ClassIndex, "HProp"))
                    Debug.Log($"PROPSOLID {actor.Name} type={type.Name} solid={solidProp} " +
                        $"blocks={blocksPlayers} collides={collidesActors} light={lightRay} " +
                        $"r={solidRadius:F3} h={solidHalfHeight:F3} ct={solidCollideType}");
                if (solidProp)
                    AddSolidPropCollider(placement, solidCollideType, solidRadius, solidHalfHeight,
                        properties.CollisionWidth);
                bool characterControlsPosition =
                    propertiesByClass.IsSubclassOf(map, actor.ClassIndex, "Duellist") ||
                    propertiesByClass.IsSubclassOf(map, actor.ClassIndex, "Ectoplasma") ||
                    propertiesByClass.IsSubclassOf(map, actor.ClassIndex, "orangesnail") ||
                    type.Name.Equals("SleepingGoyle", StringComparison.OrdinalIgnoreCase);
                bool scriptedVehicleOrProp = type.Name.ToLowerInvariant() is
                    "fordflying" or "gryf_sword" or "perch" or "fawkesperch";
                byte physics = properties.PhysicsMode ?? settings.PhysicsMode;
                if (ordinaryCharacter && !characterControlsPosition && !scriptedVehicleOrProp &&
                    (properties.CollideWorld ?? settings.CollideWorld) &&
                    !(properties.Static ?? settings.Static) && physics is 1 or 2)
                    model.ConfigureGroundMotion(properties.HasCollisionRadiusOverride ? properties.CollisionRadius : settings.CollisionRadius,
                        falling: physics == 2);
                // Only skeletal pawns get the original ActorShadow; pickups and props do not.
                model.EnableActorShadow = settings.Pawn && model.Bones != null && model.Bones.Length >= 10;
                // The placed Harry can have PHYS_None; give him the live player's cylinder height so
                // cutscene WalkTo marks resolve a sole and floor sampling keeps him on the ground.
                if (player != null && type.Name.Equals("harry", StringComparison.OrdinalIgnoreCase))
                    model.UseWalkingPlayerCylinder(player.height * .5f);
                if (settings.Pawn)
                {
                    if (type.Name.Equals("harry", StringComparison.OrdinalIgnoreCase))
                        model.SettleToFloor(.02f, 1.6f, 12);
                    else if (align && walkingPawn && !model.UsesGroundMotion)
                        model.SettleToFloor(.02f, 2.3f, 8);
                }
                if (!settings.ApplyAnimation(model, properties) && settings.Pawn)
                    if (!model.SetIdle("Idle")) model.SetIdle("Idle1");
                if (lessonDisplay) model.Renderer.enabled = false;
                model.CutsceneEyeHeight = properties.EyeHeight ?? settings.EyeHeight;
            bindings.Bind(cutName, model);
                if (settings.Pawn && PatrolRoute.HasStart(properties.InitialState, properties.FirstPatrolPoint) &&
                    !string.IsNullOrEmpty(cutName) && bindings.TryFind(cutName, out var bound) && bound == model)
                    bindings.PatrolStarts[cutName] = properties.FirstPatrolPoint;
                if (type.Name.Equals("harry", StringComparison.OrdinalIgnoreCase)) bindings.BindPlayer(cutName, model);
                if (type.Name == "WhompingWillow")
                {
                    WillowTree.Install(map, actor, properties, model, player, classes);
                    var bark = WillowBark.Create(model.Renderer);
                    if (follow) follow.RegisterTrunk(bark);
                }
                bool hasBumpLines = properties.UseBumpLines ?? settings.UseBumpLines;
                bool watchesHarry = properties.CouldWatchForHarry ?? settings.CouldWatchForHarry;
                bool ordinaryNpc = (properties.BumpCollides ?? settings.BumpCollides) &&
                    (properties.BumpBlocksPlayer ?? settings.BumpBlocksPlayer) &&
                    ordinaryCharacter && !characterControlsPosition;
                if (hasBumpLines || watchesHarry || ordinaryNpc)
                    bumps.Register(model, settings, properties, cutName, ordinaryNpc);
                if (Hp2.Spells.ChocolateFrogMotion.IsFrog(type.Name))
                    Hp2.Spells.ChocolateFrogMotion.Install(placement, model, propertiesByClass.Read(actor),
                        parent.Find("Map geometry")?.GetComponent<Collider>(), player, placed: true);
                if (type.Name.Equals("Horklumps", StringComparison.OrdinalIgnoreCase))
                {
                    Hp2.Spells.HorklumpsPoison.Install(placement, model, player ? player.transform : null,
                        propertiesByClass.Read(actor), cutName, models,
                        parent.Find("Map geometry")?.GetComponent<Collider>());
                }
                if (type.Name.Equals("GNOME", StringComparison.OrdinalIgnoreCase))
                    Hp2.Spells.GnomeAI.Install(placement, model, player ? player.transform : null, propertiesByClass.Read(actor));
            }
            progress?.Invoke(1f);
            yield return null;
            AmbientCreatureGenerators.Install(map, parent, player, stateAtLoad, propertiesByClass, bumps, SpawnCreature);
            yield return null;
            if (player != null)
            {
                if (!gameCatalogs[0].TryFind("harry",out var playableMesh) || playableMesh == null)
                    throw new InvalidDataException("No playable mesh on the local Harry class");
                if (!bindings.Player && bindings.TryFind("Harry", out var rider)) bindings.BindPlayer("Harry", rider);
                var visual=player.gameObject.AddComponent<PlayableHarryVisual>();
                visual.Initialize(classes,models,playableMesh,player.transform,player.height,bindings.Player);
            }
            CharacterModel SpawnCreature(string name, CreatureGeneratorData.Variant variant, Vector3 position,
                Quaternion rotation, out string animation, out float speed)
            {
                animation = null;
                speed = 0f;
                int classReference = Array.FindIndex(classes.Exports, item => item.ClassIndex == 0 &&
                    item.Name.Equals(variant.Class, StringComparison.OrdinalIgnoreCase)) + 1;
                if (classReference == 0) return null;
                for (int index = 0; index < gameCatalogs.Length; index++)
                {
                    if (!gameCatalogs[index].TryFind(variant.Class, out var mesh)) continue;
                    var settings = defaults.Get("HGame", variant.Class);
                    if (settings.Hidden || settings.DrawScale <= 0f) return null;
                    var properties = propertiesByClass.Resolve(classes, classReference);
                    var placement = new GameObject(name).transform;
                    placement.SetParent(parent, false);
                    placement.SetPositionAndRotation(position, rotation);
                    placement.localScale = Vector3.one * settings.DrawScale;
                    var model = CharacterModel.Create(packages[index], mesh, placement);
                    sceneModels.DressModel(model, settings, properties, null);
                    bool align = settings.ResolveAlignment(properties, out float halfHeight, out var prePivot) ||
                        settings.IsWalkingPawn(properties);
                    model.SetPlacement(align, halfHeight, prePivot, settings.IsWalkingPawn(properties));
                    if (settings.IsWalkingPawn(properties) && settings.CollideWorld)
                        model.ConfigureSpawnedGroundMotion(settings.CollisionRadius);
                    model.EnableActorShadow = settings.Pawn && model.Bones != null && model.Bones.Length >= 10;
                    if (!model.SetIdle("Idle")) model.SetIdle("Idle1");
                    bool run = string.Equals(variant.Animation, "run", StringComparison.OrdinalIgnoreCase);
                    animation = run ? properties.RunAnimName ?? "Run" : properties.WalkAnimName ?? "Walk";
                    speed = (variant.Speed != 0f ? variant.Speed : properties.GroundSpeed.GetValueOrDefault()) * .0254f;
                    if (model.HasSequence(animation)) model.PlaySequence(animation, true, tween: .25f);
                    if (follow) follow.RegisterActor(placement, properties);
                    if (model.Renderer) parent.GetComponent<WorldLights>()?.RegisterModel(model, placement, properties);
                    parent.GetComponent<MapParticleEffects>()?.AttachPawnEffects(placement, properties);
                    if (propertiesByClass.IsSubclassOf(classes, classReference, "HChar"))
                        bumps.Register(model, settings, new ActorProperties { BumpLineSet = variant.BumpSet ?? "", UseBumpLines = true });
                    return model;
                }
            return null;
        }
    }

        private static void AddSolidPropCollider(Transform placement, byte collideType,
            float radius, float halfHeight, float collisionWidth)
        {
            var node = new GameObject("Solid prop collision");
            node.layer = 2;
            node.transform.SetParent(placement, false);
            Vector3 parentScale = placement.lossyScale;
            float sx = Mathf.Max(.0001f, Mathf.Abs(parentScale.x));
            float sy = Mathf.Max(.0001f, Mathf.Abs(parentScale.y));
            float sz = Mathf.Max(.0001f, Mathf.Abs(parentScale.z));
            if (collideType is 2 or 3)
            {
                // BoxCollider dimensions are local, so cancel the placement's draw scale.
                node.transform.localScale = new Vector3(1f / sx, 1f / sy, 1f / sz);
                var box = node.AddComponent<BoxCollider>();
                float width = collisionWidth > .01f ? collisionWidth : radius;
                box.size = new Vector3(2f * width, 2f * halfHeight, 2f * radius);
                return;
            }
            // MapBlockers' primitive cylinder is radius .5 and height 2. Match the authored
            // collision cylinder rather than the concave visual mesh of a cauldron.
            node.transform.localScale = new Vector3(2f * radius / sx, halfHeight / sy, 2f * radius / sz);
            var cylinder = node.AddComponent<MeshCollider>();
            cylinder.sharedMesh = MapBlockers.CylinderMesh;
            cylinder.convex = true;
        }
    }
}
