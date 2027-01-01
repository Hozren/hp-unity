using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;
using NativeVector = System.Numerics.Vector3;

namespace Hp2.Spells
{
    internal sealed class ContainerDrops
    {
        private static readonly string[] BeanTypes = {
            "BlueJellyBean", "GreenJellyBean", "SpottedJellyBean", "GreenPurpleCheckerBean", "RedBlackStripeBean"
        };
        private static readonly Vector3[] PlacementAxes = {
            Vector3.forward, -Vector3.forward, Vector3.right, -Vector3.right, Vector3.down, Vector3.up
        };
        private static readonly Vector3[] VerticalPlacementAxis = { Vector3.up };
        private const int SampleJellybeanSkin = -1;
        private static readonly bool LogDrops = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
        private readonly DroppedItemCheckpoint checkpoint;
        private readonly string system, stateAtLoad;
        private readonly UnrealPackage map;
        private readonly Transform root;
        private readonly MapBeanPickups pickups;
        private readonly WizardCardPickups cards;
        private UnrealPackage game, meshes, props;
        private readonly MapLightSettings settings;
        private readonly Dictionary<string, int> types = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private ClassModelCatalog meshCatalog, propCatalog;
        private PlacedModelDefaults defaults;

        private readonly CampaignState state;
        private readonly Func<string, bool> dispatch;
        private readonly string mapName;
        private readonly Hp2.Preview.MapSceneContents scene;

        internal ContainerDrops(UnrealPackage map, Transform root, MapBeanPickups pickups, WizardCardPickups cards,
            CampaignState state, string stateAtLoad, Func<string, bool> dispatch)
        {
            this.map = map;
            this.stateAtLoad = stateAtLoad;
            system = Path.Combine(Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName, "System");
            settings = new MapLightSettings(map);
            this.root = root;
            scene = root.GetComponent<Hp2.Preview.MapSceneContents>();
            checkpoint = root.gameObject.AddComponent<DroppedItemCheckpoint>();
            checkpoint.Initialize(this);
            this.state = state;
            this.dispatch = dispatch;
            mapName = Path.GetFileNameWithoutExtension(map.Path);
            this.pickups = pickups;
            pickups.UseDropFactory(this);
            this.cards = cards;
        }

        internal static bool CanYieldBeans(ActorProperties data, bool chest)
        {
            var loot = data?.Loot;
            if (loot == null) return false;
            if (loot.Count <= 0) return false;
            if (chest && loot.Randomize) return true;
            foreach (string type in loot.Classes)
                if (MapBeanPickups.IsBean(type)) return true;
            return false;
        }

        internal string[] PlanContents(ActorProperties data, bool chest, bool beansOnly = false)
        {
            var loot = data.Loot;
            if (loot == null) return Array.Empty<string>();
            int count = DropCount(loot, chest);
            var contents = new string[Mathf.Min(count, loot.Classes.Length)];
            for (int i = 0; i < count; i++)
            {
                int slot = Mathf.Min(i, loot.Classes.Length - 1);
                contents[slot] = loot.Randomize ? RandomDrop(chest, i, beansOnly) : loot.Classes[slot];
            }
            // Some single-card chests inherit bean slots beyond Count. Only the
            // active slots are ejected, so their bean-only refill would be empty.
            if (beansOnly && contents.Length > 0 && !Array.Exists(contents, MapBeanPickups.IsBean))
                contents[0] = KnightCandyRules.FallbackCandy;
            return contents;
        }

        internal ContainerLoot ChestLootForDrop(string id)
        {
            int separator = id.IndexOf('/');
            if (separator < 1) return null;
            string rest = id.Substring(separator + 1);
            int nested = rest.LastIndexOf('/');
            if (nested >= 0) rest = rest.Substring(nested + 1);
            if (!int.TryParse(rest, out int attempt) || attempt < 0)
                return null;
            return root.Find(id.Substring(0, separator))?.GetComponent<PlacedSpellTargets>()?.ChestLoot;
        }

        private static int DropCount(ContainerLoot loot, bool chest) =>
            chest ? Mathf.Max(0, loot.Count) : Mathf.Clamp(loot.Count, 0, 3);

        private string RandomDrop(bool chest, int attempt, bool beansOnly = false)
        {
            if (!beansOnly && UnityEngine.Random.Range(0, 100) < 30f * (1f - state.Health / 100f) && attempt == 0)
                return "ChocolateFrog";
            return chest ? BeanTypes[UnityEngine.Random.Range(0, BeanTypes.Length)] : "Jellybean";
        }

