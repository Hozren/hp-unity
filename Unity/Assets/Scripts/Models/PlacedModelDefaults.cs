using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Packages;
using Hp2.Actors;
using UnityEngine;

namespace Hp2.Models
{
    internal sealed class PlacedModelDefaults
    {
        internal readonly struct SkinReference
        {
            public readonly UnrealPackage Package;
            public readonly int Index;
            internal SkinReference(UnrealPackage package, int index) { Package = package; Index = index; }
        }

        internal struct Settings
        {
            public bool Hidden, PawnStateGate, Pawn, WizardCard, UseAuthoredMeshPivot;
            public float DrawScale, CollisionRadius;
            internal float? EyeHeight;
            public string AnimSequence;
            public float? AnimFrame, AnimRate;
            public bool AnimLoop;
            public string BumpLineSet, BumpLinePrefix;
            public bool UseBumpLines, RandomBumpLines;
            public bool BumpCollides, BumpBlocksPlayer, CouldWatchForHarry;
            public string AlarmEvent;
            public float WatchDistance, NotifyDistance, GroundRunSpeed;
            public string RunAnimName;
            public float CollisionHeight, SavedPrePivotZ;
            public Vector3 PrePivot;
            public bool AlignBottom, AlignBottomAlways, CollideWorld, Static;
            public byte PhysicsMode, CollideType, RenderStyle;

            internal Dictionary<int,SkinReference> ClassSkins;

            internal bool TrySpriteTexture(ActorProperties props, out SkinReference texture)
            {
                const int textureSlot = -2;
                if (props.SkinOverrides != null && props.SkinOverrides.TryGetValue(textureSlot, out int reference))
                {
                    texture = new SkinReference(props.SkinPackage, reference);
                    return reference != 0;
                }
                texture = default;
                return ClassSkins != null && ClassSkins.TryGetValue(textureSlot, out texture);
            }

            internal bool ApplyAnimation(CharacterModel model, ActorProperties props = null) =>
                model.ApplyPlacedAnimation(props?.AnimSequence ?? AnimSequence, props?.AnimLoop ?? AnimLoop,
                    props?.AnimRate ?? AnimRate, props?.AnimFrame ?? AnimFrame ?? 0f);

            internal Dictionary<int,SkinReference> ResolveSkins(ActorProperties props)
            {
                var resolved = ClassSkins == null ? new Dictionary<int,SkinReference>() : new Dictionary<int,SkinReference>(ClassSkins);
                if (props.SkinOverrides != null)
                    foreach (var pair in props.SkinOverrides)
                        if (pair.Value == 0) resolved.Remove(pair.Key);
                        else resolved[pair.Key] = new SkinReference(props.SkinPackage, pair.Value);
                return resolved;
            }

            public bool IsWalkingPawn(ActorProperties props) => Pawn && !(props.Static ?? Static) && (props.PhysicsMode ?? PhysicsMode) == 1;

            public bool ResolveAlignment(ActorProperties props, out float collisionHeight, out Vector3 prePivot)
            {
                collisionHeight = props.HasCollisionHeightOverride ? props.CollisionHeight : CollisionHeight;
                prePivot = props.HasPrePivotOverride ? props.PrePivot : PrePivot;
                prePivot.y += props.SavedPrePivotZ ?? SavedPrePivotZ;
                return (props.AlignBottomAlways ?? AlignBottomAlways) ||
                    ((props.AlignBottom ?? AlignBottom) && (props.CollideWorld ?? CollideWorld) &&
                    (props.PhysicsMode ?? PhysicsMode) != 0 && (props.HasCollideTypeOverride ? props.CollideType : CollideType) != 3);
            }
        }

        private readonly Dictionary<string, UnrealPackage> packages =
            new Dictionary<string, UnrealPackage>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, PackageExport> classes =
            new Dictionary<string, PackageExport>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<PackageExport, Settings> cache = new Dictionary<PackageExport, Settings>();

        public PlacedModelDefaults(params UnrealPackage[] sources)
        {
            foreach (var source in sources)
            {
                string name = Path.GetFileNameWithoutExtension(source.Path);
                packages.Add(name, source);
                foreach (var e in source.Exports)
                    if (e.ClassIndex == 0) classes.Add(name + "." + e.Name, e);
            }
        }

