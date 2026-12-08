using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class ContainerDrops
    {
        private static readonly string[] BeanTypes = {
            "BlueJellyBean", "GreenJellyBean", "SpottedJellyBean", "GreenPurpleCheckerBean", "RedBlackStripeBean"
        };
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

        internal ContainerDrops(UnrealPackage map, Transform root, MapBeanPickups pickups, WizardCardPickups cards,
            CampaignState state, Func<string, bool> dispatch)
        {
            system = Path.Combine(Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName, "System");
            settings = new MapLightSettings(map);
            this.root = root;
            checkpoint = root.gameObject.AddComponent<DroppedItemCheckpoint>();
            checkpoint.Initialize(this);
            this.state = state;
            this.dispatch = dispatch;
            mapName = Path.GetFileNameWithoutExtension(map.Path);
            this.pickups = pickups;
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
                    ? (chest ? BeanTypes[UnityEngine.Random.Range(0, BeanTypes.Length)] : "Jellybean")
                    : loot.Classes[i];
            return contents;
        }

        internal IEnumerator Eject(Transform container, ActorProperties data, bool chest, Action<string> sound,
            string[] contents, int startIndex, Action<int> advance)
        {
            var loot = data.Loot;
            if (loot == null) yield break;
            int count = Mathf.Min(contents.Length, Mathf.Clamp(loot.Count, 0, chest ? 8 : 3));
            Quaternion direction = chest ? container.rotation : container.rotation * Quaternion.Euler(0, 5000f * 360f / 65536f, 0);
            for (int i = Mathf.Max(startIndex, 0); i < count; i++)
            {
                advance(i + 1);
                string type = contents[i];
                if (string.IsNullOrEmpty(type) || type.Equals("None", StringComparison.OrdinalIgnoreCase)) continue;
                string id = container.name + "/" + i;
                if (pickups.Collected(id)) continue;
                var body = Spawn(type, id, container.position + direction * loot.Points[i], direction, chest, out bool card);
                if (!body) continue;
                var velocity = loot.Velocities[i];
                velocity.z = Mathf.Max(0, velocity.z + (chest ? UnityEngine.Random.Range(-16, 80) : UnityEngine.Random.Range(0,64)) * .0254f);

                bool frog = ChocolateFrogMotion.IsFrog(type);
                if (!chest && (frog || card)) velocity.y *= 2;
                body.linearVelocity = direction * velocity * (frog || (!chest && card) ? 2f : 1f);
                sound(card ? "Magic_sfx.vendor_spawn_WC" : "Magic_sfx.spawn_bean0" + UnityEngine.Random.Range(1, 4));
                if (chest) yield return new WaitForSeconds(UnityEngine.Random.Range(.3f, .6f));
            }
        }

        private static readonly PhysicsMaterial DropMaterial = new PhysicsMaterial("Dropped item")
        {
            dynamicFriction = .65f, staticFriction = .75f, bounciness = .05f,
            frictionCombine = PhysicsMaterialCombine.Average, bounceCombine = PhysicsMaterialCombine.Minimum
        };

        internal Rigidbody Spawn(string type, string id, Vector3 position, Quaternion direction, bool chest, out bool card)
        {
            card = false;
            if (PotionIngredientPickup.IsIngredient(type) && state.HasPotionIngredientPickup(mapName + "/" + id)) return null;
            if (meshes == null)
            {
                game = UnrealPackage.Open(Path.Combine(system, "hgame.u"));
                for (int i = 0; i < game.Exports.Length; i++)
                    if (game.Exports[i].ClassIndex == 0) types[game.Exports[i].Name] = i + 1;
                meshes = UnrealPackage.Open(Path.Combine(system, "HPModels.u"));
                props = UnrealPackage.Open(Path.Combine(system, "HProps.u"));
                meshCatalog = new ClassModelCatalog(game, meshes);
                propCatalog = new ClassModelCatalog(game, props);
                defaults = new PlacedModelDefaults(game, props, meshes, UnrealPackage.Open(Path.Combine(system, "Engine.u")));
            }
            if (!types.TryGetValue(type, out int classIndex)) return null;
            var spec = settings.Resolve(game, classIndex);
            string pickupKey = mapName + "/" + id;
            if (HealthPickup.IsHealth(spec) && state.HasHealthPickup(pickupKey)) return null;
            if (spec.WizardCard && cards.Owns(spec.WizardCardId))
            {
                if (!chest) return null;
                type = "Jellybean";
                spec = settings.Resolve(game, types[type]);
            }
            var source = meshes;
            if (!meshCatalog.TryFind(type, out var mesh))
            {
                source = props;
                if (!propCatalog.TryFind(type, out mesh)) return null;
            }
            var item = new GameObject(type);
            item.layer = LayerMask.NameToLayer("Ignore Raycast");
            item.transform.SetParent(root, false);
            item.transform.SetPositionAndRotation(position, direction);
            var visualRoot = new GameObject(type + " artwork").transform;
            visualRoot.SetParent(item.transform, false);
            var appearance = defaults.Get("HGame", type);
            visualRoot.localScale = Vector3.one * appearance.DrawScale;
            var model = CharacterModel.Create(source, mesh, visualRoot);
            if (!appearance.ApplyAnimation(model)) model.SetIdle("Idle");
            var sphere = item.AddComponent<SphereCollider>();
            sphere.radius = Mathf.Clamp(model.Renderer.bounds.extents.magnitude * .5f, .035f, .22f);
            sphere.material = DropMaterial;
            var player = root.GetComponentInChildren<CharacterController>(true);
            if (player) Physics.IgnoreCollision(sphere, player);
            if (spec.WizardCard) cards.Add(item.transform, spec);
            var sceneModels = root.GetComponent<WorldCharacterModels>();
            if (sceneModels) sceneModels.DressModel(model, appearance, spec,
                type.Equals("Jellybean", StringComparison.OrdinalIgnoreCase) ? id : null);
            var lights = root.GetComponent<WorldLights>();
            if (lights) lights.RegisterModel(model, item.transform, spec);
            if (MapBeanPickups.IsBean(type)) pickups.Add(id, item.transform, spec.CollisionRadius, spec.CollisionHeight);
            if (PotionIngredientPickup.IsIngredient(type))
                PotionIngredientPickup.Attach(item, pickupKey, type, spec, state, root);
            if (HealthPickup.IsHealth(spec)) HealthPickup.Attach(item.transform, root, pickupKey, spec, state, dispatch);
            if (type == "VendorNimbusBroom" || type == "QArmor")
                VendorGearPickup.Attach(item, root, state, type == "VendorNimbusBroom", spec);
            var body = item.AddComponent<Rigidbody>();
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.mass = .05f;
            body.linearDamping = .45f;
            body.angularDamping = .85f;
            body.maxLinearVelocity = 9f;
            body.maxAngularVelocity = 12f;
            body.sleepThreshold = .02f;
            card = appearance.WizardCard;
            var motion = ChocolateFrogMotion.IsFrog(type)
                ? ChocolateFrogMotion.Install(item.transform, model, spec,
                    root.Find("Map geometry")?.GetComponent<Collider>(), player, placed: false) : null;
            checkpoint.Register(type, id, body, model, motion);
            return body;
        }
    }
}