        internal IEnumerator Eject(Transform container, ActorProperties data, bool chest, Action<string> sound,
            string[] contents, int startIndex, float resumeDelay, Action<int, float> advance,
            int generation = 0, bool beansOnly = false)
        {
            var loot = data.Loot;
            if (loot == null || contents.Length == 0) yield break;
            int count = DropCount(loot, chest);
            Quaternion direction = chest ? container.rotation :
                Quaternion.AngleAxis(5000f * 360f / 65536f, Vector3.up) * container.rotation;
            if (resumeDelay > 0f) yield return new WaitForSeconds(resumeDelay);
            for (int i = Mathf.Max(startIndex, 0); i < count; i++)
            {
                int slot = Mathf.Min(i, loot.Classes.Length - 1);
                string type = contents[Mathf.Min(slot, contents.Length - 1)];
                if (EjectOne(container, loot, chest, direction, type, i, slot, generation, beansOnly, out bool card) && chest)
                    sound(card ? "Magic_sfx.vendor_spawn_WC" : BeanSound());
                float interval = chest ? UnityEngine.Random.Range(.3f, .6f) : 0f;
                advance(i + 1, interval);
                if (chest) yield return new WaitForSeconds(interval);
            }
            if (!chest) sound(BeanSound());
        }

        private bool EjectOne(Transform container, ContainerLoot loot, bool chest, Quaternion direction,
            string type, int attempt, int slot, int generation, bool beansOnly, out bool card)
        {
            card = false;
            if (beansOnly && !MapBeanPickups.IsBean(type)) return false;
            // Generation 0 keeps the original key for existing saves. Later batches use
            // their own IDs so collected beans from a previous batch do not hide new ones.
            string id = generation > 0
                ? container.name + "/" + generation + "/" + attempt
                : container.name + "/" + attempt;
            // Legacy saves can mark the slot as a bean even when it holds a card.
            // Preserve unowned cards. An owned card gives a bean on reopening.
            if (chest && !beansOnly && !string.IsNullOrEmpty(type) && !MapBeanPickups.IsBean(type))
            {
                OpenCatalogs();
                if (types.TryGetValue(type, out int index))
                {
                    var item = settings.Resolve(game, index);
                    if (item.WizardCard && cards.Owns(item.WizardCardId))
                        type = KnightCandyRules.FallbackCandy;
                }
            }
            if (MapBeanPickups.IsBean(type)) id = FreshBeanId(id);
            var velocity = loot.Velocities[slot];
            velocity.z = Mathf.Max(0, velocity.z + (chest ? UnityEngine.Random.Range(-16, 80) : UnityEngine.Random.Range(0, 64)) * .0254f);
            var position = container.position + direction * loot.Points[slot];
            SpawnEffect(chest ? "Spawn_flash_1" : "Spawn_flash_2", position);
            if (string.IsNullOrEmpty(type) || type.Equals("None", StringComparison.OrdinalIgnoreCase)) return false;
            int jellybeanSkin = !chest && type.Equals("Jellybean", StringComparison.OrdinalIgnoreCase)
                ? SampleJellybeanSkin : 0;
            var body = Spawn(type, id, position, container.rotation, chest, out card, sourcePosition: container.position,
                jellybeanSkin: jellybeanSkin, cauldron: !chest);
            if (!body) return false;
            if (body.isKinematic) return true;
            bool frog = ChocolateFrogMotion.IsFrog(type);
            if (chest && card)
                EjectChestCard(container, loot.Velocities[slot], position, id, body);
            else
            {
                if (!chest && (frog || card)) velocity.y *= 2f;
                body.linearVelocity = direction * velocity * (frog || (!chest && card) ? 2f : 1f);
            }
            return true;
        }

        private void EjectChestCard(Transform container, Vector3 authoredVelocity, Vector3 initialPoint, string id, Rigidbody body)
        {
            var velocity = container.rotation * (authoredVelocity + Vector3.forward * (20f * .0254f));
            var player = scene ? scene.Player : null;
            if (player)
            {
                var toPlayer = player.transform.TransformPoint(player.center) - initialPoint;
                float angle = Vector3.SignedAngle(Vector3.ProjectOnPlane(container.forward, Vector3.up),
                    Vector3.ProjectOnPlane(toPlayer, Vector3.up), Vector3.up);
                if (toPlayer.sqrMagnitude < 1.27f * 1.27f && Mathf.Abs(angle) < 45f)
                    velocity = Quaternion.AngleAxis(angle > 0f ? -78.75f : 78.75f, Vector3.up) * velocity;
            }
            var requested = container.position + velocity;
            var shape = body.GetComponent<SphereCollider>();
            if (TryFindDropPosition(shape, requested, container.rotation, null, false, out var adjusted,
                searchAxes: false))
                body.position = adjusted;
            body.linearVelocity = velocity;
            if (LogDrops)
                Debug.Log($"Dropped card {id} requested={requested.ToString("F3")} placed={body.position.ToString("F3")}");
        }