        internal Settings Get(string owner, string className)
        {
            if (!packages.TryGetValue(owner, out var package) ||
                !classes.TryGetValue(owner + "." + className, out var cls))
                return new Settings { DrawScale = 1f };
            if (cache.TryGetValue(cls, out var value)) return value;
            var parent = new Settings { DrawScale = 1f };
            if (cls.SuperIndex > 0) parent = Get(owner, package.ObjectName(cls.SuperIndex));
            else if (cls.SuperIndex < 0)
            {
                var import = package.Imports[-cls.SuperIndex - 1];
                parent = Get(package.ObjectName(import.OuterIndex), import.Name);
            }
            // UClass serialization only writes overridden array elements.
            // Copy this class's skin table on first change to keep siblings independent.
            bool copiedSkins = false;
            for (int slot = -2; slot < 8; slot++)
            {
                string property = slot == -2 ? "Texture" : slot == -1 ? "Skin" : "MultiSkins";
                if (!TaggedDefaults.TryObject(package, cls, property, out int reference, Math.Max(0,slot))) continue;
                if (!copiedSkins)
                {
                    parent.ClassSkins = parent.ClassSkins == null ? new Dictionary<int,SkinReference>() :
                        new Dictionary<int,SkinReference>(parent.ClassSkins);
                    copiedSkins = true;
                }
                if (reference == 0) parent.ClassSkins.Remove(slot);
                else parent.ClassSkins[slot] = new SkinReference(package,reference);
            }
            TaggedDefaults.TryByte(package, cls, "Style", ref parent.RenderStyle);
            if (TaggedDefaults.TryFloat(package, cls, "DrawScale", out float scale)) parent.DrawScale = scale;
            if (TaggedDefaults.TryName(package, cls, "AnimSequence", out var animation)) parent.AnimSequence = animation;
            if (TaggedDefaults.TryFloat(package, cls, "AnimFrame", out var frame)) parent.AnimFrame = frame;
            if (TaggedDefaults.TryFloat(package, cls, "AnimRate", out var rate)) parent.AnimRate = rate;
            if (TaggedDefaults.TryBool(package, cls, "bAnimLoop", out var loop)) parent.AnimLoop = loop;
            if (TaggedDefaults.TryString(package, cls, "BumpLineSet", out var set)) parent.BumpLineSet = set;
            if (TaggedDefaults.TryString(package, cls, "BumpLineSetPrefix", out var prefix)) parent.BumpLinePrefix = prefix;
            if (TaggedDefaults.TryBool(package, cls, "bUseBumpLine", out bool useBump)) parent.UseBumpLines = useBump;
            if (TaggedDefaults.TryBool(package, cls, "bDoRandomBumpLine", out bool randomBump)) parent.RandomBumpLines = randomBump;
            if (TaggedDefaults.TryBool(package, cls, "bCollideActors", out bool bumpCollides)) parent.BumpCollides = bumpCollides;
            if (TaggedDefaults.TryBool(package, cls, "bBlockPlayers", out bool bumpBlocks)) parent.BumpBlocksPlayer = bumpBlocks;
            if (TaggedDefaults.TryBool(package, cls, "bCouldWatchForHarry", out bool watch)) parent.CouldWatchForHarry = watch;
            if (TaggedDefaults.TryName(package, cls, "EventName", out var alarmEvent)) parent.AlarmEvent = alarmEvent;
            if (TaggedDefaults.TryFloat(package, cls, "fWatchForHarryDist", out var watchDist)) parent.WatchDistance = watchDist;
            if (TaggedDefaults.TryFloat(package, cls, "fNotifyOthersHearDistance", out var hearDist)) parent.NotifyDistance = hearDist;
            if (TaggedDefaults.TryFloat(package, cls, "GroundRunSpeed", out var runSpeed)) parent.GroundRunSpeed = runSpeed;
            if (TaggedDefaults.TryName(package, cls, "RunAnimName", out var runAnim)) parent.RunAnimName = runAnim;
            const float unit = .0254f;
            if (TaggedDefaults.TryFloat(package, cls, "CollisionRadius", out float radius)) parent.CollisionRadius = radius * unit;
            if (TaggedDefaults.TryFloat(package, cls, "EyeHeight", out float eyeHeight)) parent.EyeHeight = eyeHeight * unit;
            if (TaggedDefaults.TryFloat(package, cls, "CollisionHeight", out float halfHeight))
                parent.CollisionHeight = halfHeight * unit;
            if (TaggedDefaults.TryFloat(package, cls, "SavedPrePivotZ", out float stairOffset))
                parent.SavedPrePivotZ = stairOffset * unit;
            if (TaggedDefaults.TryVector(package, cls, "PrePivot", out float x, out float y, out float z))
                parent.PrePivot = new Vector3(y,z,x) * unit;
            TaggedDefaults.TryByte(package, cls, "Physics", ref parent.PhysicsMode);
            TaggedDefaults.TryByte(package, cls, "CollideType", ref parent.CollideType);
            if (TaggedDefaults.TryBool(package, cls, "bStatic", out bool fixedInWorld)) parent.Static = fixedInWorld;
            if (TaggedDefaults.TryBool(package, cls, "bAlignBottom", out bool bottom)) parent.AlignBottom = bottom;
            if (TaggedDefaults.TryBool(package, cls, "bAlignBottomAlways", out bool always)) parent.AlignBottomAlways = always;
            if (TaggedDefaults.TryBool(package, cls, "bCollideWorld", out bool collide)) parent.CollideWorld = collide;
            if (TaggedDefaults.TryBool(package, cls, "bHidden", out bool hidden)) parent.Hidden = hidden;
            if (owner.Equals("Engine", StringComparison.OrdinalIgnoreCase) &&
                className.Equals("Pawn", StringComparison.OrdinalIgnoreCase)) parent.Pawn = true;
            if (owner.Equals("HGame", StringComparison.OrdinalIgnoreCase) &&
                className.Equals("HPawn", StringComparison.OrdinalIgnoreCase)) parent.PawnStateGate = true;
            if (owner.Equals("HGame", StringComparison.OrdinalIgnoreCase) &&
                className.Equals("WizardCardIcon", StringComparison.OrdinalIgnoreCase)) parent.WizardCard = true;
            if (owner.Equals("HGame", StringComparison.OrdinalIgnoreCase) &&
                (className.Equals("BronzeCauldron", StringComparison.OrdinalIgnoreCase) ||
                 className.Equals("CauldronMixing", StringComparison.OrdinalIgnoreCase) ||
                 className.Equals("BossRailMove", StringComparison.OrdinalIgnoreCase) ||
                 className.Equals("SpellLessonShape", StringComparison.OrdinalIgnoreCase)))
                parent.UseAuthoredMeshPivot = true;
            cache.Add(cls, parent);
            return parent;
        }
    }
}
