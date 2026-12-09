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
        private static readonly bool LogDrops = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
        private readonly DroppedItemCheckpoint checkpoint;
        private readonly string system;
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
            CampaignState state, Func<string, bool> dispatch)
        {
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

        internal string[] PlanContents(ActorProperties data, bool chest)
        {
            var loot = data.Loot;
            if (loot == null) return Array.Empty<string>();
            int count = Mathf.Clamp(loot.Count, 0, chest ? 8 : 3);
            var contents = new string[count];
            for (int i = 0; i < count; i++)
                contents[i] = loot.Randomize
                    ? RandomDrop(chest, i)
                    : loot.Classes[i];
            return contents;
        }

        private string RandomDrop(bool chest, int slot)
        {
            if (slot == 0 && UnityEngine.Random.Range(0, 100) < 30f * (1f - state.Health / 100f))
                return "ChocolateFrog";
            return chest ? BeanTypes[UnityEngine.Random.Range(0, BeanTypes.Length)] : "Jellybean";
        }

        internal IEnumerator Eject(Transform container, ActorProperties data, bool chest, Action<string> sound,
            string[] contents, int startIndex, Action<int> advance)
        {
            var loot = data.Loot;
            if (loot == null) yield break;
            int count = Mathf.Min(contents.Length, Mathf.Clamp(loot.Count, 0, chest ? 8 : 3));
            Quaternion direction = chest ? container.rotation :
                Quaternion.AngleAxis(5000f * 360f / 65536f, Vector3.up) * container.rotation;
            for (int i = Mathf.Max(startIndex, 0); i < count; i++)
            {
                advance(i + 1);
                string type = contents[i];
                if (string.IsNullOrEmpty(type) || type.Equals("None", StringComparison.OrdinalIgnoreCase)) continue;
                string id = container.name + "/" + i;
                if (pickups.Collected(id)) continue;
                var position = container.position + direction * loot.Points[i];
                var body = Spawn(type, id, position, container.rotation, chest, out bool card,
                    sourcePosition: container.position);
                if (!body) continue;
                var velocity = loot.Velocities[i];
                velocity.z = Mathf.Max(0, velocity.z + (chest ? UnityEngine.Random.Range(-16, 80) : UnityEngine.Random.Range(0,64)) * .0254f);

                bool frog = ChocolateFrogMotion.IsFrog(type);
                if (!chest && (frog || card)) velocity.y *= 2;
                if (!body.isKinematic)
                {
                    if (chest && card)
                    {
                        var cardVelocity = loot.Velocities[i] + Vector3.forward * (20f * .0254f);
                        cardVelocity = container.rotation * cardVelocity;
                        var player = scene ? scene.Player : null;
                        if (player)
                        {
                            var toPlayer = player.transform.TransformPoint(player.center) - position;
                            float angle = Vector3.SignedAngle(Vector3.ProjectOnPlane(container.forward, Vector3.up),
                                Vector3.ProjectOnPlane(toPlayer, Vector3.up), Vector3.up);
                            if (toPlayer.sqrMagnitude < 1.27f * 1.27f && Mathf.Abs(angle) < 45f)
                                cardVelocity = Quaternion.AngleAxis(angle > 0f ? -78.75f : 78.75f, Vector3.up) * cardVelocity;
                        }
                        var cardCollider = body.GetComponent<SphereCollider>();
                        var requested = container.position + cardVelocity;
                        if (TryFindDropPosition(cardCollider, requested,
                            container.rotation, body.position, false, out var adjusted))
                            body.position = adjusted;
                        body.linearVelocity = cardVelocity;
                        if (LogDrops)
                            Debug.Log($"Dropped card {id} requested={requested.ToString("F3")} placed={body.position.ToString("F3")}");
                    }
                    else body.linearVelocity = direction * velocity * (frog || (!chest && card) ? 2f : 1f);
                }
                sound(card ? "Magic_sfx.vendor_spawn_WC" : "Magic_sfx.spawn_bean0" + UnityEngine.Random.Range(1, 4));
                if (chest) yield return new WaitForSeconds(UnityEngine.Random.Range(.3f, .6f));
            }
        }

        private static readonly PhysicsMaterial DropMaterial = new PhysicsMaterial("Dropped item")
        {
            dynamicFriction = .65f, staticFriction = .75f, bounciness = .05f,
            frictionCombine = PhysicsMaterialCombine.Average, bounceCombine = PhysicsMaterialCombine.Minimum
        };

        internal Rigidbody Spawn(string type, string id, Vector3 position, Quaternion direction, bool chest, out bool card,
            bool resolvePlacement = true, bool verticalOnly = false, Vector3? sourcePosition = null, float? drawScale = null)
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
            if (spec.WizardCard && cards.Owns(spec.WizardCardId))
            {
                if (!chest) return null;
                type = "Jellybean";
                spec = settings.Resolve(game, types[type]);
            }
            bool spawner = spec.Spawner != null;
            bool gnome = settings.IsSubclassOf(game, classIndex, "GNOME");
            // Runtime actors have persistent IDs as names so restored child checkpoints never
            // move to a different instance when an earlier drop of the same class was collected.
            var name = spawner || gnome ? type + " [" + Uri.EscapeDataString(id) + "]" : type;
            var item = CreateVisual(type, name, position, direction, drawScale, spawner, out var model, out var appearance);
            if (!item)
            {
                Debug.LogWarning($"No model for dropped {type} ({id}) on {mapName}");
                return null;
            }
            var sphere = item.AddComponent<SphereCollider>();
            sphere.radius = model && model.Renderer ? Mathf.Clamp(model.Renderer.bounds.extents.magnitude * .5f, .035f, .22f) : .08f;
            sphere.sharedMaterial = DropMaterial;
            if (resolvePlacement)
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
            if (player) Physics.IgnoreCollision(sphere, player);
            if (spec.WizardCard) cards.Add(item.transform, spec);
            DressVisual(model, item.transform, appearance, spec,
                type.Equals("Jellybean", StringComparison.OrdinalIgnoreCase) ? id : null);
            if (MapBeanPickups.IsBean(type)) pickups.Add(id, item.transform, spec.CollisionRadius, spec.CollisionHeight, data: spec);
            if (PotionIngredientPickup.IsIngredient(type))
                PotionIngredientPickup.Attach(item, pickupKey, type, spec, state, root);
            if (HealthPickup.IsHealth(spec)) HealthPickup.Attach(item.transform, root, pickupKey, spec, state, dispatch);
            if (type == "VendorNimbusBroom" || type == "QArmor")
                VendorGearPickup.Attach(item, root, state, type == "VendorNimbusBroom", spec);
            var body = item.AddComponent<Rigidbody>();
            body.isKinematic = gnome;
            body.collisionDetectionMode = gnome ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.ContinuousDynamic;
            body.mass = .05f;
            body.linearDamping = .45f;
            body.angularDamping = .85f;
            body.maxLinearVelocity = 9f;
            body.maxAngularVelocity = 12f;
            body.sleepThreshold = .02f;
            if (spawner && root.TryGetComponent<SpellInteraction>(out var spells))
                GenericSpellSpawner.InstallSpawned(item.transform, spells, this, spec.CloneLighting(), dispatch, id);
            if (gnome)
                GnomeAI.Install(item.transform, model, player ? player.transform : null, spec.GroundSpeed.GetValueOrDefault(), spec.CollisionHeight);
            card = spec.WizardCard;
            var motion = ChocolateFrogMotion.IsFrog(type)
                ? ChocolateFrogMotion.Install(item.transform, model, spec,
                    root.Find("Map geometry")?.GetComponent<Collider>(), player, placed: false) : null;
            root.GetComponent<MapParticleEffects>()?.AttachPawnEffects(item.transform, spec);
            checkpoint.Register(type, id, body, model, motion, drawScale);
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
            ActorProperties spec, string skinSeed)
        {
            if (!model) return;
            if (root.TryGetComponent<WorldCharacterModels>(out var sceneModels))
                sceneModels.DressModel(model, appearance, spec, skinSeed);
            if (root.TryGetComponent<WorldLights>(out var lights))
                lights.RegisterModel(model, host, spec);
        }

        private bool TryFindDropPosition(SphereCollider sphere, Vector3 requested, Quaternion direction,
            Vector3? sourcePosition, bool verticalOnly, out Vector3 position)
        {
            var bsp = scene ? scene.Bsp : null;
            var player = scene ? scene.Player : null;
            bool checkZone = bsp != null && player && Zone(player.transform.TransformPoint(player.center)) != 0;
            float radius = sphere.radius;
            if (Clear(requested)) { position = requested; return true; }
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
