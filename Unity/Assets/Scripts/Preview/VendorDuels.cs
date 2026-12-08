using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class VendorDuels
    {
        internal sealed class Offer
        {
            internal int Price;
            internal string Map;
            internal int Mesh;
            internal Dictionary<int, int> Skins;
        }

        private readonly Offer[] offers;
        private readonly HashSet<int> excluded = new HashSet<int>();
        private readonly int minimum;
        private readonly bool allowGoyle;
        private readonly UnrealPackage game, models;

        internal VendorDuels(UnrealPackage game, string system)
        {
            this.game = game;
            models = UnrealPackage.Open(Path.Combine(system, "HPModels.u"));
            var type = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name == "Characters");
            TaggedDefaults.TryInt(game, type, "iMinDuelGState", out minimum);
            TaggedDefaults.TryBool(game, type, "bAllowGoyleInDuel", out allowGoyle);
            byte[] info = TaggedDefaults.ReadArray(game, type, "Duels");
            if (info == null)
            {
                offers = Array.Empty<Offer>();
                return;
            }
            using (var reader = new BinaryReader(new MemoryStream(info, false)))
            {
                offers = new Offer[UnrealPackage.Compact(reader)];
                for (int i = 0; i < offers.Length; i++)
                {
                    var offer = new Offer
                    {
                        Price = (int)reader.ReadSingle(), Mesh = UnrealPackage.Compact(reader),
                        Skins = new Dictionary<int, int>()
                    };
                    int count = UnrealPackage.Compact(reader);
                    for (int j = 0; j < count; j++) offer.Skins[j] = UnrealPackage.Compact(reader);
                    int length = UnrealPackage.Compact(reader);
                    offer.Map = System.Text.Encoding.ASCII.GetString(reader.ReadBytes(length)).TrimEnd('\0');
                    offers[i] = offer;
                }
            }
            byte[] states = TaggedDefaults.ReadArray(game, type, "iDuelGStateBlacklist");
            if (states == null) return;
            using var exclusions = new BinaryReader(new MemoryStream(states, false));
            int entries = UnrealPackage.Compact(exclusions);
            for (int i = 0; i < entries; i++) excluded.Add(exclusions.ReadInt32());
        }

        internal Offer At(int rank) => rank > 0 && rank <= offers.Length ? offers[rank - 1] : null;

        internal bool IsAvailable(int rank, int gameState, CampaignState state) =>
            rank <= state.DuelRank && gameState >= minimum && !excluded.Contains(gameState) &&
            (!state.IsGoyle || allowGoyle);

        internal CharacterModel CreateAppearance(Transform root, string name, ActorProperties spec, Offer offer)
        {
            string meshName = game.ObjectName(offer.Mesh);
            var mesh = Array.Find(models.Exports, e => e.Name == meshName && models.ClassName(e) == "SkeletalMesh");
            if (mesh == null) return null;
            var actor = new GameObject(name).transform;
            actor.SetParent(root, false);
            actor.SetLocalPositionAndRotation(spec.Position, spec.Rotation);
            actor.localScale = Vector3.one * spec.DrawScale;
            var model = CharacterModel.Create(models, mesh, actor);
            model.SetPlacement(true, spec.CollisionHeight, spec.PrePivot, true);
            model.SettleToFloor(.4f, 2.3f, 8);
            model.EnableActorShadow = true;
            model.SetIdle("Idle");
            var skin = new ActorProperties { SkinPackage = game, SkinOverrides = offer.Skins };
            root.GetComponent<WorldCharacterModels>()?.DressModel(model, new PlacedModelDefaults.Settings(), skin);
            root.GetComponent<WorldLights>()?.RegisterModel(model, actor, spec);
            return model;
        }
    }
}