        private static string BeanSound() => "Magic_sfx.spawn_bean0" + UnityEngine.Random.Range(1, 4);

        internal void SpawnEffect(string name, Vector3 position)
        {
            if (root.TryGetComponent<MapParticleEffects>(out var effects))
                effects.SpawnAt(name, effects.transform.InverseTransformPoint(position));
        }

        internal Transform SpawnEffect(string name, Vector3 position, Quaternion rotation) =>
            root.TryGetComponent<MapParticleEffects>(out var effects)
                ? effects.CreateCampaignSpellEmitter(name, position, rotation) : null;

        private static readonly PhysicsMaterial DropMaterial = new PhysicsMaterial("Dropped item")
        {
            dynamicFriction = .65f, staticFriction = .75f, bounciness = .05f,
            frictionCombine = PhysicsMaterialCombine.Average, bounceCombine = PhysicsMaterialCombine.Minimum
        };

        // Checkpoint replay calls Spawn directly and must retain its original IDs.
        internal string FreshBeanId(string id) => KnightCandyRules.FreshDropId(id, pickups.Collected);

        internal Rigidbody Spawn(string type, string id, Vector3 position, Quaternion direction, bool chest, out bool card,
            bool resolvePlacement = true, bool verticalOnly = false, Vector3? sourcePosition = null,
            float? drawScale = null, int jellybeanSkin = 0, bool cauldron = false)
        {
            card = false;
            if (MapBeanPickups.IsBean(type) && pickups.Collected(id)) return null;
            if (PotionIngredientPickup.IsIngredient(type) && state.HasPotionIngredientPickup(mapName + "/" + id)) return null;
            OpenCatalogs();
            if (!types.TryGetValue(type, out int classIndex))
            {
                Debug.LogWarning($"Unknown dropped item class {type} ({id}) on {mapName}");
                return null;
            }
            var spec = settings.Resolve(game, classIndex);
            string pickupKey = mapName + "/" + id;
            if (HealthPickup.IsHealth(spec) && state.HasHealthPickup(pickupKey)) return null;
            bool cardOwnedAtSpawn = spec.WizardCard && cards.Owns(spec.WizardCardId);
            if (cardOwnedAtSpawn && !chest) return null;
            bool spawner = spec.Spawner != null;
            bool gnome = settings.IsSubclassOf(game, classIndex, "GNOME");
            bool peeves = chest && type.Equals("Peeves", StringComparison.OrdinalIgnoreCase);
            // Runtime actors have persistent IDs as names so restored child checkpoints never
            // move to a different instance when an earlier drop of the same class was collected.
            var name = spawner || gnome || peeves ? type + " [" + Uri.EscapeDataString(id) + "]" : type;
            var spawnPosition = position;
            bool usesNativeSpawn = cauldron || chest;
            if (resolvePlacement && usesNativeSpawn && defaults.Get("hgame", type).CollideWorld)
            {
                Physics.SyncTransforms();
                if (!TryFindNativeDropSpot(position, spec, chest, out spawnPosition))
                {
                    Debug.LogWarning($"No clearance for dropped {type} ({id}) at {position} on {mapName}");
                    return null;
                }
            }
            var item = CreateVisual(type, name, spawnPosition, direction, drawScale, spawner, out var model, out var appearance);
            if (!item)
            {
                Debug.LogWarning($"No model for dropped {type} ({id}) on {mapName}");
                return null;
            }
            var sphere = item.AddComponent<SphereCollider>();
            sphere.radius = model && model.Renderer ? Mathf.Clamp(model.Renderer.bounds.extents.magnitude * .5f, .035f, .22f) : .08f;
            if (spec.WizardCard && model && model.Renderer)
            {
                // A wizard card is a tall, thin mesh whose pivot is not its centre. The generic
                // half-extent sphere is smaller than the card, so its lower edge rests below the
                // floor after a chest drop. Centre the collider on the card and cover its height.
                var bounds = model.Renderer.bounds;
                sphere.center = item.transform.InverseTransformPoint(bounds.center);
                // Dropped cards keep their authored pitch/yaw (FreezeRotation), so their world
                // vertical half-extent is the contact radius that puts the mesh edge on the floor.
                sphere.radius = Mathf.Max(.035f, bounds.extents.y);
            }
            sphere.sharedMaterial = DropMaterial;
            // Peeves has no world collision. His projectile target remains a logical HPawn cylinder.
            sphere.enabled = !peeves;
            if (resolvePlacement && !usesNativeSpawn)
            {
                Physics.SyncTransforms();
                if (!TryFindDropPosition(sphere, position, direction, sourcePosition, verticalOnly, out var adjusted))
                {
                    Debug.LogWarning($"No clearance for dropped {type} ({id}) at {position} on {mapName}");
                    item.SetActive(false);
                    UnityEngine.Object.Destroy(item);
                    return null;
                }
                item.transform.position = adjusted;
            }
            var player = root.GetComponentInChildren<CharacterController>(true);
            if (player && !peeves) Physics.IgnoreCollision(sphere, player);
            if (spec.WizardCard)
            {
                cards.Add(item.transform, spec, keepOwnedAtSpawn: cardOwnedAtSpawn);
                if (resolvePlacement)
                {
                    SpawnEffect("WizCard_Explo", item.transform.position);
                    SpawnEffect("Spawn_flash_1", item.transform.position);
                }
            }
            bool jellybean = type.Equals("Jellybean", StringComparison.OrdinalIgnoreCase);
            if (jellybean && jellybeanSkin == SampleJellybeanSkin)
                jellybeanSkin = UnityEngine.Random.Range(1, WorldCharacterModels.JellybeanSkinCount + 1);
            DressVisual(model, item.transform, appearance, spec, jellybean ? id : null, jellybeanSkin);
            if (MapBeanPickups.IsBean(type)) pickups.Add(id, item.transform, spec.CollisionRadius, spec.CollisionHeight, data: spec);
            if (PotionIngredientPickup.IsIngredient(type))
                PotionIngredientPickup.Attach(item, pickupKey, type, spec, state, root);
            if (HealthPickup.IsHealth(spec)) HealthPickup.Attach(item.transform, root, pickupKey, spec, state, dispatch);
            if (type == "VendorNimbusBroom" || type == "QArmor")
                VendorGearPickup.Attach(item, root, state, type == "VendorNimbusBroom", spec);
            var body = item.AddComponent<Rigidbody>();
            body.isKinematic = gnome;
            body.collisionDetectionMode = gnome ? CollisionDetectionMode.ContinuousSpeculative :
                peeves ? CollisionDetectionMode.Discrete : CollisionDetectionMode.ContinuousDynamic;
            body.mass = .05f;
            body.linearDamping = .45f;
            body.angularDamping = .85f;
            body.maxLinearVelocity = 9f;
            body.maxAngularVelocity = 12f;
            body.sleepThreshold = .02f;
            if (spec.WizardCard)
            {
                var gravityWorld = chest ? root.GetComponent<MapParticleEffects>()?.MotionWorld : null;
                item.AddComponent<DroppedWizardCardMotion>().Initialize(body, gravityWorld);
            }
            if (root.TryGetComponent<SpellInteraction>(out var spells))
            {
                if (spawner)
                    GenericSpellSpawner.InstallSpawned(item.transform, spells, this, spec.CloneLighting(), dispatch, id);
                if (peeves)
                    PeevesEncounter.InstallSpawned(map, game, root, spells, settings, stateAtLoad,
                        spec.CloneLighting(), body, model);
            }
            if (gnome)
                GnomeAI.Install(item.transform, model, player ? player.transform : null, spec);
            card = spec.WizardCard;
            var motion = ChocolateFrogMotion.IsFrog(type)
                ? ChocolateFrogMotion.Install(item.transform, model, spec,
                    root.Find("Map geometry")?.GetComponent<Collider>(), player, placed: false) : null;
            root.GetComponent<MapParticleEffects>()?.AttachPawnEffects(item.transform, spec);
            checkpoint.Register(type, id, body, model, motion, drawScale, chest, jellybeanSkin);
            if (LogDrops && jellybean && jellybeanSkin > 0)
            {
                var material = model && model.Renderer ? model.Renderer.sharedMaterial : null;
                var texture = material ? material.mainTexture : null;
                Debug.Log($"Cauldron bean skin {id} row={jellybeanSkin} texture={(texture ? texture.name : "-")} restored={!resolvePlacement}");
            }
            if (LogDrops && resolvePlacement)
                Debug.Log($"Dropped item {id} ({type}) requested={position.ToString("F3")} placed={body.position.ToString("F3")}");
            return body;
        }

        internal void AnimateRewardItem(string type, Vector3 position, Hp2.Preview.PickupBanner.Kind icon, float? flightTime = null)
        {
            OpenCatalogs();
            if (!types.TryGetValue(type, out var index)) return;
            var spec = settings.Resolve(game, index);
            var reward = CreateVisual(type, "Reward " + type, position, Quaternion.identity, null, false,
                out var model, out var appearance);
            if (!reward) return;
            DressVisual(model, reward.transform, appearance, spec,
                type.Equals("Jellybean", StringComparison.OrdinalIgnoreCase) ? Guid.NewGuid().ToString("N") : null);
            // The script already awarded the item. This object only shows its flight to the HUD.
            var flightData = new ActorProperties {
                PickupFlyTo = 2, PickupFlyTime = flightTime ?? (spec.PickupFlyTime > 0 ? spec.PickupFlyTime : .4f)
            };
            var flight = PickupFlight.Attach(reward.transform, root, flightData, icon, Finish, persist: false);
            if (!flight || !flight.Begin()) Finish();

            void Finish()
            {
                if (model && root.TryGetComponent<WorldLights>(out var lights)) lights.UnregisterRenderer(model.Renderer);
                UnityEngine.Object.Destroy(reward);
            }
        }

        private void OpenCatalogs()
        {
            if (meshes != null) return;
            game = UnrealPackage.Open(Path.Combine(system, "hgame.u"));
            for (int i = 0; i < game.Exports.Length; i++)
                if (game.Exports[i].ClassIndex == 0) types[game.Exports[i].Name] = i + 1;
            meshes = UnrealPackage.Open(Path.Combine(system, "HPModels.u"));
            props = UnrealPackage.Open(Path.Combine(system, "HProps.u"));
            meshCatalog = new ClassModelCatalog(game, meshes);
            propCatalog = new ClassModelCatalog(game, props);
            defaults = new PlacedModelDefaults(game, props, meshes, UnrealPackage.Open(Path.Combine(system, "Engine.u")));
        }

        private GameObject CreateVisual(string type, string name, Vector3 position, Quaternion direction, float? drawScale,
            bool allowMissingMesh, out CharacterModel model, out PlacedModelDefaults.Settings appearance)
        {
            model = null;
            appearance = defaults.Get("HGame", type);
            var source = meshes;
            if (!meshCatalog.TryFind(type, out var mesh))
            {
                source = props;
                if (!propCatalog.TryFind(type, out mesh) && !allowMissingMesh) return null;
            }
            var item = new GameObject(name);
            item.layer = LayerMask.NameToLayer("Ignore Raycast");
            item.transform.SetParent(root, false);
            item.transform.SetPositionAndRotation(position, direction);
            if (mesh == null) return item;
            var visualRoot = new GameObject(type + " artwork").transform;
            visualRoot.SetParent(item.transform, false);
            visualRoot.localScale = Vector3.one * (drawScale ?? appearance.DrawScale);
            model = CharacterModel.Create(source, mesh, visualRoot);
            if (model && !appearance.ApplyAnimation(model)) model.SetIdle("Idle");
            return item;
        }

        private void DressVisual(CharacterModel model, Transform host, PlacedModelDefaults.Settings appearance,
            ActorProperties spec, string skinSeed, int jellybeanSkin = 0)
        {
            if (!model) return;
            if (root.TryGetComponent<WorldCharacterModels>(out var sceneModels))
                sceneModels.DressModel(model, appearance, spec, skinSeed, jellybeanSkin);
            if (root.TryGetComponent<WorldLights>(out var lights))
                lights.RegisterModel(model, host, spec);
        }

        private bool TryFindNativeDropSpot(Vector3 requested, ActorProperties spec, bool chest, out Vector3 adjusted)
        {
            const float unit = .0254f;
            float width = spec.CollideType == 2 && spec.CollisionWidth > 0f
                ? spec.CollisionWidth : spec.CollisionRadius;
            var extent = new NativeVector(spec.CollisionRadius, width, spec.CollisionHeight) / unit;
            var authoredPoint = ToNative(root.InverseTransformPoint(requested));
            bool found = FindSpot(authoredPoint, out var point);
            // FancySpawn submits each world-axis candidate to Spawn with the same native extent.
            if (chest && !found)
                for (float distance = 2.5f; !found && distance < 70f; distance += 2.5f)
                    foreach (var axis in PlacementAxes)
                    {
                        var nativeAxis = new NativeVector(axis.z, axis.x, axis.y);
                        if (!FindSpot(authoredPoint + nativeAxis * distance, out point)) continue;
                        found = true;
                        break;
                    }

            adjusted = root.TransformPoint(ToUnity(point));
            return found;

            bool FindSpot(NativeVector candidate, out NativeVector point) =>
                scene.Bsp.TryFindSpawnSpot(candidate, extent, TraceMover, out point);

            (float time, NativeVector normal) TraceMover(NativeVector start, NativeVector offset)
            {
                var origin = root.TransformPoint(ToUnity(start));
                var delta = root.TransformVector(ToUnity(offset));
                float length = delta.magnitude;
                float time = 1f;
                NativeVector normal = default;
                foreach (var hit in Physics.RaycastAll(origin, delta / length, length, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (!hit.collider.TryGetComponent<MoverBrush>(out var brush) || brush.ProjectileBlocker != hit.collider ||
                        !hit.collider.transform.IsChildOf(root)) continue;
                    float fraction = hit.distance / length;
                    if (fraction >= time) continue;
                    time = fraction;
                    normal = NativeVector.Normalize(ToNative(root.InverseTransformDirection(hit.normal)));
                }
                return (time, normal);
            }

            static NativeVector ToNative(Vector3 v) => new NativeVector(v.z, v.x, v.y) / unit;
            static Vector3 ToUnity(NativeVector v) => new Vector3(v.Y, v.Z, v.X) * unit;
        }

        private bool TryFindDropPosition(SphereCollider sphere, Vector3 requested, Quaternion direction,
            Vector3? sourcePosition, bool verticalOnly, out Vector3 position, bool searchAxes = true)
        {
            var bsp = scene ? scene.Bsp : null;
            var player = scene ? scene.Player : null;
            bool checkZone = bsp != null && player && Zone(player.transform.TransformPoint(player.center)) != 0;
            float radius = sphere.radius;
            if (Clear(requested)) { position = requested; return true; }
            if (!searchAxes) { position = requested; return false; }
            const float stride = 2.5f * .0254f;
            const float limit = 70f * .0254f;
            Vector3? anchor = null;
            if (sourcePosition.HasValue && !verticalOnly)
            {
                var source = sourcePosition.Value;
                for (float distance = 0f; distance < limit; distance += stride)
                {
                    var candidate = source + Vector3.up * distance;
                    if (Clear(candidate)) { anchor = candidate; break; }
                }
            }
            // Keep a replacement on the source's side of a wall whenever a clear source point exists.
            var axes = verticalOnly ? VerticalPlacementAxis : PlacementAxes;
            for (float distance = stride; distance < limit; distance += stride)
                foreach (var axis in axes)
                {
                    var candidate = requested + axis * distance;
                    if (!Clear(candidate) || (anchor.HasValue && !Reachable(anchor.Value, candidate))) continue;
                    position = candidate;
                    return true;
                }
            position = anchor.GetValueOrDefault();
            return anchor.HasValue;

            int Zone(Vector3 point)
            {
                var local = root.InverseTransformPoint(point) / .0254f;
                return bsp.FindZone(local.z, local.x, local.y);
            }

            bool Clear(Vector3 point)
            {
                if (checkZone && Zone(point) == 0) return false;
                foreach (var collider in Physics.OverlapSphere(point, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (collider == sphere || collider == player || !collider.transform.IsChildOf(root)) continue;
                    if (Physics.ComputePenetration(sphere, point, direction, collider, collider.transform.position,
                        collider.transform.rotation, out _, out float depth) && depth > .002f) return false;
                }
                return true;
            }

            bool Reachable(Vector3 origin, Vector3 target)
            {
                var delta = target - origin;
                float distance = delta.magnitude;
                if (distance <= .002f) return true;
                foreach (var hit in Physics.SphereCastAll(origin, radius, delta / distance, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    if (hit.distance > .002f && hit.collider != player && hit.collider.transform.IsChildOf(root))
                        return false;
                return true;
            }
        }
    }
}
